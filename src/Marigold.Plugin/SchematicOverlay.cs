using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using HarmonyLib;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Gui;
using Sandbox.Graphics;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace Marigold
{
    internal sealed partial class SchematicOverlay : IDisposable
    {
        private const string PatchId = "Marigold.Schematic.0.2";
        private const string Texture = "Textures\\GUI\\Blank.dds";
        private static SchematicOverlay active;
        private Harmony harmony;
        private MyCubeGrid grid;
        private GridObservation observation;
        private int observationRevision = -1;
        private Point3[] points = new Point3[0];
        private readonly IntegrityAlerts alerts = new IntegrityAlerts();

        private readonly OffensiveDefinitions weaponDefinitions;
        private readonly CombatMonitor combatMonitor = new CombatMonitor();
        private readonly CombatActivity combatActivity = new CombatActivity();

        public SchematicOverlay(OffensiveDefinitions definitions)
        {
            weaponDefinitions = definitions;
        }

        private bool HasCombatBars()
        {
            foreach (var bar in controls.HealthBars.Bars)
                if (bar.Enabled && bar.Visibility == BarVisibility.Combat) return true;
            bool combatLook = controls.CombatHud && controls.UseCombatLayout;
            foreach (var view in customBarViews)
            {
                if (view.Bar.Layout.Enabled && view.Bar.Layout.Visibility == BarVisibility.Combat) return true;
                if (combatLook && combatBars.TryGetValue(view.Bar.Id, out var own) && own.Enabled && own.Visibility == BarVisibility.Combat)
                    return true;
            }
            return false;
        }

        // An owned neutral may opt into detection. Never count debris or friendly co-owners as neutral.
        private bool IsEnemyGrid(VRage.Game.Entity.MyEntity entity)
        {
            var target = entity as IMyCubeGrid;
            var player = MyAPIGateway.Session?.LocalHumanPlayer;
            if (target == null || player == null || target.BigOwners == null) return false;
            bool neutral = false, friendly = false;
            foreach (long owner in target.BigOwners)
            {
                if (owner == 0) continue;
                var relation = player.GetRelationTo(owner);
                if (relation == VRage.Game.MyRelationsBetweenPlayerAndBlock.Enemies) return true;
                if (relation == VRage.Game.MyRelationsBetweenPlayerAndBlock.Neutral) neutral = true;
                else friendly = true;
            }
            return controls.CountsAsThreat(false, neutral, friendly);
        }

        private readonly PdcMonitor pdcMonitor = new PdcMonitor
        {
            IsOn = block => (block as Sandbox.ModAPI.Ingame.IMyFunctionalBlock)?.Enabled ?? true
        };
        private PdcMonitor.Readiness pdcStatus;
        // Which view the ship is being drawn in, so view-specific opacity follows it.
        private bool drawingExpanded;

        // The warning shows only while WeaponCore reports enemies or torpedoes, and checks the PDCs only then.
        private void UpdatePdcWarning(double now)
        {
            if (!controls.CombatHud || !controls.Visible || !controls.PdcWarning || grid == null || previewBlocks != null || recoveryPreview != null
                || !PdcMonitor.HasQuery(weaponDefinitions.WeaponApi))
            {
                pdcMonitor.Stop();
                pdcStatus = default;
                return;
            }
            pdcStatus = combatActivity.Recent(CombatTrigger.Enemy | CombatTrigger.Torpedoes, now, PdcHoldSeconds)
                ? pdcMonitor.Sample(grid, weaponDefinitions.WeaponApi, now) : default;
        }

        private const double PdcHoldSeconds = 4;

        private void DrawPdcWarning()
        {
            if (!controls.CombatHud || !controls.Visible || MyHud.MinimalHud || pdcStatus.Ready || pdcStatus.Total == 0 || grid == null || faulted || MyAPIGateway.Gui == null
                || MyAPIGateway.Gui.IsCursorVisible || MyHud.CutsceneHud)
                return;
            string off = pdcStatus.Off > 0 ? pdcStatus.Off + " " + UiText.Get(controls.Language, "off") : null;
            string reason = off;
            // A fast pulse reads at a glance. Never fade fully out.
            double pulse = .65 + .35 * Math.Sin(clock.Elapsed.TotalSeconds * 10);
            var color = new Color(255, 40, 40, (byte)(255 * pulse));
            DrawCentered(UiText.Get(controls.Language, "PDCs NOT READY"), .38f, 1.7f, color);
            DrawCentered(reason, .44f, 1f, color);
        }

        // Centers text on the real screen. DrawString aligns using safe-area units but positions in full-client units,
        // so on wide or non-16:9 screens its own centering drifts off to one side.
        private static void DrawCentered(string text, float centerY, float scale, Color color)
        {
            if (string.IsNullOrEmpty(text))
                return;
            Vector2 screen = MyGuiManager.GetScreenSizeFromNormalizedSize(Vector2.One, true);
            Vector2 safe = MyGuiManager.GetScreenSizeFromNormalizedSize(Vector2.One);
            Vector2 size = MyGuiManager.MeasureString("White", text, scale);
            float left = (screen.X - size.X * safe.X) / 2;
            float top = screen.Y * centerY - size.Y * safe.Y / 2;
            MyGuiManager.DrawString("White", text, new Vector2(left / screen.X, top / screen.Y), scale, color,
                useFullClientArea: true);
        }

        private void UpdateCombat(double now, bool visible)
        {
            if (!controls.CombatHud || !visible || !controls.Visible)
            {
                combatMonitor.Stop();
                combatActivity.ClearSignals();
                enemySound.Reset();
                torpedoSound.Reset();
                return;
            }
            bool hudFeature = (controls.CombatHud && (controls.ExpandInCombat || (controls.UseCombatLayout && combatLayout != null)))
                || HasCombatBars();
            var triggers = hudFeature ? controls.CombatTriggers & ~CombatTrigger.Damage : CombatTrigger.None;
            // The PDC warning needs both signals even when the HUD ignores them.
            if (controls.PdcWarning) triggers |= CombatTrigger.Enemy | CombatTrigger.Torpedoes;
            // Sounds read the same signals, and only while one of them is switched on.
            if (controls.Sounds.Enemy) triggers |= CombatTrigger.Enemy;
            if (controls.Sounds.Torpedo) triggers |= CombatTrigger.Torpedoes;
            if (triggers == CombatTrigger.None || previewBlocks != null || recoveryPreview != null)
            {
                combatMonitor.Stop();
                combatActivity.ClearSignals();
                // A pause is quiet, not a restart: what is still there afterwards does not sound again.
                if (controls.Sounds.Enemy) enemySound.Observe(now, false); else enemySound.Reset();
                if (controls.Sounds.Torpedo) torpedoSound.Observe(now, false); else torpedoSound.Reset();
                return;
            }
            combatMonitor.IsEnemy = IsEnemyGrid;
            combatActivity.Observe(now, combatMonitor.Sample(grid, weaponDefinitions.WeaponApi, triggers, now));
            UpdateSounds(now);
        }

        private readonly SoundEdge enemySound = new SoundEdge(15, 5), torpedoSound = new SoundEdge(10, 5);

        private static readonly VRage.Audio.MyGuiSounds[] SoundCues =
        {
            VRage.Audio.MyGuiSounds.HudGPSNotification1, VRage.Audio.MyGuiSounds.HudGPSNotification2,
            VRage.Audio.MyGuiSounds.HudGPSNotification3, VRage.Audio.MyGuiSounds.HudLockingSuccess,
            VRage.Audio.MyGuiSounds.HudLockingLost, VRage.Audio.MyGuiSounds.HudBleep, VRage.Audio.MyGuiSounds.HudErrorMessage
        };

        internal static string[] SoundCueNames => new[]
        {
            "Notification 1", "Notification 2", "Notification 3", "Lock acquired", "Lock lost", "Blip", "Error"
        };

        // The game's own sound call, so it follows the game's volume and mute. A failure is never fatal.
        internal static void PlayCue(int cue)
        {
            if (cue < 0 || cue >= SoundCues.Length) return;
            try { Sandbox.Game.GUI.MyGuiAudio.PlaySound(SoundCues[cue]); }
            catch (Exception e) { VRage.Utils.MyLog.Default.WriteLine("[Marigold] Combat sound: " + e.Message); }
        }

        private void UpdateSounds(double now)
        {
            var sounds = controls.Sounds;
            if (sounds.Enemy && CombatMonitor.HasEnemyQuery(weaponDefinitions.WeaponApi))
            {
                if (enemySound.Observe(now, combatActivity.Recent(CombatTrigger.Enemy, now, 2))) PlayCue(sounds.EnemyCue);
            }
            else enemySound.Reset();
            if (sounds.Torpedo && CombatMonitor.HasInboundQuery(weaponDefinitions.WeaponApi))
            {
                if (torpedoSound.Observe(now, combatActivity.Recent(CombatTrigger.Torpedoes, now, 2))) PlayCue(sounds.TorpedoCue);
            }
            else torpedoSound.Reset();
        }

        private void ObserveAlerts(BlockSample[] reference)
        {
            if (reference == null || !health.HasBaseline)
            {
                alerts.Reset();
                return;
            }
            alerts.Begin(reference);
            for (int i = 1; i < ShipHealth.Names.Length; i++)
                alerts.Observe(ShipHealth.Names[i], UiText.Get(controls.Language, ShipHealth.Names[i]),
                    controls.CombatHud && controls.CriticalAlerts ? 25 : 0, health.Integrity[i]);
            // While the combat layout is showing, a custom bar's alert follows its combat look.
            bool combatLook = controls.CombatHud && controls.UseCombatLayout && combatLayout != null && InCombat;
            var systems = (combatLook ? combatLayout : controls).HealthBars.Bars;
            for (int i = 0; i < systems.Length; i++)
            {
                var rule = systems[i];
                if (!rule.Enabled || rule.Mode != BarMode.Segmented || rule.AlertPercent == 0) continue;
                for (int slot = 0; slot < health.SegmentCount(i); slot++)
                {
                    var caption = i == 0 ? UiText.Get(controls.Language, ShipHealth.Names[slot + 1])
                        : UiText.Get(controls.Language, ShipHealth.Names[i]) + " " + (slot + 1);
                    alerts.Observe("system:" + i + "#" + slot, caption, rule.AlertPercent, health.Segment(i, slot));
                }
            }
            foreach (var view in customBarViews)
            {
                var layout = combatLook && combatBars.TryGetValue(view.Bar.Id, out var own) ? own.FollowSegments(view.Bar.Layout) : view.Bar.Layout;
                CustomHealthBars.ObserveWarnings(alerts, view.Bar, view.Health, layout, view.Dynamic);
            }
            alerts.EndSample();
        }

        private readonly DamagePulse damagePulse = new DamagePulse();
        private double[] pulseStarts = new double[0];
        private HashSet<int> wireMarkers = new HashSet<int>();
        private int[] shadedMarkers = new int[0];
        private readonly List<FillBand> fillBands = new List<FillBand>();
        private ChangeKind[] lineKinds = new ChangeKind[0];
        private bool[] drawLine = new bool[0];
        private int renderedLines, renderedFills, unmergedFills;
        private int mainHullLines;
        private readonly FillRaster fillRaster = new FillRaster();
        private Point3[] rotated = new Point3[0];
        private bool dirty, faulted;
        private int cooldown, reconcile;
        private readonly SchematicControls controls = new SchematicControls();
        private IMyUtilities commandUtilities;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private double lastTime;
        private string caption = "";
        private int classificationRevision = -1;
        private Task<BuildResult> pending;
        private int generation;
        private BlockSample[] lastObservation;
        private int lastObservationGeneration = -1, lastSegmentMask = -1;

        private sealed class Reference
        {
            public BlockSample[] Blocks;
            public string ProfileId;
            public AnchorFrame Anchor;
        }

        private ProfileStore profileStore;
        private string settingsPath;
        private readonly Dictionary<MyCubeGrid, Reference> references = new Dictionary<MyCubeGrid, Reference>();
        private readonly Dictionary<MyCubeGrid, bool> stationByGrid = new Dictionary<MyCubeGrid, bool>();
        private string comparisonReport = "No reference captured.";

        private void ClearReferences()
        {
            CancelRecovery();
            CancelBlueprintPreview();
            blueprintLoad = null;
            blueprint = null;
            converted = null;
            blueprintAnchors.Clear();
            blueprintGrid = -1;
            manualDetached.Clear();
            ResetAssociation();
            foreach (var pair in references)
                pair.Key.OnGridSplit -= OnSplit;
            references.Clear();
            stationByGrid.Clear();
            stationBaselines.Clear();
            generation++;
            comparisonReport = "No reference captured.";
        }

        private void OnSplit(MyCubeGrid original, MyCubeGrid detached)
        {
            CancelRecovery();
            CancelBlueprintPreview();
            Reference reference;
            var controlled = Sandbox.Game.World.MySession.Static?.ControlledEntity?.Entity as IMyShipController;
            if (references.TryGetValue(original, out reference) && controlled != null && controlled.CubeGrid == detached)
            {
                // SE splits preserve block-local coordinates and the grid world basis.
                Detach(original);
                references[detached] = reference;
                detached.OnGridSplit += OnSplit;
                bool station;
                if (stationByGrid.TryGetValue(original, out station))
                    stationByGrid[detached] = station;
            }

            generation++;
            dirty = true;
            cooldown = 0;
        }

        private static BlockSample[] Sample(MyCubeGrid source)
        {
            var result = new List<BlockSample>();
            foreach (var block in source.GetBlocks())
                result.Add(GridObservation.Read(block));
            return result.ToArray();
        }

        private void RefreshReference(string message)
        {
            generation++;
            dirty = true;
            cooldown = 0;
            comparisonReport = message;
        }

        private void ClearDisplayedPreview()
        {
            if (!healthPreview)
                return;

            points = Array.Empty<Point3>();
            shadedMarkers = Array.Empty<int>();
            fillBands.Clear();
            schematicBounds = null;
            mainHullLines = 0;
            health = new ShipHealth();
            healthPreview = false;
        }

        private void Detach(MyCubeGrid target)
        {
            if (target == grid)
            {
                alerts.Reset();
                CancelRecovery();
                CancelBlueprintPreview();
            }

            if (references.Remove(target))
                target.OnGridSplit -= OnSplit;
        }

        private void DeleteProfiles(HashSet<string> ids)
        {
            profileStore.DeleteMany(ids);
            if (recoveryBindingStore == null) RecoveryBindings();
            else PruneRecoveryBindings();
            if (recoveryProfile != null && ids.Contains(recoveryProfile.Id))
                CancelRecovery();
            stationBaselines.Clear();
            var detach = new List<MyCubeGrid>();
            foreach (var pair in references)
                if (ids.Contains(pair.Value.ProfileId))
                    detach.Add(pair.Key);
            foreach (var target in detach)
                Detach(target);
            RefreshReference("Profile deleted.");
        }

        private void BindProfile(ShipProfile profile, AnchorFrame anchor)
        {
            CancelBlueprintPreview();
            health = new ShipHealth();
            healthPreview = false;
            ResetCustomBarHealth();
            CancelRecovery();
            stationBaselines.Clear();
            var closed = new List<MyCubeGrid>();
            foreach (var pair in references)
                if (pair.Key.Closed || pair.Key.MarkedForClose)
                    closed.Add(pair.Key);
            foreach (var old in closed)
                Detach(old);
            if (!references.ContainsKey(grid))
                grid.OnGridSplit += OnSplit;
            controls.Station = profile.Station;
            stationByGrid[grid] = profile.Station;
            LoadShipSettings(profile.Id);
            references[grid] = new Reference
            {
                ProfileId = profile.Id,
                Anchor = anchor,
                Blocks = ProfileAlignment.Transform(profile.Blocks, anchor, false)
            };
            RefreshReference(profile.Blocks == null ? "Profile anchored; use /mg capture." : "Comparison pending.");
        }

        private AnchorFrame SeatedAnchor()
        {
            var cockpit = Sandbox.Game.World.MySession.Static?.ControlledEntity?.Entity as MyCockpit;
            if (cockpit == null || cockpit.CubeGrid != grid)
                throw new InvalidOperationException("Sit in the intended anchor cockpit first.");
            Matrix m;
            cockpit.Orientation.GetMatrix(out m);
            return new AnchorFrame
            {
                Position = new Point3(cockpit.Position.X, cockpit.Position.Y, cockpit.Position.Z),
                Right = new Point3(m.Right.X, m.Right.Y, m.Right.Z),
                Up = new Point3(m.Up.X, m.Up.Y, m.Up.Z),
                Backward = new Point3(m.Backward.X, m.Backward.Y, m.Backward.Z),
                Definition = cockpit.BlockDefinition.Id.ToString(),
                Name = cockpit.CustomName.ToString()
            };
        }

        private string ReferenceCommand(string action)
        {
            if (action == "ui" || action == "quickstart")
            {
                OpenPanel(action == "quickstart");
                return "Marigold controls opened.";
            }
            if (action == "profile force")
                return RecoveryCommand("force");
            if (action.StartsWith("recovery ", StringComparison.Ordinal))
                return RecoveryCommand(action.Substring(9));
            if (DisplayFilter.Contains("capture clear anchor", action) || action == "profile delete")
                CancelRecovery();
            if (action.StartsWith("language ", StringComparison.Ordinal))
            {
                string previous = controls.Language;
                controls.Language = action.Substring(9);
                try
                {
                    DisplaySettings.SavePreferences(settingsPath, controls);
                }
                catch
                {
                    controls.Language = previous;
                    throw;
                }

                return "Interface language saved. Diagnostic messages remain in English.";
            }

            if (action.StartsWith("auto ", StringComparison.Ordinal))
                return AutomationCommand(action.Substring(5));
            if (action.StartsWith("station ", StringComparison.Ordinal))
            {
                if (action != "station status")
                {
                    if (grid == null)
                        return "Control the grid whose station mode you want to change.";
                    bool enabled = action == "station on";
                    if (enabled && !CanUseStationMode())
                        return StationModeRequirement;

                    Reference binding;
                    if (references.TryGetValue(grid, out binding))
                    {
                        var p = profileStore.Find(binding.ProfileId);
                        var updated = p.Copy();
                        updated.Station = enabled;
                        profileStore.Put(updated, true);
                    }

                    controls.Station = enabled;
                    stationByGrid[grid] = enabled;
                }

                UpdateStationConnections(reconcileNow: action == "station status");
                if (action == "station status" && !CanUseStationMode())
                    return StationModeRequirement;
                return "Station mode " + (stationModeActive ? "on" : "off") + ". " + stationStatus;
            }

            if (action.StartsWith("settings ", StringComparison.Ordinal))
            {
                int savedRules = 0;
                if (action == "settings save")
                    savedRules = SaveDefaultDisplay();
                else if (action == "settings load")
                    DisplaySettings.Load(settingsPath, controls);
                else
                    DisplaySettings.Reset(controls);
                bool station;
                controls.Station = grid != null && stationByGrid.TryGetValue(grid, out station) && station;
                ResetAssociation();
                if (action == "settings save")
                    return (UsesSavedShipLayout
                        ? "Default display saved. This ship is set to load its saved layout on reconnect."
                        : "Default display saved.") + (savedRules > 0 ? " Reusable bars saved: " + savedRules + "." : "");
                if (action == "settings load")
                    return UsesSavedShipLayout
                        ? "Default layout loaded for now. This ship will still use its own layout on reconnect."
                        : "Default layout loaded.";
                return "Display settings reset. Use /mg settings save to keep these defaults.";
            }

            if (action.StartsWith("blueprint ", StringComparison.Ordinal))
                return BlueprintCommand(action.Substring(10));
            if (action == "profiles")
            {
                var lines = new List<string>();
                if (profileStore.Warning != null)
                    lines.Add(profileStore.Warning);
                foreach (var p in profileStore.Profiles)
                    lines.Add(p.Number + " | " + p.Name + " | "
                        + (p.Blocks == null ? "anchor only" : p.Blocks.Length + " baseline blocks"));
                return lines.Count == 0 ? "No saved profiles. Sit in a cockpit and use /mg anchor." : string.Join("\n", lines);
            }

            if (action == "recover")
            {
                ProfileStore versions = null;
                if (controls.ProfileArgument != null)
                    versions = Revisions(profileStore.Find(controls.ProfileArgument));
                else if (!profileStore.CanRecover && grid != null && references.ContainsKey(grid))
                    versions = Revisions(SelectedProfile());

                var target = controls.ProfileArgument != null ? versions
                    : ProfileStore.PendingBackup(profileStore, versions, RecoveryBindings());
                target.Recover();
                if (target == recoveryBindingStore) PruneRecoveryBindings();
                if (target != profileStore)
                    return target.StoreName + " backup restored.";
                PruneRecoveryBindings();
                ClearReferences();
                RefreshReference("Select a restored profile.");
                return "Backup restored. Use /mg profile select ID from the matching cockpit.";
            }

            if (action == "profile delete")
            {
                var deleted = profileStore.Find(controls.ProfileArgument);
                DeleteProfiles(new HashSet<string> { deleted.Id });
                return "Deleted profile " + deleted.Name + ". Backup expires on the next profile save.";
            }

            if (grid == null || grid.Closed || grid.MarkedForClose)
                return "Control a ship first.";
            Reference selected;
            references.TryGetValue(grid, out selected);
            if (action == "report")
            {
                UpdateStationConnections(reconcileNow: true);
                return (recoveryPreview != null
                    ? "UNSAVED recovery preview. "
                    : previewBlocks == null ? "" : "UNSAVED blueprint preview. ") + (selected == null
                    ? "No profile selected. Use /mg profiles or /mg anchor. "
                    : "Profile " + profileStore.Find(selected.ProfileId).Number + ". ")
                    + (!controls.Visible ? "Hidden; comparison paused. " : dirty || pending != null ? "Refresh pending. " : "")
                    + comparisonReport + " " + stationStatus;
            }
            if (action == "profile suggest")
            {
                var anchor = SeatedAnchor();
                var current = ProfileAlignment.Transform(Sample(grid), anchor, true);
                var suggestions = new List<Tuple<double, string>>();
                foreach (var p in profileStore.Profiles)
                {
                    if (p.Blocks == null
                        || p.Anchor.Definition != anchor.Definition
                        || Math.Abs(p.GridSize - grid.GridSize) > .001)
                        continue;
                    double score = ProfileSuggestions.Score(p.Blocks, current);
                    suggestions.Add(Tuple.Create(score, p.Number + " | " + p.Name + " | " + score.ToString("P0") + " layout overlap"));
                }

                suggestions.Sort((a, b) => b.Item1.CompareTo(a.Item1));
                var lines = new List<string>();
                foreach (var suggestion in suggestions)
                    lines.Add(suggestion.Item2);
                return lines.Count == 0
                    ? "No compatible saved baselines. Sit in the original anchor cockpit or its equivalent."
                    : string.Join("\n", lines)
                    + "\nSuggestions are not identity checks. Choose with /mg profile select ID; identical ships can tie.";
            }

            if (action == "profile detach")
            {
                manualDetached.Add(grid);
                matchStability.Reset();
                associationStatus = "Manually detached for this session. /mg auto retry to allow matching again.";
                Detach(grid);
                RefreshReference("No profile selected.");
                return "Detached this ship from its profile; saved data is unchanged.";
            }

            if (action == "profile select")
            {
                var profile = profileStore.Find(controls.ProfileArgument);
                var anchor = SeatedAnchor();
                if (profile.Anchor.Definition != anchor.Definition || Math.Abs(profile.GridSize - grid.GridSize) > .001)
                    return "Anchor cockpit definition or grid size does not match this profile.";
                foreach (var pair in references)
                    if (pair.Value.ProfileId == profile.Id
                        && pair.Key != grid
                        && !pair.Key.Closed
                        && !pair.Key.MarkedForClose)
                        return "That profile is attached to another ship this session. Detach it there before reusing it.";
                BindProfile(profile, anchor);
                return "Selected " + profile.Name
                    + " using this cockpit as its saved anchor counterpart. Verify alignment before capturing again.";
            }

            if (action == "anchor")
            {
                var anchor = SeatedAnchor();
                var profile = new ShipProfile
                {
                    Id = selected == null ? Guid.NewGuid().ToString("N") : selected.ProfileId,
                    Name = grid.DisplayName ?? "Unnamed ship",
                    GridSize = grid.GridSize,
                    Anchor = anchor,
                    Station = controls.Station,
                    Blocks = selected == null ? null : ProfileAlignment.Transform(selected.Blocks, anchor, true)
                };
                if (selected != null)
                {
                    var previous = profileStore.Find(selected.ProfileId);
                    foreach (var bar in previous.CustomBars)
                    {
                        var aligned = bar.Copy();
                        var members = ProfileAlignment.Transform(bar.Members, selected.Anchor, false);
                        aligned.Members = ProfileAlignment.Transform(members, anchor, true);
                        profile.CustomBars.Add(aligned);
                    }
                    ArchiveBaseline(profileStore.Find(selected.ProfileId));
                }
                profileStore.Put(profile);
                BindProfile(profile, anchor);
                return "Saved cockpit anchor for " + profile.Name + " (" + profile.Number.ToString() + "). "
                    + (profile.Blocks == null ? "Use /mg capture to save the baseline." : "Existing baseline preserved.");
            }

            if (selected == null && action == "capture")
            {
                var anchor = SeatedAnchor();
                if (previewBlocks != null)
                    return "Accept or cancel the blueprint preview first.";
                var p = new ShipProfile
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = grid.DisplayName ?? "Ship",
                    GridSize = grid.GridSize,
                    Anchor = anchor,
                    Blocks = ProfileAlignment.Transform(SnapshotComparison.HealthyBaseline(Sample(grid)), anchor, true),
                    Station = controls.Station
                };
                profileStore.Put(p);
                BindProfile(p, anchor);
                return "Captured profile " + p.Number + " with this cockpit as its anchor and full-health baseline.";
            }

            if (selected == null)
                return "Use /mg capture to create a profile, or /mg profile select ID to reconnect an existing one.";
            var saved = profileStore.Find(selected.ProfileId);
            if (action == "clear" || action == "capture")
            {
                if (previewBlocks != null)
                    return "Accept or cancel the blueprint preview first.";
                var blocks = action == "clear"
                    ? null
                    : ProfileAlignment.Transform(SnapshotComparison.HealthyBaseline(Sample(grid)), selected.Anchor, true);
                var updated = new ShipProfile
                {
                    Id = saved.Id,
                    Name = grid.DisplayName ?? saved.Name,
                    GridSize = saved.GridSize,
                    Anchor = selected.Anchor,
                    Blocks = blocks
                };
                ArchiveBaseline(saved);
                profileStore.Put(updated);
                BindProfile(updated, selected.Anchor);
                return action == "clear"
                    ? "Baseline cleared. Profile " + saved.Number + " (" + saved.Name
                    + ") and its cockpit anchor are still saved; /mg profiles lists it."
                    : "Saved " + blocks.Length + " baseline blocks to profile " + saved.Number.ToString()
                    + ". This reference survives leaving the world. Custom bars from the old baseline remain in Saved versions.";
            }

            return SchematicControls.Help;
        }

        private Color LineColor(ChangeKind kind, byte missingAlpha, byte weight = 100)
        {
            var appearance = DrawingAppearance;
            uint rgb = appearance.Color((int)kind);
            int alpha = kind == ChangeKind.Missing
                ? missingAlpha
                : kind == ChangeKind.Damaged ? 90 : kind == ChangeKind.Hull ? 110 : kind == ChangeKind.Unknown ? 220 : 240;
            return new Color(
                (byte)(rgb >> 16),
                (byte)(rgb >> 8),
                (byte)rgb,
                (byte)Math.Min(255, alpha * appearance.Outline
                    * (weight == 0 ? appearance.ContextOpacity : weight / 100.0))
            );
        }

        private ShipHealth health = new ShipHealth();
        private bool healthPreview;
        private byte[] lineWeights = new byte[0];
        private double buildMs, snapshotMs, drawTotalMs, drawMaxMs, cellSize;
        private int drawSamples;

        private string Statistics(bool includeTextureDetails = true)
        {
            return (dirty || pending != null ? "Rebuild pending; displayed model: " : "") + "Requested detail " + controls.DetailName + "; " + points.Length / 2
                + " geometry lines / " + renderedLines + " rendered / " + renderedFills
                + (renderedPreciseSchematic ? " fill regions (HD Wireframe)" : " fills (from " + unmergedFills + ")")
                + "; cell " + cellSize + "; snapshot "
                + snapshotMs.ToString("F2") + " ms; worker " + buildMs.ToString("F2")
                + " ms; HUD CPU mean/max " + (drawSamples == 0
                ? "no samples"
                : (drawTotalMs / drawSamples).ToString("F2") + "/" + drawMaxMs.ToString("F2") + " ms (" + drawSamples + " draws)")
                + ". HUD CPU only; excludes GPU and other game work."
                + (includeTextureDetails && controls.Appearance.UsesShipModel ? TexturedStatistics() : "")
                + (wireframeActive ? (displayedGpuFrame == null ? " CPU wireframe fallback." : " GPU wireframe.") : "");
        }

        private Point3 cockpitRight = new Point3(1, 0, 0),
            cockpitUp = new Point3(0, 1, 0),
            cockpitBackward = new Point3(0, 0, 1);

        private sealed class BuildResult
        {
            public int Generation, Count, Cells, MainHullLines, Page = 1;
            public Point3[] Points;
            public double Milliseconds, CellSize;
            public Exception Error;
            public ChangeKind[] Kinds;
            public readonly HashSet<int> WireMarkers = new HashSet<int>();
            public int[] ShadedMarkers;
            public Box3? Bounds;
            public ShipHealth Health;
            public CustomBarView[] CustomBars;
            public bool Preview;
            public byte[] Weights;
            public string Report;
            public StationGrid[] Station;
            public BlockSample[] Snapshot, Reference;
            public readonly List<BlockChange> Regions = new List<BlockChange>();
            public readonly List<BlockChange> OutlineAlerts = new List<BlockChange>();
            public readonly List<int> OutlineAlertLines = new List<int>();
        }

        private static BuildResult Build(
            BlockSample[] snapshot,
            BlockSample[] reference,
            int version,
            int detail,
            string mode,
            string category,
            string stateFilter,
            int page,
            bool preview,
            StationGrid[] station,
            string styles,
            bool outlineOnly,
            CustomBarView[] customBars, int segmentMask
        )
        {
            var timer = Stopwatch.StartNew();
            var result = new BuildResult
            {
                Snapshot = snapshot,
                Reference = reference,
                Generation = version,
                Count = snapshot.Length,
                Station = station,
                Preview = preview
            };
            try
            {
                result.Health = ShipHealth.Build(reference, snapshot, segmentMask);
                BuildCustomBarHealth(customBars, snapshot);
                result.CustomBars = customBars;
                var boxes = new List<Box3>();
                var faded = new List<Box3>();
                var highlighted = new List<Box3>();
                var wire = new List<Box3>();
                category = DisplayFilter.VisibleCategories(category, styles);
                Box3? frame = null;
                foreach (var block in snapshot)
                    frame = frame.HasValue ? SchematicGeometry.Union(frame.Value, block.Bounds) : block.Bounds;
                if (reference != null)
                    foreach (var block in reference)
                        frame = frame.HasValue ? SchematicGeometry.Union(frame.Value, block.Bounds) : block.Bounds;
                var stationReports = new List<string>();
                foreach (var connected in station)
                {
                    if (connected.Baseline == null && connected.Anchors != null && connected.Profiles != null)
                    {
                        var match = AutoMatcher.Find(connected.Blocks, connected.Anchors, connected.Profiles, connected.GridSize);
                        if (match.ProfileId != null)
                            foreach (var profile in connected.Profiles)
                                if (profile.Id == match.ProfileId)
                                {
                                    connected.Baseline = ProfileAlignment.Transform(profile.Blocks, connected.Anchors[match.AnchorIndex], false);
                                    connected.MatchedProfile = profile.Id;
                                }
                    }

                    if (connected.Baseline != null)
                        foreach (var b in connected.Baseline)
                        {
                            var bounds = connected.Bounds(b.Bounds);
                            frame = frame.HasValue ? SchematicGeometry.Union(frame.Value, bounds) : bounds;
                        }
                }

                foreach (var connected in station)
                    foreach (var block in connected.Blocks)
                    {
                        var bounds = connected.Bounds(block.Bounds);
                        frame = frame.HasValue ? SchematicGeometry.Union(frame.Value, bounds) : bounds;
                    }

                mode = "compare";
                var outlineSource = snapshot;
                foreach (var block in outlineSource)
                    if (DisplayFilter.CategoryMatches(block.Definition, category))
                    {
                        char style = DisplayFilter.Style(block.Definition, styles);
                        (style == '4' ? wire : style == '2' ? faded : style == '3' ? highlighted : boxes).Add(block.Bounds);
                    }

                var model = OutlineGeometry.Build(boxes, detail, frame);
                var geometry = new List<Point3>(model.Points);
                var kinds = new List<ChangeKind>();
                var shaded = new List<int>();
                var weights = new List<byte>();
                for (int i = 0; i < model.Points.Length / 2; i++)
                {
                    kinds.Add(ChangeKind.Hull);
                    weights.Add(100);
                }

                for (int group = 0; group < 2; group++)
                {
                    var styled = OutlineGeometry.Build(group == 0 ? faded : highlighted, detail, frame);
                    geometry.AddRange(styled.Points);
                    for (int i = 0; i < styled.Points.Length / 2; i++)
                    {
                        kinds.Add(ChangeKind.Hull);
                        weights.Add(group == 0 ? (byte)25 : (byte)230);
                    }
                }

                // Retain a cheap whole-ship outline when focusing on one or more systems.
                // Weight zero is reserved for context, so opacity changes need no geometry rebuild.
                var contextBoxes = DisplayFilter.ContextBoxes(snapshot, reference, category, styles);
                var contextModel = OutlineGeometry.Build(contextBoxes, 0, frame, 768);
                geometry.AddRange(contextModel.Points);
                for (int i = 0; i < contextModel.Points.Length / 2; i++)
                {
                    kinds.Add(ChangeKind.Hull);
                    weights.Add(0);
                }
                result.MainHullLines = kinds.Count;

                // Textured renderers skip the normal hull. Explicit wireframe overrides
                // are drawn with the overlays and survive both CPU and GPU compositing.
                if (wire.Count > 0)
                {
                    var outlines = OutlineGeometry.Build(wire, detail, frame);
                    geometry.AddRange(outlines.Points);
                    for (int i = 0; i < outlines.Points.Length / 2; i++)
                    {
                        kinds.Add(ChangeKind.Hull);
                        weights.Add(101);
                    }
                }

                if (frame.HasValue)
                    foreach (var connected in station)
                    {
                        for (int group = 1; group <= 4; group++)
                        {
                            var styledBoxes = StationGeometry.StyledBoxes(connected.Blocks, category, styles, (char)('0' + group));
                            var context = StationGeometry.Build(connected, category, frame.Value, styledBoxes, detail, 256);
                            geometry.AddRange(context);
                            for (int i = 0; i < context.Length / 2; i++)
                            {
                                kinds.Add(ChangeKind.Hull);
                                weights.Add(group == 2 ? (byte)25 : group == 3 ? (byte)230 : (byte)100);
                            }
                        }

                        var otherSystems = DisplayFilter.ContextBoxes(connected.Blocks, connected.Baseline, category, styles);
                        var contextLines = StationGeometry.Build(connected, category, frame.Value, otherSystems, 0, 256);
                        geometry.AddRange(contextLines);
                        for (int i = 0; i < contextLines.Length / 2; i++)
                        {
                            kinds.Add(ChangeKind.Hull);
                            weights.Add(0);
                        }

                        if (connected.Baseline != null)
                        {
                            var differences = SnapshotComparison.Compare(connected.Baseline, connected.Blocks);
                            stationReports.Add(connected.Name + ": " + differences.Summary);
                            foreach (ChangeKind kind in new[]
                            {
                                ChangeKind.Damaged,
                                ChangeKind.NonFunctional,
                                ChangeKind.Missing,
                                ChangeKind.Added,
                                ChangeKind.Replaced,
                                ChangeKind.Unknown
                            })
                            {
                                var changed = new List<Box3>();
                                foreach (var change in differences.Changes)
                                    if (change.Kind == kind
                                        && DisplayFilter.StateMatches(kind, stateFilter)
                                        && DisplayFilter.CategoryMatches(change.Definition, category))
                                        changed.Add(change.Bounds);
                                if (changed.Count == 0)
                                    continue;
                                var lines = StationGeometry.Build(connected, category, frame.Value, changed, detail);
                                geometry.AddRange(lines);
                                for (int i = 0; i < lines.Length / 2; i++)
                                {
                                    kinds.Add(kind);
                                    weights.Add(100);
                                }
                            }
                        }
                        else
                            stationReports.Add(connected.Name + ": no unambiguous baseline (context only).");
                    }

                result.Report = "No reference captured.";
                if (reference != null)
                {
                    var comparison = SnapshotComparison.Compare(reference, snapshot);
                    var visible = comparison.Changes.FindAll(change => DisplayFilter.CategoryMatches(change.Definition, category)
                        && DisplayFilter.StateMatches(change.Kind, stateFilter));
                    int pages = Math.Max(1, (visible.Count + 127) / 128),
                        actualPage = Math.Min(page, pages),
                        start = (actualPage - 1) * 128;
                    result.Page = actualPage;
                    int shown = Math.Min(128, Math.Max(0, visible.Count - start));
                    // Whole-ship fault layers must never depend on the 128-detail-marker page.
                    foreach (var kind in new[]
                    {
                        ChangeKind.Missing,
                        ChangeKind.Damaged,
                        ChangeKind.NonFunctional,
                        ChangeKind.Replaced,
                        ChangeKind.Added,
                        ChangeKind.Unknown
                    })
                    {
                        if (!outlineOnly
                            && (kind == ChangeKind.Missing || kind == ChangeKind.Damaged || kind == ChangeKind.NonFunctional))
                            continue; // Filled boxes already include complete outlines.
                        var overview = OutlineGeometry.Faults(visible, kind, frame.Value);
                        int firstLine = geometry.Count / 2;
                        geometry.AddRange(overview.Points);
                        for (int i = 0; i < overview.Points.Length / 2; i++)
                        {
                            kinds.Add(kind);
                            if (outlineOnly && DamagePulse.VisibleFor(kind))
                            {
                                result.OutlineAlertLines.Add(firstLine + i);
                                result.OutlineAlerts.Add(DamagePulse.OutlineRegion(
                                    kind,
                                    overview.Points[i * 2],
                                    overview.Points[i * 2 + 1],
                                    frame.Value,
                                    overview.CellSize
                                ));
                            }
                        }
                    }

                    if (preview)
                    {
                        var ghostBoxes = new List<Box3>();
                        foreach (var block in reference)
                            if (DisplayFilter.CategoryMatches(block.Definition, category))
                                ghostBoxes.Add(block.Bounds);
                        var ghost = OutlineGeometry.Build(ghostBoxes, 0, frame);
                        geometry.AddRange(ghost.Points);
                        for (int i = 0; i < ghost.Points.Length / 2; i++)
                            kinds.Add(ChangeKind.Replaced);
                    }

                    // Every primary fault gets fill coverage, independent of marker pages.
                    // Dense same-state regions merge rather than dropping later blocks.
                    if (!outlineOnly)
                        foreach (var kind in new[]
                        {
                            ChangeKind.Damaged,
                            ChangeKind.Missing,
                            ChangeKind.NonFunctional
                        })
                        {
                            var regions = MarkerFill.Regions(visible, kind, styles, out int wireStart);
                            for (int i = 0; i < regions.Count; i++)
                            {
                                if (i >= wireStart) result.WireMarkers.Add(geometry.Count);
                                result.Regions.Add(regions[i]);
                                shaded.Add(geometry.Count);
                                AddMarker(geometry, kinds, regions[i], frame.Value);
                            }
                        }

                    for (int i = 0; i < shown; i++)
                    {
                        var change = visible[start + i];
                        if (change.Kind == ChangeKind.Damaged
                            || change.Kind == ChangeKind.NonFunctional
                            || change.Kind == ChangeKind.Missing)
                            continue;
                        AddMarker(geometry, kinds, change, frame.Value);
                    }

                    result.Report = comparison.Summary + (outlineOnly
                        ? ". Outline-only mode: merged fault contours, no translucent fills."
                        : ". All matching damage, missing and non-functional regions highlighted across every page (dense fills may merge).")
                        + " Detail marker page " + actualPage + "/" + pages + "; " + shown + " shown of " + visible.Count
                        + " matching filters. Mode " + mode + "; system " + category + "; filter " + stateFilter + ".";
                }

                result.Report += "\nSchematic uses block envelopes, not model meshes. Coarse detail can merge small gaps; use High detail for inspection.";
                if (stationReports.Count > 0)
                    result.Report += "\nDocked grids: " + string.Join("; ", stationReports);
                while (weights.Count < kinds.Count)
                    weights.Add(100);
                result.Weights = weights.ToArray();
                result.Points = geometry.ToArray();
                result.Kinds = kinds.ToArray();
                result.ShadedMarkers = shaded.ToArray();
                result.Bounds = frame;
                result.Cells = model.Cells;
                result.CellSize = model.CellSize;
            }
            catch (Exception e)
            {
                result.Error = e;
            }

            result.Milliseconds = timer.Elapsed.TotalMilliseconds;
            return result;
        }

        private static void AddMarker(List<Point3> points, List<ChangeKind> kinds, BlockChange change, Box3 frame)
        {
            double x = (frame.Min.X + frame.Max.X) / 2,
                y = (frame.Min.Y + frame.Max.Y) / 2,
                z = (frame.Min.Z + frame.Max.Z) / 2;
            double dx = frame.Max.X - frame.Min.X, dy = frame.Max.Y - frame.Min.Y, dz = frame.Max.Z - frame.Min.Z;
            double radius = Math.Max(.5, Math.Sqrt(dx * dx + dy * dy + dz * dz) / 2);
            var corners = new Point3[8];
            for (int i = 0; i < 8; i++)
                corners[i] = new Point3(
                    (((i & 1) == 0 ? change.Bounds.Min.X : change.Bounds.Max.X) - x) / radius,
                    (((i & 2) == 0 ? change.Bounds.Min.Y : change.Bounds.Max.Y) - y) / radius,
                    (((i & 4) == 0 ? change.Bounds.Min.Z : change.Bounds.Max.Z) - z) / radius
                );
            for (int i = 0; i < 8; i++)
                for (int axis = 1; axis <= 4; axis *= 2)
                    if ((i & axis) == 0)
                    {
                        points.Add(corners[i]);
                        points.Add(corners[i | axis]);
                        kinds.Add(change.Kind);
                    }
        }

        public void Init()
        {
            var paths = DataPaths.Initialize(VRage.FileSystem.MyFileSystem.UserDataPath);
            settingsPath = System.IO.Path.Combine(paths.Root, "display.txt");
            profileStore = new ProfileStore(paths.Root,
                reportFileError: message => MyLog.Default.WriteLineAndConsole("[Marigold] " + message));
            try
            {
                DisplaySettings.Load(settingsPath, controls);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("[Marigold] Display settings: " + e.Message);
            }
            ReadDefaultBars();
            combatLayout = DisplaySettings.LoadPreferences(settingsPath, controls,
                message => MyLog.Default.WriteLineAndConsole("[Marigold] " + message));
            try { combatBars = DisplaySettings.LoadCombatBars(settingsPath); }
            catch (Exception e) when (e is System.IO.IOException || e is System.IO.InvalidDataException || e is UnauthorizedAccessException)
            {
                combatBars = new Dictionary<string, HealthBarLayout>();
                MyLog.Default.WriteLineAndConsole("[Marigold] Combat bar layouts: " + e.Message);
            }

            if (profileStore.Warning != null)
                MyLog.Default.WriteLineAndConsole("[Marigold] " + profileStore.Warning);
            harmony = new Harmony(PatchId);
            harmony.Patch(
                AccessTools.Method(typeof(MyGuiScreenHudSpace), "Draw"),
                postfix: new HarmonyMethod(typeof(SchematicOverlay), nameof(AfterHudDraw))
            );
            active = this;
        }

        private static void AfterHudDraw(bool __result)
        {
            if (__result && active?.panel == null)
                active?.DrawSafely();
        }

        public void SetGrid(MyCubeGrid next)
        {
            if (ReferenceEquals(grid, next))
                return;
            ClosePanel();
            ReleaseSchematicTexture();
            ReleaseTexturedShip();
            schematicBounds = null;
            mainHullLines = 0;
            combatMonitor.Stop();
            pdcMonitor.Stop();
            pdcStatus = default;
            combatActivity.Reset();
            enemySound.Reset();
            torpedoSound.Reset();
            combatBarViews.Clear();
            observation?.Dispose();
            observation = null;
            observationRevision = -1;
            ClearStationObservers();
            CancelBlueprintPreview();
            ResetAssociation();
            CancelRecovery();
            stationStatus = "";
            lastObservation = null;
            lastObservationGeneration = -1;
            Array.Clear(faultUntil, 0, faultUntil.Length);
            alerts.Reset();
            damagePulse.Reset();
            pulseStarts = new double[0];
            grid = next;
            health = new ShipHealth();
            healthPreview = false;
            ResetCustomBarHealth();
            bool auto = controls.AutoAssociate;
            string language = controls.Language;
            try
            {
                DisplaySettings.Reset(controls);
                DisplaySettings.Load(settingsPath, controls);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLine("[Marigold] Display defaults: " + e.Message);
            }

            controls.AutoAssociate = auto;
            controls.Language = language;
            Reference savedBinding;
            if (grid != null && references.TryGetValue(grid, out savedBinding))
                LoadShipSettings(savedBinding.ProfileId);
            bool station;
            controls.Station = grid != null && stationByGrid.TryGetValue(grid, out station) && station;
            generation++;
            points = new Point3[0];
            rotated = new Point3[0];
            lineKinds = new ChangeKind[0];
            shadedMarkers = new int[0];
            fillBands.Clear();
            comparisonReport = grid != null && references.ContainsKey(grid) ? "Comparison pending." : "No reference captured.";
            drawSamples = 0;
            drawTotalMs = drawMaxMs = buildMs = snapshotMs = cellSize = 0;
            dirty = grid != null;
            cooldown = 0;
            reconcile = 0;
            faulted = false;
            if (grid != null)
                observation = new GridObservation(grid);
        }

        private void BindCommands(IMyUtilities utilities)
        {
            if (ReferenceEquals(commandUtilities, utilities))
                return;
            if (commandUtilities != null)
                commandUtilities.MessageEntered -= OnMessage;
            commandUtilities = utilities;
            if (commandUtilities != null)
                commandUtilities.MessageEntered += OnMessage;
        }

        public void BindSessionCommands(bool available)
        {
            if (!available)
                ClosePanel();
            if (!available && (references.Count > 0 || stationBaselines.Count > 0 || stationByGrid.Count > 0))
                ClearReferences();
            BindCommands(available ? MyAPIGateway.Utilities : null);
        }

        private void OnMessage(string text, ref bool sendToOthers)
        {
            try
            {
#if LOCAL_BUILD && MARIGOLD_UI_SHOTS
                // Diagnostic: saves a picture of every menu page, so layout can be checked without screenshots by hand.
                if (text != null && text.Trim().Equals("/mg ui shots", StringComparison.OrdinalIgnoreCase))
                {
                    sendToOthers = false;
                    OpenPanel();
                    commandUtilities?.ShowMessage("Marigold", panel.StartShots());
                    return;
                }
#endif
                string response;
                string before = controls.GeometryOptions;
                if (controls.TryHandle(text, ref sendToOthers, out response))
                {
                    if (controls.ReferenceAction != null)
                        response = ReferenceCommand(controls.ReferenceAction);
                    if (controls.CopyDiagnostics)
                    {
                        // Explicit fields only. Never export exception strings, paths or user data.
                        string summary = "Marigold " + Plugin.Version + " / CLR " + Environment.Version
                            + " / " + controls.Appearance.Rendering + " / textured preference "
                            + (controls.UseGpuTexturedShip ? "GPU " + controls.GpuPreviewHz + " Hz" : "CPU")
                            + " / " + (controls.Expanded ? "expanded" : "compact") + " / " + Statistics(false);
                        new Sandbox.Graphics.MyClipboardService().SetText(summary);
                        response = "Marigold diagnostics copied to clipboard.";
                    }
                    if (controls.StatsRequested)
                    {
                        response = Statistics();
                        MyLog.Default.WriteLine("[Marigold] " + response);
                    }

                    if (before != controls.GeometryOptions)
                    {
                        generation++;
                        dirty = true;
                        cooldown = 0;
                    }

                    commandUtilities?.ShowMessage("Marigold", response);
                }
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("[Marigold] Command failed: " + e);
                commandUtilities?.ShowMessage("Marigold", "Command failed: " + e.Message);
            }
        }

        private bool captureHintShown;
        private int firstSeatTicks;

        private void QuickStartOpened()
        {
            captureHintShown = true;
            if (QuickStartOffer.ShouldOffer(DataRoot) && !QuickStartOffer.TryMarkSeen(DataRoot))
                MyLog.Default.WriteLine("[Marigold] Could not mark Quick start as seen.");
        }

        private void OfferFirstCapture()
        {
            if (captureHintShown || grid == null || !controls.Visible || panel != null || commandUtilities == null
                || profileStore == null || previewBlocks != null || recoveryPreview != null || ++firstSeatTicks < 180) return;
            var gui = MyAPIGateway.Gui;
            if (gui == null || gui.IsCursorVisible || gui.ChatEntryVisible || MyHud.MinimalHud || MyHud.CutsceneHud) return;
            captureHintShown = true;
            if (profileStore.Warning != null || profileStore.Profiles.Count != 0) return;
            if (QuickStartOffer.ShouldOffer(DataRoot))
            {
                try
                {
                    OpenPanel(quickStart: true);
                    return;
                }
                catch (Exception error)
                {
                    MyLog.Default.WriteLine("[Marigold] Cannot open Quick start: " + error);
                }
            }
            commandUtilities.ShowMessage("Marigold", UiText.Get(controls.Language,
                "No saved ships yet. Use /mg capture on an intact ship or /mg ui to import a blueprint."));
        }

        public void Update(MyCubeGrid current, IMyShipController controller)
        {
            SetGrid(current);
            if (classificationRevision != DisplayFilter.ClassificationRevision)
            {
                classificationRevision = DisplayFilter.ClassificationRevision;
                generation++;
                dirty = true;
            }

            UpdateBlueprint();
            UpdateRecovery();
            UpdateHotkeys();
            bool updateHud = controls.Visible || panel?.ArrangingHud == true;
            if (observation != null && (updateHud || controls.AutoAssociate))
            {
                var sampling = Stopwatch.StartNew();
                observation.Step(512);
                snapshotMs = sampling.Elapsed.TotalMilliseconds;
                if (observation.Revision != observationRevision)
                {
                    observationRevision = observation.Revision;
                    dirty = true;
                }
            }

            UpdateStationView(updateHud);
            UpdateAssociation();
            if (grid == null || faulted)
                return;
            try
            {
                OfferFirstCapture();
                caption = (string.IsNullOrWhiteSpace(grid.DisplayName) ? "Unnamed ship" : grid.DisplayName)
                    + (recoveryPreview != null ? " [recovery preview]" : previewBlocks == null ? "" : " [blueprint preview]")
                    + (stationModeActive ? " [station]" : "");
                Matrix orientation;
                controller.Orientation.GetMatrix(out orientation);
                cockpitRight = new Point3(orientation.Right.X, orientation.Right.Y, orientation.Right.Z);
                cockpitUp = new Point3(orientation.Up.X, orientation.Up.Y, orientation.Up.Z);
                cockpitBackward = new Point3(orientation.Backward.X, orientation.Backward.Y, orientation.Backward.Z);
                double now = clock.Elapsed.TotalSeconds, elapsed = Math.Min(0.1, now - lastTime);
                lastTime = now;
                UpdateCombat(now, updateHud);
                UpdatePdcWarning(now);
                if (!updateHud)
                    return;
                if (controls.Spin && !(panel?.RecoveryFocus ?? false))
                    controls.Yaw = (controls.Yaw + elapsed * 0.25) % (Math.PI * 2);
                if (pending != null && pending.IsCompleted)
                {
                    var result = pending.Result;
                    pending = null;
                    if (result.Generation == generation)
                    {
                        if (result.Error != null)
                            throw result.Error;
                        if (stationBaselines.Count > 128)
                            stationBaselines.Clear();
                        foreach (var docked in result.Station)
                        {
                            if (docked.MatchedProfile == null)
                                continue;

                            var candidate = stationGrids.Find(currentGrid => currentGrid.EntityId == docked.EntityId);
                            if (candidate != null)
                                stationBaselines[candidate] = new StationGrid
                                {
                                    Baseline = docked.Baseline,
                                    MatchedProfile = docked.MatchedProfile
                                };
                        }
                        controls.Page = result.Page;
                        health = result.Health;
                        healthPreview = result.Preview;
                        customBarViews = result.CustomBars;
                        pulseStarts = new double[result.Kinds.Length];
                        for (int i = 0; i < pulseStarts.Length; i++)
                            pulseStarts[i] = double.NegativeInfinity;
                        if (result.Preview)
                        {
                            alerts.Reset();
                            damagePulse.Reset();
                        }
                        else
                        {
                            damagePulse.Observe(result.Reference, result.Snapshot, now);
                            ObserveAlerts(result.Reference);
                            for (int i = 0; i < result.Regions.Count; i++)
                            {
                                double start = damagePulse.Start(result.Regions[i]);
                                int first = result.ShadedMarkers[i] / 2;
                                for (int j = first; j < first + 12; j++)
                                    pulseStarts[j] = start;
                            }
                            for (int i = 0; i < result.OutlineAlerts.Count; i++)
                                pulseStarts[result.OutlineAlertLines[i]] = damagePulse.StartOutline(result.OutlineAlerts[i]);
                        }

                        points = result.Points;
                        lineWeights = result.Weights;
                        lineKinds = result.Kinds;
                        wireMarkers = result.WireMarkers;
                        shadedMarkers = result.ShadedMarkers;
                        schematicBounds = result.Bounds;
                        mainHullLines = result.MainHullLines;
                        comparisonReport = result.Report;
                        rotated = new Point3[points.Length];
                        // Remove identical same-state edges, retaining the latest alert on shared boundaries.
                        drawLine = new bool[lineKinds.Length];
                        renderedLines = 0;
                        var unique = new Dictionary<ChangeKind, Dictionary<Point3, Dictionary<Point3, int>>>();
                        for (int i = 0; i < lineKinds.Length; i++)
                        {
                            var a = points[i * 2];
                            var b = points[i * 2 + 1];
                            if (a.X > b.X || (a.X == b.X && (a.Y > b.Y || (a.Y == b.Y && a.Z > b.Z))))
                            {
                                var swap = a;
                                a = b;
                                b = swap;
                            }

                            Dictionary<Point3, Dictionary<Point3, int>> first;
                            Dictionary<Point3, int> second;
                            int prior;
                            if (!unique.TryGetValue(lineKinds[i], out first))
                                unique[lineKinds[i]] = first = new Dictionary<Point3, Dictionary<Point3, int>>();
                            if (!first.TryGetValue(a, out second))
                                first[a] = second = new Dictionary<Point3, int>();
                            if (second.TryGetValue(b, out prior) && lineWeights[prior] == lineWeights[i])
                            {
                                pulseStarts[prior] = Math.Max(pulseStarts[prior], pulseStarts[i]);
                                continue;
                            }

                            second[b] = i;
                            drawLine[i] = true;
                            renderedLines++;
                        }

                        buildMs = result.Milliseconds;
                        cellSize = result.CellSize;
                        drawSamples = 0;
                        drawTotalMs = drawMaxMs = 0;
                    }
                }

                if (controls.Visible && commandUtilities != null && previewBlocks == null && recoveryPreview == null
                    && pending == null)
                {
                    string warning = alerts.Drain(now);
                    if (warning != null) commandUtilities.ShowMessage("Marigold", warning);
                }

                if (++reconcile >= (references.ContainsKey(grid) || stationModeActive ? 60 : 600))
                {
                    dirty = true;
                    reconcile = 0;
                }

                if (cooldown > 0)
                    cooldown--;
                bool inCombat = controls.CombatHud && InCombat;
                var activeBars = inCombat && controls.UseCombatLayout && combatLayout != null
                    ? combatLayout.HealthBars : controls.HealthBars;
                var displayedBars = panel?.ArrangementBars ?? (panel != null || healthPreview ? controls.HealthBars : activeBars);
                int segmentMask = displayedBars.SegmentMask(inCombat);
                if (displayedBars != activeBars && controls.Visible)
                    segmentMask |= activeBars.SegmentMask(inCombat, alertsOnly: true);
                if (segmentMask != lastSegmentMask) dirty = true;
                if (dirty && cooldown == 0 && pending == null && observation.Ready)
                {
                    var timer = Stopwatch.StartNew();
                    var snapshot = observation.Snapshot();
                    Reference reference;
                    references.TryGetValue(grid, out reference);
                    var baseline = recoveryPreview ?? previewBlocks ?? (reference == null ? null : reference.Blocks);
                    var station = SampleStation();
                    if (recoveryPreview == null && previewBlocks == null)
                        RefreshMembership(reference, now);
                    if (!stationModeActive && lastSegmentMask == segmentMask
                        && lastObservationGeneration == generation
                        && ObservationCache.Same(lastObservation, snapshot))
                    {
                        dirty = false;
                        cooldown = 30;
                        snapshotMs = timer.Elapsed.TotalMilliseconds;
                        return;
                    }

                    lastSegmentMask = segmentMask;
                    lastObservation = snapshot;
                    lastObservationGeneration = generation;
                    int version = generation, detail = controls.Detail, page = controls.Page;
                    string mode = controls.Mode, category = controls.Category, stateFilter = controls.StateFilter;
                    bool preview = recoveryPreview != null || previewBlocks != null;
                    string styles = controls.SystemStyles;
                    bool outlineOnly = !controls.Appearance.DrawFills && !(panel?.RecoveryFocus ?? false);
                    var customBars = CustomBarsForBuild(reference, preview);
                    pending = Task.Run(() => Build(
                        snapshot,
                        baseline,
                        version,
                        detail,
                        mode,
                        category,
                        stateFilter,
                        page,
                        preview,
                        station,
                        styles,
                        outlineOnly,
                        customBars, segmentMask
                    ));
                    snapshotMs = timer.Elapsed.TotalMilliseconds;
                    dirty = false;
                    cooldown = 30;
                }
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private void DrawDamageFlashes(ShipProjection projection, RectangleF area)
        {
            if (!schematicBounds.HasValue) return;
            double now = clock.Elapsed.TotalSeconds;
            var center = StationGeometry.Center(schematicBounds.Value);
            double radius = StationGeometry.Radius(schematicBounds.Value);
            float half = area.Width / 2;
            foreach (var flash in damagePulse.Flashes)
            {
                double age = (now - flash.Time) / DamagePulse.FlashDuration;
                if (age < 0 || age >= 1 || !DisplayFilter.StateMatches(flash.Kind, controls.StateFilter)
                    || DisplayFilter.Style(flash.Definition, controls.SystemStyles) == '0'
                    || !DisplayFilter.CategoryMatches(flash.Definition, controls.Category)) continue;
                var p = projection.Project(new Point3((flash.Center.X - center.X) / radius,
                    (flash.Center.Y - center.Y) / radius, (flash.Center.Z - center.Z) / radius));
                float x = area.X + half + (float)(p.X * projection.Zoom) * half;
                float y = area.Y + half - (float)(p.Y * projection.Zoom) * half;
                float r = (float)(3 + age * 5);
                if (x - r < area.X || x + r > area.Right || y - r < area.Y || y + r > area.Bottom) continue;
                uint rgb = flash.Kind == ChangeKind.Hull ? 0x5CF59Bu : DrawingAppearance.Color((int)flash.Kind);
                var color = new Color((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb,
                    (byte)(225 * DrawingAppearance.Outline * (1 - age)));
                var horizontal = new RectangleF(x - r, y - 1, 2 * r, 2);
                var vertical = new RectangleF(x - 1, y - r, 2, 2 * r);
                MyRenderProxy.DrawSprite(Texture, ref horizontal, null, color, 0, false, false);
                MyRenderProxy.DrawSprite(Texture, ref vertical, null, color, 0, false, false);
            }
        }

        private void DrawSafely()
        {
            // A combat layout only changes the presentation. Never swap the live controls
            // used by input, saving, filter compilation, or station reconciliation.
            flightOverride = controls.CombatHud && controls.UseCombatLayout && panel == null && !healthPreview && InCombat
                && previewBlocks == null && recoveryPreview == null ? combatLayout : null;
            if (flightOverride != null)
                flightOverride.Appearance.Rendering = controls.Appearance.Rendering;
            try { DrawCurrentHud(); }
            finally { flightOverride = null; }
            DrawPdcWarning();
        }

        private void DrawCurrentHud()
        {
            var layout = hudLayoutPreview;
            if ((layout == null && !controls.Visible)
                || (stationRefreshDeferred && stationModeActive)
                || faulted
                || grid == null
                || grid.Closed
                || grid.MarkedForClose
                || MyAPIGateway.Gui == null
                || (MyAPIGateway.Gui.IsCursorVisible && panel == null)
                || (layout == null && MyHud.MinimalHud)
                || MyHud.CutsceneHud)
            {
                barTrails = null;
                return;
            }
            try
            {
                long drawStart = Stopwatch.GetTimestamp();
                renderedPreciseSchematic = false;
                Vector2 screen = MyGuiManager.GetScreenSizeFromNormalizedSize(Vector2.One, true);
                bool editingPanel = layout == null && panel != null && !panel.PreviewingHud;
                bool recoveryFocus = editingPanel && panel.RecoveryFocus;
                var view = recoveryFocus ? panel.RecoveryView : controls;
                bool expanded = layout?.Expanded ?? controls.ExpandedForFlight(InCombat && !recoveryFocus && !healthPreview);
                drawingExpanded = expanded;
                if ((layout?.ShipVisible ?? flightOverride?.SchematicVisible ?? controls.SchematicVisible) || recoveryFocus)
                {
                    var appearance = DrawingAppearance;
                    RectangleF bounds, panelRect;
                    if (editingPanel)
                    {
                        bounds = panel.PreviewBounds;
                        float panelTop = bounds.Y - 8;
                        panelRect = new RectangleF(bounds.X - 8, panelTop, bounds.Width + 16,
                            Math.Min(bounds.Height + 16, screen.Y - panelTop));
                    }
                    else
                    {
                        var layoutBounds = HudLayoutGeometry.ShipLayout(screen, appearance, expanded);
                        bounds = layoutBounds.Model;
                        panelRect = layoutBounds.Background;
                    }
                    float side = bounds.Width, left = bounds.X, top = bounds.Y;

                    MyRenderProxy.DrawSprite(
                        Texture,
                        ref panelRect,
                        null,
                        new Color(5, 18, 25, (byte)(255 * appearance.View(expanded).Background)),
                        0,
                        false,
                        false
                    );
                    // Projection is linear. Evaluate trigonometry three times per frame, not per endpoint.
                    var projection = new ShipProjection
                    {
                        X = view.Project(SchematicGeometry.ToBasis(new Point3(1, 0, 0), cockpitRight, cockpitUp, cockpitBackward)),
                        Y = view.Project(SchematicGeometry.ToBasis(new Point3(0, 1, 0), cockpitRight, cockpitUp, cockpitBackward)),
                        Z = view.Project(SchematicGeometry.ToBasis(new Point3(0, 0, 1), cockpitRight, cockpitUp, cockpitBackward)),
                        Zoom = view.Zoom
                    };
                    bool gpuTextured = IsGpuTexturedShip(recoveryFocus);
                    bool textured = false;
                    if (controls.GpuWireframe && appearance.Rendering == HudAppearance.HdWireframe
                        && !recoveryFocus && previewBlocks == null && recoveryPreview == null)
                    {
                        if (!DrawGpuWireframe(projection, left, top, side))
                            DrawSchematicModel(projection, left, top, side, false, false);
                    }
                    else
                    {
                        if (wireframeActive) ReleaseTexturedShip();
                        textured = TryDrawTexturedShip(ref projection, left, top, side, recoveryFocus, expanded && !editingPanel);
                        if (!gpuTextured || !textured)
                            DrawSchematicModel(projection, left, top, side, recoveryFocus, textured);
                    }

                    if (!editingPanel && !healthPreview && appearance.NewDamagePulse && damagePulse.Flashes.Count != 0)
                    {
                        if (displayedGpuFrame != null && (textured || wireframeActive))
                            projection = displayedGpuFrame.View;
                        DrawDamageFlashes(projection, bounds);
                    }
                    if (!editingPanel && appearance.ShowShipLabel)
                        DrawShipCaption(screen, panelRect, expanded, textured);
                }

                if (!editingPanel)
                    DrawHealthBars(screen);
                else
                    barTrails = null;
                double drawMs = (Stopwatch.GetTimestamp() - drawStart) * 1000.0 / Stopwatch.Frequency;
                if (drawSamples >= 600)
                {
                    drawSamples = 0;
                    drawTotalMs = drawMaxMs = 0;
                }

                drawSamples++;
                drawTotalMs += drawMs;
                drawMaxMs = Math.Max(drawMaxMs, drawMs);
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private void DrawShipCaption(Vector2 screen, RectangleF background, bool expanded, bool textured)
        {
            const string font = "White";
            const float titleScale = .55f, detailScale = .5f;
            string category = controls.Category.Replace("weapons", "Offensive");
            string systems = category == "all" ? "All systems" : category == "none" ? "No systems" : category.Replace(",", ", ");
            string state = controls.StateFilter == "all" ? "All states"
                : controls.StateFilter == "broken" ? "Non-functional" : controls.StateFilter;
            string title = caption + TexturedCaption(textured) + " | " + systems + " | " + state;
            string details = expanded ? controls.Mode + " | " + category + " | " + controls.StateFilter + " | /mg report for counts" : null;
            float maxWidth = expanded ? .65f : .28f;
            float safeWidth = MyGuiManager.GetScreenSizeFromNormalizedSize(Vector2.One).X;
            float left = background.X;
            // DrawString uses the safe GUI width for its text limit, even with full-client positioning.
            if (left + maxWidth * safeWidth + 2 > screen.X)
            {
                float width = MyGuiManager.MeasureString(font, title, titleScale).X;
                if (details != null)
                    width = Math.Max(width, MyGuiManager.MeasureString(font, details, detailScale).X);
                left = HudLayoutGeometry.CaptionLeft(screen.X, left, Math.Min(maxWidth, width) * safeWidth);
            }

            float x = left / screen.X;
            MyGuiManager.DrawString(font, title, new Vector2(x, (background.Bottom + 4) / screen.Y), titleScale,
                useFullClientArea: true, maxTextWidth: maxWidth);
            if (details != null)
                MyGuiManager.DrawString(font, details, new Vector2(x, (background.Bottom + 24) / screen.Y), detailScale,
                    useFullClientArea: true, maxTextWidth: maxWidth);
        }

        private void Fail(Exception e)
        {
            faulted = true;
            MyLog.Default.WriteLineAndConsole("[Marigold] Schematic disabled until grid change: " + e);
        }

        public void Dispose()
        {
            if (ReferenceEquals(active, this))
                active = null;
            SetGrid(null);
            gpuShipRenderer?.Dispose();
            gpuShipRenderer = null;
            ClearReferences();
            BindCommands(null);
            harmony?.Unpatch(AccessTools.Method(typeof(MyGuiScreenHudSpace), "Draw"), HarmonyPatchType.Postfix, PatchId);
            harmony = null;
        }
    }
}
