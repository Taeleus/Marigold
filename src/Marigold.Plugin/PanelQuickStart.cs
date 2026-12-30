using System;
using System.IO;
using Sandbox.Graphics.GUI;
using VRage.Utils;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private const int QuickStartPage = 29;
            private QuickStartPreset setup;
            private bool reviewingSetup;
            private bool hasSavedDefaults;

            private void StartQuickSetup()
            {
                setup = null;
                reviewingSetup = false;
                Switch(QuickStartPage);
                owner.QuickStartOpened();
            }

            private void ShowSetupStep(bool review)
            {
                reviewingSetup = review;
                status = "";
                renderedTab = -1;
                pageScroll.Remove(QuickStartPage);
                RecreateControls(false);
            }

            private void CancelSetup()
            {
                if (history.Count == 0) CloseScreen();
                else Back();
            }

            private void QuickStart()
            {
                if (setup == null)
                {
                    hasSavedDefaults = File.Exists(owner.settingsPath);
                    setup = QuickStartPreset.Suggest(owner.controls, hasSavedDefaults);
                }
                if (reviewingSetup)
                {
                    ReviewSetup();
                    return;
                }

                Intro("Marigold shows ship damage and repairs. Sit in an intact ship and type /mg capture to save its baseline.");
                Columns(() =>
                {
                    Heading("Your HUD");
                    ChoiceField("Bars", hasSavedDefaults
                        ? new[] { "Ship only", "Cruise bars", "Keep default bars" }
                        : new[] { "Ship only", "Cruise bars" },
                        (int)setup.Bars, i => setup.Bars = (QuickStartBars)i, share: .70f);
                    Note("Cruise bars show overall health and highlight systems with recent faults.");
                    CheckField("Default damage trail", setup.DamageTrail, value => setup.DamageTrail = value)
                        .SetToolTip(TrailHelp);
                    Note("Damage trail shows recent losses of integrity.");
                    ChoiceField("Preset", new[] { "Standard (GPU)", "Weak GPU (CPU)" },
                        setup.UseGpu ? 0 : 1, i => setup.UseGpu = i == 0, share: .70f);
                    Note("Weak GPU uses the CPU to draw Textured Ship.");
                    MyGuiControlCheckbox cues = null;
                    CheckField("Enable combat HUD", setup.Combat, value =>
                    {
                        setup.Combat = value;
                        cues.Enabled = value;
                    });
                    Note("Choose what changes during combat on the Combat page.");
                    cues = CheckField("Play combat sounds", setup.Sounds, value => setup.Sounds = value);
                    cues.Enabled = setup.Combat;
                    Note("Enemy and torpedo alerts need the combat HUD and WeaponCore.");
                }, () =>
                {
                    Heading("Using Marigold");
                    Note("Open /mg ui or press Ctrl+Alt+/ and select Marigold. Use Arrange HUD on the left to move and resize items.");
                    Heading("Shortcuts");
                    owner.LoadHotkeys();
                    for (int i = 0; i < ShortcutActions.Length; i++)
                    {
                        string key = KeyNames.Display(owner.hotkeys[i]);
                        Note(T(i == 4 ? "Open Marigold menu" : ShortcutActions[i]) + "  —  " + (string.IsNullOrWhiteSpace(key) ? T("Unbound") : key));
                    }
                    Note("Assign keys in Options under Keyboard shortcuts.");
                });
                ActionRow("Review changes", () => ShowSetupStep(true), "Skip", CancelSetup);
            }

            private void ReviewSetup()
            {
                Heading("Default display");
                Note("Show the Marigold HUD and the ship schematic in Textured Ship mode.");
                Note(setup.Bars == QuickStartBars.Keep ? "Keep the saved default system bars."
                    : setup.Bars == QuickStartBars.Cruise
                    ? "Replace default system bars with Cruise bars. Overall stays visible. Other systems appear after a fault."
                    : "Hide all default system bars.");
                Note("Keep saved ship layouts, custom bar definitions and baselines.");
                Heading("All ships");
                Note(setup.DamageTrail
                    ? "Default damage trail on. Bars with their own setting keep it."
                    : "Default damage trail off. Bars with their own setting keep it.");
                Note(setup.UseGpu
                    ? "Ship renderer — GPU for Textured Ship and Monochrome Ship."
                    : "Ship renderer — CPU for Textured Ship and Monochrome Ship.");
                if (!setup.Combat)
                    Note("Combat HUD off. Keep any saved combat layout.");
                else if (!owner.controls.UseCombatLayout)
                    Note("Combat HUD on. Keep the current view settings.");
                else if (owner.combatLayout != null)
                    Note("Combat HUD on. Use your existing combat layout.");
                else
                    Note(setup.Bars == QuickStartBars.Cruise
                        ? "Combat HUD on. Create a combat layout with Combat bars."
                        : "Combat HUD on. Copy the default layout for combat. Customize it under Combat.");
                var sounds = setup.ResolveSounds(owner.controls.Sounds);
                if (!setup.Combat || !sounds.Any)
                    Note("Enemy and torpedo sounds off.");
                else
                {
                    var names = SchematicOverlay.SoundCueNames;
                    if (sounds.Enemy) Note(T("Enemy detected sound") + " — " + T(names[sounds.EnemyCue]));
                    if (sounds.Torpedo) Note(T("Torpedo inbound sound") + " — " + T(names[sounds.TorpedoCue]));
                }
                ActionRow("Edit choices", () => ShowSetupStep(false), "Cancel", CancelSetup);
                PrimaryAction("Apply", ApplySetup);
            }

            private void ApplySetup()
            {
                try
                {
                    owner.combatLayout = DisplaySettings.ApplyQuickStart(owner.settingsPath, setup,
                        owner.controls, owner.UsesSavedShipLayout, owner.combatLayout);
                }
                catch (Exception error)
                {
                    MyLog.Default.WriteLine("[Marigold] Quick start: " + error);
                    Status("Could not save Quick start. Check the game log and your Marigold settings folder.");
                    return;
                }
                if (!setup.Combat) owner.combatActivity.Reset();
                owner.alerts.Reset();
                owner.ReleaseTexturedShip();
                owner.ReleaseSchematicTexture();
                owner.drawSamples = 0;
                owner.drawTotalMs = owner.drawMaxMs = 0;
                owner.RefreshReference("Quick start applied.");
                Switch(0);
                Status(BaselineName() == null
                    ? "Settings saved. Use /mg capture on an intact ship or import a blueprint for damage tracking."
                    : "Quick start applied.");
            }
        }
    }
}
