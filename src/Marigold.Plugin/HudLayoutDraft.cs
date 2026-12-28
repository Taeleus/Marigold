using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed class HudLayoutDraft
        {
            public MyCubeGrid Grid;
            public Reference Binding;
            public HudAppearance Appearance;
            public HealthBarSettings Bars;
            public bool ShipVisible;
            public bool Expanded;
            public string ReferenceId;
            public List<CustomHealthBar> CustomBars;
        }

        private HudLayoutDraft hudLayoutPreview;
        private SchematicControls combatLayout;
        private Dictionary<string, HealthBarLayout> combatBars = new Dictionary<string, HealthBarLayout>();
        private readonly Dictionary<string, CustomHealthBar> combatBarViews = new Dictionary<string, CustomHealthBar>();
        private SchematicControls flightOverride;
        private HudAppearance DrawingAppearance => hudLayoutPreview?.Appearance ?? flightOverride?.Appearance ?? controls.Appearance;
        private HealthBarSettings DrawingBars => hudLayoutPreview?.Bars ?? flightOverride?.HealthBars ?? controls.HealthBars;

        private HudLayoutDraft CaptureHudLayout()
        {
            if (grid == null || grid.Closed || grid.MarkedForClose)
                throw new InvalidOperationException(UiText.Get(controls.Language, "Sit in a cockpit to arrange the HUD."));
            if (previewBlocks != null || recoveryPreview != null)
                throw new InvalidOperationException(UiText.Get(controls.Language, "Finish the baseline preview before arranging the HUD."));

            references.TryGetValue(grid, out var binding);
            var profile = binding == null ? null : profileStore.Find(binding.ProfileId);
            var customBars = new List<CustomHealthBar>();
            if (profile != null)
                foreach (var bar in profile.CustomBars)
                    customBars.Add(new CustomHealthBar
                    {
                        Id = bar.Id,
                        Name = bar.Name,
                        // Arrange HUD edits only the layout. Keep member order and labels read-only.
                        Members = bar.Live ? FindCustomBar(dynamicBars, bar.Id)?.Members ?? bar.Members : bar.Members,
                        Aliases = bar.Aliases,
                        Layout = HealthBarLayout.Parse(bar.Layout.Encode())
                    });
            return new HudLayoutDraft
            {
                Grid = grid,
                Binding = binding,
                Appearance = HudAppearance.Parse(controls.Appearance.Encode()),
                Bars = HealthBarSettings.Parse(controls.HealthBars.Encode()),
                ShipVisible = controls.SchematicVisible,
                Expanded = controls.Expanded,
                ReferenceId = profile?.ReferenceId,
                CustomBars = customBars
            };
        }

        // The combat layout starts from the saved combat layout, or from the live HUD when there is none yet.
        // Custom bars live with the ship. Each starts from its combat look when it has one, else its normal look.
        private HudLayoutDraft CaptureCombatHudLayout(HudLayoutDraft cruise)
        {
            var source = combatLayout ?? controls;
            var appearance = HudAppearance.Parse(source.Appearance.Encode());
            appearance.Rendering = controls.Appearance.Rendering;
            var customBars = new List<CustomHealthBar>();
            foreach (var bar in cruise.CustomBars)
            {
                var draft = new CustomHealthBar
                {
                    Id = bar.Id,
                    Name = bar.Name,
                    Members = bar.Members,
                    Aliases = bar.Aliases
                };
                if (combatBars.TryGetValue(bar.Id, out var own))
                    draft.Layout = own.Copy().FollowSegments(bar.Layout);
                else
                    draft.InheritLayout(bar.Layout);
                customBars.Add(draft);
            }
            return new HudLayoutDraft
            {
                Grid = cruise.Grid,
                Binding = cruise.Binding,
                Appearance = appearance,
                Bars = HealthBarSettings.Parse(source.HealthBars.Encode()),
                ShipVisible = source.SchematicVisible,
                Expanded = controls.ExpandedForFlight(true),
                ReferenceId = cruise.ReferenceId,
                CustomBars = customBars
            };
        }

        private static string HudSignature(HudLayoutDraft draft)
        {
            string signature = draft.Appearance.Encode() + "|" + draft.Bars.Encode() + "|" + draft.ShipVisible;
            foreach (var bar in draft.CustomBars)
                if (!bar.FollowsCruise) signature += "|" + bar.Id + ":" + bar.Layout.Encode() + ":" + bar.Layout.OwnColumns + ":" + bar.Layout.OwnPercent;
            return signature;
        }

        private void ApplyCombatHudLayout(HudLayoutDraft draft, HudLayoutDraft cruise)
        {
            if (grid == null || !ReferenceEquals(grid, draft.Grid) || grid.Closed || grid.MarkedForClose)
                throw new InvalidOperationException(UiText.Get(controls.Language, "The controlled grid changed. Reopen Arrange HUD."));
            combatLayout = DisplaySettings.SaveCombatArrangement(settingsPath, combatLayout ?? controls,
                draft.Appearance, draft.Bars, draft.ShipVisible);
            // Keep only the custom bars that differ from their normal look, so the rest keep following it.
            var bars = new Dictionary<string, HealthBarLayout>(combatBars);
            foreach (var bar in draft.CustomBars)
            {
                var normal = cruise.CustomBars.Find(other => other.Id == bar.Id);
                if (bar.FollowsCruise || (normal != null && normal.Layout.Encode() == bar.Layout.Encode()))
                    bars.Remove(bar.Id);
                else
                    bars[bar.Id] = bar.Layout.Copy();
            }
            DisplaySettings.SaveCombatBars(settingsPath, bars);
            combatBars = bars;
        }

        private bool ApplyHudLayout(HudLayoutDraft draft)
        {
            if (grid == null || !ReferenceEquals(grid, draft.Grid) || grid.Closed || grid.MarkedForClose)
                throw new InvalidOperationException(UiText.Get(controls.Language, "The controlled grid changed. Reopen Arrange HUD."));
            references.TryGetValue(grid, out var binding);
            if (!ReferenceEquals(binding, draft.Binding))
                throw new InvalidOperationException(UiText.Get(controls.Language, "The active baseline changed. Reopen Arrange HUD."));

            var appearance = HudAppearance.Parse(draft.Appearance.Encode());
            var bars = HealthBarSettings.Parse(draft.Bars.Encode());
            ShipProfile updated = null;
            if (draft.CustomBars.Count > 0)
            {
                var profile = profileStore.Find(binding.ProfileId);
                if (profile.ReferenceId != draft.ReferenceId)
                    throw new InvalidOperationException(UiText.Get(controls.Language, "The active baseline changed. Reopen Arrange HUD."));
                updated = CustomHealthBars.WithLayouts(profile, draft.CustomBars);
                if (updated != null)
                    profileStore.Put(updated);
            }
            controls.Appearance = appearance;
            controls.HealthBars = bars;
            controls.SchematicVisible = draft.ShipVisible;
            return updated != null;
        }

        private void DrawHudLayout(HudLayoutDraft draft)
        {
            if (!ReferenceEquals(grid, draft.Grid))
                return;
            // The live HUD draw reads the draft only for this pass. Saves and commands still see the active layout.
            hudLayoutPreview = draft;
            try
            {
                DrawSafely();
            }
            finally
            {
                hudLayoutPreview = null;
            }
        }
    }
}
