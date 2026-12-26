using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Sandbox.Graphics.GUI;
using VRageMath;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private void Appearance()
            {
                Note("Choose how the schematic looks. Use Arrange HUD to move, resize or fade it.");
                Columns(() =>
                {
                    CheckField("Show ship schematic", owner.controls.SchematicVisible, visible =>
                    {
                        owner.controls.SchematicVisible = visible;
                        Status("Updated. Save & share to keep this setting.");
                    });
                    CheckField("Show ship label", owner.controls.Appearance.ShowShipLabel, visible =>
                    {
                        owner.controls.Appearance.ShowShipLabel = visible;
                        Status("Updated. Save & share to keep this setting.");
                    });
                    Heading("Layout");
                    ChoiceField("Schematic layout", new[] { "Compact", "Expanded" }, owner.controls.Expanded ? 1 : 0,
                        i => Run("layout " + (i == 1 ? "expanded" : "compact")));
                    Note("Compact and expanded each remember their own position, size and opacity.");
                    Heading("Rendering");
                    RenderingMode();
                    DamagePulses();
                }, () =>
                {
                    Heading("State colors");
                    foreach (int state in new[] { 0, 2, 6, 1 })
                        ColorRow(state);
                    ActionControl("More colors...", () => Switch(16));
                    Heading("Reset");
                    ActionControl("Reset this view's layout", ResetHudLayout);
                    Note("Resets position, size and transparency of the view you are using. Colors and pulses stay.");
                    MoreOptions("outline detail, damage fill opacity", () =>
                    {
                        var details = new[] { "low", "medium", "high" };
                        ChoiceField("Outline detail", new[] { "Low", "Medium", "High" },
                            Math.Max(0, Array.IndexOf(details, owner.controls.DetailName)), i => Run("detail " + details[i]));
                        var fill = TextField("Fill opacity (0-1)", Number(owner.controls.Appearance.Fill), 24);
                        ActionControl("Apply opacity", () =>
                        {
                            owner.controls.Appearance.Set("fill", fill.Text);
                            Status("Updated. Save & share to keep this setting.");
                        });
                    });
                });
            }

            // A state color as a swatch and name. Clicking it opens the color picker.
            private void ColorRow(int state)
            {
                uint rgb = owner.controls.Appearance.Color(state);
                var row = new MyGuiControlParent(size: new Vector2(ContentWidth, .036f));
                row.Controls.Add(new ColorSwatchControl(new Vector2(-ContentWidth / 2 + .014f, 0), new Vector2(.022f, .030f), () => rgb));
                float width = ContentWidth - .036f;
                var pick = MakeAction(T(ColorStateNames[state]) + "   " + rgb.ToString("X6"), () => OpenColorPicker(state), width, .60f);
                pick.Position = new Vector2(ContentWidth / 2 - width / 2, 0);
                pick.SetToolTip(T("Choose color visually..."));
                row.Controls.Add(pick);
                AddContent(row, row.Size.Y);
            }

            // Only the view you are using is reset. The other keeps its own look.
            private void ResetHudLayout()
            {
                var previous = owner.controls.Appearance;
                bool expanded = owner.controls.Expanded;
                owner.controls.Appearance = new HudAppearance
                {
                    Colors = previous.Colors,
                    Pulse = previous.Pulse,
                    NewDamagePulse = previous.NewDamagePulse,
                    HealthyBarColor = previous.HealthyBarColor,
                    MatchHealthyBarColor = previous.MatchHealthyBarColor,
                    ContextOpacity = previous.ContextOpacity,
                    Rendering = previous.Rendering,
                    ShowShipLabel = previous.ShowShipLabel,
                    ScaleBackgroundWithShip = previous.ScaleBackgroundWithShip,
                    Compact = expanded ? previous.Compact : new HudAppearance().Compact,
                    Expanded = expanded ? new HudAppearance().Expanded : previous.Expanded
                };
                RecreateControls(false);
                Status(expanded ? "Expanded view position, size and opacity reset. Colors and the compact view unchanged."
                    : "Compact view position, size and opacity reset. Colors and the expanded view unchanged.");
            }

            private static string Number(double value)
            {
                return value.ToString(CultureInfo.InvariantCulture);
            }

            private void RenderingMode()
            {
                var modes = new[]
                {
                    HudAppearance.Textured, HudAppearance.Monochrome, HudAppearance.HdWireframe, HudAppearance.SdWireframe, HudAppearance.Outlines
                };
                ChoiceField("Rendering mode", new[]
                {
                    "Textured Ship", "Monochrome Ship", "HD Wireframe", "SD Wireframe", "Outlines only"
                }, Array.IndexOf(modes, owner.controls.Appearance.Rendering), i =>
                {
                    owner.controls.Appearance.Rendering = modes[i];
                    owner.ReleaseTexturedShip();
                    owner.ReleaseSchematicTexture();
                    owner.drawSamples = 0;
                    owner.drawTotalMs = owner.drawMaxMs = 0;
                    owner.RefreshReference("Rendering mode changed.");
                    Status("Updated. Save & share to keep this setting.");
                });
                Note("Textured Ship shows models and paint. Outlines only skips damage shading.");
            }

            private void DamagePulses()
            {
                Heading("Damage pulses");
                CheckField("Pulse missing blocks", owner.controls.Appearance.Pulse > 0, enabled =>
                {
                    owner.controls.Appearance.Pulse = enabled ? 1 : 0;
                    Status("Updated. Save & share to keep this setting.");
                });
                CheckField("Flash new hits and repairs", owner.controls.Appearance.NewDamagePulse, enabled =>
                {
                    owner.controls.Appearance.NewDamagePulse = enabled;
                    Status("Updated. Save & share to keep this setting.");
                });
                Note("New faults pulse for four seconds. Turn both off for a still display.");
            }

            private void Shortcuts()
            {
                Intro("Choose an action, then record a shortcut or type one with Ctrl, Alt or Shift.");
                owner.LoadHotkeys();
                var action = ChoiceField("Action", new[]
                {
                    "Cycle system", "Cycle block states", "Toggle expanded HUD", "Show / hide HUD", "Open this panel", "Switch cruise / combat view"
                }, 0);
                var binding = TextField("Shortcut", owner.hotkeys[0] ?? "", 80);
                shortcutBox = binding;
                action.ItemSelected += () =>
                {
                    captureShortcut = -1;
                    binding.Text = owner.hotkeys[(int)action.GetSelectedKey()] ?? "";
                };
                ActionRow("Press a key", () =>
                {
                    captureShortcut = (int)action.GetSelectedKey();
                    Status("Press your shortcut with any modifiers. Escape cancels. The binding saves automatically.");
                }, "Save typed shortcut", () =>
                    Status(owner.SaveHotkey((int)action.GetSelectedKey(), binding.Text)));
                PrimaryAction("Remove shortcut", () =>
                {
                    captureShortcut = -1;
                    Status(owner.SaveHotkey((int)action.GetSelectedKey(), ""));
                    binding.Text = "";
                });
                Note("Shortcuts save immediately. Escape cancels key recording. The game still receives bound keys, so choose combinations that suit your controls.");
            }


            private void ChangeCombat(int seconds, bool alerts, bool? useLayout = null,
                bool? expand = null, CombatTrigger? triggers = null, bool? hud = null, bool? neutrals = null)
            {
                try
                {
                    DisplaySettings.SaveCombat(owner.settingsPath, owner.controls, seconds, alerts, useLayout, expand, triggers, hud, neutrals);
                    if (!owner.controls.CombatHud) owner.combatActivity.Reset();
                    if (useLayout.HasValue || expand.HasValue || triggers.HasValue || hud.HasValue)
                        RecreateControls(false);
                    if (!alerts || !owner.controls.CombatHud)
                        foreach (string name in ShipHealth.Names)
                            owner.alerts.Remove(name);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    RecreateControls(false);
                    Status(error.Message);
                }
            }

            private void Combat()
            {
                var settings = owner.controls;
                bool hasFocus = CombatMonitor.HasTargetQuery(owner.weaponDefinitions.WeaponApi);
                bool hasEnemy = CombatMonitor.HasEnemyQuery(owner.weaponDefinitions.WeaponApi);
                bool hasInbound = CombatMonitor.HasInboundQuery(owner.weaponDefinitions.WeaponApi);
                void Trigger(string label, CombatTrigger flag, bool available, string tip)
                {
                    var box = CheckField(label, (settings.CombatTriggers & flag) != 0, enabled =>
                        ChangeCombat(settings.CombatSeconds, settings.CriticalAlerts,
                            triggers: enabled ? settings.CombatTriggers | flag : settings.CombatTriggers & ~flag));
                    box.Enabled = available;
                    box.SetToolTip(T(tip));
                }
                Columns(() =>
                {
                    CheckField("Enable combat HUD", settings.CombatHud,
                        value => ChangeCombat(settings.CombatSeconds, settings.CriticalAlerts, hud: value));
                    Note("Off pauses combat switching, combat-only bars, warnings and sounds. Your choices are kept.");
                    Heading("When combat starts");
                    CheckField("Expand schematic during combat", settings.ExpandInCombat,
                        value => ChangeCombat(settings.CombatSeconds, settings.CriticalAlerts, expand: value))
                        .Enabled = settings.CombatHud;
                    CheckField("Use combat layout", settings.UseCombatLayout,
                        value => ChangeCombat(settings.CombatSeconds, settings.CriticalAlerts, useLayout: value))
                        .Enabled = settings.CombatHud;
                    ActionControl("Arrange combat HUD...", () => ArrangeHud(true));
                    if (owner.combatLayout == null)
                        Note("Arrange and apply a combat HUD to create the layout. Until then, your usual layout stays in use.");
                    int[] durations = { 15, 30, 60, 120 };
                    ChoiceField("Return to normal after", new[] { "15 s", "30 s", "60 s", "120 s" },
                        Array.IndexOf(durations, settings.CombatSeconds), index =>
                        ChangeCombat(durations[index], settings.CriticalAlerts));
                    CheckField("Warn when a system falls below 25%", settings.CriticalAlerts, enabled =>
                        ChangeCombat(settings.CombatSeconds, enabled));
                    Heading("Sounds");
                    var sounds = owner.controls.Sounds;
                    SoundRow("Enemy detected sound", sounds.Enemy, sounds.EnemyCue,
                        on => sounds.Enemy = on, cue => sounds.EnemyCue = cue);
                    SoundRow("Torpedo inbound sound", sounds.Torpedo, sounds.TorpedoCue,
                        on => sounds.Torpedo = on, cue => sounds.TorpedoCue = cue);
                    Note("Needs WeaponCore. Off by default. Each plays once when the signal appears after a quiet spell, and follows your game volume.");
                }, () =>
                {
                    Heading("What counts as combat");
                    CheckField("Include neutral grids", settings.IncludeNeutrals, value =>
                        ChangeCombat(settings.CombatSeconds, settings.CriticalAlerts, neutrals: value))
                        .SetToolTip(T("Count owned neutral grids in WeaponCore enemy detection and its sound."));
                    Trigger("WeaponCore target lock", CombatTrigger.Target, hasFocus,
                        "A shared target keeps combat active until the lock is released.");
                    Trigger("Weapons firing", CombatTrigger.Weapons, true, "Your weapons are firing.");
                    Trigger("Automatic turret fire", CombatTrigger.Turrets, true, "Automatic turrets are firing.");
                    Trigger("Taking damage", CombatTrigger.Damage, true, "Your ship takes damage.");
                    Trigger("WeaponCore enemy detected", CombatTrigger.Enemy, hasEnemy,
                        "WeaponCore detects a hostile grid or an owned neutral grid if included.");
                    Trigger("Torpedoes inbound", CombatTrigger.Torpedoes, hasInbound,
                        "Uses WeaponCore's own count of projectiles locked on to you, whoever fired them.");
                    var available = CombatTrigger.Damage | CombatTrigger.Weapons | CombatTrigger.Turrets
                        | (hasFocus ? CombatTrigger.Target : 0) | (hasEnemy ? CombatTrigger.Enemy : 0)
                        | (hasInbound ? CombatTrigger.Torpedoes : 0);
                    if ((settings.CombatTriggers & available) == 0)
                        Note("No active triggers. Choose at least one above.");
                    else if (!hasFocus || !hasEnemy || !hasInbound)
                        Note("Greyed triggers need WeaponCore.");
                    Heading("Point defense");
                    var pdc = CheckField("Warn when PDCs are not ready", settings.PdcWarning, enabled =>
                    {
                        try
                        {
                            DisplaySettings.SavePdcWarning(owner.settingsPath, enabled);
                            owner.controls.PdcWarning = enabled;
                        }
                        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                        {
                            RecreateControls(false);
                            Status(error.Message);
                        }
                    });
                    pdc.SetToolTip(T("Needs WeaponCore. Flashes a warning when enemies are detected or torpedoes are inbound and a PDC is turned off. Off by default."));
                });
                Note("The timer restarts with each selected trigger. Combat-only bars use the same timer.");
            }

            private void SoundRow(string label, bool on, int cue, Action<bool> setOn, Action<int> setCue)
            {
                Action save = () =>
                {
                    try { DisplaySettings.SaveCombatSounds(owner.settingsPath, owner.controls.Sounds); }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                    {
                        Status(error.Message);
                    }
                };
                CheckField(label, on, value =>
                {
                    setOn(value);
                    save();
                });
                int selected = cue;
                var choice = ChoiceField("Sound", SchematicOverlay.SoundCueNames, cue, index =>
                {
                    selected = index;
                    setCue(index);
                    save();
                });
                ActionControl("Play this sound", () => SchematicOverlay.PlayCue(selected));
            }

            private void Options()
            {
                Columns(() =>
                {
                    Heading("Language");
                    ChoiceField("Interface language", new[] { "English", "Español" },
                        owner.controls.Language == "es" ? 1 : 0, i =>
                        {
                            Run("language " + (i == 1 ? "es" : "en"));
                            RecreateControls(false);
                        });
                    Heading("Shortcuts");
                    ActionControl("Keyboard shortcuts", () => Switch(11));
                }, () =>
                {
                    Heading("Ship rendering");
                    var renderer = ChoiceField("Ship renderer", new[] { "CPU", "GPU (experimental)" },
                        owner.controls.UseGpuTexturedShip ? 1 : 0, share: .66f);
                    renderer.ItemSelected += () =>
                    {
                        bool useGpu = renderer.GetSelectedKey() == 1;
                        if (useGpu == owner.controls.UseGpuTexturedShip)
                            return;

                        string message = "Textured Ship renderer saved for all ships.";
                        try
                        {
                            DisplaySettings.SaveTexturedShipRenderer(owner.settingsPath, useGpu);
                            owner.controls.UseGpuTexturedShip = useGpu;
                        }
                        catch (Exception error)
                        {
                            renderer.SelectItemByKey(owner.controls.UseGpuTexturedShip ? 1 : 0, false);
                            message = error.Message;
                        }
                        Status(message);
                    };
                    Note("Switch to CPU here if the experimental GPU renderer cannot draw the ship.");
                    CheckField("Use GPU for HD Wireframe (experimental)", owner.controls.GpuWireframe, enabled =>
                    {
                        try
                        {
                            DisplaySettings.SaveGpuWireframe(owner.settingsPath, enabled);
                            owner.controls.GpuWireframe = enabled;
                        }
                        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                        {
                            RecreateControls(false);
                            Status(error.Message);
                        }
                    });
                    int[] rates = { 15, 24, 30 };
                    var rate = ChoiceField("GPU preview limit", new[] { "15 FPS", "24 FPS", "30 FPS" },
                        Array.IndexOf(rates, owner.controls.GpuPreviewHz));
                    rate.ItemSelected += () =>
                    {
                        int index = (int)rate.GetSelectedKey();
                        if (index < 0 || index >= rates.Length) return;
                        try
                        {
                            DisplaySettings.SaveGpuRate(owner.settingsPath, rates[index]);
                            owner.controls.GpuPreviewHz = rates[index];
                        }
                        catch (Exception error)
                        {
                            rate.SelectItemByKey(Array.IndexOf(rates, owner.controls.GpuPreviewHz), false);
                            Status(error.Message);
                        }
                    };
                    Note("Limits GPU ship previews for all ships. Does not cap game FPS.");
                });
            }

            private void StarterBars(bool combat)
            {
                string key = combat ? "starter-combat" : "starter-cruise";
                if (confirm != key)
                {
                    confirm = key;
                    Status(T("Click the same action again to confirm. No changes yet."));
                    return;
                }
                confirm = null;
                var bars = new HealthBarSettings();
                for (int i = 0; i < bars.Bars.Length; i++)
                {
                    var bar = bars.Bars[i];
                    bar.Enabled = true;
                    bar.Mode = BarMode.Combined;
                    bar.TitleOnly = !combat && i != 0;
                    if (i != 0 && (!combat || (i != 2 && i != 3 && i != 6)))
                        bar.Visibility = BarVisibility.RecentFault;
                }
                owner.controls.HealthBars = bars;
                Status(T("Starter bars applied. Save & share to keep them."));
            }

            private void SavedDisplays()
            {
                bool hasDefault = File.Exists(owner.settingsPath);
                Heading("Save the current layout");
                if (owner.ActiveShipSettingsPath != null)
                {
                    ActionRow("Save as my default", () => ChangeDefault("settings save"),
                        "Save for this ship", () => ChangeShipDisplay("ship-save"));
                    Note("Ships use your default unless you save a layout for them. Arrange HUD saves custom bars with their ship.");
                }
                else
                {
                    PrimaryAction("Save as my default", () => ChangeDefault("settings save"));
                    Note("To save a layout for one ship, capture or load its baseline first.");
                }

                Heading("When you return");
                bool useShipLayout = owner.UsesSavedShipLayout;
                if (owner.HasSavedShipLayout)
                {
                    ChoiceField("Use on reconnect", new[] { "My default", "This ship's layout" },
                        useShipLayout ? 1 : 0, i => ChangeShipDisplay(i == 0 ? "ship-default" : "ship-load"));
                    Note("Changing this choice loads that layout now and on reconnect.");
                }
                else
                    Note("Your default loads when you return.");

                if (useShipLayout)
                    ActionRow("Reload saved layout", () => ChangeShipDisplay("ship-load"),
                        hasDefault ? "Load my default now" : null, () => ChangeDefault("settings load"));
                else if (hasDefault)
                    ActionRow("Reload saved layout", () => ChangeDefault("settings load"));

                Heading("Starter bars");
                Note("Replace system bars only. Your schematic and custom bars stay as they are. Save to keep changes.");
                ActionRow("Cruise bars", () => StarterBars(false), "Combat bars", () => StarterBars(true));

                Heading("Reuse or share");
                ActionRow("Named layouts", () => Switch(27), "Copy or paste layout", () => Switch(17));

                void ChangeDefault(string command)
                {
                    Run(command);
                    RecreateControls(false);
                }

                void ChangeShipDisplay(string action)
                {
                    string message;
                    try
                    {
                        message = owner.DisplayProfileAction(action, null);
                    }
                    catch (Exception error)
                    {
                        message = error.Message;
                    }
                    RecreateControls(false);
                    Status(message);
                }
            }

            private void NamedLayouts()
            {
                if (confirm == "delete-layout" && selectedNamedLayout != null)
                {
                    string target = selectedNamedLayout;
                    Heading(string.Format(T("Delete layout {0}?"), target));
                    Note("Your current HUD, default and ship layouts will stay unchanged.");
                    ActionRow("Delete layout", () =>
                    {
                        DisplaySettings.DeleteNamedLayout(owner.DataRoot, target);
                        selectedNamedLayout = null;
                        confirm = null;
                        RecreateControls(false);
                        Status(T("Layout deleted."));
                    }, "Cancel", () => { confirm = null; RecreateControls(false); });
                    return;
                }
                Intro("Keep layouts you can load on any ship. Custom bar positions stay with their ship.");
                Heading("Save a named copy");
                var name = TextField("Layout name", "", 40);
                ActionRow("Save named layout", () =>
                {
                    string message = owner.DisplayProfileAction("preset-save", name.Text);
                    selectedNamedLayout = name.Text.Trim();
                    RecreateControls(false);
                    Status(message);
                });
                Note("Saving with an existing name replaces that copy.");

                Heading("Manage saved layouts");
                string[] layouts;
                try
                {
                    layouts = DisplaySettings.SavedLayoutNames(owner.DataRoot);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Note("Couldn't read your named layouts.");
                    return;
                }
                if (layouts.Length == 0)
                {
                    Note("Your named layouts will appear here after you save one.");
                    return;
                }

                int selected = Array.FindIndex(layouts, layout =>
                    string.Equals(layout, selectedNamedLayout, StringComparison.OrdinalIgnoreCase));
                var list = ChoiceField("Saved layout", layouts, Math.Max(0, selected),
                    i => selectedNamedLayout = layouts[i], translateItems: false);
                ActionRow("Load selected layout", () =>
                {
                    string message = owner.DisplayProfileAction("preset-load", layouts[(int)list.GetSelectedKey()]);
                    RecreateControls(false);
                    Status(message);
                }, "Preview placement", () =>
                {
                    var saved = new SchematicControls();
                    string source = layouts[(int)list.GetSelectedKey()];
                    DisplaySettings.Load(DisplaySettings.NamedLayoutPath(owner.DataRoot, source), saved);
                    var draft = owner.CaptureHudLayout();
                    draft.Appearance = saved.Appearance;
                    draft.Bars = saved.HealthBars;
                    draft.ShipVisible = saved.SchematicVisible;
                    OpenHudChild(new HudPreviewScreen(this, draft));
                });
                Note("Use Layout name above for a new name or a duplicate.");
                Action<bool> change = duplicate =>
                {
                    string source = layouts[(int)list.GetSelectedKey()];
                    DisplaySettings.ChangeNamedLayout(owner.DataRoot, source, name.Text, duplicate);
                    selectedNamedLayout = name.Text.Trim();
                    RecreateControls(false);
                    Status(T(duplicate ? "Layout duplicated." : "Layout renamed."));
                };
                ActionRow("Rename", () => change(false), "Duplicate", () => change(true));
                ActionRow("Delete layout", () =>
                {
                    selectedNamedLayout = layouts[(int)list.GetSelectedKey()];
                    confirm = "delete-layout";
                    RecreateControls(false);
                });
                Note("Loading applies the layout now. Use Save & share to keep it as your default or for this ship.");
            }

            private void ClipboardConfig()
            {
                Intro("Copy your HUD layout to share it or use it on another computer.");
                Note("Includes the schematic, standard health bars, colors, filters and preferences. Custom bars, baselines and shortcuts stay on this computer.");
                ActionRow("Copy layout", () =>
                {
                    new Sandbox.Graphics.MyClipboardService().SetText(DisplaySettings.Export(owner.controls));
                    Status("HUD layout copied to the clipboard.");
                }, "Paste layout", () =>
                {
                    DisplaySettings.Import(new Sandbox.Graphics.MyClipboardService().GetText(), owner.controls);
                    owner.RefreshReference("Display config imported.");
                    Status("Imported. Use Save & share to keep it after restarting.");
                });
                Note("Pasting applies immediately. Invalid configurations leave your settings unchanged.");
                Note("Use Save & share to keep the imported layout as your default, for this ship, or as a named copy.");
            }

            private void Systems()
            {
                Intro("Focus on the systems you need while keeping the rest of the ship in context.");
                ActionRow("Damage overview", () =>
                {
                    Run("isolate all");
                    Run("filter faults");
                    RecreateControls(false);
                }, "Show all states", () => Run("filter all"));

                var items = DisplayFilter.Categories.Split(' ');
                if (advancedControls)
                    CombinedSystemChoices(items);
                else
                    QuickSystemChoices(items);

                ContextSettings();
                if (advancedControls)
                    SystemPresentation(items);
            }

            private void QuickSystemChoices(string[] items)
            {
                var choices = new List<string> { "all", "none", "thrusters,power,tanks,control", "conveyors,cargo" };
                var names = new List<string> { T("All systems"), T("No systems"), T("Propulsion"), T("Conveyors and cargo") };
                for (int i = 1; i < items.Length; i++)
                {
                    choices.Add(items[i]);
                    names.Add(SystemName(items[i]));
                }

                string current = owner.controls.Category;
                int selected = choices.IndexOf(current);
                if (selected < 0)
                {
                    selected = choices.Count;
                    choices.Add(current);
                    names.Add(T("Multiple systems"));
                }
                ChoiceField("Systems in focus", names.ToArray(), selected,
                    i => SelectSystems(choices[i]), translateItems: false);
                Note("Use Advanced to combine systems and adjust their appearance.");
            }

            private void CombinedSystemChoices(string[] items)
            {
                Heading("Systems in focus");
                ActionRow("All systems", () => SelectSystems("all"), "No systems", () => SelectSystems("none"));
                ActionRow("Propulsion", () => SelectSystems("thrusters,power,tanks,control"),
                    "Conveyors and cargo", () => SelectSystems("conveyors,cargo"));
                for (int i = 1; i < items.Length; i++)
                {
                    string category = items[i];
                    bool selected = owner.controls.Category == "all"
                        || Array.IndexOf(owner.controls.Category.Split(','), category) >= 0;
                    CheckField(SystemName(category), selected, enabled =>
                    {
                        var current = new List<string>(owner.controls.Category == "all"
                            ? items : owner.controls.Category.Split(','));
                        current.Remove("all");
                        current.Remove("none");
                        if (enabled && !current.Contains(category))
                            current.Add(category);
                        if (!enabled)
                            current.Remove(category);
                        Run("isolate " + (current.Count == 0 ? "none" : string.Join(",", current)));
                    });
                }
            }

            private void SystemPresentation(string[] items)
            {
                Heading("Outline presentation");
                Note("Set a style for one system or all systems. Damage markers keep their state colors.");
                MyGuiControlCombobox style = null;
                var system = ChoiceField("Apply style to", Array.ConvertAll(items, SystemName), 1, i =>
                {
                    if (style != null)
                        style.SelectItemByKey(i == 0 ? 1 : owner.controls.SystemStyles[i] - '0');
                });
                style = ChoiceField("Presentation style", new[] { "Hidden", "Normal", "Faint outline", "Highlighted", "Wireframe" },
                    owner.controls.SystemStyles[1] - '0');
                PrimaryAction("Apply style", () =>
                {
                    int index = (int)system.GetSelectedKey();
                    var values = owner.controls.SystemStyles.ToCharArray();
                    if (index == 0)
                    {
                        for (int i = 1; i < values.Length; i++)
                            values[i] = (char)('0' + style.GetSelectedKey());
                    }
                    else
                        values[index] = (char)('0' + style.GetSelectedKey());
                    owner.controls.SystemStyles = new string(values);
                    owner.RefreshReference("System presentation updated; damage markers retain their state colors.");
                    Status(owner.comparisonReport);
                });
            }

            private void SelectSystems(string categories)
            {
                Run("isolate " + categories);
                RecreateControls(false);
            }

            private string SystemName(string category)
            {
                string name = T(category == "weapons" ? "Offensive" : category == "other" ? "Utility" : category);
                return name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name.Substring(1);
            }

            private void ContextSettings()
            {
                Heading("Background systems");
                if (!advancedControls)
                {
                    ActionRow("Hide other systems", () => SetContextOpacity(0), "Dim other systems", () => SetContextOpacity(.15));
                    return;
                }
                var value = TextField("Other systems opacity (0 to 1)", Number(owner.controls.Appearance.ContextOpacity), 24);
                PrimaryAction("Apply opacity", () =>
                {
                    double opacity;
                    if (!double.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out opacity)
                        || double.IsNaN(opacity) || double.IsInfinity(opacity) || opacity < 0 || opacity > 1)
                        throw new InvalidOperationException("Other systems opacity must be between 0 and 1.");
                    SetContextOpacity(opacity);
                });
                ActionRow("Hide other systems", () =>
                {
                    SetContextOpacity(0);
                    value.Text = "0";
                }, "Dim other systems", () =>
                {
                    SetContextOpacity(.15);
                    value.Text = "0.15";
                });
                Note("Set opacity to 0 to hide unselected systems or 1 to show them at full strength.");
            }

            private void SetContextOpacity(double opacity)
            {
                owner.controls.Appearance.ContextOpacity = opacity;
                owner.RefreshReference("Other systems presentation updated.");
                Status("Updated. Save & share to keep this setting.");
            }
        }
    }
}
