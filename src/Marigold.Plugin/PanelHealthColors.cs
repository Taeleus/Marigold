using System;
using System.Collections.Generic;
using Sandbox.Graphics.GUI;
using VRageMath;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private bool customBarSelected;
            private static readonly string[] BarStyles = { "Use default", "Solid", "Pips" };
            private string BarStyleHelp => T("Damage trail shows recent losses of integrity.") + "\n"
                + T("In Block states it tracks the number of healthy blocks.") + "\n"
                + T("Pips mark equal steps. Numbered segments each get one pip.") + "\n"
                + T("Use default follows both the fill and the damage trail.");

            private void BarStyleField(HealthBarLayout layout = null, Action changed = null)
            {
                bool global = layout == null;
                BarStyle Current() => global ? owner.controls.DefaultBarStyle : layout.Style;
                BarStyle Effective() => global ? Current() : BarEffects.Resolve(layout, owner.controls.DefaultBarStyle);
                int Selected() => BarEffects.FillIndex(Current()) - (global ? 1 : 0);

                var field = ChoiceField(global ? "Default style" : "Bar style",
                    global ? new[] { BarStyles[1], BarStyles[2] } : BarStyles, Selected(), share: .60f);
                field.SetToolTip(BarStyleHelp);
                bool syncing = false;
                MyGuiControlCheckbox trail = null;
                trail = CheckField(global ? "Default damage trail" : "Damage trail", BarEffects.HasTrail(Effective()), on =>
                {
                    // Changing a checkbox on an inherited bar pins the fill the player is seeing.
                    if (!syncing) ApplyStyle(BarEffects.Compose(BarEffects.HasPips(Effective()), on));
                });
                trail.SetToolTip(BarStyleHelp);
                field.ItemSelected += () =>
                {
                    int index = (int)field.GetSelectedKey();
                    if (syncing || index < 0 || index == Selected()) return;
                    if (global) index++;
                    ApplyStyle(index == 0 ? BarStyle.Default : BarEffects.Compose(index == 2, trail.IsChecked));
                };
                if (global) Note("Saves immediately for all ships. Bars with their own style keep it.");

                void ApplyStyle(BarStyle style)
                {
                    if (style == Current()) return;
                    if (global)
                    {
                        try
                        {
                            DisplaySettings.SaveBarStyle(owner.settingsPath, style);
                            owner.controls.DefaultBarStyle = style;
                            rebuildBars = true; // Refresh the selected bar if it follows the default.
                            Status("Default bar style saved for all ships.");
                        }
                        catch (Exception error) { Status(error.Message); }
                    }
                    else
                    {
                        layout.Style = style;
                        changed?.Invoke();
                    }

                    syncing = true;
                    if (field.GetSelectedKey() != Selected()) field.SelectItemByKey(Selected(), false);
                    trail.IsChecked = BarEffects.HasTrail(Effective());
                    syncing = false;
                }
            }

            private void VisibilityRule(HealthBarLayout layout, Action changed = null)
            {
                ChoiceField("Show when", new[] { "Always", "Damaged or missing", "Non-functional/missing",
                    "Below 75%", "Below 50%", "Below 25%", "Until 5 s after fix", "In combat" },
                    (int)layout.Visibility, index =>
                    {
                        layout.Visibility = (BarVisibility)index;
                        // A rule only applies to a bar that is on. Choosing one means the player wants the bar.
                        if (layout.Visibility != BarVisibility.Always && !layout.Enabled)
                        {
                            layout.Enabled = true;
                            rebuildBars = true;
                            Status("This bar was off. It is on now so the rule can apply.");
                        }
                        changed?.Invoke();
                    }, true, .66f);
                Note("Combat-only bars require Enable combat HUD and use its triggers and timer.");
                var flight = owner.combatLayout;
                if (owner.controls.CombatHud && owner.controls.UseCombatLayout && flight != null)
                {
                    Note("The combat layout can override these bars. Edit it separately below.");
                    ButtonRow(new[] { "Edit combat bars..." }, new Action[] { () => ArrangeHud(true) });
                }
            }

            // The saved ship's custom bars, or none when there is no baseline yet.
            private List<CustomHealthBar> CustomBarList()
            {
                try
                {
                    var profile = owner.SelectedProfile();
                    if (profile.Blocks != null)
                        return profile.CustomBars;
                }
                catch (InvalidOperationException) { }
                return null;
            }

            private void SaveCustom(CustomHealthBar bar)
            {
                try { Status(owner.SaveCustomBar(bar)); }
                catch (Exception e) { rebuildBars = true; Status(e.Message); }
            }

            private void HealthBars()
            {
                Action customBarButtons = null;
                Note("Choose which bars to show. Use Arrange HUD to move or resize them.");
                var bars = owner.controls.HealthBars.Bars;
                var customBars = CustomBarList();
                var custom = customBarSelected && customBars != null ? customBars.Find(item => item.Id == customBarId)?.Copy() : null;
                customBarSelected = custom != null;
                var layout = bars[healthBarSelected];
                customBarButtons = () =>
                {
                    Heading("Add or manage");
                    if (customBars == null)
                        Note("Custom bars need a baseline. Capture one on the Ship page.");
                    else
                        ButtonRow(new[] { "Add custom bar...", "Manage custom bars..." },
                            new Action[] { AddCustomBar, () => Switch(20) });
                };
                Columns(() =>
                {
                    BarStyleField();
                    Heading("System bars");
                    for (int i = 0; i < bars.Length; i++)
                    {
                        int index = i;
                        var bar = bars[i];
                        BarRow(ShipHealth.Names[i], bar.Enabled, on => bar.Enabled = on, !customBarSelected && i == healthBarSelected, () =>
                        {
                            healthBarSelected = index;
                            customBarSelected = false;
                            RecreateControls(false);
                        });
                    }
                    if (customBars != null && customBars.Count > 0)
                        Heading("Custom bars");
                    foreach (var item in customBars ?? new List<CustomHealthBar>())
                    {
                        var bar = item;
                        BarRow(bar.Name, bar.Layout.Enabled, on =>
                        {
                            // The toggle and the selected bar's settings must save the same draft.
                            var changed = bar.Id == custom?.Id ? custom : bar.Copy();
                            changed.Layout.Enabled = on;
                            SaveCustom(changed);
                        }, customBarSelected && bar.Id == customBarId, () =>
                        {
                            customBarId = bar.Id;
                            customBarSelected = true;
                            RecreateControls(false);
                        });
                    }
                }, () =>
                {
                    if (custom != null)
                    {
                        Heading(custom.Name);
                        BarStyleField(custom.Layout, () => SaveCustom(custom));
                        VisibilityRule(custom.Layout, () => SaveCustom(custom));
                        CheckField("Show its label", custom.Layout.Label, value =>
                        {
                            custom.Layout.Label = value;
                            SaveCustom(custom);
                        });
                        if (custom.Layout.Mode == BarMode.Segmented)
                        {
                            SegmentRowField(custom.Layout, () => SaveCustom(custom));
                            CheckField("Show each segment's percentage", custom.Layout.SegmentPercent, value =>
                            {
                                custom.Layout.SegmentPercent = value;
                                SaveCustom(custom);
                            });
                        }
                        ButtonRow(new[] { "Edit bar", "Duplicate" }, new Action[] { EditCustomBar, DuplicateCustomBar });
                        customBarButtons();
                        return;
                    }
                    Heading(ShipHealth.Names[healthBarSelected]);
                    bool capped = healthBarSelected != 0 && owner.health.Total(healthBarSelected) > ShipHealth.SegmentLimit;
                    var types = capped ? new[] { "Block states", "Combined integrity" }
                        : new[] { "Block states", "Combined integrity", "Segmented" };
                    ChoiceField("Display type", types, Math.Min(types.Length - 1, (int)layout.Mode), i =>
                    {
                        layout.Mode = (BarMode)i;
                        rebuildBars = true;
                        owner.dirty = true;
                    }, true, .66f);
                    BarStyleField(layout);
                    if (capped) Note("Segmented supports up to 100 blocks. Larger systems use combined integrity instead of segments.");
                    else if (layout.Mode == BarMode.Segmented)
                    {
                        Note(healthBarSelected == 0 ? "One segment per system in the order shown on the left."
                            : "One segment per baseline block. Widen the bar to fit percentages.");
                        CheckField("Show each segment's percentage", layout.SegmentPercent, on => layout.SegmentPercent = on);
                        SegmentRowField(layout);
                        ChoiceField("Warn below per segment", new[] { "Off", "25%", "50%", "75%" },
                            layout.AlertPercent / 25, i => layout.AlertPercent = i * 25);
                    }
                    VisibilityRule(layout);
                    CheckField("Show its label", layout.Label, value => layout.Label = value);
                    if (healthBarSelected == 2 && (capped || layout.Mode != BarMode.Segmented))
                        PowerSections(layout);
                    customBarButtons();
                });

                MoreOptions("bar colors, reset", () =>
                {
                    ActionRow("Bar colors", () => Switch(25), "Reset this bar", () =>
                    {
                        if (customBarSelected)
                            throw new InvalidOperationException("Reset applies to the system bars. Use Edit bar for a custom bar.");
                        owner.controls.HealthBars.Bars[healthBarSelected] = new HealthBarSettings().Bars[healthBarSelected];
                        RecreateControls(false);
                    });
                    ActionRow("Hide system bars", () =>
                    {
                        foreach (var bar in owner.controls.HealthBars.Bars)
                            bar.Enabled = false;
                        RecreateControls(false);
                    });
                });
            }

            // One bar: a tick box for on or off, and its name. Clicking the name shows that bar's settings.
            private void BarRow(string name, bool enabledNow, Action<bool> setEnabled, bool selected, Action pick)
            {
                var row = new MyGuiControlParent(size: new Vector2(ContentWidth, .036f));
                var enabled = new MyGuiControlCheckbox(new Vector2(-ContentWidth / 2 + .016f, 0), isChecked: enabledNow);
                enabled.IsCheckedChanged += box => setEnabled(box.IsChecked);
                row.Controls.Add(enabled);
                float width = ContentWidth - .044f;
                var button = MakeAction(string.IsNullOrEmpty(name) ? T("Custom bar") : T(name), pick, width, .62f);
                button.Position = new Vector2(ContentWidth / 2 - width / 2, 0);
                button.Checked = selected;
                row.Controls.Add(button);
                AddContent(row, row.Size.Y);
                if (firstContentFocus == null)
                    firstContentFocus = enabled;
            }

            private void PowerSections(HealthBarLayout layout)
            {
                Heading("Power sections");
                for (int i = 0; i < 3; i++)
                {
                    int bit = 1 << i;
                    CheckField(ShipHealth.PowerNames[i], (layout.PowerMask & bit) != 0, value =>
                    {
                        layout.PowerMask = value ? layout.PowerMask | bit : layout.PowerMask & ~bit;
                    });
                }
                Note("Unchecked sources stay in Other.");
            }

            private void Colors()
            {
                Intro("Choose which block state to edit. The visual picker lets you compare a new color with the current one before applying it.");
                var state = ChoiceField("Block state", ColorStateNames, colorStateIndex);
                state.ItemSelected += () =>
                {
                    colorStateIndex = (int)state.GetSelectedKey();
                    RecreateControls(false);
                };
                PrimaryAction("Choose color visually...", () => OpenColorPicker(colorStateIndex));
                Heading("Related settings");
                ActionRow("Health bar colors", () => Switch(25), "Damage pulse settings", () => Switch(12));
                Note("Orange/red alerts pulse for four seconds. Yellow stays steady.");
                ActionControl("Restore default state colors", () =>
                {
                    owner.controls.Appearance.Colors = new HudAppearance().Colors;
                    RecreateControls(false);
                });
                Note("Use Save & share to keep your colors.");
            }

            private void BarColors()
            {
                var appearance = owner.controls.Appearance;
                Intro("Choose the healthy color used by all system and custom health bars. Damage segments follow the block-state colors.");
                CheckField("Match healthy schematic outline", appearance.MatchHealthyBarColor, value =>
                {
                    appearance.MatchHealthyBarColor = value;
                    RecreateControls(false);
                });
                PrimaryAction("Choose color visually...", () => OpenColorPicker(0, true));
                Note("Choosing an independent bar color turns off outline matching.");
                Heading("Related settings");
                ActionRow("Block-state colors", () => Switch(16), "Restore healthy blue", () =>
                {
                    appearance.HealthyBarColor = "3296FF";
                    appearance.MatchHealthyBarColor = false;
                    RecreateControls(false);
                    Status("Color updated. Save & share to keep it.");
                });
                Note("Use Save & share to keep your colors.");
            }
        }
    }
}
