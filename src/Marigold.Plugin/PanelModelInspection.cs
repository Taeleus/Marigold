using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Input;
using VRageMath;
using VRageRender;
using VRageRender.Messages;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            // Opens the textured, orbiting inspector. Ships the textured renderer cannot draw fall back to the block map.
            private void OpenInspection()
            {
                var context = owner.CaptureHudLayout();
                if (context.Binding?.Blocks == null || owner.lastObservation == null)
                    throw new InvalidOperationException(T("Load or capture a profile first."));
                if (!TexturedShipMesh.TrySnapshot(context.Grid, out var snapshot, out string reason))
                {
                    Status(T("Showing the block map. ") + T(reason));
                    OpenBlockMap(context);
                    return;
                }
                OpenHudChild(new ModelInspectionScreen(this, context, snapshot), () => { if (mapRequested) OpenBlockMap(context); });
            }

            private bool mapRequested;

            private void OpenBlockMap(HudLayoutDraft context)
            {
                mapRequested = false;
                OpenHudChild(new InspectionScreen(this, context, new InspectionMap(context.Binding.Blocks, owner.lastObservation)));
            }

            private sealed class ModelInspectionScreen : MyGuiScreenBase
            {
                private sealed class Entry
                {
                    public BlockSample Block;
                    public MemberHealth Health;
                    public int Group;
                }

                private sealed class BuildResult
                {
                    public TexturedShipMesh Mesh;
                    public string Reason;
                }

                private readonly Panel panel;
                private readonly HudLayoutDraft context;
                private readonly List<Entry> entries = new List<Entry>();
                private readonly Dictionary<Point3, int> entryAt = new Dictionary<Point3, int>();
                private readonly Dictionary<Point3, string> groupNames = new Dictionary<Point3, string>();
                private readonly Color[] colors = new Color[5];
                private readonly InspectionCamera camera = new InspectionCamera();
                private readonly TexturedShipRaster raster = new TexturedShipRaster();
                private readonly TexturedShipFilter filter =
                    new TexturedShipFilter("all", "all", TexturedShipFilter.DefaultStyles, 255, null, null, null);
                private readonly string textureName = "marigoldinspect" + Guid.NewGuid().ToString("N");
                private readonly Stopwatch clock = Stopwatch.StartNew();
                private readonly Box3 bounds;
                private readonly double radius;
                private readonly int renderSize;
                private Task<BuildResult> building;
                private Task<TexturedShipImage> rendering;
                private TexturedShipMesh mesh;
                private TexturedShipImage image;
                private int textureSize;
                private int[] partEntry;
                private byte[] partAlphas;
                private uint[] partTints;
                private int version, renderedVersion, group, selected = -1;
                private bool showMissing = true, spin, groupsLoaded, dragging, moved, panning, ended;
                private Vector2 lastCursor, pressCursor;
                private double nextFrame, lastTick;
                private string status;
                private RectangleF viewport, picture;
                private MyGuiControlLabel summary, detail;
                private SchematicOverlay Overlay => panel.owner;

                public ModelInspectionScreen(Panel panel, HudLayoutDraft context, TexturedShipMesh.Snapshot snapshot)
                    : base(new Vector2(.5f, .5f), null, Vector2.One)
                {
                    this.panel = panel;
                    this.context = context;
                    for (int i = 0; i < colors.Length; i++)
                    {
                        uint rgb = Overlay.DrawingAppearance.HealthBarColor(i);
                        colors[i] = new Color((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                    }

                    var baseline = context.Binding.Blocks;
                    var live = new ShipHealth.Observation(Overlay.lastObservation);
                    bounds = baseline[0].Bounds;
                    foreach (var block in baseline)
                    {
                        bounds = SchematicGeometry.Union(bounds, block.Bounds);
                        entryAt[block.Position] = entries.Count;
                        entries.Add(new Entry { Block = block, Health = live.Health(block), Group = live.GroupFor(block.Definition) });
                    }
                    double dx = bounds.Max.X - bounds.Min.X, dy = bounds.Max.Y - bounds.Min.Y, dz = bounds.Max.Z - bounds.Min.Z;
                    // The raster sizes the picture from the bounds' diagonal, so the pan limit and missing-block markers must too.
                    radius = Math.Max(.5, Math.Sqrt(dx * dx + dy * dy + dz * dz) / 2);
                    renderSize = baseline.Length > 8192 ? 512 : 768;
                    status = panel.T("Preparing the ship model...");

                    // Models and textures load away from the game thread, as the HUD does.
                    var assets = new TexturedShipMesh.AssetCache();
                    building = Task.Run(() =>
                    {
                        var result = new BuildResult();
                        result.Mesh = assets.TryBuild(snapshot, out var built, out string reason) ? built : null;
                        result.Reason = reason;
                        return result;
                    });
                    CanHideOthers = true;
                    EnabledBackgroundFade = false;
                    RecreateControls(true);
                }

                public override string GetFriendlyName() => "MarigoldModelInspection";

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
                    var blockMap = panel.MakeAction("Block map", () => { panel.mapRequested = true; CloseScreen(); }, .18f);
                    blockMap.Position = new Vector2(.35f, -.45f);
                    Controls.Add(blockMap);
                    detail = Label(.354f);
                    Button("Iso", 0, -.39f, () => Look("iso"));
                    Button("Front", 1, -.39f, () => Look("front"));
                    Button("Side", 2, -.39f, () => Look("side"));
                    Button("Top", 3, -.39f, () => Look("top"));
                    Button("Missing", 4, -.39f, () => { showMissing = !showMissing; Changed(false); });
                    Button("Spin", 5, -.39f, () => { spin = !spin; lastTick = clock.Elapsed.TotalSeconds; Changed(false); });
                    Button("Zoom -", 0, .42f, () => { camera.ZoomBy(1 / 1.4); Changed(true); });
                    Button("Zoom +", 1, .42f, () => { camera.ZoomBy(1.4); Changed(true); });
                    Button("Isolate", 2, .42f, () =>
                    {
                        if (selected < 0) return;
                        group = entries[selected].Group;
                        Changed(true);
                    });
                    Button("All systems", 3, .42f, () => { group = 0; Changed(true); });
                    Button("Track block", 4, .42f, Track);
                    Button("Back", 5, .42f, () => CloseScreen());
                    Layout();
                    Changed(true);
                }

                private void Look(string preset)
                {
                    camera.Preset(preset);
                    spin = false;
                    Changed(false);
                }

                private void Layout()
                {
                    var a = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(new Vector2(.055f, .155f));
                    var b = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(new Vector2(.945f, .825f));
                    viewport = new RectangleF(a.X, a.Y, b.X - a.X, b.Y - a.Y);
                    float side = Math.Min(viewport.Width, viewport.Height);
                    picture = new RectangleF(viewport.X + (viewport.Width - side) / 2, viewport.Y + (viewport.Height - side) / 2, side, side);
                }

                // Anything that changes what is drawn. Selection and isolation also change part colors and opacity.
                private void Changed(bool parts)
                {
                    if (parts) RebuildParts();
                    version++;
                    UpdateSummary();
                }

                private void UpdateSummary()
                {
                    summary.Text = panel.T("Ship model") + "   /   "
                        + panel.T(group == 0 ? "All systems" : ShipHealth.Names[group]) + "   /   "
                        + (int)Math.Round(camera.Zoom * 100) + "%";
                    if (selected < 0)
                        detail.Text = status;
                }

                private void RebuildParts()
                {
                    if (mesh == null) return;
                    var parts = mesh.Parts;
                    if (partEntry == null)
                    {
                        partEntry = new int[parts.Length];
                        for (int i = 0; i < parts.Length; i++)
                            partEntry[i] = parts[i].BlockPosition is Point3 at && entryAt.TryGetValue(at, out int index) ? index : -1;
                    }

                    // New arrays each time: the render thread may still be reading the last ones.
                    var tints = new uint[parts.Length];
                    byte[] alphas = group == 0 ? null : new byte[parts.Length];
                    for (int i = 0; i < parts.Length; i++)
                    {
                        int index = partEntry[i];
                        if (alphas != null)
                            alphas[i] = index >= 0 && entries[index].Group == group ? (byte)255 : (byte)36;
                        if (index < 0) continue;
                        int state = entries[index].Health.State;
                        if (index == selected) tints[i] = Tint(Color.White, 150);
                        else if (state == 1) tints[i] = Tint(colors[1], 150);
                        else if (state == 2) tints[i] = Tint(colors[2], 180);
                    }
                    partAlphas = alphas;
                    partTints = tints;
                }

                private static uint Tint(Color color, byte strength)
                {
                    return ((uint)strength << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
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
                            foreach (var named in Overlay.CustomBarSources(true, ""))
                                foreach (var member in named.Blocks)
                                {
                                    var p = member.Position;
                                    var key = new Point3(p.X, p.Y, p.Z);
                                    if (!groupNames.TryGetValue(key, out string prior)) groupNames[key] = named.Name;
                                    else if (prior.Length < 256) groupNames[key] = prior + ", " + named.Name;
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
                    var block = entries[selected].Block;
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

                private void Select(int index)
                {
                    selected = index;
                    detail.SetToolTip("");
                    if (index < 0)
                    {
                        detail.Text = status;
                    }
                    else
                    {
                        var entry = entries[index];
                        var state = new[] { "Healthy", "Damaged", "Non-functional", "Missing", "Unknown" };
                        detail.Text = BlockName(entry.Block) + "   /   " + panel.T(ShipHealth.Names[entry.Group])
                            + "   /   " + panel.T(state[entry.Health.State]) + "   /   "
                            + (entry.Health.State == 4 ? "?" : IntegrityTotals.Format(entry.Health.Fraction));
                        string groups = entry.Health.State == 3 ? "" : Groups(entry.Block.Position);
                        if (groups.Length > 0) detail.Text += "   /   " + groups;
                        detail.SetToolTip(detail.Text);
                    }
                    Changed(true);
                }

                private int PartAt(Vector2 cursor)
                {
                    var shown = image;
                    if (shown?.PartIds == null || partEntry == null) return -1;
                    if (cursor.X < picture.X || cursor.X >= picture.Right || cursor.Y < picture.Y || cursor.Y >= picture.Bottom) return -1;
                    int x = (int)((cursor.X - picture.X) / picture.Width * shown.Size);
                    int y = (int)((cursor.Y - picture.Y) / picture.Height * shown.Size);
                    if (x < 0 || y < 0 || x >= shown.Size || y >= shown.Size) return -1;
                    int part = shown.PartIds[y * shown.Size + x];
                    if (part < 0 || part >= partEntry.Length) return -1;
                    // Faint context left by Isolate is not part of the view.
                    return partAlphas != null && partAlphas[part] < 255 ? -1 : partEntry[part];
                }

                public override void HandleInput(bool receivedFocusInThisUpdate)
                {
                    if (!Current()) { CloseScreen(); return; }
                    var input = MyInput.Static;
                    if (input != null && !receivedFocusInThisUpdate)
                    {
                        var cursor = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
                        bool inside = cursor.X >= viewport.X && cursor.X <= viewport.Right
                            && cursor.Y >= viewport.Y && cursor.Y <= viewport.Bottom;
                        int wheel = input.DeltaMouseScrollWheelValue();
                        if (inside && wheel != 0)
                        {
                            camera.ZoomBy(Math.Pow(1.15, Math.Sign(wheel)));
                            Changed(false);
                        }

                        if (inside && input.IsNewLeftMousePressed())
                        {
                            dragging = true;
                            moved = false;
                            pressCursor = lastCursor = cursor;
                        }
                        if (dragging)
                        {
                            if (!input.IsLeftMousePressed())
                            {
                                dragging = false;
                                if (!moved) Select(PartAt(cursor));
                            }
                            else
                            {
                                if (!moved && Vector2.Distance(cursor, pressCursor) > 5) moved = true;
                                if (moved && cursor != lastCursor)
                                {
                                    camera.Orbit((cursor.X - lastCursor.X) * .008, (cursor.Y - lastCursor.Y) * .008);
                                    spin = false;
                                    Changed(false);
                                }
                                lastCursor = cursor;
                            }
                        }

                        if (inside && input.IsNewRightMousePressed()) { panning = true; lastCursor = cursor; }
                        if (!input.IsRightMousePressed()) panning = false;
                        if (panning && cursor != lastCursor && picture.Width > 0)
                        {
                            float toImage = (image?.Size ?? renderSize) / picture.Width;
                            camera.Pan((cursor.X - lastCursor.X) * toImage, (cursor.Y - lastCursor.Y) * toImage,
                                image?.Size ?? renderSize, radius, radius);
                            lastCursor = cursor;
                            Changed(false);
                        }
                    }
                    base.HandleInput(receivedFocusInThisUpdate);
                }

                private void Advance()
                {
                    double now = clock.Elapsed.TotalSeconds;
                    if (building != null && building.IsCompleted)
                    {
                        var result = building.Status == TaskStatus.RanToCompletion ? building.Result : null;
                        building = null;
                        mesh = result?.Mesh;
                        if (mesh == null)
                            status = panel.T("Ship model unavailable: ") + (result?.Reason ?? panel.T("it could not be built."))
                                + " " + panel.T("Use Block map.");
                        else
                        {
                            status = panel.T("Click a block to inspect. Left-drag turns the ship and right-drag pans.");
                            RebuildParts();
                            version++;
                        }
                        if (selected < 0) detail.Text = status;
                    }

                    if (rendering != null && rendering.IsCompleted)
                    {
                        var finished = rendering.Status == TaskStatus.RanToCompletion ? rendering.Result : null;
                        rendering = null;
                        if (finished?.Pixels != null) Upload(finished);
                        else if (finished != null && selected < 0) detail.Text = finished.Status;
                    }

                    if (spin)
                    {
                        camera.Orbit((now - lastTick) * .6, 0);
                        version++;
                    }
                    lastTick = now;

                    if (mesh != null && rendering == null && renderedVersion != version && now >= nextFrame)
                    {
                        renderedVersion = version;
                        nextFrame = now + .05;
                        raster.Inspection = new RasterInspection { PartAlphas = partAlphas, PartTints = partTints };
                        var view = camera.Projection;
                        var shifted = camera.Shift(bounds);
                        var model = mesh;
                        int size = renderSize;
                        rendering = Task.Run(() => raster.Render(model, shifted, view, size, size, filter, false));
                    }
                }

                private void Upload(TexturedShipImage finished)
                {
                    if (textureSize != finished.Size)
                    {
                        Release();
                        MyRenderProxy.CreateGeneratedTexture(textureName, finished.Size, finished.Size,
                            MyGeneratedTextureType.RGBA, 1, finished.Pixels, generateMipmaps: false, immediatelyReady: true);
                        textureSize = finished.Size;
                    }
                    else
                        MyRenderProxy.ResetGeneratedTexture(textureName, finished.Pixels);
                    image = finished;
                }

                private void Release()
                {
                    if (textureSize > 0)
                        MyRenderProxy.DestroyGeneratedTexture(textureName);
                    textureSize = 0;
                }

                public override bool CloseScreen(bool isUnloading = false)
                {
                    if (!ended)
                    {
                        ended = true;
                        Release();
                        image = null;
                    }
                    return base.CloseScreen(isUnloading);
                }

                public override bool Draw()
                {
                    if (!Current()) { CloseScreen(); return false; }
                    var corner = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(new Vector2(.055f, .155f));
                    if (corner.X != viewport.X || corner.Y != viewport.Y) { Layout(); version++; }
                    Advance();
                    var rect = viewport;
                    MyRenderProxy.DrawSprite(Texture, ref rect, null, new Color(6, 16, 22, 248), 0, false, false);
                    var shown = image;
                    if (shown != null && textureSize == shown.Size)
                    {
                        rect = picture;
                        MyRenderProxy.DrawSprite(textureName, ref rect, null, Color.White, 0, false, false);
                        DrawMissing(shown);
                    }
                    return base.Draw();
                }

                // Blocks gone from the ship have no surface to draw. Mark where they were, over the picture they were rendered with.
                private void DrawMissing(TexturedShipImage shown)
                {
                    if (!showMissing) return;
                    var min = shown.Bounds.Min;
                    var max = shown.Bounds.Max;
                    var center = new Point3((min.X + max.X) / 2, (min.Y + max.Y) / 2, (min.Z + max.Z) / 2);
                    double scale = shown.Size * .5 * shown.View.Zoom / radius;
                    float toScreen = picture.Width / shown.Size;
                    int drawn = 0;
                    foreach (var entry in entries)
                    {
                        if (entry.Health.State != 3) continue;
                        if (group != 0 && entry.Group != group) continue;
                        var b = entry.Block.Bounds;
                        var p = shown.View.Project(new Point3((b.Min.X + b.Max.X) / 2 - center.X,
                            (b.Min.Y + b.Max.Y) / 2 - center.Y, (b.Min.Z + b.Max.Z) / 2 - center.Z));
                        double extent = Math.Max(b.Max.X - b.Min.X, Math.Max(b.Max.Y - b.Min.Y, b.Max.Z - b.Min.Z));
                        float side = Math.Max(4, (float)(extent * scale * .7) * toScreen);
                        float x = picture.X + (float)(shown.Size * .5 + p.X * scale) * toScreen;
                        float y = picture.Y + (float)(shown.Size * .5 - p.Y * scale) * toScreen;
                        var rect = new RectangleF(x - side / 2, y - side / 2, side, side);
                        var color = colors[3];
                        color.A = 150;
                        MyRenderProxy.DrawSprite(Texture, ref rect, null, color, 0, false, false);
                        if (++drawn >= 2000) break;
                    }
                }
            }
        }
    }
}
