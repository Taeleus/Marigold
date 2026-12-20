using System;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Input;
using VRageMath;
using VRageRender;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private void OpenInspection()
            {
                var context = owner.CaptureHudLayout();
                if (context.Binding?.Blocks == null || owner.lastObservation == null)
                    throw new InvalidOperationException(T("Load or capture a profile first."));
                var map = new InspectionMap(context.Binding.Blocks, owner.lastObservation);
                OpenHudChild(new InspectionScreen(this, context, map));
            }

            private sealed class InspectionScreen : MyGuiScreenBase
            {
                private readonly System.Collections.Generic.Dictionary<Point3, string> groupNames =
                    new System.Collections.Generic.Dictionary<Point3, string>();
                private bool groupsLoaded;
                private readonly Panel panel;
                private readonly HudLayoutDraft context;
                private readonly InspectionMap map;
                private MyGuiControlLabel summary, detail;
                private readonly Color[] colors = new Color[5];
                private RectangleF viewport;
                private Vector2 drag;
                private bool panning;
                private int selected = -1;
                private SchematicOverlay Overlay => panel.owner;

                public InspectionScreen(Panel panel, HudLayoutDraft context, InspectionMap map)
                    : base(new Vector2(.5f, .5f), null, Vector2.One)
                {
                    this.panel = panel;
                    this.context = context;
                    this.map = map;
                    for (int i = 0; i < colors.Length; i++)
                    {
                        uint rgb = Overlay.DrawingAppearance.HealthBarColor(i);
                        colors[i] = new Color((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                    }
                    CanHideOthers = true;
                    EnabledBackgroundFade = false;
                    RecreateControls(true);
                }

                public override string GetFriendlyName() => "MarigoldInspection";

                private bool Current()
                {
                    return Overlay.grid == context.Grid && !context.Grid.Closed && !context.Grid.MarkedForClose
                        && Overlay.references.TryGetValue(context.Grid, out var binding) && binding == context.Binding
                        && Overlay.profileStore.Find(binding.ProfileId)?.ReferenceId == context.ReferenceId;
                }

                private void Button(string text, int index, float y, Action run)
                {
                    var button = panel.MakeAction(text, () =>
                    {
                        if (!Current()) { CloseScreen(); return; }
                        try { run(); }
                        catch (Exception e) { detail.Text = e.Message; }
                    }, .14f);
                    button.Position = new Vector2(-.375f + .15f * index, y);
                    Controls.Add(button);
                }

                private MyGuiControlLabel Label(float y, float width = .88f)
                {
                    var label = new MyGuiControlLabel(new Vector2(-.44f, y), text: " ", textScale: .7f,
                        maxWidth: width, isAutoEllipsisEnabled: true);
                    Controls.Add(label);
                    return label;
                }

                public override void RecreateControls(bool constructor)
                {
                    base.RecreateControls(constructor);
                    summary = Label(-.45f, .66f);
                    var hull = panel.MakeAction("Hull context", () => { map.ShowHull = !map.ShowHull; Project(); }, .18f);
                    hull.Position = new Vector2(.35f, -.45f);
                    Controls.Add(hull);
                    detail = Label(.354f);
                    Button("Axis", 0, -.39f, () => { map.SetAxis((map.Axis + 1) % 3); Project(); });
                    Button("Slice", 1, -.39f, () => { map.Slice = !map.Slice; Project(); });
                    Button("Layer -", 2, -.39f, () => Step(-1));
                    Button("Layer +", 3, -.39f, () => Step(1));
                    Button("Rotate", 4, -.39f, () => { map.Turns++; Project(); });
                    Button("Reset", 5, -.39f, () =>
                    {
                        map.Group = map.Turns = 0;
                        map.Slice = map.ShowHull = false;
                        map.SetAxis(1);
                        Project();
                    });
                    Button("Zoom -", 0, .42f, () => { map.Zoom = Math.Max(.5f, map.Zoom / 1.4f); Project(); });
                    Button("Zoom +", 1, .42f, () => { map.Zoom = Math.Min(32, map.Zoom * 1.4f); Project(); });
                    Button("Isolate", 2, .42f, () =>
                    {
                        if (selected < 0) return;
                        map.Group = map.Visible[selected].Group;
                        Project();
                    });
                    Button("All systems", 3, .42f, () => { map.Group = 0; Project(); });
                    Button("Track block", 4, .42f, Track);
                    Button("Back", 5, .42f, () => CloseScreen());
                    Project();
                }

                private void Step(int delta)
                {
                    map.Slice = true;
                    map.Layer = Math.Max(map.First, Math.Min(map.Last, map.Layer + delta));
                    Project();
                }

                private void Project()
                {
                    var a = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(new Vector2(.055f, .155f));
                    var b = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(new Vector2(.945f, .825f));
                    viewport = new RectangleF(a.X, a.Y, b.X - a.X, b.Y - a.Y);
                    map.Project(viewport);
                    selected = -1;
                    detail.SetToolTip("");
                    summary.Text = panel.T("Ship snapshot") + "   /   " + "XYZ"[map.Axis] + "   /   "
                        + (map.Slice ? panel.T("Layer") + " " + map.Layer + " (" + map.First + " … " + map.Last + ")"
                            : panel.T("Full depth")) + "   /   " + panel.T(map.Group == 0 ? "All systems" : ShipHealth.Names[map.Group]);
                    detail.Text = panel.T(map.Overview ? "Overview. Zoom in or slice for exact block shapes."
                        : "Click a block to inspect. Right-drag to pan.");
                }

                private static string BlockName(BlockSample block)
                {
                    string name = block.Definition ?? "Block";
                    return name.Substring(name.LastIndexOf('/') + 1);
                }

                private string Groups(Point3 position)
                {
                    if (!groupsLoaded)
                    {
                        groupsLoaded = true;
                        try
                        {
                            foreach (var group in Overlay.CustomBarSources(true, ""))
                                foreach (var member in group.Blocks)
                                {
                                    var p = member.Position;
                                    var key = new Point3(p.X, p.Y, p.Z);
                                    if (!groupNames.TryGetValue(key, out string prior)) groupNames[key] = group.Name;
                                    else if (prior.Length < 256) groupNames[key] = prior + ", " + group.Name;
                                }
                        }
                        catch (Exception)
                        {
                            groupNames.Clear();
                            return panel.T("Terminal groups unavailable.");
                        }
                    }
                    return groupNames.TryGetValue(position, out string groups) ? groups : "";
                }

                private void Track()
                {
                    if (selected < 0) return;
                    var block = map.Visible[selected].Block;
                    var local = ProfileAlignment.Transform(new[] { block }, context.Binding.Anchor, true)[0];
                    var profile = Overlay.SelectedProfile();
                    foreach (var expected in profile.Blocks)
                    {
                        if (!expected.Position.Equals(local.Position) || !CustomHealthBars.SameMember(expected, local)) continue;
                        string name = BlockName(block);
                        if (string.IsNullOrWhiteSpace(name)) name = "Block";
                        if (name.Length > 40) name = name.Substring(0, 40);
                        var bar = CustomHealthBars.Create(name, "", new[] { expected });
                        bar.Layout.X = .45;
                        bar.Layout.Y = .20 + profile.CustomBars.Count * .045;
                        panel.Status(Overlay.SaveCustomBar(bar));
                        CloseScreen();
                        return;
                    }
                    detail.Text = panel.T("This block no longer matches the baseline.");
                }

                public override void HandleInput(bool receivedFocusInThisUpdate)
                {
                    if (!Current()) { CloseScreen(); return; }
                    var input = MyInput.Static;
                    if (input != null && !receivedFocusInThisUpdate)
                    {
                        var cursor = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
                        bool inside = cursor.X >= viewport.X && cursor.X <= viewport.Right &&
                            cursor.Y >= viewport.Y && cursor.Y <= viewport.Bottom;
                        int wheel = input.DeltaMouseScrollWheelValue();
                        if (inside && wheel != 0 && map.Slice)
                            Step(Math.Sign(wheel) * (input.IsAnyShiftKeyPressed() ? 10 : 1));
                        if (inside && input.IsNewRightMousePressed()) { panning = true; drag = cursor; }
                        if (!input.IsRightMousePressed()) panning = false;
                        if (panning && cursor != drag)
                        {
                            map.Pan += cursor - drag;
                            drag = cursor;
                            Project();
                        }
                        if (inside && input.IsNewLeftMousePressed())
                        {
                            selected = map.Pick(cursor);
                            detail.SetToolTip("");
                            if (selected < 0) detail.Text = panel.T("Click a block to inspect. Right-drag to pan.");
                            else
                            {
                                var part = map.Visible[selected];
                                var state = new[] { "Healthy", "Damaged", "Non-functional", "Missing", "Unknown" };
                                detail.Text = BlockName(part.Block) + "   /   " + panel.T(ShipHealth.Names[part.Group])
                                    + "   /   " + panel.T(state[part.Health.State]) + "   /   "
                                    + (part.Health.State == 4 ? "?" : IntegrityTotals.Format(part.Health.Fraction));
                                string groups = part.Health.State == 3 ? "" : Groups(part.Block.Position);
                                if (groups.Length > 0) detail.Text += "   /   " + groups;
                                detail.SetToolTip(detail.Text);
                            }
                        }
                    }
                    base.HandleInput(receivedFocusInThisUpdate);
                }

                public override bool Draw()
                {
                    if (!Current()) { CloseScreen(); return false; }
                    var screen = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(new Vector2(.055f, .155f));
                    if (screen.X != viewport.X || screen.Y != viewport.Y) Project();
                    var rect = viewport;
                    MyRenderProxy.DrawSprite(Texture, ref rect, null, new Color(6, 16, 22, 248), 0, false, false);
                    foreach (var tile in map.Silhouette)
                    {
                        rect = tile;
                        MyRenderProxy.DrawSprite(Texture, ref rect, null, new Color(46, 74, 83, 170), 0, false, false);
                    }
                    for (int i = 0; i < map.Visible.Count; i++)
                    {
                        var part = map.Visible[i];
                        rect = part.Rect;
                        if (rect.Width > 3) rect.Width -= 1;
                        if (rect.Height > 3) rect.Height -= 1;
                        bool highlight = selected >= 0 && part.Block.Position.Equals(map.Visible[selected].Block.Position);
                        var color = highlight ? Color.White : colors[part.Health.State];
                        MyRenderProxy.DrawSprite(Texture, ref rect, null, color, 0, false, false);
                    }
                    return base.Draw();
                }
            }
        }
    }
}
