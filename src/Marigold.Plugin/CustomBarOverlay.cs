using System;
using System.Collections.Generic;
using System.IO;
using Sandbox.Graphics;
using Sandbox.ModAPI;
using VRageMath;
using VRageRender;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed class CustomBarSource
        {
            public string Name;
            public string GroupName = "";
            public IMyTerminalBlock[] Blocks;
        }

        private sealed class CustomBarView
        {
            public CustomHealthBar Bar;
            public CustomHealthBar Aligned;
            public bool Dynamic;
            public CustomHealthBars.Observation Health;
        }

        private CustomBarView[] customBarViews = new CustomBarView[0];
        private ShipProfile customAlignedProfile;
        private List<CustomHealthBar> defaultBars = new List<CustomHealthBar>();
        private List<CustomHealthBar> dynamicBars = new List<CustomHealthBar>();
        private readonly Dictionary<string, string> failedPatterns = new Dictionary<string, string>();
        private string DefaultBarPath => Path.Combine(Path.GetDirectoryName(settingsPath), "default-bars.txt");
        private bool defaultsUnreadable;
        private double nextMembership;
        private bool memberLimitReported;
        private ShipProfile dynamicProfile;

        private void ReadDefaultBars()
        {
            try
            {
                if (!File.Exists(DefaultBarPath)) return;
                if (new FileInfo(DefaultBarPath).Length > 65536) throw new InvalidDataException("Default bar file too large.");
                defaultBars = DefaultBars.Parse(File.ReadAllText(DefaultBarPath));
            }
            catch (Exception e)
            {
                defaultsUnreadable = true;
                VRage.Utils.MyLog.Default.WriteLineAndConsole("[Marigold] Default bars: " + e.Message);
            }
        }

        private void ChangeDefaultBar(CustomHealthBar source, bool remove)
        {
            if (defaultsUnreadable) throw new InvalidDataException("Repair default-bars.txt before editing default bars.");
            var next = new List<CustomHealthBar>(defaultBars);
            if (remove) next.RemoveAll(item => item.Id == source.Id);
            else
            {
                if (source.Live) CountMatches(source.Pattern);
                DefaultBars.Merge(next, new[] { source });
            }
            SaveDefaultBars(next);
        }

        private int SaveDefaultDisplay()
        {
            var next = new List<CustomHealthBar>(defaultBars);
            int count = 0;
            if (grid != null && references.TryGetValue(grid, out var binding) && previewBlocks == null && recoveryPreview == null)
                count = DefaultBars.Merge(next, profileStore.Find(binding.ProfileId).CustomBars);
            if (count > 0 && defaultsUnreadable)
                throw new InvalidDataException("Repair default-bars.txt before editing default bars.");
            DisplaySettings.Save(settingsPath, controls);
            if (count > 0) SaveDefaultBars(next);
            return count;
        }

        private void SaveDefaultBars(List<CustomHealthBar> next)
        {
            DisplaySettings.SaveText(DefaultBarPath, DefaultBars.Encode(next));
            defaultBars = next;
            nextMembership = 0;
            RefreshReference("Updating default bars.");
        }

        private int CountMatches(string pattern, List<string> names = null)
        {
            var match = new BarNameMatch(pattern);
            int count = 0;
            if (grid != null)
                foreach (var block in grid.GetFatBlocks())
                    if (block is IMyTerminalBlock terminal && terminal.CubeGrid == grid && match.Matches(terminal.CustomName))
                    {
                        count++;
                        if (names != null)
                        {
                            var p = terminal.Position;
                            names.Add(terminal.CustomName + " (" + p.X + ", " + p.Y + ", " + p.Z + ")");
                        }
                    }
            names?.Sort(StringComparer.OrdinalIgnoreCase);
            return count;
        }

        // Read game objects on the update thread. The worker receives only immutable member samples.
        private void RefreshMembership(Reference binding, double now)
        {
            if (binding == null) return;
            var profile = profileStore.Find(binding.ProfileId);
            if (ReferenceEquals(dynamicProfile, profile) && now < nextMembership) return;
            nextMembership = now + 2;
            if (dynamicProfile?.Id != profile.Id)
            {
                dynamicBars.Clear();
                failedPatterns.Clear();
                memberLimitReported = false;
            }
            dynamicProfile = profile;
            if (defaultBars.Count == 0 && !profile.CustomBars.Exists(bar => bar.Live) && dynamicBars.Count == 0) return;
            var rules = profile.CustomBars.FindAll(bar => bar.Live);
            if (defaultBars.Count != 0)
                rules.AddRange(DefaultBars.Inherited(defaultBars, profile.CustomBars, UsesSavedShipLayout));
            var next = new List<CustomHealthBar>();
            var blocks = new List<IMyTerminalBlock>();
            if (rules.Exists(bar => bar.Live))
                foreach (var block in grid.GetFatBlocks())
                    if (block is IMyTerminalBlock terminal && terminal.CubeGrid == grid) blocks.Add(terminal);
            var groups = new List<IMyBlockGroup>();
            if (rules.Exists(bar => !bar.Live))
                MyAPIGateway.TerminalActionsHelper?.GetTerminalSystemForGrid(grid)?.GetBlockGroups(groups);
            int remaining = CustomHealthBars.MaximumMembers;
            bool overLimit = false;
            foreach (var rule in rules)
            {
                if (failedPatterns.TryGetValue(rule.Id, out var failed) && failed == rule.Pattern) continue;
                var members = new Dictionary<Point3, BlockSample>();
                try
                {
                    var source = blocks;
                    var matcher = rule.Live ? new BarNameMatch(rule.Pattern) : null;
                    if (!rule.Live)
                    {
                        source = new List<IMyTerminalBlock>();
                        foreach (var group in groups)
                            if (string.Equals(group.Name, rule.GroupName, StringComparison.OrdinalIgnoreCase))
                                group.GetBlocks(source, block => block.CubeGrid == grid);
                    }
                    foreach (var block in source)
                    {
                        if (block.CubeGrid != grid || matcher != null && !matcher.Matches(block.CustomName)) continue;
                        var p = block.Position;
                        var position = new Point3(p.X, p.Y, p.Z);
                        if (observation.TrySample(position, out var sample)) members[position] = sample;
                    }
                }
                catch (InvalidOperationException e)
                {
                    failedPatterns[rule.Id] = rule.Pattern;
                    commandUtilities?.ShowMessage("Marigold", rule.Name + ": " + e.Message);
                    continue;
                }
                var bar = LiveMembers.Resolve(rule, FindCustomBar(dynamicBars, rule.Id), members,
                    position => observation.TrySample(position, out _));
                if (bar == null) continue;
                if (bar.Members.Length > remaining)
                {
                    overLimit = true;
                    break;
                }
                remaining -= bar.Members.Length;
                next.Add(bar);
            }
            if (overLimit && !memberLimitReported)
                commandUtilities?.ShowMessage("Marigold", "Live bars reached 250,000 members. Narrow the name patterns.");
            memberLimitReported = overLimit;
            if (CustomHealthBars.Same(dynamicBars, next)) return;
            dynamicBars = next;
            lastObservationGeneration = -1;
        }

        private AnchorFrame customAlignedAnchor;
        private readonly Dictionary<string, CustomHealthBar> customAlignedMembers = new Dictionary<string, CustomHealthBar>();

        private static CustomHealthBar FindCustomBar(List<CustomHealthBar> bars, string id)
        {
            if (bars != null)
                foreach (var bar in bars)
                    if (bar.Id == id)
                        return bar;
            return null;
        }

        private void ResetCustomBarHealth()
        {
            barTrails = null;
            alerts.Reset();
            dynamicProfile = null;
            dynamicBars.Clear();
            failedPatterns.Clear();
            customBarViews = new CustomBarView[0];
            customAlignedProfile = null;
            customAlignedMembers.Clear();
        }

        // Prepare immutable expected members on the update thread, only when profile/alignment changes.
        private CustomBarView[] CustomBarsForBuild(Reference binding, bool preview)
        {
            if (preview || binding == null)
                return new CustomBarView[0];

            var profile = profileStore.Find(binding.ProfileId);
            if (profile.CustomBars.Count == 0 && dynamicBars.Count == 0)
                return new CustomBarView[0];
            if (!ReferenceEquals(profile, customAlignedProfile) || !ReferenceHistory.SameAnchor(binding.Anchor, customAlignedAnchor))
            {
                customAlignedMembers.Clear();
                foreach (var bar in profile.CustomBars)
                    if (!bar.Live) customAlignedMembers.Add(bar.Id, new CustomHealthBar
                    {
                        Id = bar.Id,
                        Name = bar.Name,
                        GroupName = bar.GroupName,
                        Layout = bar.Layout,
                        Members = ProfileAlignment.Transform(bar.Members, binding.Anchor, false)
                    });
                customAlignedProfile = profile;
                customAlignedAnchor = binding.Anchor;
            }
            var views = new List<CustomBarView>();
            foreach (var bar in profile.CustomBars)
                if (!bar.Live) views.Add(new CustomBarView
                {
                    Bar = bar,
                    Aligned = customAlignedMembers[bar.Id]
                });
            foreach (var bar in dynamicBars)
                views.Add(new CustomBarView { Bar = bar, Aligned = bar, Dynamic = true });
            return views.ToArray();
        }

        // Condition counting shares the geometry worker and its observation, never the draw/update loop.
        private static void BuildCustomBarHealth(CustomBarView[] views, BlockSample[] snapshot)
        {
            if (views.Length == 0)
                return;
            var live = new Dictionary<Point3, BlockSample>();
            foreach (var block in snapshot)
                live[block.Position] = block;
            foreach (var view in views)
                view.Health = CustomHealthBars.Observe(view.Aligned, live, view.Bar);
        }

        private List<CustomBarSource> CustomBarSources(bool groups, string search)
        {
            if (grid == null)
                throw new InvalidOperationException("Sit in the ship you want to customize first.");
            var terminal = MyAPIGateway.TerminalActionsHelper?.GetTerminalSystemForGrid(grid);
            if (terminal == null)
                throw new InvalidOperationException("The ship terminal is still loading. Try again shortly.");
            var result = new List<CustomBarSource>();
            search = (search ?? "").Trim();
            if (groups)
            {
                var available = new List<IMyBlockGroup>();
                terminal.GetBlockGroups(available);
                foreach (var group in available)
                {
                    if (group.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    var members = new List<IMyTerminalBlock>();
                    group.GetBlocks(members, block => block.CubeGrid == grid);
                    if (members.Count > 0)
                        result.Add(new CustomBarSource
                        {
                            Name = group.Name,
                            GroupName = group.Name,
                            Blocks = members.ToArray()
                        });
                }
            }
            else
            {
                var available = new List<IMyTerminalBlock>();
                terminal.GetBlocks(available);
                foreach (var block in available)
                {
                    if (block.CubeGrid != grid || block.CustomName.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    result.Add(new CustomBarSource
                    {
                        Name = block.CustomName + " (" + block.Position.X + ", " + block.Position.Y + ", " + block.Position.Z + ")",
                        Blocks = new[] { block }
                    });
                }
            }
            result.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
            return result;
        }

        private BlockSample[] CustomBarMembers(CustomBarSource source, out Dictionary<Point3, string> labels,
            bool fromGroupSnapshot = false)
        {
            var profile = SelectedProfile();
            Reference binding;
            if (profile.Blocks == null || !references.TryGetValue(grid, out binding))
                throw new InvalidOperationException("Capture or load a baseline before adding a custom bar.");
            if (recoveryPreview != null || previewBlocks != null)
                throw new InvalidOperationException("Finish or cancel the baseline preview first.");
            if (!fromGroupSnapshot && !string.IsNullOrEmpty(source.GroupName))
            {
                source = CustomBarSources(true, source.GroupName).Find(item => item.GroupName == source.GroupName);
                if (source == null)
                    throw new InvalidOperationException("Terminal group not found. This bar keeps its saved block list and continues updating damage and repairs.");
            }

            labels = new Dictionary<Point3, string>();
            var selectedNames = new List<string>();
            var selected = new List<BlockSample>();
            foreach (var block in source.Blocks)
            {
                if (block.CubeGrid != grid)
                    continue;
                var slim = grid.GetCubeBlock(block.Position);
                if (slim != null)
                {
                    selected.Add(GridObservation.Read(slim));
                    selectedNames.Add(block.CustomName);
                }
            }
            var local = ProfileAlignment.Transform(selected.ToArray(), binding.Anchor, true);
            var baseline = new Dictionary<Point3, BlockSample>();
            foreach (var expected in profile.Blocks)
                baseline[expected.Position] = expected;
            var members = new List<BlockSample>();
            for (int i = 0; i < local.Length; i++)
            {
                var block = local[i];
                BlockSample expected;
                if (baseline.TryGetValue(block.Position, out expected) && CustomHealthBars.SameMember(expected, block))
                {
                    string label = selectedNames[i]?.Trim();
                    if (labels.Count < CustomHealthBars.MaxSegments && !string.IsNullOrEmpty(label))
                        labels[expected.Position] = label.Length <= 64 ? label :
                            label.Substring(0, char.IsHighSurrogate(label[63]) ? 63 : 64);
                    members.Add(expected);
                }
            }
            if (members.Count == 0 && !fromGroupSnapshot)
                throw new InvalidOperationException("No matching baseline blocks in this selection. Choose another block or update the baseline.");
            return members.ToArray();
        }

        private static void AddMemberLabels(CustomHealthBar bar, Dictionary<Point3, string> labels)
        {
            if (bar.GroupName.Length == 0 || bar.Members.Length > CustomHealthBars.MaxSegments) return;
            for (int i = 0; i < bar.Members.Length; i++)
                if (!bar.Aliases.ContainsKey(i) && labels.TryGetValue(bar.Members[i].Position, out var label))
                    bar.Aliases[i] = label;
        }

        private string SaveCustomBar(CustomHealthBar bar)
        {
            if (string.IsNullOrWhiteSpace(bar.Name))
                throw new InvalidOperationException("Enter a name for this bar.");
            if (bar.Live)
            {
                CountMatches(bar.Pattern);
                failedPatterns.Remove(bar.Id);
            }
            var updated = SelectedProfile().Copy();
            int index = updated.CustomBars.FindIndex(item => item.Id == bar.Id);
            if (index < 0)
                updated.CustomBars.Add(bar.Copy());
            else
                updated.CustomBars[index] = bar.Copy();
            profileStore.Put(updated);
            alerts.Remove(bar.Id);
            RefreshReference("Custom bar saved; updating its health.");
            return "Custom bar saved for this ship and baseline version.";
        }

        private string DeleteCustomBar(string id)
        {
            var updated = SelectedProfile().Copy();
            updated.CustomBars.RemoveAll(bar => bar.Id == id);
            profileStore.Put(updated);
            alerts.Remove(id);
            customBarViews = Array.FindAll(customBarViews, view => view.Bar.Id != id);
            // Its combat look goes with it.
            if (combatBars.Remove(id))
            {
                combatBarViews.Remove(id);
                try { DisplaySettings.SaveCombatBars(settingsPath, combatBars); }
                catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
                {
                    VRage.Utils.MyLog.Default.WriteLineAndConsole("[Marigold] Combat bar layouts: " + e.Message);
                }
            }
            RefreshReference("Custom bar deleted.");
            return "Custom bar deleted. The ship baseline is unchanged.";
        }

        private string RefreshCustomGroup(CustomHealthBar bar)
        {
            if (string.IsNullOrEmpty(bar.GroupName))
                return "Single-block bars update damage and repairs automatically. Create another bar to track a different block.";
            var source = CustomBarSources(true, bar.GroupName).Find(item => item.GroupName == bar.GroupName);
            if (source == null)
                return "Terminal group not found. This bar keeps its saved block list and continues updating damage and repairs.";
            var members = CustomBarMembers(source, out var labels);
            var updated = CustomHealthBars.Refresh(bar, members);
            AddMemberLabels(updated, labels);
            SaveCustomBar(updated);
            return "Tracked blocks updated from the terminal group. Damage and repairs continue to update automatically.";
        }

        private void DrawCustomHealthBars(Vector2 screen)
        {
            if (customBarViews.Length == 0 || !references.TryGetValue(grid, out var binding))
                return;

            // The current profile supplies layout and name even while counts are rebuilding.
            var profile = profileStore.Find(binding.ProfileId);
            var editorDraft = panel?.CustomBarPreview;
            foreach (var view in customBarViews)
            {
                var saved = view.Dynamic ? view.Bar : FindCustomBar(profile.CustomBars, view.Bar.Id);
                if (saved == null)
                    continue;
                var draft = FindCustomBar(hudLayoutPreview?.CustomBars, saved.Id);
                if (draft == null && editorDraft?.Id == saved.Id)
                    draft = editorDraft;
                var shown = draft ?? saved;
                if (draft == null && flightOverride != null && combatBars.TryGetValue(saved.Id, out var combatLook))
                    shown = CombatBarView(saved, combatLook);
                DrawCustomBar(screen, view, shown, draft != null);
                if (editorDraft?.PreviewSourceId == saved.Id)
                    DrawCustomBar(screen, view, editorDraft, true);
            }
        }

        // The bar as the combat layout draws it. The wrapper keeps its own transient fault timers.
        private CustomHealthBar CombatBarView(CustomHealthBar saved, HealthBarLayout layout)
        {
            if (!combatBarViews.TryGetValue(saved.Id, out var view))
                combatBarViews[saved.Id] = view = new CustomHealthBar { Id = saved.Id };
            view.Name = saved.Name;
            view.GroupName = saved.GroupName;
            view.Members = saved.Members;
            view.Aliases = saved.Aliases;
            view.Layout = layout.FollowSegments(saved.Layout);
            return view;
        }

        private static void DrawSegmentNumber(RectangleF cell, string text, double opacity)
        {
            const float scale = .42f;
            Vector2 full = MyGuiManager.GetScreenSizeFromNormalizedSize(Vector2.One, true);
            Vector2 safe = MyGuiManager.GetScreenSizeFromNormalizedSize(Vector2.One);
            Vector2 size = MyGuiManager.MeasureString("White", text, scale);
            float left = cell.X + (cell.Width - size.X * safe.X) / 2;
            float top = cell.Y + (cell.Height - size.Y * safe.Y) / 2;
            MyGuiManager.DrawString("White", text, new Vector2(left / full.X, top / full.Y), scale,
                new Color(255, 255, 255, (byte)(255 * opacity)), useFullClientArea: true);
        }

        private void DrawCustomBar(Vector2 screen, CustomBarView view, CustomHealthBar bar, bool preview)
        {
            var layout = bar.Layout;
            if (!layout.Enabled)
                return;
            var health = view.Health;
            // Editor drafts hold rules, while the worker view holds their current members.
            if (view.Dynamic && bar.Members != view.Bar.Members) bar = view.Bar;
            int total = bar.Members.Length;
            if (view.Aligned.Members.Length != total || total == 0) return;
            var style = BarEffects.Resolve(layout, controls.DefaultBarStyle);
            // Oversized live groups fall back to a combined bar. Keep the layout
            // instance stable so the damage trail survives from frame to frame.
            bool individual = layout.Mode == BarMode.Individual && total <= CustomHealthBars.MaxIndividual;
            int count = individual ? total : 1;
            int columns = layout.ColumnsFor(total), rows = layout.RowsFor(total);
            var bounds = HudLayoutGeometry.Bar(screen, layout, false, layout.Mode == BarMode.Segmented ? rows : count);
            float rowHeight = (bounds.Height - (layout.Label ? HudLayoutGeometry.BarLabelHeight : 0) - 2 * (rows - 1)) / rows;
            float gap = HudLayoutGeometry.Gap(screen, layout, count);
            bool crowded = layout.Mode == BarMode.Segmented && (total > CustomHealthBars.MaxSegments || bounds.Width < columns * 4 || rowHeight < 2);
            // Segment numbers need room. When they do not fit, the bar shows its combined integrity as before.
            bool segmentNumbers = layout.Mode == BarMode.Segmented && layout.SegmentPercent && !crowded
                && rowHeight >= 10 && HudLayoutGeometry.SegmentNumbersFit(bounds.Width, columns);
            double weakestFraction = double.NaN;
            // The visibility rules follow the weakest segment only while the bar shows each segment's percentage,
            // so what you see always matches the rule. Warnings follow every segment either way.
            if (segmentNumbers)
            {
                var weakest = CustomHealthBars.Weakest(bar, health);
                if (weakest.Maximum > 0) weakestFraction = weakest.Sum / weakest.Maximum;
            }
            for (int i = 0; i < count; i++)
            {
                var item = HudLayoutGeometry.Item(bounds, layout.Horizontal, i, count, gap);
                MemberHealth member = default;
                if (individual && (health.Details == null ||
                    !health.Details.TryGetValue(bar.Members[i].Position, out member)))
                    continue;

                if (!preview && layout.Visibility != BarVisibility.Always)
                {
                    bool disabled = individual ? member.State == 2 || member.State == 3
                        : health.Counts[2] + health.Counts[3] > 0;
                    bool fault = disabled || (individual ? member.State == 1 : health.Counts[1] > 0);
                    double fraction = individual ? (member.State == 4 ? double.NaN : member.Fraction)
                        : !double.IsNaN(weakestFraction) ? weakestFraction
                        : health.Integrity.KnownFraction;
                    if (bar.FaultUntil == null || bar.FaultUntil.Length != count)
                        bar.FaultUntil = new double[count];
                    if (!ShowBar(layout, fault, disabled, fraction, ref bar.FaultUntil[i],
                        individual ? member.State == 4 : health.Integrity.Unknown > 0)) continue;
                }

                if (layout.Label)
                {
                    string text = individual ? bar.Caption(i) : bar.Name;
                    if (!layout.TitleOnly)
                    {
                        if (layout.Mode == BarMode.States)
                            text += ": " + health.Counts[0] + "/" + total + " " + UiText.Get(controls.Language, "healthy blocks");
                        else if (individual)
                            text += ": " + (member.State == 4 ? "?" : IntegrityTotals.Format(member.Fraction));
                        else if (!segmentNumbers)
                            text += ": " + health.Integrity.Percent;
                        if (crowded) text += " (" + UiText.Get(controls.Language, "Combined integrity") + ")";
                    }
                    float caption = Math.Min(HudLayoutGeometry.BarLabelHeight, item.Height - 4);
                    MyGuiManager.DrawString("White", text, new Vector2(item.X / screen.X, item.Y / screen.Y),
                        .45f * caption / HudLayoutGeometry.BarLabelHeight,
                        new Color(255, 255, 255, (byte)(255 * layout.Opacity)),
                        useFullClientArea: true, maxTextWidth: item.Width / screen.X);
                    item.Y += caption;
                    item.Height -= caption;
                }
                var background = new RectangleF(item.X - 2, item.Y - 2, item.Width + 4, item.Height + 4);
                MyRenderProxy.DrawSprite(Texture, ref background, null, new Color(12, 22, 32, (byte)(210 * layout.Opacity)), 0, false, false);
                var paint = new BarPaint(style, item, count);
                if (layout.Mode == BarMode.States)
                {
                    double offset = 0;
                    for (int state = 0; state < health.Counts.Length; state++)
                    {
                        double portion = (double)health.Counts[state] / total;
                        DrawPortion(item, offset, portion, state, layout.Opacity, paint);
                        offset += portion;
                    }
                    if (paint.Trail)
                        DrawTrail(item, layout, paint, BarEffects.HealthyFraction(health.Counts[0], total, health.Counts[4]),
                            0, 1, bar.Members);
                }
                else if (individual)
                    DrawMember(item, member, layout, paint, i, bar.Members);
                else if (layout.Mode == BarMode.Segmented && !crowded && health.Details != null)
                {
                    for (int slot = 0; slot < total; slot++)
                        if (health.Details.TryGetValue(bar.Members[slot].Position, out member))
                        {
                            var cell = HudLayoutGeometry.SegmentCell(item, slot, columns, rows);
                            DrawMember(cell, member, layout, new BarPaint(style, cell, total, segmentNumbers), slot, bar.Members);
                        }
                    if (segmentNumbers)
                    {
                        for (int slot = 0; slot < total; slot++)
                            if (health.Details.TryGetValue(bar.Members[slot].Position, out member))
                                DrawSegmentNumber(HudLayoutGeometry.SegmentCell(item, slot, columns, rows),
                                    member.State == 4 ? "?" : IntegrityTotals.Format(member.Fraction), layout.Opacity);
                    }
                }
                else
                    DrawIntegrity(item, health.Integrity, layout, paint, 0, 1, bar.Members);
            }
        }
    }
}
