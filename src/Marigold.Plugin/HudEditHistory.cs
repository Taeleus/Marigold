using System;
using System.Collections.Generic;
using Sandbox.Graphics.GUI;
using VRage.Input;
using VRageMath;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private sealed partial class HudLayoutScreen
            {
                private sealed class Edit
                {
                    public int Selected;
                    public bool Visible;
                    public HudAppearance Appearance;
                    public HealthBarLayout[] Bars;
                }

                private readonly List<Edit> undo = new List<Edit>(), redo = new List<Edit>();
                private readonly HashSet<int> locked = new HashSet<int>(), linked = new HashSet<int>();
                private readonly Dictionary<int, RectangleF> origins = new Dictionary<int, RectangleF>();
                private MyGuiControlButton undoButton, redoButton;
                private MyGuiControlBase editing;
                private HealthBarLayout copied;
                private bool snap;

                private Edit Snapshot()
                {
                    var edit = new Edit
                    {
                        Selected = selected,
                        Visible = draft.ShipVisible,
                        Appearance = HudAppearance.Parse(draft.Appearance.Encode()),
                        Bars = new HealthBarLayout[ElementCount]
                    };
                    for (int i = 1; i < ElementCount; i++)
                        edit.Bars[i] = Bar(i).Copy();
                    return edit;
                }

                // Coalesce continuous slider movement or typing into a single edit.
                private void Checkpoint(MyGuiControlBase field = null)
                {
                    if (field != null && field == editing) return;
                    editing = field;
                    if (undo.Count == 50) undo.RemoveAt(0);
                    undo.Add(Snapshot());
                    redo.Clear();
                }

                private void Restore(List<Edit> from, List<Edit> to)
                {
                    if (from.Count == 0) return;
                    var edit = from[from.Count - 1];
                    to.Add(Snapshot());
                    from.RemoveAt(from.Count - 1);
                    draft.Appearance = edit.Appearance;
                    draft.ShipVisible = edit.Visible;
                    for (int i = 1; i < ElementCount; i++)
                    {
                        if (i <= SystemCount) draft.Bars.Bars[i - 1] = edit.Bars[i];
                        else draft.CustomBars[i - SystemCount - 1].Layout = edit.Bars[i];
                    }
                    linked.Clear();
                    Select(edit.Selected);
                }

                private bool Shortcuts()
                {
                    var input = MyInput.Static;
                    bool ctrl = input.IsAnyCtrlKeyPressed();
                    if (FocusedControl is MyGuiControlTextbox) return false;
                    if (ctrl && input.IsNewKeyPressed(MyKeys.Z)) Restore(undo, redo);
                    else if (ctrl && input.IsNewKeyPressed(MyKeys.Y)) Restore(redo, undo);
                    else if (!ctrl && input.IsNewKeyPressed(MyKeys.G))
                    {
                        snap = !snap;
                        hint.Text = editor.T(snap ? "Snapping on" : "Snapping off");
                    }
                    else if (!ctrl && input.IsNewKeyPressed(MyKeys.L))
                    {
                        if (!locked.Add(selected)) locked.Remove(selected);
                        hint.Text = editor.T(locked.Contains(selected) ? "Drag locked" : "Drag unlocked");
                    }
                    else if (selected > 0 && ctrl && input.IsNewKeyPressed(MyKeys.C))
                    {
                        copied = Bar(selected).Copy();
                        hint.Text = editor.T("Bar settings copied");
                    }
                    else if (selected > 0 && ctrl && input.IsNewKeyPressed(MyKeys.V) && copied != null)
                    {
                        Checkpoint();
                        var bar = Bar(selected);
                        MatchSize(copied, bar);
                        bar.Label = copied.Label;
                        bar.TitleOnly = copied.TitleOnly;
                        bar.Opacity = copied.Opacity;
                        SetBarTrail(BarEffects.TrailEnabled(copied, editor.owner.controls.DefaultBarStyle));
                        Select(selected);
                    }
                    else if (!ctrl && !locked.Contains(selected) && linked.Count >= 2 && input.IsNewKeyPressed(MyKeys.H))
                        Distribute(true);
                    else if (!ctrl && !locked.Contains(selected) && linked.Count >= 2 && input.IsNewKeyPressed(MyKeys.V))
                        Distribute(false);
                    else if (selected > 0 && !ctrl && linked.Count > 0 && input.IsNewKeyPressed(MyKeys.M))
                    {
                        Checkpoint();
                        foreach (int key in linked)
                            if (key != 0) MatchSize(Bar(selected), Bar(key));
                    }
                    else return false;
                    return true;
                }

                private void Distribute(bool horizontal)
                {
                    var keys = new List<int>(linked) { selected };
                    dragScreen = ScreenSize();
                    keys.Sort((a, b) =>
                    {
                        var first = Bounds(dragScreen, a);
                        var second = Bounds(dragScreen, b);
                        return horizontal ? first.X.CompareTo(second.X) : first.Y.CompareTo(second.Y);
                    });
                    var start = Bounds(dragScreen, keys[0]);
                    var end = Bounds(dragScreen, keys[keys.Count - 1]);
                    float space = horizontal ? end.X - start.X : end.Y - start.Y;
                    for (int i = 0; i < keys.Count - 1; i++)
                    {
                        var box = Bounds(dragScreen, keys[i]);
                        space -= horizontal ? box.Width : box.Height;
                    }
                    if (space < 0)
                    {
                        hint.Text = editor.T("Move the outer elements farther apart.");
                        return;
                    }
                    Checkpoint();
                    float gap = space / (keys.Count - 1);
                    float offset = horizontal ? start.X : start.Y;
                    for (int i = 1; i < keys.Count - 1; i++)
                    {
                        var previous = Bounds(dragScreen, keys[i - 1]);
                        offset += gap + (horizontal ? previous.Width : previous.Height);
                        var box = Bounds(dragScreen, keys[i]);
                        Move(keys[i], horizontal ? new Vector2(offset, box.Y) : new Vector2(box.X, offset));
                    }
                    Select(selected);
                }

                private static void MatchSize(HealthBarLayout source, HealthBarLayout target)
                {
                    target.Width = target.Mode == BarMode.Individual && target.Horizontal
                        ? source.Width : Math.Max(HealthBarLayout.MinWidth, source.Width);
                    target.Height = source.Height;
                }

                private void Move(int key, Vector2 point)
                {
                    if (key == 0)
                        HudLayoutGeometry.MoveShip(dragScreen, draft.Appearance, draft.Expanded, point);
                    else
                    {
                        var bar = Bar(key);
                        HudLayoutGeometry.MoveBar(dragScreen, bar, key == 3 && bar.PowerMask != 0 && bar.Mode != BarMode.Segmented, point, BarCount(key));
                    }
                }

                private Vector2 Snap(Vector2 point)
                {
                    var box = Bounds(dragScreen, selected);
                    float x = (float)Math.Round(point.X / 8) * 8;
                    float y = (float)Math.Round(point.Y / 8) * 8;
                    for (int i = 0; i < ElementCount; i++)
                    {
                        if (i == selected || linked.Contains(i) || !IsShown(i)) continue;
                        var other = Bounds(dragScreen, i);
                        if (Math.Abs(point.X - other.X) <= 5) x = other.X;
                        if (Math.Abs(point.Y - other.Y) <= 5) y = other.Y;
                    }
                    float cx = (dragScreen.X - box.Width) / 2, cy = (dragScreen.Y - box.Height) / 2;
                    if (Math.Abs(point.X - cx) <= 5) x = cx;
                    if (Math.Abs(point.Y - cy) <= 5) y = cy;
                    return new Vector2(x, y);
                }
            }
        }
    }
}
