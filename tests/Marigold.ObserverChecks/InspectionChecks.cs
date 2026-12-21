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
    }
}
