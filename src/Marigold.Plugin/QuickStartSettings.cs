using System;
using System.Collections.Generic;
using System.IO;

namespace Marigold
{
    internal enum QuickStartBars { None, Cruise, Keep }

    // Only the review page commits this draft. It holds no references to live settings.
    internal sealed class QuickStartPreset
    {
        public QuickStartBars Bars;
        public bool UseGpu = true;
        public bool Combat;
        public bool Sounds;
    }

    internal static partial class DisplaySettings
    {
        public static SchematicControls ApplyQuickStart(string path, QuickStartPreset preset,
            SchematicControls live, bool usingShipLayout, SchematicControls combatLayout)
        {
            // Start from disk so a ship override or unsaved edits cannot become the new default.
            var defaults = new SchematicControls();
            Load(path, defaults);
            defaults.Visible = defaults.SchematicVisible = true;
            defaults.Appearance.Rendering = HudAppearance.Textured;
            if (preset.Bars == QuickStartBars.Cruise)
                defaults.HealthBars = HealthBarSettings.Starter(false);
            else if (preset.Bars == QuickStartBars.None)
                foreach (var bar in defaults.HealthBars.Bars) bar.Enabled = false;

            var sounds = preset.Combat && preset.Sounds
                ? new CombatSoundSettings { Enemy = true, Torpedo = true }
                : new CombatSoundSettings { EnemyCue = live.Sounds.EnemyCue, TorpedoCue = live.Sounds.TorpedoCue };

            // SaveText leaves the previous file in .bak. Undo completed writes if a later save fails.
            var undo = new Stack<Action>();
            void Write(string file, Action save)
            {
                bool existed = File.Exists(file);
                save();
                undo.Push(() =>
                {
                    if (existed) File.Replace(file + ".bak", file, null);
                    else File.Delete(file);
                });
            }

            try
            {
                if (preset.Combat && combatLayout == null)
                {
                    // Never replace an unreadable combat layout with a starter layout.
                    combatLayout = LoadCombatLayout(path);
                    if (combatLayout == null)
                    {
                        var starter = new SchematicControls();
                        Import(Export(defaults), starter);
                        if (preset.Bars == QuickStartBars.Cruise) starter.HealthBars = HealthBarSettings.Starter(true);
                        Write(CombatLayoutPath(path), () => Save(CombatLayoutPath(path), starter));
                        combatLayout = starter;
                    }
                }
                Write(path, () => Save(path, defaults));
                Write(TexturedShipRendererPath(path), () => SaveTexturedShipRenderer(path, preset.UseGpu));
                Write(SoundsPath(path), () => SaveCombatSounds(path, sounds));
                // SaveCombat only updates live controls after the final file is saved.
                SaveCombat(path, live, live.CombatSeconds, live.CriticalAlerts,
                    useLayout: preset.Combat || live.UseCombatLayout, hud: preset.Combat);
            }
            catch (Exception saveError)
            {
                Exception rollbackError = null;
                foreach (var restore in undo)
                {
                    try { restore(); }
                    catch (Exception error) { rollbackError = error; }
                }
                if (rollbackError != null) throw new AggregateException(saveError, rollbackError);
                throw;
            }

            live.UseGpuTexturedShip = preset.UseGpu;
            live.Sounds = sounds;
            if (!usingShipLayout)
            {
                live.Visible = live.SchematicVisible = true;
                live.Appearance.Rendering = HudAppearance.Textured;
                if (preset.Bars != QuickStartBars.Keep) live.HealthBars = defaults.HealthBars;
            }
            return combatLayout;
        }
    }
}
