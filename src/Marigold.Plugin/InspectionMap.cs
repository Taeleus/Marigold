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
        private readonly int[] projected;
        private const int Tiles = 64, HullTiles = 32;
        private readonly int[] cells = new int[Tiles * Tiles];
        private readonly bool[] hull = new bool[HullTiles * HullTiles];
        public readonly List<RectangleF> Silhouette = new List<RectangleF>();
        public bool ShowHull;
        public bool Overview { get; private set; }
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
            var live = new ShipHealth.Observation(observed);
            projected = new int[expected.Length];
            parts = new Part[expected.Length];
            bounds = expected[0].Bounds;
            for (int i = 0; i < parts.Length; i++)
            {
                var block = expected[i];
                bounds = SchematicGeometry.Union(bounds, block.Bounds);
                parts[i] = new Part
                {
                    Block = block,
                    Group = live.GroupFor(block.Definition),
                    Health = live.Health(block)
                };
            }
            SetAxis(1);
        }

        private static double Coordinate(Point3 p, int axis) => axis == 0 ? p.X : axis == 1 ? p.Y : p.Z;

        public void SetAxis(int axis)
        {
            Axis = axis;
            // Sort once per axis. Panning and stepping through decks reuse that order.
            for (int i = 0; i < parts.Length; i++)
                parts[i].Depth = Coordinate(parts[i].Block.Bounds.Max, axis);
            Array.Sort(parts, (a, b) => a.Depth.CompareTo(b.Depth));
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
            int count = 0;
            Silhouette.Clear();
            bool context = ShowHull && (Slice || Group != 0);
            if (context) Array.Clear(hull, 0, hull.Length);
            var start = Plane(bounds.Min);
            var end = Plane(bounds.Max);
            var center = (start + end) * .5f;
            float scale = Zoom * .94f * Math.Min(viewport.Width / Math.Max(.01f, Math.Abs(end.X - start.X)),
                viewport.Height / Math.Max(.01f, Math.Abs(end.Y - start.Y)));
            var origin = new Vector2(viewport.X + viewport.Width / 2, viewport.Y + viewport.Height / 2) + Pan;
            for (int index = 0; index < parts.Length; index++)
            {
                var part = parts[index];
                var box = part.Block.Bounds;
                bool included = (Group == 0 || Group == part.Group)
                    && (!Slice || (Layer >= Coordinate(box.Min, Axis) && Layer <= part.Depth));
                if (!included && !context) continue;
                var a = origin + (Plane(box.Min) - center) * scale;
                var b = origin + (Plane(box.Max) - center) * scale;
                float left = Math.Max(viewport.X, Math.Min(a.X, b.X));
                float top = Math.Max(viewport.Y, Math.Min(a.Y, b.Y));
                float width = Math.Min(viewport.Right, Math.Max(a.X, b.X)) - left;
                float height = Math.Min(viewport.Bottom, Math.Max(a.Y, b.Y)) - top;
                if (width <= 0 || height <= 0) continue;
                part.Rect = new RectangleF(left, top, width, height);
                if (included)
                {
                    parts[index].Rect = part.Rect;
                    projected[count++] = index;
                }
                else if (context)
                {
                    TileRange(viewport, part.Rect, HullTiles, out int x0, out int y0, out int x1, out int y1);
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                            hull[y * HullTiles + x] = true;
                }
            }

            if (context)
                for (int i = 0; i < hull.Length; i++)
                    if (hull[i]) Silhouette.Add(Tile(viewport, HullTiles, i));

            Overview = count > 6000;
            if (!Overview)
            {
                for (int i = 0; i < count; i++) Visible.Add(parts[projected[i]]);
                return;
            }

            // Bound draw calls even for dense stations. Only the frontmost block
            // represented by a tile can be picked. Zoom restores exact block footprints.
            Array.Clear(cells, 0, cells.Length);
            for (int i = 0; i < count; i++)
            {
                TileRange(viewport, parts[projected[i]].Rect, Tiles, out int x0, out int y0, out int x1, out int y1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        cells[y * Tiles + x] = i + 1;
            }
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] == 0) continue;
                var part = parts[projected[cells[i] - 1]];
                part.Rect = Tile(viewport, Tiles, i);
                Visible.Add(part);
            }
        }

        private static RectangleF Tile(RectangleF view, int n, int index)
        {
            float w = view.Width / n, h = view.Height / n;
            return new RectangleF(view.X + index % n * w, view.Y + index / n * h, w, h);
        }

        private static void TileRange(RectangleF view, RectangleF rect, int n,
            out int left, out int top, out int right, out int bottom)
        {
            left = Math.Max(0, (int)Math.Ceiling((rect.X - view.X) * n / view.Width - .5));
            top = Math.Max(0, (int)Math.Ceiling((rect.Y - view.Y) * n / view.Height - .5));
            right = Math.Min(n - 1, (int)Math.Ceiling((rect.Right - view.X) * n / view.Width - .5) - 1);
            bottom = Math.Min(n - 1, (int)Math.Ceiling((rect.Bottom - view.Y) * n / view.Height - .5) - 1);
            // Retain thin structures which lie between two sample centers.
            if (left > right) left = right = Math.Min(n - 1, (int)((rect.X + rect.Width / 2 - view.X) * n / view.Width));
            if (top > bottom) top = bottom = Math.Min(n - 1, (int)((rect.Y + rect.Height / 2 - view.Y) * n / view.Height));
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
