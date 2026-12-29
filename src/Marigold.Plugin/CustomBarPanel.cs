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

            private void AddCustomBar()
            {
                var profile = owner.SelectedProfile();
                if (profile.Blocks == null)
                    throw new InvalidOperationException("Capture or load a baseline before adding a custom bar.");
                if (profile.CustomBars.Count >= CustomHealthBars.MaximumBars)
                    throw new InvalidOperationException("Limit: 16 custom bars per ship.");
                customSources = null;
                customSearch = "";
                customName = T("My custom bar");
                Switch(21);
            }

            private void EditCustomBar()
            {
                selectedMember = 0;
                customBarDraft = SelectedCustomBar().Copy();
                Switch(22);
            }

            private void DuplicateCustomBar()
            {
                if (owner.SelectedProfile().CustomBars.Count >= CustomHealthBars.MaximumBars)
                    throw new InvalidOperationException("Limit: 16 custom bars per ship.");
                selectedMember = 0;
                customBarDraft = CustomHealthBars.Duplicate(SelectedCustomBar());
                Switch(22);
            }

            private void CustomBars()
            {
                Intro("Watch one block, a terminal group or a live name match. Edit a group or name match to copy it to your default layout.");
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
                PrimaryAction("Add custom bar...", AddCustomBar);
                if (owner.defaultBars.Count > 0)
                {
                    Heading("Default custom bars");
                    Note("Ships using your default inherit these bars. A ship bar with the same name takes priority.");
                    var selectedDefault = owner.defaultBars[0];
                    ChoiceField("Default bar", owner.defaultBars.ConvertAll(bar => bar.Name).ToArray(), 0,
                        i => selectedDefault = owner.defaultBars[i], translateItems: false);
                    ActionControl("Remove from default layout", () =>
                        ConfirmCustomAction("remove-default-" + selectedDefault.Id, () =>
                        {
                            owner.ChangeDefaultBar(selectedDefault, true);
                            RecreateControls(false);
                            Status("Removed from default layout.");
                        }));
                }
                GroupTemplates(profile);
                if (profile.CustomBars.Count == 0)
                {
                    Note("No ship-specific bars yet. Add one to track blocks on this ship.");
                    return;
                }
                Heading("Your custom bars");
                var names = new List<string>();
                foreach (var bar in profile.CustomBars)
                    names.Add(bar.Live ? bar.Name + " (" + bar.Pattern + ")" : bar.Name + " (" + bar.Members.Length + " " + T("saved blocks") + ")");
                int selected = profile.CustomBars.FindIndex(item => item.Id == customBarId);
                if (selected < 0)
                    customBarId = profile.CustomBars[selected = 0].Id;
                ChoiceField("Custom health bar", names.ToArray(), selected, i =>
                {
                    customBarId = profile.CustomBars[i].Id;
                    confirm = null;
                });
                ActionRow("Edit bar", EditCustomBar, "Duplicate", DuplicateCustomBar);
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

            // Dropdown lists cut long entries off mid-word, so shorten them ourselves.
            internal static string Shorten(string text, int length)
            {
                return text == null || text.Length <= length ? text : text.Substring(0, length - 1).TrimEnd() + "\u2026";
            }

            private static string[] BarTypes(bool group)
            {
                return group
                    ? new[] { "Block states", "Combined", "Segmented", "Individual" }
                    : new[] { "Block states", "Integrity" };
            }

            private void CreateCustomBar()
            {
                Note("Name match tracks all results, including new blocks. Use spaces or * between terms, ; for alternatives or regex: for a regular expression.");
                MyGuiControlTextbox name = null, search = null;
                MyGuiControlCombobox track = null, choice = null, mode = null;
                MyGuiControlLabel result = null;
                bool visible = true, label = true, simple = false;
                var segments = new HealthBarLayout { SegmentPercent = true };
                MyGuiControlCombobox columns = null;
                MyGuiControlCheckbox percentages = null;
                Columns(() =>
                {
                    Heading("What to watch");
                    track = ChoiceField("Track", new[] { "Single block", "Terminal group", "Name match" }, customGroupSource ? 1 : 0);
                    search = TextField("Find by name", customSearch, 128);
                    columns = SegmentRowField(segments);
                    percentages = CheckField("Show each segment's percentage", true, on => segments.SegmentPercent = on);
                }, () =>
                {
                    Heading("Bar settings");
                    name = TextField("Bar name", customName, 128);
                    name.TextChanged += box => customName = box.Text;
                    mode = ChoiceField("Display type", BarTypes(customGroupSource), customGroupSource ? 2 : 1);
                    BarStyleField(segments);
                    CheckField("Show this bar", visible, value => visible = value);
                    CheckField("Show its label", label, value => label = value);
                    CheckField("Simple label", simple, value => simple = value);
                });
                // Full width, so long block and group names fit in the dropdown and its open list.
                choice = ChoiceField("Block or group", Array.Empty<string>(), 0, null, true, .8f);
                result = TextRow("");
                var matchedNames = new List<string>();
                choice.ItemSelected += () =>
                {
                    int key = (int)choice.GetSelectedKey();
                    if (key >= 0 && key < matchedNames.Count)
                        result.Text = matchedNames.Count + " | " + matchedNames[key];
                    else if (customSources != null && key >= 0 && key < customSources.Count)
                        result.Text = customSources[key].Name;
                };
                Action updateSegments = () => columns.Enabled = percentages.Enabled = mode.GetSelectedKey() == (int)BarMode.Segmented;
                mode.ItemSelected += () => updateSegments();
                updateSegments();
                bool showingGroup = customGroupSource, matching = false;
                List<CustomBarSource> available = null;
                // Input callbacks run while the game enumerates the form. Only queue work here.
                Action refresh = () =>
                {
                    if (showingGroup != (customGroupSource || matching))
                    {
                        showingGroup = customGroupSource || matching;
                        mode.ClearItems();
                        var types = BarTypes(showingGroup);
                        for (int i = 0; i < types.Length; i++) mode.AddItem(i, T(types[i]), sort: false);
                        mode.SelectItemByKey(showingGroup ? 2 : 1, false);
                        updateSegments();
                    }
                    matchedNames.Clear();
                    choice.ClearItems();
                    choice.Enabled = false;
                    customSources = null;
                    result.Text = "";
                    if (matching)
                    {
                        if (customSearch.Trim().Length == 0) return;
                        int count = owner.CountMatches(customSearch.Trim(), matchedNames);
                        for (int i = 0; i < count; i++) choice.AddItem(i, matchedNames[i], sort: false);
                        if (count > 0) choice.SelectItemByKey(0, false);
                        choice.Enabled = count > 0;
                        result.Text = T("Matching blocks") + ": " + count + ". " + T("All matches are tracked.");
                        return;
                    }
                    if (available == null)
                        available = owner.CustomBarSources(customGroupSource, "");
                    string query = customSearch.Trim();
                    var matches = available.FindAll(item => item.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                    for (int i = 0; i < matches.Count; i++)
                        choice.AddItem(i, Shorten(matches[i].Name, 48), sort: false);
                    customSources = matches;
                    if (matches.Count == 0)
                        result.Text = T("No matches. Try another name.");
                    else
                    {
                        choice.SelectItemByKey(0, false);
                        choice.Enabled = true;
                        result.Text = matches[0].Name;
                    }
                };
                Action queueSearch = () =>
                {
                    customSearch = search.Text;
                    customGroupSource = track.GetSelectedKey() == 1;
                    matching = track.GetSelectedKey() == 2;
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
                queueSearch();
                Note("Individual bars hold up to 100 blocks. Damage and repairs update automatically. Resize in Arrange HUD.");
                ButtonRow(new[] { "Find", "Create bar", "Cancel" }, new Action[]
                {
                    reload,
                    CreateBar,
                    Back
                });

                void CreateBar()
                {
                    int index = (int)choice.GetSelectedKey();
                    if (pendingSourceRefresh != null) throw new InvalidOperationException("Wait for the search to finish.");
                    if (!matching && (customSources == null || index < 0 || index >= customSources.Count))
                        throw new InvalidOperationException("Choose a block or terminal group first.");
                    if (string.IsNullOrWhiteSpace(name.Text))
                        throw new InvalidOperationException("Enter a name for this bar.");
                    CustomHealthBar bar;
                    if (matching)
                    {
                        if (string.IsNullOrWhiteSpace(search.Text)) throw new InvalidOperationException("Enter a name pattern.");
                        bar = new CustomHealthBar { Name = name.Text.Trim(), Pattern = search.Text.Trim() };
                    }
                    else
                    {
                        var source = customSources[index];
                        var members = owner.CustomBarMembers(source, out var labels);
                        bar = CustomHealthBars.Create(name.Text, source.GroupName, members);
                        AddMemberLabels(bar, labels);
                    }
                    bar.Layout.Mode = (BarMode)mode.GetSelectedKey();
                    bar.Layout.Style = segments.Style;
                    if (bar.Layout.Mode == BarMode.Segmented)
                    {
                        bar.Layout.SegmentPercent = segments.SegmentPercent;
                        bar.Layout.SegmentColumns = segments.SegmentColumns;
                    }
                    else bar.Layout.SegmentPercent = false;
                    bar.Layout.Enabled = visible;
                    bar.Layout.Label = label;
                    bar.Layout.TitleOnly = simple;
                    bar.Layout.X = .45;
                    bar.Layout.Y = .20 + owner.SelectedProfile().CustomBars.Count * .045;
                    string message = owner.SaveCustomBar(bar);
                    customBarId = bar.Id;
                    Back();
                    Status(message);
                }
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

            private MyGuiControlCombobox SegmentRowField(HealthBarLayout layout, Action changed = null)
            {
                var options = new string[CustomHealthBars.MaxSegments + 1];
                options[0] = "Single row";
                for (int i = 1; i < options.Length; i++) options[i] = i.ToString();
                return ChoiceField("Segments per row", options, layout.SegmentColumns, i =>
                {
                    layout.SegmentColumns = i;
                    changed?.Invoke();
                });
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
                bool group = draft.Live || draft.GroupName.Length > 0;
                if (draft.Live)
                {
                    var pattern = TextField("Name match", draft.Pattern, 128);
                    pattern.TextChanged += box => draft.Pattern = box.Text.Trim();
                    var matches = ChoiceField("Matching blocks", Array.Empty<string>(), 0, null, true, .76f);
                    void ListMatches()
                    {
                        matches.ClearItems();
                        matches.Enabled = false;
                        var names = new List<string>();
                        int count = owner.CountMatches(draft.Pattern, names);
                        for (int i = 0; i < count; i++) matches.AddItem(i, names[i], sort: false);
                        matches.Enabled = count > 0;
                        if (count > 0) matches.SelectItemByKey(0, false);
                        Status(T("Matching blocks") + ": " + count);
                    }
                    ActionControl("Count matching blocks", ListMatches);
                }
                ChoiceField("Display type", BarTypes(group), (int)draft.Layout.Mode, i =>
                {
                    if (i < 0) return;
                    var next = (BarMode)i;
                    if (next == BarMode.Individual && draft.Members.Length > CustomHealthBars.MaxIndividual)
                        Status("Individual integrity supports up to 100 blocks. Choose another display type.");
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
                BarStyleField(draft.Layout);
                CheckField("Show this bar", draft.Layout.Enabled, value => draft.Layout.Enabled = value);
                VisibilityRule(draft.Layout);
                ChoiceField(draft.Layout.Mode == BarMode.Segmented ? "Warn below per segment" : "Warn below total integrity", new[] { "Off", "25%", "50%", "75%" },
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
                    if (draft.Layout.Mode == BarMode.Segmented)
                    {
                        SegmentRowField(draft.Layout);
                        CheckField("Show each segment's percentage", draft.Layout.SegmentPercent,
                            value => draft.Layout.SegmentPercent = value);
                        Note("Each segment warns on its own, not the group total. Numbers need a wide bar.");
                    }
                    if (draft.Members.Length > 0 && draft.Members.Length <= CustomHealthBars.MaxSegments)
                        MemberEditor(draft);
                    Note("Individual bars support 100 blocks. Narrow segmented bars show combined integrity. Resize in Arrange HUD.");
                }
                if (group)
                {
                    Note("Copy this bar and its position to ships using your default. A matching default name is replaced.");
                    ActionControl("Add to default layout", () =>
                        ConfirmCustomAction("default-" + draft.Id, () =>
                        {
                            owner.ChangeDefaultBar(draft, false);
                            Status("Default bar saved.");
                        }));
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
                        SegmentPercent = draft.Layout.Mode == BarMode.Segmented,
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
