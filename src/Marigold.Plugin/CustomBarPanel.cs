using System;
using System.Collections.Generic;
using Sandbox.Graphics.GUI;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private string customBarId;
            private CustomHealthBar customBarDraft;
            private bool customGroupSource;
            private string customSearch = "";
            private string customName = "My custom bar";
            private Action pendingSourceRefresh;
            private List<CustomBarSource> customSources;

            public CustomHealthBar CustomBarPreview
            {
                get { return tab == 22 ? customBarDraft : null; }
            }

            private CustomHealthBar SelectedCustomBar()
            {
                var profile = owner.SelectedProfile();
                var bar = FindCustomBar(profile.CustomBars, customBarId);
                if (bar == null)
                    throw new InvalidOperationException("Select a custom bar first.");
                return bar;
            }

            private void ConfirmCustomAction(string key, Action action, string prompt = null)
            {
                if (confirm != key)
                {
                    confirm = key;
                    Status(prompt ?? "Click the same action again to confirm. No changes yet.");
                    return;
                }
                confirm = null;
                action();
            }

            private void CustomBars()
            {
                Intro("Watch one named block or a terminal group. Each custom bar belongs to this ship and its saved baseline versions.");
                ShipProfile profile;
                try
                {
                    profile = owner.SelectedProfile();
                    if (profile.Blocks == null)
                        throw new InvalidOperationException("Capture or load a baseline before adding a custom bar.");
                }
                catch (InvalidOperationException e)
                {
                    Note(e.Message);
                    PrimaryAction("Set up a baseline", () => Switch(1));
                    return;
                }
                PrimaryAction("Add custom bar...", () =>
                {
                    if (profile.CustomBars.Count >= CustomHealthBars.MaximumBars)
                        throw new InvalidOperationException("Limit: 16 custom bars per ship.");
                    customSources = null;
                    customSearch = "";
                    customName = T("My custom bar");
                    Switch(21);
                });
                if (profile.CustomBars.Count == 0)
                {
                    Note("No custom bars yet. Add one for a block or terminal group you want to watch.");
                    return;
                }
                Heading("Your custom bars");
                var names = new List<string>();
                foreach (var bar in profile.CustomBars)
                    names.Add(bar.Name + " (" + bar.Members.Length + " " + T("saved blocks") + ")");
                int selected = profile.CustomBars.FindIndex(item => item.Id == customBarId);
                if (selected < 0)
                    customBarId = profile.CustomBars[selected = 0].Id;
                ChoiceField("Custom health bar", names.ToArray(), selected, i =>
                {
                    customBarId = profile.CustomBars[i].Id;
                    confirm = null;
                });
                ActionControl("Edit bar", () =>
                {
                    customBarDraft = SelectedCustomBar().Copy();
                    Switch(22);
                });
                Note("Damage and repairs update automatically. Destroyed blocks remain tracked as missing.");
                Heading("After changing a terminal group");
                Note("Use Update tracked blocks only when you want to add or remove tracked group members. It is not needed for repairs.");
                ActionControl("Update tracked blocks", () =>
                {
                    var bar = SelectedCustomBar();
                    if (string.IsNullOrEmpty(bar.GroupName))
                    {
                        Status("Single-block bars update damage and repairs automatically. Create another bar to track a different block.");
                        return;
                    }
                    ConfirmCustomAction("refresh-custom-" + bar.Id, () =>
                    {
                        string message = owner.RefreshCustomGroup(bar);
                        RecreateControls(false);
                        Status(message);
                    }, "Update the tracked list to the group's current blocks? Members absent from that list stop counting. Click again to confirm.");
                });
                Heading("Remove a bar");
                ActionControl("Delete custom bar", () =>
                {
                    var bar = SelectedCustomBar();
                    ConfirmCustomAction("delete-custom-" + bar.Id, () =>
                    {
                        string message = owner.DeleteCustomBar(bar.Id);
                        customBarId = null;
                        RecreateControls(false);
                        Status(message);
                    });
                });
                Note("Deleting a custom bar leaves the ship baseline unchanged.");
            }

            private void CreateCustomBar()
            {
                Intro("Choose what to watch, then give the bar a name. Only blocks present in your saved baseline can be tracked.");
                var name = TextField("Bar name", customName, 128);
                name.TextChanged += box => customName = box.Text;
                var track = ChoiceField("Track", new[] { "Single block", "Terminal group" }, customGroupSource ? 1 : 0);
                var search = TextField("Find by name", customSearch, 128);
                var choice = ChoiceField("Block or terminal group", Array.Empty<string>(), 0);
                var result = TextRow("");

                List<CustomBarSource> available = null;
                // Input callbacks run while the game enumerates the form. Only queue work here.
                Action refresh = () =>
                {
                    choice.ClearItems();
                    choice.Enabled = false;
                    customSources = null;
                    result.Text = "";
                    if (available == null)
                        available = owner.CustomBarSources(customGroupSource, "");
                    string query = customSearch.Trim();
                    var matches = available.FindAll(item => item.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                    for (int i = 0; i < matches.Count; i++)
                        choice.AddItem(i, matches[i].Name, sort: false);
                    customSources = matches;
                    if (matches.Count == 0)
                        result.Text = T("No matching blocks or groups. Try another name or check your baseline.");
                    else
                    {
                        choice.SelectItemByKey(0, false);
                        choice.Enabled = true;
                    }
                };
                Action queueSearch = () =>
                {
                    customSearch = search.Text;
                    customGroupSource = track.GetSelectedKey() == 1;
                    pendingSourceRefresh = refresh;
                };
                Action reload = () =>
                {
                    available = null;
                    queueSearch();
                };
                track.ItemSelected += () => reload();
                search.TextChanged += box => queueSearch();
                search.EnterPressed += box => queueSearch();
                ActionControl("Find", reload);
                queueSearch();
                Note("Damage and repairs update automatically. The tracked block list stays fixed until you choose to update it.");
                PrimaryAction("Create bar", () =>
                {
                    int index = (int)choice.GetSelectedKey();
                    if (pendingSourceRefresh != null || customSources == null || index < 0 || index >= customSources.Count)
                        throw new InvalidOperationException("Choose a block or terminal group first.");
                    if (string.IsNullOrWhiteSpace(name.Text))
                        throw new InvalidOperationException("Enter a name for this bar.");
                    var source = customSources[index];
                    var bar = CustomHealthBars.Create(name.Text, source.GroupName, owner.CustomBarMembers(source));
                    bar.Layout.X = .45;
                    bar.Layout.Y = .20 + owner.SelectedProfile().CustomBars.Count * .045;
                    string message = owner.SaveCustomBar(bar);
                    customBarId = bar.Id;
                    Back();
                    Status(message);
                });
                ActionControl("Cancel", Back);
            }

            private void CustomBarLayout()
            {
                if (customBarDraft == null)
                    customBarDraft = SelectedCustomBar().Copy();
                var draft = customBarDraft;
                Intro("Changes preview on the HUD. Save bar keeps this ship's edits; leaving this page discards unsaved edits.");
                var name = TextField("Bar name", draft.Name, 128);
                name.TextChanged += box => draft.Name = box.Text;
                CheckField("Show this bar", draft.Layout.Enabled, value => draft.Layout.Enabled = value);
                CheckField("Show its label", draft.Layout.Label, value => draft.Layout.Label = value);
                PrimaryAction("Save bar", () =>
                {
                    draft.Name = draft.Name.Trim();
                    string message = owner.SaveCustomBar(draft);
                    Back();
                    Status(message);
                });
                ActionControl("Cancel", Back);
                ActionControl("Reset layout", () =>
                {
                    int index = owner.SelectedProfile().CustomBars.FindIndex(bar => bar.Id == draft.Id);
                    draft.Layout = new HealthBarLayout
                    {
                        Enabled = true,
                        X = .45,
                        Y = .20 + Math.Max(0, index) * .045
                    };
                    RecreateControls(false);
                });
                Note("Use Arrange HUD to move or resize this bar.");
            }
        }
    }
}
