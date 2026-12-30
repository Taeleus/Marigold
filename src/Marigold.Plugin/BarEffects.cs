using System;
using System.Collections.Generic;
using VRageMath;

namespace Marigold
{
    internal static class BarEffects
    {
        public static BarStyle Resolve(HealthBarLayout layout, BarStyle defaultStyle)
            => layout.Style == BarStyle.Default ? defaultStyle : layout.Style;

        // Keep 0.31.0's stored style ids while editing the fill and trail separately.
        public static bool HasPips(BarStyle style) => style == BarStyle.Pips || style == BarStyle.PipsTrail;
        public static bool HasTrail(BarStyle style) => style == BarStyle.Trail || style == BarStyle.PipsTrail;
        public static BarStyle Compose(bool pips, bool trail) => pips
            ? (trail ? BarStyle.PipsTrail : BarStyle.Pips)
            : (trail ? BarStyle.Trail : BarStyle.Solid);

        public static int FillIndex(BarStyle style) => style == BarStyle.Default ? 0 : HasPips(style) ? 2 : 1;

        public static double HealthyFraction(int healthy, int total, int unknown)
            => unknown > 0 || total <= 0 ? double.NaN : (double)healthy / total;
    }

    // One set of cuts for the entire track, including all power sources, colors
    // and the moving trail. Empty gutters let the real background show through.
    internal readonly struct BarPaint
    {
        public readonly bool Trail;
        public readonly int Pips;
        private readonly float left, width;

        public BarPaint(BarStyle style, RectangleF track, int cells = 1, bool numbered = false)
        {
            Trail = BarEffects.HasTrail(style);
            left = track.X;
            width = track.Width;
            Pips = 0;
            if (!BarEffects.HasPips(style) || width <= 0) return;

            // A percentage needs one uninterrupted cell. Otherwise keep familiar
            // half, fifth or tenth intervals and bound the cost of large stacks.
            int budget = 1 + 128 / Math.Max(1, cells);
            Pips = numbered ? 1 : width >= 80 && budget >= 10 ? 10
                : width >= 40 && budget >= 5 ? 5 : width >= 16 && budget >= 2 ? 2 : 1;
        }

        // Map each fraction into the usable pixels of its pip. Adjacent colors
        // share the same rounded boundary, so partial health stays proportional.
        public RectangleF Slice(RectangleF range, int index)
        {
            float start = (range.X - left) * Pips / width - index;
            float end = (range.Right - left) * Pips / width - index;
            if (end <= 0 || start >= 1) return default;
            float x = Edge(index), w = Edge(index + 1) - 2 - x;
            float a = x + Pixel(Math.Max(0, start) * w);
            float b = x + Pixel(Math.Min(1, end) * w);
            float y = Pixel(range.Y);
            return new RectangleF(a, y, b - a, Pixel(range.Bottom) - y);
        }

        // Match HudLayoutGeometry.SegmentCell's two-pixel gutter, including
        // the final partial row. Round boundaries once, never the stride.
        private float Edge(int index) => Pixel(left + (width + 2) * index / Pips);
        private static float Pixel(float n) => (float)Math.Floor(n + .5f);
    }

    // Only visible trail bars enter this cache. Layout instances identify bars
    // without allocating keys, and each wrapped member has its own history.
    internal sealed class BarTrails
    {
        private struct Trail
        {
            private double last, peak, hitTime, lastTime;
            private long frame;

            public double Sample(long currentFrame, double now, double value)
            {
                if (!(value >= 0 && value <= 1))
                {
                    this = default;
                    return 0;
                }

                if (frame == 0 || frame != currentFrame - 1 || now < lastTime || now - lastTime > 1.5 || value > last)
                    peak = value;
                else if (value < last)
                {
                    peak = Level(now);
                    hitTime = now;
                }
                last = value;
                lastTime = now;
                frame = currentFrame;
                return Level(now) - value;
            }

            // Hold the previous level briefly, then drain over one second.
            private double Level(double now)
                => last + (peak - last) * Math.Max(0, Math.Min(1, 1.2 - (now - hitTime)));
        }

        private sealed class Series
        {
            public object Members;
            public BarMode Mode;
            public int PowerMask;
            public Trail[] Cells;
        }

        private Dictionary<HealthBarLayout, Series> previous = new Dictionary<HealthBarLayout, Series>();
        private Dictionary<HealthBarLayout, Series> visible = new Dictionary<HealthBarLayout, Series>();
        private long frame = 1;
        public readonly HealthBarSettings Layout;

        public BarTrails(HealthBarSettings layout) { Layout = layout; }

        public double Sample(HealthBarLayout bar, object members, int slot, int count, double now, double value)
        {
            if (!visible.TryGetValue(bar, out var series))
            {
                if (!previous.TryGetValue(bar, out series) || !ReferenceEquals(series.Members, members)
                    || series.Mode != bar.Mode || series.PowerMask != bar.PowerMask || series.Cells.Length != count)
                    series = new Series { Members = members, Mode = bar.Mode, PowerMask = bar.PowerMask, Cells = new Trail[count] };
                visible.Add(bar, series);
            }
            return series.Cells[slot].Sample(frame, now, value);
        }

        public bool EndFrame()
        {
            frame++;
            previous.Clear();
            var spare = previous;
            previous = visible;
            visible = spare;
            return previous.Count != 0;
        }
    }
}
