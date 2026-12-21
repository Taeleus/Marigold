using System;

namespace Marigold
{
    // The orbit camera and the raster's inspector extras, with no game assets.
    internal static class InspectionChecks
    {
        private static void Expect(bool value, string message)
        {
            if (!value) throw new Exception("Inspector check failed: " + message);
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

        public static void Run()
        {
            Camera();
            Raster();
            Perspective();
            LargeShip();
        }

        private static void Camera()
        {
            var camera = new InspectionCamera();
            var iso = camera.Projection;
            Expect(Near(Dot(iso.X, iso.X), 1) && Near(Dot(iso.Y, iso.Y), 1) && Near(Dot(iso.X, iso.Y), 0), "the default view must be a rotation");

            // Grid space is up (+Y), backward (+Z). Screen space is up (+Y) and toward the viewer (+Z).
            camera.Preset("rear");
            var view = camera.Projection;
            Expect(Near(view.X.X, 1) && Near(view.Y.Y, 1) && Near(view.Z.Z, 1), "rear view must match the grid axes");
            camera.Preset("front");
            view = camera.Projection;
            Expect(Near(view.Z.Z, -1) && Near(view.X.X, -1), "front view must look at the ship's nose");
            camera.Preset("top");
            view = camera.Projection;
            Expect(Near(view.Y.Z, 1) && Near(view.Z.Y, -1), "top view must face the ship's up side with its nose at the top of the picture");
            camera.Preset("side");
            view = camera.Projection;
            Expect(Near(Math.Abs(view.X.Z), 1) && Near(view.Y.Y, 1), "side view must be level");

            camera.Preset("iso");
            camera.Orbit(100, 100);
            Expect(Near(camera.Pitch, Math.PI / 2), "pitch must stop at straight above");
            camera.Orbit(0, -100);
            Expect(Near(camera.Pitch, -Math.PI / 2), "pitch must stop at straight below");
            Expect(Math.Abs(camera.Yaw) <= Math.PI + 1e-9, "yaw must stay within a half turn either way");

            camera.Reset();
            camera.ZoomBy(1000);
            Expect(Near(camera.Zoom, InspectionCamera.MaximumZoom), "zoom must stop at the maximum");
            camera.ZoomBy(1e-9);
            Expect(Near(camera.Zoom, InspectionCamera.MinimumZoom), "zoom must stop at the minimum");
            camera.ZoomBy(double.NaN);
            camera.ZoomBy(-3);
            Expect(Near(camera.Zoom, InspectionCamera.MinimumZoom), "a bad zoom factor must be ignored");

            // Dragging moves the picture with the cursor: ten pixels at ten pixels per unit moves the centre one unit back.
            camera.Preset("rear");
            camera.Reset();
            camera.SetView(0, 0);
            camera.ZoomBy(1 / camera.Zoom);
            camera.Pan(10, 0, 100, 5, 100);
            Expect(Near(camera.Offset.X, -1) && Near(camera.Offset.Y, 0) && Near(camera.Offset.Z, 0), "dragging right must move the centre left");
            camera.Pan(0, 10, 100, 5, 100);
            Expect(Near(camera.Offset.Y, 1), "dragging down must move the centre up");
            camera.Pan(100000, 0, 100, 5, 4);
            double length = Math.Sqrt(Dot(camera.Offset, camera.Offset));
            Expect(length <= 4 + 1e-9, "panning must stay near the ship");
            var shifted = camera.Shift(new Box3(new Point3(0, 0, 0), new Point3(2, 2, 2)));
            Expect(Near(shifted.Max.X - shifted.Min.X, 2) && Near(shifted.Min.X, camera.Offset.X), "panning moves the view, not the ship's size");
            camera.SetView(1, .5);
            Expect(Near(camera.Offset.X, 0) && Near(camera.Offset.Y, 0), "a preset view recentres on the ship");
        }

        private static double Dot(Point3 a, Point3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        private static void Raster()
        {
            var mesh = new TexturedShipMesh();
            var raster = new TexturedShipRaster();
            var view = new ShipProjection { X = new Point3(1, 0, 0), Y = new Point3(0, 1, 0), Z = new Point3(0, 0, 1), Zoom = 1 };
            var bounds = new Box3(new Point3(-1, -1, -1), new Point3(1, 1, 1));
            var filter = new TexturedShipFilter("all", "all", TexturedShipFilter.DefaultStyles, 255, null, null);
            int center = 4 * (32 * 64 + 32);

            var plain = raster.Render(mesh, bounds, view, 64, 64, filter, false);
            Expect(plain.PartIds == null, "the HUD's frames must not carry part ids");
            Expect(plain.Pixels[center] == 255 && plain.Pixels[center + 1] == 255, "an untinted part keeps its paint");

            raster.Inspection = new RasterInspection { PartTints = new uint[] { 0xFFFF0000 } };
            var tinted = raster.Render(mesh, bounds, view, 64, 64, filter, false);
            Expect(tinted.PartIds != null && tinted.PartIds.Length == 64 * 64, "an inspector frame records a part per pixel");
            Expect(tinted.PartIds[32 * 64 + 32] == 0, "the part under the middle of the triangle must be found");
            Expect(tinted.PartIds[0] == -1, "empty corners must report no part");
            Expect(tinted.Pixels[center] == 255 && tinted.Pixels[center + 1] == 0 && tinted.Pixels[center + 2] == 0, "a full tint replaces the paint");

            raster.Inspection = new RasterInspection { PartTints = new uint[] { 0x80FF0000 } };
            var half = raster.Render(mesh, bounds, view, 64, 64, filter, false);
            Expect(half.Pixels[center + 1] > 100 && half.Pixels[center + 1] < 160 && half.Pixels[center] > 200, "half strength mixes tint and paint");

            raster.Inspection = new RasterInspection { PartAlphas = new byte[] { 64 } };
            var faint = raster.Render(mesh, bounds, view, 64, 64, filter, false);
            Expect(faint.Pixels[center + 3] == 64, "a context part is drawn faintly");
            raster.Inspection = new RasterInspection { PartAlphas = new byte[] { 0 } };
            var hidden = raster.Render(mesh, bounds, view, 64, 64, filter, false);
            Expect(hidden.Pixels[center + 3] == 0 && hidden.Status.Contains("filters"), "a hidden part is not drawn");

            raster.Inspection = new RasterInspection { PartTints = new uint[3] };
            Expect(raster.Render(mesh, bounds, view, 64, 64, filter, false).Pixels == null, "tints for another model are refused");

            raster.Inspection = null;
            var after = raster.Render(mesh, bounds, view, 64, 64, filter, false);
            Expect(after.PartIds == null && after.Pixels[center + 3] == 255, "removing the inspector restores ordinary frames");
        }

        private static int Covered(TexturedShipImage image)
        {
            int count = 0;
            for (int i = 3; i < image.Pixels.Length; i += 4)
                if (image.Pixels[i] != 0) count++;
            return count;
        }

        private static void Perspective()
        {
            var camera = new InspectionCamera();
            Expect(camera.Perspective && Near(camera.EyeDistance, InspectionCamera.EyeRadii), "the inspector starts in perspective");
            camera.Perspective = false;
            Expect(Near(camera.EyeDistance, 0), "orthographic mode sends no eye distance");

            var view = new ShipProjection { X = new Point3(1, 0, 0), Y = new Point3(0, 1, 0), Z = new Point3(0, 0, 1), Zoom = 1 };
            var bounds = new Box3(new Point3(-1, -1, -1), new Point3(1, 1, 1));
            var filter = new TexturedShipFilter("all", "all", TexturedShipFilter.DefaultStyles, 255, null, null);

            // On the plane through the centre, perspective and orthographic pictures agree.
            var flat = new TexturedShipMesh();
            var ortho = new TexturedShipRaster { Inspection = new RasterInspection() }.Render(flat, bounds, view, 64, 64, filter, false);
            var persp = new TexturedShipRaster { Inspection = new RasterInspection { EyeDistance = InspectionCamera.EyeRadii } }
                .Render(flat, bounds, view, 64, 64, filter, false);
            Expect(Covered(ortho) > 0 && Math.Abs(Covered(ortho) - Covered(persp)) <= 2, "the centre plane must look the same in perspective");

            // Moved toward the viewer, the same triangle grows, and the camera's own arithmetic finds where it landed.
            var near = new TexturedShipMesh
            {
                Vertices = new[] { (new Point3(-1, -1, 1), default(VRageMath.Vector2)), (new Point3(1, -1, 1), default(VRageMath.Vector2)),
                    (new Point3(0, 1, 1), default(VRageMath.Vector2)) }
            };
            var close = new TexturedShipRaster { Inspection = new RasterInspection { EyeDistance = InspectionCamera.EyeRadii } }
                .Render(near, bounds, view, 64, 64, filter, false);
            var far = new TexturedShipRaster { Inspection = new RasterInspection { EyeDistance = 0 } }.Render(near, bounds, view, 64, 64, filter, false);
            double growth = (double)Covered(close) / Covered(far);
            Expect(growth > 1.3 && growth < 1.8, "a nearer surface must be drawn larger in perspective (" + growth.ToString("F2") + ")");
            InspectionCamera.Locate(new Point3(0, 1, 1), bounds, view, 64, InspectionCamera.EyeRadii, out double x, out double y, out double unit);
            Expect(Math.Abs(x - 32) < 1e-6 && y > 8.5 && y < 10, "the apex lands where the raster drew it");
            Expect(close.Pixels[4 * (15 * 64 + 32) + 3] != 0 && close.Pixels[4 * (7 * 64 + 32) + 3] == 0, "pixels agree with the located apex");
            InspectionCamera.Locate(new Point3(0, 0, 0), bounds, view, 64, 0, out x, out y, out unit);
            Expect(Math.Abs(x - 32) < 1e-6 && Math.Abs(y - 32) < 1e-6 && Math.Abs(unit - 32 / (Math.Sqrt(12) / 2)) < 1e-6, "the centre stays put in orthographic mode");
        }

        // A 50,000-block grid of cubes, drawn the way the inspector draws. The time is printed for tuning, not asserted.
        private static void LargeShip()
        {
            int nx = 60, ny = 30, nz = 28, blocks = nx * ny * nz;
            var vertices = new (Point3 Position, VRageMath.Vector2 Uv)[blocks * 8];
            var triangles = new (int A, int B, int C, int Part, string ColorTexture, uint PaintRgb)[blocks * 12];
            var parts = new TexturedShipMesh.ModelPart[blocks];
            int[] cube = { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3 };
            int block = 0;
            for (int x = 0; x < nx; x++)
                for (int y = 0; y < ny; y++)
                    for (int z = 0; z < nz; z++, block++)
                    {
                        parts[block] = new TexturedShipMesh.ModelPart { BlockPosition = new Point3(x, y, z) };
                        for (int corner = 0; corner < 8; corner++)
                            vertices[block * 8 + corner] = (new Point3(x + (corner & 1), y + ((corner >> 1) & 1), z + ((corner >> 2) & 1)), default);
                        for (int i = 0; i < 36; i += 3)
                            triangles[block * 12 + i / 3] = (block * 8 + cube[i], block * 8 + cube[i + 1], block * 8 + cube[i + 2], block, "material.dds", 0x8899aa);
                    }
            var mesh = new TexturedShipMesh { Vertices = vertices, Triangles = triangles, Parts = parts };
            var bounds = new Box3(new Point3(0, 0, 0), new Point3(nx, ny, nz));
            var camera = new InspectionCamera();
            var filter = new TexturedShipFilter("all", "all", TexturedShipFilter.DefaultStyles, 255, null, null);
            var tints = new uint[blocks];
            for (int i = 0; i < blocks; i += 7) tints[i] = 0xAAFF3030;
            foreach (int budget in new[] { 0, 10000000 })
            foreach (int size in new[] { 384, 512, 768 })
            {
                var raster = new TexturedShipRaster { Inspection = new RasterInspection { PartTints = tints, EyeDistance = InspectionCamera.EyeRadii, SampleBudget = budget } };
                raster.Render(mesh, bounds, camera.Projection, size, size, filter, false);
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var image = raster.Render(mesh, bounds, camera.Projection, size, size, filter, false);
                if (image.Pixels == null) { Console.WriteLine("benchmark inspector " + size + " px with budget " + budget + " refused: " + image.Status); continue; }
                Expect(Covered(image) > 0 && image.PartIds != null, "a 50,000-block ship must render at " + size + " px");
                Console.WriteLine("benchmark inspector " + blocks + " blocks, " + mesh.Triangles.Length + " triangles, requested " + size + " px, drawn "
                    + image.Size + " px, budget " + budget + ": " + timer.Elapsed.TotalMilliseconds.ToString("F0") + " ms");
            }
        }
    }
}
