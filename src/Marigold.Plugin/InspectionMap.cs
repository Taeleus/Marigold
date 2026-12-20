using System;
using System.Collections.Generic;
using VRageMath;

namespace Marigold
{
    // A frozen observation keeps selection stable while damage and repairs continue.
    internal sealed class InspectionMap
    {
        public struct Part
        {
            public BlockSample Block;
            public MemberHealth Health;
            public RectangleF Rect;
            public int Group;
            public double Depth;
        }

        private readonly Part[] parts;
        private readonly Box3 bounds;
        public readonly List<Part> Visible = new List<Part>();
        public int Axis { get; private set; }
        public int Turns;
        public int First, Last, Layer;
        public bool Slice;
        public int Group = 0;
        public float Zoom = 1;
        public Vector2 Pan;

        public InspectionMap(BlockSample[] expected, BlockSample[] observed)
        {
            if (expected == null || expected.Length == 0) throw new InvalidOperationException("No baseline selected.");
            var live = new Dictionary<Point3, BlockSample>();
            foreach (var block in observed) live[block.Position] = block;
            parts = new Part[expected.Length];
            bounds = expected[0].Bounds;
            for (int i = 0; i < parts.Length; i++)
            {
                var block = expected[i];
                bounds = SchematicGeometry.Union(bounds, block.Bounds);
                parts[i] = new Part
                {
                    Block = block,
                    Group = ShipHealth.Group(block.Definition),
                    Health = new MemberHealth(block, live.TryGetValue(block.Position, out var current)
                        ? (BlockSample?)current : null)
                };
            }
            SetAxis(1);
        }

        private static double Coordinate(Point3 p, int axis) => axis == 0 ? p.X : axis == 1 ? p.Y : p.Z;

        public void SetAxis(int axis)
        {
            Axis = axis;
            First = (int)Math.Ceiling(Coordinate(bounds.Min, axis));
            Last = (int)Math.Floor(Coordinate(bounds.Max, axis));
            Layer = (int)Math.Floor(((double)First + Last) / 2);
            Pan = Vector2.Zero;
            Zoom = 1;
        }

        private Vector2 Plane(Point3 point)
        {
            float x = (float)Coordinate(point, (Axis + 1) % 3);
            float y = (float)-Coordinate(point, (Axis + 2) % 3);
            switch (Turns % 4)
            {
                case 1: return new Vector2(-y, x);
                case 2: return new Vector2(-x, -y);
                case 3: return new Vector2(y, -x);
                default: return new Vector2(x, y);
            }
        }

        public void Project(RectangleF viewport)
        {
            Visible.Clear();
            var start = Plane(bounds.Min);
            var end = Plane(bounds.Max);
            var center = (start + end) * .5f;
            float scale = Zoom * .94f * Math.Min(viewport.Width / Math.Max(.01f, Math.Abs(end.X - start.X)),
                viewport.Height / Math.Max(.01f, Math.Abs(end.Y - start.Y)));
            var origin = new Vector2(viewport.X + viewport.Width / 2, viewport.Y + viewport.Height / 2) + Pan;
            foreach (var source in parts)
            {
                var part = source;
                if (Group != 0 && Group != part.Group) continue;
                var box = part.Block.Bounds;
                part.Depth = Coordinate(box.Max, Axis);
                if (Slice && (Layer < Coordinate(box.Min, Axis) || Layer > part.Depth)) continue;
                var a = origin + (Plane(box.Min) - center) * scale;
                var b = origin + (Plane(box.Max) - center) * scale;
                float left = Math.Max(viewport.X, Math.Min(a.X, b.X));
                float top = Math.Max(viewport.Y, Math.Min(a.Y, b.Y));
                float width = Math.Min(viewport.Right, Math.Max(a.X, b.X)) - left;
                float height = Math.Min(viewport.Bottom, Math.Max(a.Y, b.Y)) - top;
                if (width <= 0 || height <= 0) continue;
                part.Rect = new RectangleF(left, top, width, height);
                Visible.Add(part);
            }
            Visible.Sort((a, b) => a.Depth.CompareTo(b.Depth));
        }

        public int Pick(Vector2 point)
        {
            for (int i = Visible.Count - 1; i >= 0; i--)
            {
                var rect = Visible[i].Rect;
                if (point.X >= rect.X && point.X < rect.Right && point.Y >= rect.Y && point.Y < rect.Bottom)
                    return i;
            }
            return -1;
        }
    }
}
