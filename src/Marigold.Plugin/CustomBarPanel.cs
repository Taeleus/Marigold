using System;
using System.Collections.Generic;
using Sandbox.Graphics.GUI;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private int selectedMember;
            private bool rebuildBarEditor;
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
                GroupTemplates(profile);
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
                ActionRow("Edit bar", () =>
                {
                    selectedMember = 0;
                    customBarDraft = SelectedCustomBar().Copy();
                    Switch(22);
                }, "Duplicate", () =>
                {
                    if (owner.SelectedProfile().CustomBars.Count >= CustomHealthBars.MaximumBars)
                        throw new InvalidOperationException("Limit: 16 custom bars per ship.");
                    selectedMember = 0;
                    customBarDraft = CustomHealthBars.Duplicate(SelectedCustomBar());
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

            private void GroupTemplates(ShipProfile destination)
            {
                if (destination.CustomBars.Count >= CustomHealthBars.MaximumBars) return;
                var sources = new List<ShipProfile>();
                var names = new List<string>();
                foreach (var source in owner.profileStore.Profiles)
                {
                    if (source.Id == destination.Id || !source.CustomBars.Exists(b => b.GroupName.Length > 0)) continue;
                    sources.Add(source);
                    names.Add("#" + source.Number + " " + source.Name);
                }
                if (sources.Count == 0) return;
                var list = ChoiceField("Copy group bars from", names.ToArray(), 0, i => confirm = null, translateItems: false);
                Note("Matches exact terminal group names on this ship. Existing bars and missing groups are skipped.");
                ActionControl("Match groups", () =>
                {
                    var source = sources[(int)list.GetSelectedKey()];
                    ConfirmCustomAction("groups-" + source.Id, () =>
                    {
                        if (!ReferenceEquals(owner.SelectedProfile(), destination))
                            throw new InvalidOperationException("The active baseline changed. Reopen Custom bars.");
                        var updated = destination.Copy();
                        var groups = owner.CustomBarSources(true, "");
                        Dictionary<Point3, string> labels = null;
                        var report = CustomHealthBars.MatchGroups(updated, source.CustomBars, group =>
                        {
                            var candidates = groups.FindAll(item => item.GroupName == group);
                            return candidates.Count == 1
                                ? owner.CustomBarMembers(candidates[0], out labels, fromGroupSnapshot: true)
                                : null;
                        }, copy => AddMemberLabels(copy, labels));
                        if (report.Added > 0)
                        {
                            CustomHealthBars.Validate(updated);
                            owner.profileStore.Put(updated);
                            owner.RefreshReference("Updating group bars.");
                            RecreateControls(false);
                        }
                        Status(string.Format(T("Added {0} | Existing {1} | No match {2} | Oversized {3} | No room {4}"),
                            report.Added, report.Existing, report.Unmatched, report.Oversized, report.Full));
                    });
                });
            }

            private static string[] BarTypes(bool group)
            {
                return group
                    ? new[] { "Block states", "Combined integrity", "Segmented integrity", "Individual integrity" }
                    : new[] { "Block states", "Integrity" };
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
                var mode = ChoiceField("Display type", BarTypes(customGroupSource), customGroupSource ? 2 : 1);
                Note("Fill shows remaining integrity. Color shows block state. Group integrity is weighted by maximum integrity.");
                bool showingGroup = customGroupSource;
                bool visible = true, label = true, simple = false;
                CheckField("Show this bar", visible, value => visible = value);
                CheckField("Show its label", label, value => label = value);
                CheckField("Simple label", simple, value => simple = value);

                List<CustomBarSource> available = null;
                // Input callbacks run while the game enumerates the form. Only queue work here.
                Action refresh = () =>
                {
                    if (showingGroup != customGroupSource)
                    {
                        showingGroup = customGroupSource;
                        mode.ClearItems();
                        var types = BarTypes(showingGroup);
                        for (int i = 0; i < types.Length; i++) mode.AddItem(i, T(types[i]), sort: false);
                        mode.SelectItemByKey(showingGroup ? 2 : 1, false);
                    }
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
                Note("Individual bars support 32 blocks. Narrow segmented bars show combined integrity. Resize in Arrange HUD.");
                PrimaryAction("Create bar", () =>
                {
                    int index = (int)choice.GetSelectedKey();
                    if (pendingSourceRefresh != null || customSources == null || index < 0 || index >= customSources.Count)
                        throw new InvalidOperationException("Choose a block or terminal group first.");
                    if (string.IsNullOrWhiteSpace(name.Text))
                        throw new InvalidOperationException("Enter a name for this bar.");
                    var source = customSources[index];
                    var members = owner.CustomBarMembers(source, out var labels);
                    var bar = CustomHealthBars.Create(name.Text, source.GroupName, members);
                    AddMemberLabels(bar, labels);
                    bar.Layout.Mode = (BarMode)mode.GetSelectedKey();
                    bar.Layout.Enabled = visible;
                    bar.Layout.Label = label;
                    bar.Layout.TitleOnly = simple;
                    bar.Layout.X = .45;
                    bar.Layout.Y = .20 + owner.SelectedProfile().CustomBars.Count * .045;
                    string message = owner.SaveCustomBar(bar);
                    customBarId = bar.Id;
                    Back();
                    Status(message);
                });
                ActionControl("Cancel", Back);
            }

            private void MemberEditor(CustomHealthBar draft)
            {
                Heading("Member order and names");
                var names = new string[draft.Members.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    var p = draft.Members[i].Position;
                    names[i] = (i + 1) + ". " + draft.Caption(i) + " (" + p.X + ", " + p.Y + ", " + p.Z + ")";
                }
                ChoiceField("Member", names, selectedMember, i =>
                {
                    if (i < 0) return;
                    selectedMember = i;
                    rebuildBarEditor = true;
                }, translateItems: false);
                int index = selectedMember;
                var alias = TextField("HUD name", draft.Caption(index), 64);
                alias.TextChanged += box =>
                {
                    if (string.IsNullOrWhiteSpace(box.Text)) draft.Aliases.Remove(index);
                    else draft.Aliases[index] = box.Text.Trim();
                };
                ActionRow("Move earlier", () => MoveMember(draft, index, -1),
                    "Move later", () => MoveMember(draft, index, 1));
                Note("Names appear on individual bars. Changing them here leaves terminal names alone.");
            }

            private void MoveMember(CustomHealthBar draft, int index, int direction)
            {
                int next = index + direction;
                if (next < 0 || next >= draft.Members.Length) return;
                draft.Swap(index, next);
                selectedMember = next;
                rebuildBarEditor = true;
            }

            private void CustomBarLayout()
            {
                if (customBarDraft == null)
                {
                    selectedMember = 0;
                    customBarDraft = SelectedCustomBar().Copy();
                }
                var draft = customBarDraft;
                Intro("Changes preview on the HUD. Save bar keeps this ship's edits; leaving this page discards unsaved edits.");
                var name = TextField("Bar name", draft.Name, 128);
                name.TextChanged += box => draft.Name = box.Text;
                bool group = draft.GroupName.Length > 0;
                ChoiceField("Display type", BarTypes(group), (int)draft.Layout.Mode, i =>
                {
                    if (i < 0) return;
                    var next = (BarMode)i;
                    if (next == BarMode.Individual && draft.Members.Length > CustomHealthBars.MaxIndividual)
                        Status("Individual integrity supports up to 32 blocks. Choose another display type.");
                    else if (next == BarMode.Segmented && draft.Members.Length > CustomHealthBars.MaxSegments)
                        Status("Use Combined integrity for groups over 512 blocks.");
                    else
                    {
                        draft.Layout.Mode = next;
                        if (next != BarMode.Individual)
                            draft.Layout.Width = Math.Max(HealthBarLayout.MinWidth, draft.Layout.Width);
                        Status("");
                    }
                    rebuildBarEditor = true;
                });
                CheckField("Show this bar", draft.Layout.Enabled, value => draft.Layout.Enabled = value);
                VisibilityRule(draft.Layout);
                ChoiceField("Warn below total integrity", new[] { "Off", "25%", "50%", "75%" },
                    draft.Layout.AlertPercent / 25, index => draft.Layout.AlertPercent = index * 25);
                CheckField("Show its label", draft.Layout.Label, value => draft.Layout.Label = value);
                CheckField("Simple label", draft.Layout.TitleOnly, value => draft.Layout.TitleOnly = value);
                if (group && draft.Layout.Mode >= BarMode.Segmented)
                {
                    if (draft.Layout.Mode == BarMode.Individual)
                        CheckField("Horizontal stack", draft.Layout.Horizontal, value =>
                        {
                            draft.Layout.Horizontal = value;
                            if (!value)
                                draft.Layout.Width = Math.Max(HealthBarLayout.MinWidth, draft.Layout.Width);
                        });
                    if (draft.Members.Length <= CustomHealthBars.MaxSegments)
                        MemberEditor(draft);
                    Note("Individual bars support 32 blocks. Narrow segmented bars show combined integrity. Resize in Arrange HUD.");
                }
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
                    var bars = owner.SelectedProfile().CustomBars;
                    int index = bars.FindIndex(bar => bar.Id == draft.Id);
                    if (index < 0) index = bars.Count;
                    draft.Layout = new HealthBarLayout
                    {
                        Mode = draft.Layout.Mode,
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
