using System;

namespace Marigold
{
    // An orbiting orthographic camera for the ship inspector. It only produces the same ShipProjection the HUD
    // already uses, so the textured raster needs nothing new to draw it.
    // Grid space is right (+X), up (+Y) and backward (+Z). Screen space has +Y up and +Z toward the viewer.
    internal sealed class InspectionCamera
    {
        public const double MinimumZoom = .4, MaximumZoom = 24;
        // The eye's distance from the middle of the ship, in ship radii. It stays outside the ship at every zoom.
        public const double EyeRadii = 3;
        private const double PitchLimit = Math.PI / 2;

        public double Yaw { get; private set; }
        public double Pitch { get; private set; }
        public double Zoom { get; private set; } = 1;
        // How far the view centre has moved from the middle of the ship, in grid units.
        public Point3 Offset { get; private set; }
        public bool Perspective { get; set; } = true;
        // What the raster expects: zero for an orthographic picture.
        public double EyeDistance => Perspective ? EyeRadii : 0;

        public InspectionCamera()
        {
            Reset();
        }

        public void Reset()
        {
            SetView(Math.PI / 5, Math.PI / 7);
            Zoom = 1;
            Offset = new Point3(0, 0, 0);
        }

        // Sets a view and recentres on the ship. The zoom is kept.
        public void SetView(double yaw, double pitch)
        {
            Yaw = Wrap(yaw);
            Pitch = Math.Max(-PitchLimit, Math.Min(PitchLimit, pitch));
            Offset = new Point3(0, 0, 0);
        }

        public void Preset(string name)
        {
            switch (name)
            {
                case "front": SetView(Math.PI, 0); break;
                case "rear": SetView(0, 0); break;
                case "side": SetView(Math.PI / 2, 0); break;
                case "top": SetView(0, PitchLimit); break;
                default: Reset(); break;
            }
        }

        // Dragging right turns the ship to the right. Dragging down tips its top toward the viewer.
        public void Orbit(double yawDelta, double pitchDelta)
        {
            Yaw = Wrap(Yaw + yawDelta);
            Pitch = Math.Max(-PitchLimit, Math.Min(PitchLimit, Pitch + pitchDelta));
        }

        public void ZoomBy(double factor)
        {
            if (factor <= 0 || double.IsNaN(factor) || double.IsInfinity(factor)) return;
            Zoom = Math.Max(MinimumZoom, Math.Min(MaximumZoom, Zoom * factor));
        }

        public ShipProjection Projection
        {
            get
            {
                return new ShipProjection { X = Rotate(1, 0, 0), Y = Rotate(0, 1, 0), Z = Rotate(0, 0, 1), Zoom = Zoom };
            }
        }

        // Moves the view by whole image pixels, as dragged. The content follows the cursor.
        public void Pan(double pixelsRight, double pixelsDown, int imageSize, double radius, double limit)
        {
            if (imageSize <= 0 || radius <= 0) return;
            double scale = imageSize * .5 * Zoom / radius;
            var view = Projection;
            double vx = -pixelsRight / scale, vy = pixelsDown / scale;
            // The projection is a rotation, so its transpose takes a screen-space move back to grid space.
            double dx = vx * view.X.X + vy * view.X.Y;
            double dy = vx * view.Y.X + vy * view.Y.Y;
            double dz = vx * view.Z.X + vy * view.Z.Y;
            var next = new Point3(Offset.X + dx, Offset.Y + dy, Offset.Z + dz);
            double length = Math.Sqrt(next.X * next.X + next.Y * next.Y + next.Z * next.Z);
            if (length > limit && length > 0)
                next = new Point3(next.X * limit / length, next.Y * limit / length, next.Z * limit / length);
            Offset = next;
        }

        // Where a point of the ship lands in a picture the raster drew, in pixels from its top left, and how many pixels
        // one grid unit spans there. This is the raster's own arithmetic, so markers sit exactly on the surfaces.
        public static void Locate(Point3 point, Box3 bounds, ShipProjection view, int size, double eyeRadii,
            out double x, out double y, out double pixelsPerUnit)
        {
            var center = new Point3((bounds.Min.X + bounds.Max.X) / 2, (bounds.Min.Y + bounds.Max.Y) / 2, (bounds.Min.Z + bounds.Max.Z) / 2);
            double dx = bounds.Max.X - bounds.Min.X, dy = bounds.Max.Y - bounds.Min.Y, dz = bounds.Max.Z - bounds.Min.Z;
            double radius = Math.Max(.5, Math.Sqrt(dx * dx + dy * dy + dz * dz) / 2);
            double scale = size * .5 * view.Zoom / radius;
            var v = view.Project(new Point3(point.X - center.X, point.Y - center.Y, point.Z - center.Z));
            double inverse = 1;
            if (eyeRadii > 0)
                inverse = 1 / Math.Max(.05, (eyeRadii * radius - v.Z) / (eyeRadii * radius));
            x = size * .5 + v.X * scale * inverse;
            y = size * .5 - v.Y * scale * inverse;
            pixelsPerUnit = scale * inverse;
        }

        public Box3 Shift(Box3 bounds)
        {
            var o = Offset;
            return new Box3(new Point3(bounds.Min.X + o.X, bounds.Min.Y + o.Y, bounds.Min.Z + o.Z),
                new Point3(bounds.Max.X + o.X, bounds.Max.Y + o.Y, bounds.Max.Z + o.Z));
        }

        // Rotates about the grid's up axis, then tips the result about the screen's horizontal axis.
        private Point3 Rotate(double x, double y, double z)
        {
            double cy = Math.Cos(Yaw), sy = Math.Sin(Yaw), cp = Math.Cos(Pitch), sp = Math.Sin(Pitch);
            double yawedX = x * cy + z * sy, yawedZ = -x * sy + z * cy;
            return new Point3(yawedX, y * cp - yawedZ * sp, y * sp + yawedZ * cp);
        }

        private static double Wrap(double angle)
        {
            angle %= 2 * Math.PI;
            return angle > Math.PI ? angle - 2 * Math.PI : angle < -Math.PI ? angle + 2 * Math.PI : angle;
        }
    }
}
