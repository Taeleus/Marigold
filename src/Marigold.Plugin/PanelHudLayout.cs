using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Input;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private void ArrangeHud(bool combat = false)
            {
                if (hudPreview != null)
                    return;

                var screen = new HudLayoutScreen(this, owner.CaptureHudLayout());
#if LOCAL_BUILD && MARIGOLD_UI_SHOTS
                shotHudScreen = screen;
#endif
                if (combat)
                    screen.StartInCombat();
                OpenHudChild(screen, () =>
                {
                    if (screen.Applied)
                    {
                        RecreateControls(false);
                        string combatNote = screen.CombatSaved
                            ? (owner.controls.CombatHud && owner.controls.UseCombatLayout
                                ? " Combat layout saved."
                                : " Combat layout saved. Turn on Enable combat HUD and Use combat layout on the Combat page.")
                            : "";
                        Status(T(screen.CustomBarsSaved
                            ? "Custom bars saved for this ship. Use Save & share to keep the schematic and system bars."
                            : "Layout applied. Save cruise changes in Save & share.") + (combatNote.Length > 0 ? T(combatNote) : ""));
                    }
                });
            }

            private sealed partial class HudLayoutScreen : MyGuiScreenBase
            {
                private static readonly Vector2 ToolbarSize = new Vector2(.94f, .27f);
                private static readonly Vector4 InvalidValueColor = new Vector4(1, .65f, .55f, 1);

                private sealed class NumericField
                {
                    public MyGuiControlLabel Label, Unit;
                    public MyGuiControlSlider Slider;
                    public MyGuiControlTextbox Input;
                    public double Minimum, Maximum;
                    public Func<double> Read;
                    public Action<double> Write;
                }

                private readonly Panel editor;
                private HudLayoutDraft draft;
                private HudLayoutDraft cruiseDraft, combatDraft;
                private string combatBaseline;
                private MyGuiControlButton layoutButton;
                private bool editingCombat;
                private readonly List<MyGuiControlBase> toolbar = new List<MyGuiControlBase>();
                private readonly NumericField[] fields = new NumericField[8];
                private MyGuiControlCombobox element, segmentColumns, barStyle;
                private MyGuiControlCheckbox segmentPercent, barTrail;
                private MyGuiControlLabel segmentColumnsText, segmentPercentText, barStyleText, barTrailText;
                private MyGuiControlCheckbox showElement, showLabel, simpleLabel, scaleBackground, horizontal;
                private MyGuiControlLabel hint, simpleLabelText, scaleBackgroundText, horizontalText;
                private int selected;
                private bool controlsAtTop, syncing, dragging, dragMoved, resizing;
                private Vector2 dragOrigin, dragOffset, dragScreen, dragCursor;
                private Vector2 resizeAnchor, resizeBodySize;

                public void StartInCombat()
                {
                    if (!editingCombat)
                        SwitchLayout();
                }

                public bool Applied { get; private set; }
                public bool CustomBarsSaved { get; private set; }
                public bool CombatSaved { get; private set; }

                private float ToolbarY => controlsAtTop ? -.355f : .355f;
                public HealthBarSettings PreviewBars => draft.Bars;
                private int SystemCount => draft.Bars.Bars.Length;
                private int BarCount(int key)
                {
                    if (key > 0 && Bar(key).Mode == BarMode.Segmented)
                        return Bar(key).RowsFor(key > SystemCount ? draft.CustomBars[key - SystemCount - 1].Members.Length
                            : editor.owner.health.SegmentCount(key - 1));
                    return key > SystemCount && Bar(key).Mode == BarMode.Individual
                        ? IndividualCount(draft.CustomBars[key - SystemCount - 1].Members.Length) : 1;
                }

                private static int IndividualCount(int count)
                    => count > 0 && count <= CustomHealthBars.MaxIndividual ? count : 1;

                private int ElementCount => 1 + SystemCount + draft.CustomBars.Count;
                private bool Textured => draft.Appearance.UsesShipModel;

                public HudLayoutScreen(Panel editor, HudLayoutDraft draft)
                    : base(new Vector2(.5f, .5f), null, Vector2.One)
                {
                    this.editor = editor;
                    this.draft = cruiseDraft = draft;
                    CanHideOthers = true;
                    EnabledBackgroundFade = false;
                    RecreateControls(true);
                }

                public override string GetFriendlyName()
                {
                    return "MarigoldHudLayout";
                }

                public override void RecreateControls(bool constructor)
                {
                    base.RecreateControls(constructor);
                    toolbar.Clear();
                    // The title doubles as the layout selector: your normal HUD or your combat HUD.
                    layoutButton = AddButton(editingCombat ? "Combat HUD" : "Cruise HUD", -.374f, -.110f, .142f, SwitchLayout);
                    layoutButton.SetToolTip(editor.T("Choose which HUD you are arranging. Click to switch between your cruise HUD and your combat HUD."));
                    undoButton = AddButton("Undo", -.26f, -.110f, .08f, () => Restore(undo, redo));
                    redoButton = AddButton("Redo", -.17f, -.110f, .08f, () => Restore(redo, undo));
                    undoButton.SetToolTip(editor.T("Ctrl+Z to undo. Ctrl+Y to redo."));
                    redoButton.SetToolTip(editor.T("Ctrl+Y to redo."));
                    AddButton("Move controls", -.024f, -.110f, .195f, MoveToolbar);
                    AddButton("Cancel", .16f, -.110f, .15f, () => CloseScreen());
                    var apply = AddButton("Apply layout", .341f, -.110f, .19f, Apply);
                    apply.ColorMask = new Vector4(.52f, .79f, .83f, 1);
                    hint = AddLabel("", -.445f, -.072f, .89f);

                    AddLabel("Element", -.445f, -.040f, .09f);
                    element = new MyGuiControlCombobox(
                        position: new Vector2(-.215f, -.040f), size: new Vector2(.265f, .036f),
                        openAreaItemsCount: 7, isAutoEllipsisEnabled: true
                    );
                    element.AddItem(0, editor.T("Ship schematic"), sort: false);
                    for (int i = 0; i < SystemCount; i++)
                        element.AddItem(i + 1, editor.T(ShipHealth.Names[i]), sort: false);
                    for (int i = 0; i < draft.CustomBars.Count; i++)
                        element.AddItem(1 + SystemCount + i, Panel.Shorten(draft.CustomBars[i].Name, 22), sort: false);
                    element.ItemSelected += () => { linked.Clear(); Select((int)element.GetSelectedKey()); };
                    Add(element);

                    showElement = AddCheckbox(-.06f, "Show element");
                    AddLabel("Show element", -.036f, -.040f, .116f);
                    showElement.IsCheckedChanged += checkbox =>
                    {
                        if (syncing)
                            return;
                        Checkpoint();
                        if (selected == 0)
                            draft.ShipVisible = checkbox.IsChecked;
                        else
                            Bar(selected).Enabled = checkbox.IsChecked;
                    };
                    showLabel = AddCheckbox(.097f, "Show label");
                    AddLabel("Show label", .121f, -.040f, .118f);
                    showLabel.IsCheckedChanged += checkbox =>
                    {
                        if (syncing)
                            return;
                        Checkpoint();
                        if (selected == 0)
                            draft.Appearance.ShowShipLabel = checkbox.IsChecked;
                        else
                        {
                            Bar(selected).Label = checkbox.IsChecked;
                            simpleLabel.Enabled = checkbox.IsChecked;
                            simpleLabelText.Enabled = checkbox.IsChecked;
                        }
                    };
                    simpleLabel = AddCheckbox(.255f, "Show only the bar title.");
                    simpleLabelText = AddLabel("Simple label", .279f, -.040f, .176f);
                    simpleLabel.IsCheckedChanged += checkbox =>
                    {
                        if (!syncing && selected != 0)
                        {
                            Checkpoint();
                            Bar(selected).TitleOnly = checkbox.IsChecked;
                        }
                    };
                    scaleBackground = AddCheckbox(.255f, "Scale background with ship");
                    scaleBackgroundText = AddLabel("Scale background with ship", .279f, -.040f, .176f, .57f);
                    scaleBackground.IsCheckedChanged += checkbox =>
                    {
                        if (!syncing && selected == 0)
                        {
                            Checkpoint();
                            draft.Appearance.ScaleBackgroundWithShip = checkbox.IsChecked;
                        }
                    };

                    segmentColumnsText = AddLabel("Segments per row", -.221f, .076f, .212f);
                    segmentColumns = new MyGuiControlCombobox(new Vector2(-.118f, .110f),
                        size: new Vector2(.206f, .036f), openAreaItemsCount: 6, isAutoEllipsisEnabled: true);
                    segmentColumns.AddItem(0, editor.T("Single row"), sort: false);
                    for (int i = 1; i <= CustomHealthBars.MaxSegments; i++)
                        segmentColumns.AddItem(i, i.ToString(), sort: false);
                    Add(segmentColumns);
                    segmentColumns.ItemSelected += () =>
                    {
                        if (syncing || selected == 0) return;
                        int columns = (int)segmentColumns.GetSelectedKey();
                        var bar = Bar(selected);
                        if (columns < 0 || columns == bar.SegmentColumns) return;
                        Checkpoint();
                        bar.SegmentColumns = columns;
                        if (editingCombat && selected > SystemCount)
                            bar.OwnColumns = columns != cruiseDraft.CustomBars[selected - SystemCount - 1].Layout.SegmentColumns;
                        ResetHint();
                    };
                    segmentPercent = AddCheckbox(.015f, "Show each segment's percentage", .110f);
                    segmentPercentText = AddLabel("Show percentages", .039f, .110f, .176f);
                    segmentPercent.IsCheckedChanged += checkbox =>
                    {
                        if (syncing || selected == 0) return;
                        Checkpoint();
                        var bar = Bar(selected);
                        bar.SegmentPercent = checkbox.IsChecked;
                        if (editingCombat && selected > SystemCount)
                            bar.OwnPercent = bar.SegmentPercent != cruiseDraft.CustomBars[selected - SystemCount - 1].Layout.SegmentPercent;
                    };

                    horizontal = AddCheckbox(.015f, "Horizontal stack", .110f);
                    horizontalText = AddLabel("Horizontal stack", .039f, .110f, .176f);
                    horizontal.IsCheckedChanged += checkbox =>
                    {
                        if (!syncing && selected > SystemCount)
                        {
                            Checkpoint();
                            Bar(selected).Horizontal = checkbox.IsChecked;
                            Synchronize(() => SetBarDimensions(Bar(selected), BarCount(selected)));
                        }
                    };

                    // Share the third column with the percentage or stack toggle below.
                    barTrail = AddCheckbox(.015f, "Damage trail", .072f);
                    barTrailText = AddLabel("Damage trail", .039f, .072f, .176f);
                    barTrail.SetToolTip(editor.BarStyleHelp);
                    barTrail.IsCheckedChanged += checkbox =>
                    {
                        if (syncing || selected == 0) return;
                        var fill = BarEffects.Resolve(Bar(selected), editor.owner.controls.DefaultBarStyle);
                        Checkpoint();
                        SetBarStyle(BarEffects.Compose(BarEffects.HasPips(fill), checkbox.IsChecked));
                    };

                    // The fourth slot on the lower row is only used for opacity when editing the ship.
                    barStyleText = AddLabel("Bar style", .227f, .076f, .212f);
                    barStyle = new MyGuiControlCombobox(new Vector2(.330f, .110f),
                        size: new Vector2(.206f, .036f), openAreaItemsCount: BarStyles.Length, isAutoEllipsisEnabled: true);
                    for (int i = 0; i < BarStyles.Length; i++)
                        barStyle.AddItem(i, editor.T(BarStyles[i]), sort: false);
                    barStyle.SetToolTip(editor.BarStyleHelp);
                    Add(barStyle);
                    barStyle.ItemSelected += () =>
                    {
                        if (syncing || selected == 0) return;
                        int index = (int)barStyle.GetSelectedKey();
                        if (index < 0 || index >= BarStyles.Length || index == BarEffects.FillIndex(Bar(selected).Style)) return;
                        Checkpoint();
                        SetBarStyle(index == 0 ? BarStyle.Default : BarEffects.Compose(index == 2, barTrail.IsChecked));
                    };

                    for (int i = 0; i < fields.Length; i++)
                    {
                        float x = -.445f + .224f * (i % 4), y = .034f + .076f * (i / 4);
                        var field = new NumericField
                        {
                            Label = AddLabel("", x, y - .034f, .212f),
                            Slider = new MyGuiControlSlider(new Vector2(x + .052f, y), width: .104f),
                            Input = new MyGuiControlTextbox(new Vector2(x + .153f, y), maxLength: 10, textScale: .65f)
                            {
                                Size = new Vector2(.078f, .034f)
                            }
                        };
                        field.Slider.ValueChanged += slider => SetFromSlider(field);
                        field.Input.TextChanged += box => SetFromText(field);
                        field.Input.EnterPressed += box =>
                        {
                            if (ValidateValue(field))
                                Synchronize(() => SyncValue(field));
                        };
                        Add(field.Slider);
                        Add(field.Input);
                        field.Unit = AddLabel("%", x + .195f, y, .023f);
                        fields[i] = field;
                    }

                    Select(selected);
                    FocusedControl = element;
                    element.SetToolTip(editor.T("Ctrl+click to group. G snaps. L locks dragging. Ctrl+C/V copies bar style. M matches size. H/V spaces groups."));
                }

                private void Add(MyGuiControlBase control)
                {
                    control.Position += new Vector2(0, ToolbarY);
                    toolbar.Add(control);
                    Controls.Add(control);
                }

                private MyGuiControlLabel AddLabel(string text, float x, float y, float width, float scale = .63f)
                {
                    var label = new MyGuiControlLabel(
                        new Vector2(x, y), text: editor.T(text), font: "White", textScale: scale,
                        maxWidth: width, isAutoEllipsisEnabled: true
                    );
                    Add(label);
                    return label;
                }

                private MyGuiControlButton AddButton(string text, float x, float y, float width, Action action)
                {
                    var button = editor.MakeAction(text, action, width);
                    button.Position = new Vector2(x, y);
                    Add(button);
                    return button;
                }

                private MyGuiControlCheckbox AddCheckbox(float x, string tooltip, float y = -.040f)
                {
                    var checkbox = new MyGuiControlCheckbox(new Vector2(x, y));
                    checkbox.SetToolTip(editor.T(tooltip));
                    Add(checkbox);
                    return checkbox;
                }

                private void MoveToolbar()
                {
                    float oldY = ToolbarY;
                    controlsAtTop = !controlsAtTop;
                    var delta = new Vector2(0, ToolbarY - oldY);
                    foreach (var control in toolbar)
                        control.Position += delta;
                }

                private void SwitchLayout()
                {
                    foreach (var field in fields)
                        if (field.Input.Visible && !ValidateValue(field))
                            return;
                    if (!editingCombat && combatDraft == null)
                    {
                        combatDraft = editor.owner.CaptureCombatHudLayout(cruiseDraft);
                        // With no combat layout yet, Apply saves the one you arrange even if it matches the live HUD.
                        combatBaseline = editor.owner.combatLayout == null ? "" : HudSignature(combatDraft);
                    }
                    else if (!editingCombat)
                    {
                        foreach (var bar in combatDraft.CustomBars)
                        {
                            var normal = cruiseDraft.CustomBars.Find(other => other.Id == bar.Id).Layout;
                            if (bar.FollowsCruise) bar.InheritLayout(normal);
                            else bar.Layout.FollowSegments(normal);
                        }
                    }
                    editingCombat = !editingCombat;
                    draft = editingCombat ? combatDraft : cruiseDraft;
                    // Each layout has its own edits. History from the other layout no longer applies.
                    undo.Clear();
                    redo.Clear();
                    linked.Clear();
                    locked.Clear();
                    layoutButton.Text = editor.T(editingCombat ? "Combat HUD" : "Cruise HUD");
                    Select(selected < ElementCount ? selected : 0);
                    hint.Text = editor.T(editingCombat
                        ? "Arranging your combat HUD. Custom bars you change here look different only in combat."
                        : "Arranging your cruise HUD.");
                }

                private void Apply()
                {
                    foreach (var field in fields)
                        if (field.Input.Visible && !ValidateValue(field))
                            return;
                    try
                    {
                        CustomBarsSaved = editor.owner.ApplyHudLayout(cruiseDraft);
                        // Visiting the combat layout without changing it never creates or rewrites one.
                        if (combatDraft != null && HudSignature(combatDraft) != combatBaseline)
                        {
                            editor.owner.ApplyCombatHudLayout(combatDraft, cruiseDraft);
                            CombatSaved = true;
                        }
                        Applied = true;
                        CloseScreen();
                    }
                    catch (Exception error)
                    {
                        hint.Text = editor.T(error.Message);
                        hint.ColorMask = InvalidValueColor;
                    }
                }

                private HealthBarLayout Bar(int key)
                {
                    return key <= SystemCount
                        ? draft.Bars.Bars[key - 1]
                        : draft.CustomBars[key - SystemCount - 1].Layout;
                }

                private void SetBarStyle(BarStyle style)
                {
                    var bar = Bar(selected);
                    bar.Style = style;
                    if (editingCombat && selected > SystemCount)
                        bar.OwnStyle = style != cruiseDraft.CustomBars[selected - SystemCount - 1].Layout.Style;
                    Synchronize(() => SyncBarStyle(bar));
                }

                private void SyncBarStyle(HealthBarLayout bar)
                {
                    int index = BarEffects.FillIndex(bar.Style);
                    if (barStyle.GetSelectedKey() != index) barStyle.SelectItemByKey(index, false);
                    barTrail.IsChecked = BarEffects.HasTrail(BarEffects.Resolve(bar, editor.owner.controls.DefaultBarStyle));
                }

                private double ShipX
                {
                    get { return draft.Appearance.View(draft.Expanded).X; }
                    set { draft.Appearance.View(draft.Expanded).X = value; }
                }

                private void Select(int key)
                {
                    editing = null;
                    selected = key;
                    syncing = true;
                    try
                    {
                        element.SelectItemByKey(key, false);
                        var bar = key == 0 ? null : Bar(key);
                        showElement.IsChecked = bar == null ? draft.ShipVisible : bar.Enabled;
                        showLabel.IsChecked = bar?.Label ?? draft.Appearance.ShowShipLabel;
                        simpleLabel.Visible = simpleLabelText.Visible = bar != null;
                        simpleLabel.Enabled = simpleLabelText.Enabled = bar?.Label ?? false;
                        simpleLabel.IsChecked = bar?.TitleOnly ?? false;
                        scaleBackground.Visible = scaleBackgroundText.Visible = bar == null;
                        scaleBackground.IsChecked = draft.Appearance.ScaleBackgroundWithShip;
                        ResetHint();

                        var appearance = draft.Appearance;
                        // Compact and expanded each keep their own placement, size and opacity.
                        var look = appearance.View(draft.Expanded);
                        if (bar == null)
                        {
                            SetField(0, "Horizontal position", () => ShipX, value => ShipX = value);
                            SetField(1, "Vertical position", () => look.Y, value => look.Y = value);
                            SetField(2, "Ship scale", () => look.Size, ResizeShip, .12, draft.Expanded ? HudAppearance.MaxExpandedSize : .7);
                            SetField(3, "Outline opacity", () => appearance.Outline, value => appearance.Outline = value);
                            SetField(4, "Background width", () => look.BackgroundWidth, value => look.BackgroundWidth = value,
                                HudAppearance.MinBackgroundSize, HudAppearance.MaxBackgroundSize);
                            SetField(5, "Background height", () => look.BackgroundHeight, value => look.BackgroundHeight = value,
                                HudAppearance.MinBackgroundSize, HudAppearance.MaxBackgroundSize);
                            SetField(6, "Background opacity", () => look.Background, value => look.Background = value);
                            if (Textured)
                                SetField(7, "Textured ship opacity", () => look.ShipOpacity, value => look.ShipOpacity = value);
                        }
                        else
                        {
                            SetField(0, "Horizontal position", () => bar.X, value => bar.X = value);
                            SetField(1, "Vertical position", () => bar.Y, value => bar.Y = value);
                            SetBarDimensions(bar, BarCount(key));
                            SetField(3, "Height", () => bar.Height, value => bar.Height = value,
                                HealthBarLayout.MinHeight, HealthBarLayout.MaxHeight);
                            SetField(4, "Opacity", () => bar.Opacity, value => bar.Opacity = value);
                        }

                        barStyle.Visible = barStyleText.Visible = bar != null;
                        barTrail.Visible = barTrailText.Visible = bar != null;
                        if (bar != null) SyncBarStyle(bar);
                        bool segmented = bar?.Mode == BarMode.Segmented;
                        segmentColumns.Visible = segmentColumnsText.Visible = segmented;
                        segmentPercent.Visible = segmentPercentText.Visible = segmented;
                        if (segmented)
                        {
                            segmentColumns.SelectItemByKey(bar.SegmentColumns, false);
                            segmentPercent.IsChecked = bar.SegmentPercent;
                        }
                        bool stack = bar?.Mode == BarMode.Individual;
                        horizontal.Visible = horizontalText.Visible = stack;
                        horizontal.IsChecked = stack && bar.Horizontal;
                        int visibleFields = stack ? 6 : bar != null ? 5 : Textured ? 8 : 7;
                        for (int i = 0; i < fields.Length; i++)
                        {
                            var field = fields[i];
                            field.Label.Visible = field.Slider.Visible = field.Input.Visible = field.Unit.Visible = i < visibleFields;
                        }
                    }
                    finally
                    {
                        syncing = false;
                    }
                }

                private void SetBarDimensions(HealthBarLayout bar, int count)
                {
                    var screen = ScreenSize();
                    if (bar.Mode == BarMode.Individual)
                    {
                        double maxGap = HudLayoutGeometry.MaxGap(screen, bar.Horizontal, count);
                        bar.Gap = Math.Min(bar.Gap, maxGap);
                        SetField(5, "Spacing", () => bar.Gap, value =>
                        {
                            bar.Gap = value;
                            if (bar.Horizontal)
                                Synchronize(() => SetBarWidth(bar, count));
                        }, 0, maxGap);
                    }
                    SetBarWidth(bar, count);
                }

                private void SetBarWidth(HealthBarLayout bar, int count)
                {
                    HudLayoutGeometry.WidthLimits(ScreenSize(), bar, count, out double min, out double max);
                    bar.Width = Math.Max(min, Math.Min(max, bar.Width));
                    SetField(2, "Width", () => bar.Width, value => bar.Width = value, min, max);
                }

                private void ResetHint()
                {
                    if (selected > SystemCount)
                    {
                        var custom = draft.CustomBars[selected - SystemCount - 1];
                        if (custom.Layout.Mode == BarMode.Segmented && custom.Layout.Width * ScreenSize().X < custom.Layout.ColumnsFor(custom.Members.Length) * 4)
                        {
                            hint.Text = editor.T("Showing combined integrity. Widen the bar or track fewer blocks to see separate segments.");
                            hint.ColorMask = InvalidValueColor;
                            return;
                        }
                    }
                    hint.Text = editor.T(editingCombat
                        ? "Apply layout saves your combat HUD. Untouched custom bars follow cruise."
                        : selected == 0
                        ? "Drag to move. Apply updates the HUD. Save & share keeps it."
                        : selected > SystemCount
                        ? "Drag the corner to resize. Apply layout saves custom bars for this ship."
                        : "Drag the corner to resize. Apply, then Save & share.");
                    hint.ColorMask = Vector4.One;
                }

                private void ResizeShip(double size)
                {
                    var appearance = draft.Appearance;
                    appearance.View(draft.Expanded).ResizeShip(size, appearance.ScaleBackgroundWithShip);
                    if (appearance.ScaleBackgroundWithShip)
                        Synchronize(() =>
                        {
                            SyncValue(fields[4]);
                            SyncValue(fields[5]);
                        });
                }

                private void SetField(int index, string text, Func<double> read, Action<double> write,
                    double minimum = 0, double maximum = 1)
                {
                    var field = fields[index];
                    field.Read = read;
                    field.Write = write;
                    field.Minimum = minimum;
                    field.Maximum = maximum;
                    field.Label.Text = editor.T(text);
                    field.Slider.SetToolTip(field.Label.Text);
                    field.Input.SetToolTip(field.Label.Text + " (%)");
                    field.Slider.SetBounds((float)(minimum * 100), (float)(maximum * 100));
                    SyncValue(field);
                }

                private static string Percentage(double value)
                {
                    return (value * 100).ToString("0.####", CultureInfo.InvariantCulture);
                }

                private static void SyncValue(NumericField field)
                {
                    double value = field.Read();
                    field.Slider.Value = (float)(value * 100);
                    field.Input.Text = Percentage(value);
                    field.Input.ColorMask = Vector4.One;
                }

                private void Synchronize(Action action)
                {
                    syncing = true;
                    try { action(); }
                    finally { syncing = false; }
                }

                private void SetFromSlider(NumericField field)
                {
                    if (syncing)
                        return;
                    Checkpoint(field.Slider);
                    field.Write(Math.Max(field.Minimum, Math.Min(field.Maximum, field.Slider.Value / 100d)));
                    Synchronize(() => SyncValue(field));
                    ResetHint();
                }

                private void SetFromText(NumericField field)
                {
                    if (syncing)
                        return;
                    bool valid = TryReadValue(field, out double value);
                    field.Input.ColorMask = valid ? Vector4.One : InvalidValueColor;
                    if (valid)
                    {
                        Checkpoint(field.Input);
                        field.Write(value);
                        Synchronize(() => field.Slider.Value = (float)(value * 100));
                        ResetHint();
                    }
                }

                private static bool TryReadValue(NumericField field, out double value)
                {
                    string text = field.Input.Text;
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                        && !double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
                        return false;
                    value /= 100;
                    // Decimal percentages can round a fraction of a ULP past a dynamic bound.
                    if (double.IsNaN(value) || value < field.Minimum - 1e-12 || value > field.Maximum + 1e-12)
                        return false;
                    value = Math.Max(field.Minimum, Math.Min(field.Maximum, value));
                    return true;
                }

                private bool ValidateValue(NumericField field)
                {
                    if (TryReadValue(field, out _))
                        return true;
                    hint.Text = string.Format(editor.T("{0} must be between {1}% and {2}%."), field.Label.Text,
                        Percentage(field.Minimum), Percentage(field.Maximum));
                    hint.ColorMask = InvalidValueColor;
                    FocusedControl = field.Input;
                    return false;
                }

                public override bool Update(bool hasFocus)
                {
                    if (!hasFocus)
                        dragging = false;
                    return base.Update(hasFocus);
                }

                public override void InputLost()
                {
                    dragging = false;
                    base.InputLost();
                }

                public override void HandleInput(bool receivedFocusInThisUpdate)
                {
                    var input = MyInput.Static;
                    if (input == null || !IsLoaded || State != MyGuiScreenState.OPENED)
                    {
                        dragging = false;
                        return;
                    }

                    if (!input.IsLeftMousePressed() && editing is MyGuiControlSlider)
                        editing = null;
                    // A dropdown can extend beyond the toolbar and cover draggable HUD elements.
                    bool choosing = element.IsOpen || segmentColumns.IsOpen || barStyle.IsOpen;
                    if (!receivedFocusInThisUpdate && !dragging && !choosing && Shortcuts())
                        return;
                    var normalized = MyGuiManager.MouseCursorPosition;
                    var cursor = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(normalized);
                    if (dragging)
                    {
                        if (input.IsNewKeyPressed(MyKeys.Escape))
                        {
                            dragging = false;
                            CloseScreen();
                        }
                        else if (!input.IsLeftMousePressed() || ScreenSize() != dragScreen)
                            dragging = false;
                        else if (cursor != dragCursor && (dragMoved || (cursor - dragOrigin).LengthSquared() >= 9))
                        {
                            if (!dragMoved) Checkpoint();
                            dragMoved = true;
                            dragCursor = cursor;
                            Drag(cursor);
                        }
                        return;
                    }

                    bool overToolbar = Math.Abs(normalized.X - .5f) <= ToolbarSize.X / 2
                        && Math.Abs(normalized.Y - .5f - ToolbarY) <= ToolbarSize.Y / 2;
                    if (!receivedFocusInThisUpdate && !overToolbar && !choosing && (input.IsNewLeftMousePressed() || input.IsNewRightMousePressed()))
                    {
                        var screen = ScreenSize();
                        resizing = selected != 0 && Hit(ResizeHandle(screen, Bounds(screen, selected)), cursor);
                        int key = resizing ? selected : Pick(screen, cursor);
                        if (key >= 0)
                        {
                            if (input.IsAnyCtrlKeyPressed() && key != selected && !locked.Contains(key))
                            {
                                if (!linked.Add(key)) linked.Remove(key);
                                return;
                            }
                            if (key != selected)
                            {
                                linked.Clear();
                                Select(key);
                            }
                            if (input.IsNewRightMousePressed() || locked.Contains(key))
                                return;
                            origins.Clear();
                            foreach (int other in linked)
                                origins[other] = Bounds(screen, other);
                            var bounds = Bounds(screen, key);
                            dragScreen = screen;
                            dragOrigin = dragCursor = cursor;
                            dragOffset = cursor - new Vector2(bounds.X, bounds.Y);
                            if (resizing)
                            {
                                var bar = Bar(key);
                                resizeAnchor = new Vector2(bounds.X, bounds.Y);
                                int count = BarCount(key);
                                var first = HudLayoutGeometry.Item(bounds, bar.Horizontal && bar.Mode != BarMode.Segmented, 0, count, HudLayoutGeometry.Gap(screen, bar, count));
                                float bodyHeight = (float)(bar.Height * screen.Y);
                                if (count > 1 && bar.Mode == BarMode.Segmented)
                                    bodyHeight = Math.Max(4, first.Height - (bar.Label ? (float)HudLayoutGeometry.BarLabelHeight / count : 0));
                                else if (count > 1 && !bar.Horizontal)
                                    bodyHeight = Math.Max(4, first.Height - (bar.Label ? HudLayoutGeometry.BarLabelHeight : 0));
                                resizeBodySize = new Vector2(first.Width, bodyHeight);
                            }
                            dragMoved = false;
                            dragging = true;
                            return;
                        }
                    }
                    base.HandleInput(receivedFocusInThisUpdate);
                }

                private static Vector2 ScreenSize()
                {
                    return MyGuiManager.GetScreenSizeFromNormalizedSize(Vector2.One, true);
                }

                private RectangleF Bounds(Vector2 screen, int key)
                {
                    if (key == 0)
                        return HudLayoutGeometry.Ship(screen, draft.Appearance, draft.Expanded);
                    var bar = Bar(key);
                    return HudLayoutGeometry.Bar(screen, bar, key == 3 && bar.PowerMask != 0 && bar.Mode != BarMode.Segmented && bar.Mode != BarMode.Segmented, BarCount(key));
                }

                private bool IsShown(int key)
                {
                    return key == 0 ? draft.ShipVisible : Bar(key).Enabled;
                }

                private int Pick(Vector2 screen, Vector2 cursor)
                {
                    // Test frontmost bars first, matching their draw order over the ship.
                    for (int key = ElementCount - 1; key >= 0; key--)
                        if (IsShown(key) && Hit(Bounds(screen, key), cursor))
                            return key;
                    return !IsShown(selected) && Hit(Bounds(screen, selected), cursor) ? selected : -1;
                }

                private static bool Hit(RectangleF bounds, Vector2 cursor)
                {
                    const float margin = 5;
                    return cursor.X >= bounds.X - margin && cursor.X <= bounds.Right + margin
                        && cursor.Y >= bounds.Y - margin && cursor.Y <= bounds.Bottom + margin;
                }

                private void Drag(Vector2 cursor)
                {
                    var bar = selected == 0 ? null : Bar(selected);
                    if (resizing)
                    {
                        var delta = cursor - dragOrigin;
                        int count = BarCount(selected);
                        if (bar.Horizontal && bar.Mode != BarMode.Segmented) delta.X /= count;
                        else delta.Y /= count;
                        HudLayoutGeometry.ResizeBar(dragScreen, bar, selected == 3 && bar.PowerMask != 0,
                            resizeAnchor, resizeBodySize + delta, count);
                    }
                    else
                    {
                        Vector2 target = cursor - dragOffset;
                        if (snap) target = Snap(target);
                        Move(selected, target);
                        var actual = Bounds(dragScreen, selected);
                        var delta = new Vector2(actual.X, actual.Y) - (dragOrigin - dragOffset);
                        foreach (var pair in origins)
                            Move(pair.Key, new Vector2(pair.Value.X, pair.Value.Y) + delta);
                    }

                    syncing = true;
                    SyncValue(fields[0]);
                    SyncValue(fields[1]);
                    if (resizing)
                    {
                        SyncValue(fields[2]);
                        SyncValue(fields[3]);
                    }
                    syncing = false;
                    ResetHint();
                }

                public override bool Draw()
                {
                    editor.owner.DrawHudLayout(draft);
                    var screen = ScreenSize();
                    var bounds = Bounds(screen, selected);
                    var selectionColor = IsShown(selected) ? new Color(143, 216, 225) : new Color(135, 164, 176);
                    undoButton.Enabled = undo.Count > 0;
                    redoButton.Enabled = redo.Count > 0;
                    DrawSelection(bounds, locked.Contains(selected) ? Color.Orange : selectionColor, screen.Y);
                    foreach (int key in linked)
                        DrawSelection(Bounds(screen, key), Color.Yellow, screen.Y);
                    if (dragging && snap && !resizing)
                    {
                        DrawEdge(new RectangleF(bounds.X, 0, 1, screen.Y), selectionColor);
                        DrawEdge(new RectangleF(0, bounds.Y, screen.X, 1), selectionColor);
                    }
                    if (selected != 0)
                        DrawEdge(ResizeHandle(screen, bounds), new Color(143, 216, 225));
                    MyGuiManager.DrawSpriteBatch(
                        Texture, new Vector2(.5f, .5f + ToolbarY), ToolbarSize, new Color(9, 22, 31, 248),
                        MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER
                    );
                    return base.Draw();
                }

                private static RectangleF ResizeHandle(Vector2 screen, RectangleF bounds)
                {
                    float side = Math.Max(10, screen.Y * .01f);
                    return new RectangleF(bounds.Right - side, bounds.Bottom - side, side, side);
                }

                private static void DrawSelection(RectangleF rect, Color color, float screenHeight)
                {
                    const float edge = 2;
                    DrawEdge(new RectangleF(rect.X - edge, rect.Y - edge, rect.Width + 2 * edge, edge), color);
                    DrawEdge(new RectangleF(rect.X - edge, Math.Min(rect.Bottom, screenHeight - edge), rect.Width + 2 * edge, edge), color);
                    DrawEdge(new RectangleF(rect.X - edge, rect.Y, edge, rect.Height), color);
                    DrawEdge(new RectangleF(rect.Right, rect.Y, edge, rect.Height), color);
                }

                private static void DrawEdge(RectangleF rect, Color color)
                {
                    MyRenderProxy.DrawSprite(Texture, ref rect, null, color, 0, false, false);
                }
            }
        }
    }
}
