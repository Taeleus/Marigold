using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Game;
using VRage.Utils;
using VRageMath;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private const float FullWidth = .60f;
            // Compact metrics shared by every page, so a page fits without scrolling.
            private const float ButtonHeight = .036f, FieldHeight = .036f;
            // Pages with room to spare get airier rows. Dense pages stay tight so they fit without scrolling.
            private float RowGap => tab == 0 || tab == 1 || tab == 12 || tab == 13 || tab == 28 ? .014f : .008f;
            private static readonly Vector4 Accent = new Vector4(1f, .70f, .16f, 1f);
            private static readonly Vector4 Dim = new Vector4(.74f, .80f, .83f, 1f);
            private float columnWidth = FullWidth, columnX;
            private float ContentWidth => columnWidth;
            private readonly List<KeyValuePair<MyGuiControlBase, Vector2>> flowControls =
                new List<KeyValuePair<MyGuiControlBase, Vector2>>();
            private readonly Dictionary<int, float> pageScroll = new Dictionary<int, float>();
            private MyGuiControlParent content;
            private MyGuiControlScrollablePanel scroll;
            private MyGuiControlBase firstContentFocus;
            private float flowY;
            private int renderedTab = -1;
            // Each page remembers its own Standard or Advanced choice.
            private readonly HashSet<int> advancedPages = new HashSet<int>();
            private bool advancedControls => advancedPages.Contains(tab);

            public RectangleF PreviewBounds
            {
                get
                {
                    var area = RecoveryFocus ? new Vector2(.78f, .37f) : new Vector2(.18f, .14f);
                    var center = RecoveryFocus ? new Vector2(.5f, .365f) : new Vector2(.15f, .615f);
                    var pixels = MyGuiManager.GetScreenSizeFromNormalizedSize(area);
                    float side = Math.Min(pixels.X, pixels.Y);
                    var pixelCenter = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(center);
                    return new RectangleF(pixelCenter.X - side / 2, pixelCenter.Y - side / 2, side, side);
                }
            }

            private string SaveHint
            {
                get
                {
                    if (tab == QuickStartPage)
                        return "Only Apply saves changes. Reopen Quick start in Options or with /mg quickstart.";
                    if (tab == 13 || tab == 17 || tab == 27)
                        return "";
                    if (tab == 22)
                        return "Custom bar draft. Save bar keeps these edits; leaving this page discards them.";
                    if (tab == 21)
                        return "Create bar saves this selection with the current ship.";
                    if (tab == 26)
                        return "Color preview. Use color applies it; Cancel keeps the original.";
                    if (tab == 28)
                        return "Combat settings save as you change them.";
                    if (tab == 11)
                        return "Shortcuts save when you bind, save or remove them.";
                    if (tab == 12)
                        return "Options save as you change them.";
                    if (tab == 0)
                        return "Capture and import save when confirmed. The view changes apply now.";
                    if (tab == 8)
                        return "Edit a group or name match to add it to your default layout. Save system bars in Save & share.";
                    if (tab == 1 || tab == 2 || tab == 6 || tab == 7 || tab == 10 || tab == 15 || tab == 18 || tab == 20)
                        return "Ship and baseline actions save when confirmed. Display settings are separate.";
                    return "Display changes apply now. Save & share keeps them after restarting.";
                }
            }

            private int NavigationGroup
            {
                get
                {
                    if (tab == 0 || tab == 2 || tab == 5 || tab == 18)
                        return 0;
                    if (tab == 1 || tab == 6 || tab == 7 || tab == 10 || tab == 15)
                        return 1;
                    if (tab == 8 || tab == 20 || tab == 21 || tab == 22 || tab == 25 || (tab == 26 && pickingBarColor))
                        return 8;
                    if (tab == 28)
                        return 28;
                    if (tab == 11 || tab == 12 || tab == QuickStartPage)
                        return 12;
                    return tab == 13 || tab == 17 || tab == 27 ? -1 : 4;
                }
            }

            private MyGuiControlButton MakeAction(string text, Action action, float width, float scale = .64f)
            {
                return new MyGuiControlButton(
                    visualStyle: MyGuiControlButtonStyleEnum.Rectangular,
                    size: new Vector2(width, ButtonHeight),
                    text: new StringBuilder(T(text)),
                    textScale: scale,
                    onButtonClick: button =>
                    {
                        try { action(); }
                        catch (Exception exception) { Status(exception.Message); }
                    }
                );
            }

            private void RememberScroll()
            {
                if (scroll != null && renderedTab == tab)
                    pageScroll[tab] = scroll.ScrollbarVPosition;
            }

            // The six pages in the sidebar and the page each one opens.
            private static readonly string[] NavigationTitles = { "Ship", "Display", "Bars", "Combat", "Ships", "Options" };
            private static readonly int[] NavigationRoutes = { 0, 4, 8, 28, 1, 12 };

            private bool IsNavigationPage => Array.IndexOf(NavigationRoutes, tab) >= 0;

            private void CreateWorkspace()
            {
                Label(-.44f, -.425f, "Marigold " + Plugin.Version);
                for (int i = 0; i < NavigationRoutes.Length; i++)
                {
                    int route = NavigationRoutes[i];
                    var item = MakeAction(NavigationTitles[i], () => Switch(route), .19f, .70f);
                    item.Position = new Vector2(-.35f, -.31f + i * .058f);
                    item.Size = new Vector2(.19f, .048f);
                    item.Checked = NavigationGroup == route;
                    Controls.Add(item);
                }
                var separators = new MyGuiControlSeparatorList();
                separators.AddVertical(new Vector2(-.235f, -.39f), .77f);
                separators.AddHorizontal(new Vector2(-.20f, .29f), .64f);
                Controls.Add(separators);
                // Only the Systems page still has a real Standard and Advanced mode. Other pages fold their extras away.
                bool showMode = tab == 5;
                bool showBack = !IsNavigationPage && history.Count > 0;
                string baseline = tab == 0 || tab == 1 ? BaselineName() : null;
                string title = tab == 0 && owner.grid != null ? owner.grid.DisplayName : T(PageNames[tab]);
                Controls.Add(new MyGuiControlLabel(
                    new Vector2(-.19f, -.36f), text: title, textScale: .88f,
                    font: "White", maxWidth: showMode && showBack ? .27f : showMode || showBack ? .38f : baseline != null ? .34f : .63f,
                    isAutoEllipsisEnabled: true
                ));
                if (baseline != null)
                    Controls.Add(new MyGuiControlLabel(
                        new Vector2(.4425f, -.36f), text: T("Baseline: ") + baseline, textScale: .64f, font: "White", colorMask: Dim,
                        originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_CENTER, maxWidth: .26f, isAutoEllipsisEnabled: true
                    ));
                if (showMode)
                {
                    var standard = MakeAction("Standard", () => ChangeMenuMode(false), .115f);
                    standard.Position = new Vector2(.26f, -.36f);
                    standard.Checked = !advancedControls;
                    standard.SetToolTip(T("Show everyday controls."));
                    Controls.Add(standard);
                    var advanced = MakeAction("Advanced", () => ChangeMenuMode(true), .115f);
                    advanced.Position = new Vector2(.385f, -.36f);
                    advanced.Checked = advancedControls;
                    advanced.SetToolTip(T("Show detailed controls and diagnostics."));
                    Controls.Add(advanced);
                }
                if (showBack)
                {
                    var back = MakeAction("Back", Back, .115f);
                    back.Position = new Vector2(showMode ? .135f : .385f, -.36f);
                    Controls.Add(back);
                }
                // Pinned actions, under the ship preview.
                var arrange = MakeAction("Arrange HUD", () => ArrangeHud(), .19f);
                arrange.Position = new Vector2(-.35f, .245f);
                arrange.Size = new Vector2(.19f, .048f);
                arrange.Enabled = tab != 22 && tab != 26;
                arrange.SetToolTip(T("Move and resize HUD elements on the live preview."));
                Controls.Add(arrange);
                var inspect = MakeAction("Preview HUD", InspectHud, .19f);
                inspect.Position = new Vector2(-.35f, .305f);
                inspect.Size = new Vector2(.19f, .048f);
                Controls.Add(inspect);
                var layouts = MakeAction("Save & share", () => Switch(13), .19f);
                layouts.Position = new Vector2(-.35f, .365f);
                layouts.Size = new Vector2(.19f, .048f);
                layouts.Checked = tab == 13 || tab == 17 || tab == 27;
                Controls.Add(layouts);
                var close = MakeAction("Close", () => CloseScreen(), .19f);
                close.Position = new Vector2(-.35f, .425f);
                close.Size = new Vector2(.19f, .048f);
                Controls.Add(close);
                output = new MyGuiControlMultilineText(
                    new Vector2(.12f, .345f), new Vector2(.64f, .09f), font: "White", textScale: .64f,
                    contents: new StringBuilder(string.IsNullOrEmpty(status) ? T(SaveHint) : status),
                    drawScrollbarH: false
                );
                Controls.Add(output);
                content = new MyGuiControlParent(size: new Vector2(FullWidth, .57f));
                scroll = new MyGuiControlScrollablePanel(content)
                {
                    Position = new Vector2(.12f, -.015f),
                    Size = new Vector2(.64f, .59f),
                    ScrollbarVEnabled = true,
                    ScrollbarHEnabled = false
                };
                Controls.Add(scroll);
                flowY = 0;
                columnWidth = FullWidth;
                columnX = 0;
                flowControls.Clear();
                firstContentFocus = null;
            }

            // Two side-by-side columns. Each fills from the same top, and the page continues below the taller one.
            private void Columns(Action left, Action right)
            {
                const float gap = .03f;
                float width = (FullWidth - gap) / 2, top = flowY;
                columnWidth = width;
                columnX = 0;
                left();
                float leftEnd = flowY;
                flowY = top;
                columnX = width + gap;
                right();
                columnWidth = FullWidth;
                columnX = 0;
                flowY = Math.Max(leftEnd, flowY);
            }

            private void ChangeMenuMode(bool advanced)
            {
                if (advancedControls == advanced)
                    return;
                if (advanced)
                    advancedPages.Add(tab);
                else
                    advancedPages.Remove(tab);
                renderedTab = -1;
                RecreateControls(false);
            }

            private string BaselineName()
            {
                Reference binding;
                if (owner.grid != null && owner.references.TryGetValue(owner.grid, out binding) && binding.Blocks != null)
                    return owner.profileStore.Find(binding.ProfileId)?.Name;
                return null;
            }

            private void PlaceContent(MyGuiControlBase control, float x, float y)
            {
                control.OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP;
                content.Controls.Add(control);
                flowControls.Add(new KeyValuePair<MyGuiControlBase, Vector2>(control, new Vector2(columnX + x, y)));
                if (firstContentFocus == null && control.CanHaveFocus && !(control is MyGuiControlParent))
                    firstContentFocus = control;
            }

            private void AddContent(MyGuiControlBase control, float height)
            {
                PlaceContent(control, 0, flowY);
                flowY += height + RowGap;
            }

            private void FinishWorkspace()
            {
                float height = Math.Max(.57f, flowY);
                content.Size = new Vector2(FullWidth, height);
                foreach (var row in flowControls)
                    row.Key.Position = new Vector2(-FullWidth / 2, -height / 2) + row.Value;
                scroll.RefreshInternals();
                // RecreateControls resets this flag on every page. Do not auto-focus Ship
                // over the selected page. Keyboard navigation can still acquire focus.
                FocusedControl = null;
                FirstUpdateServed = true;
                float previous;
                if (pageScroll.TryGetValue(tab, out previous))
                    scroll.ScrollbarVPosition = previous;
                renderedTab = tab;
            }

            private void Intro(string text)
            {
                Note(text);
            }

            private void Note(string text)
            {
                var paragraph = new MyGuiControlMultilineText(
                    size: new Vector2(ContentWidth, .04f), font: "White", textScale: .58f,
                    contents: new StringBuilder(T(text)), drawScrollbarV: false, drawScrollbarH: false,
                    textAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP,
                    textBoxAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP
                );
                paragraph.ColorMask = Dim;
                float height = Math.Max(.024f, paragraph.TextSize.Y + .008f);
                paragraph.Size = new Vector2(ContentWidth, height);
                AddContent(paragraph, height);
            }

            // Small accent title with a thin rule under it.
            private void Heading(string text)
            {
                flowY += .010f;
                var label = new MyGuiControlLabel(
                    text: T(text).ToUpperInvariant(), textScale: .62f, font: "White", colorMask: Accent,
                    maxWidth: ContentWidth, isAutoEllipsisEnabled: true
                );
                PlaceContent(label, 0, flowY);
                flowY += .026f;
                Rule();
            }

            private void Rule()
            {
                PlaceContent(new MyGuiControlPanel(
                    size: new Vector2(ContentWidth, .0016f), backgroundColor: new Vector4(.40f, .46f, .50f, 1f),
                    texture: "Textures\\GUI\\Blank.dds"), 0, flowY);
                flowY += .010f;
            }

            private MyGuiControlLabel TextRow(string text)
            {
                var label = new MyGuiControlLabel(
                    text: T(text), textScale: .62f, font: "White", maxWidth: ContentWidth,
                    isAutoEllipsisEnabled: true
                );
                label.SetToolTip(T(text));
                AddContent(label, .026f);
                return label;
            }

            private MyGuiControlButton ActionControl(string text, Action action)
            {
                var button = MakeAction(text, action, ContentWidth);
                AddContent(button, button.Size.Y);
                return button;
            }

            private void PrimaryAction(string text, Action action)
            {
                var button = ActionControl(text, action);
                button.ColorMask = new Vector4(.52f, .79f, .83f, 1);
            }

            private void ActionRow(string left, Action leftAction, string right = null, Action rightAction = null)
            {
                if (right == null)
                {
                    ActionControl(left, leftAction);
                    return;
                }
                ButtonRow(new[] { left, right }, new[] { leftAction, rightAction });
            }

            // Two to four buttons side by side.
            private void ButtonRow(string[] labels, Action[] actions)
            {
                const float gap = .010f;
                float width = (ContentWidth - gap * (labels.Length - 1)) / labels.Length;
                for (int i = 0; i < labels.Length; i++)
                    PlaceContent(MakeAction(labels[i], actions[i], width, labels.Length > 2 ? .60f : .64f), i * (width + gap), flowY);
                flowY += ButtonHeight + RowGap;
            }

            // Collapsible extras. The button shows the fold state and each page remembers its own.
            private void MoreOptions(string summary, Action body)
            {
                bool open = advancedControls;
                flowY += .006f;
                var toggle = MakeAction((open ? "- " : "+ ") + T("More options"), () => ChangeMenuMode(!open),
                    ContentWidth, .58f);
                toggle.ColorMask = Dim;
                toggle.SetToolTip(T(summary));
                AddContent(toggle, toggle.Size.Y);
                if (open)
                    body();
            }

            private void InlineLabel(string text, float width)
            {
                var label = new MyGuiControlLabel(
                    text: T(text), textScale: .62f, font: "White", maxWidth: width, isAutoEllipsisEnabled: true
                );
                label.SetToolTip(T(text));
                PlaceContent(label, 0, flowY + .008f);
            }

            private MyGuiControlTextbox TextField(string label, string value, int maxLength = 128)
            {
                float fieldWidth = Math.Max(.14f, ContentWidth * .5f);
                InlineLabel(label, ContentWidth - fieldWidth - .010f);
                var field = new MyGuiControlTextbox(defaultText: value ?? "", maxLength: maxLength, textScale: .66f)
                {
                    Size = new Vector2(fieldWidth, .040f)
                };
                PlaceContent(field, ContentWidth - fieldWidth, flowY);
                flowY += .040f + RowGap;
                return field;
            }

            private MyGuiControlCombobox ChoiceField(string label, string[] items, int selected, Action<int> change = null,
                bool translateItems = true, float share = .5f)
            {
                float fieldWidth = Math.Max(.14f, ContentWidth * share);
                InlineLabel(label, ContentWidth - fieldWidth - .010f);
                var field = new MyGuiControlCombobox(size: new Vector2(fieldWidth, FieldHeight), openAreaItemsCount: 6, isAutoEllipsisEnabled: true);
                for (int i = 0; i < items.Length; i++)
                    field.AddItem(i, translateItems ? T(items[i]) : items[i], sort: false);
                if (items.Length > 0)
                    field.SelectItemByKey(Math.Max(0, Math.Min(selected, items.Length - 1)), false);
                else
                    field.Enabled = false;
                if (change != null)
                    field.ItemSelected += () => change((int)field.GetSelectedKey());
                PlaceContent(field, ContentWidth - fieldWidth, flowY);
                flowY += FieldHeight + RowGap;
                return field;
            }

            private MyGuiControlCheckbox CheckField(string label, bool selected, Action<bool> change)
            {
                var row = new MyGuiControlParent(size: new Vector2(ContentWidth, .036f));
                var field = new MyGuiControlCheckbox(new Vector2(-ContentWidth / 2 + .016f, 0), isChecked: selected);
                field.IsCheckedChanged += checkbox => change(checkbox.IsChecked);
                row.Controls.Add(field);
                var text = new MyGuiControlLabel(
                    new Vector2(-ContentWidth / 2 + .042f, 0), text: T(label), textScale: .62f, font: "White",
                    maxWidth: ContentWidth - .05f, isAutoEllipsisEnabled: true
                );
                text.SetToolTip(T(label));
                row.Controls.Add(text);
                AddContent(row, row.Size.Y);
                if (firstContentFocus == null)
                    firstContentFocus = field;
                return field;
            }
        }
    }
}
