using System;
using System.Collections.Generic;

namespace Marigold
{
    internal static class BarEffects
    {
        public static BarStyle Resolve(HealthBarLayout layout, BarStyle defaultStyle)
            => layout.Style == BarStyle.Default ? defaultStyle : layout.Style;

        // Use the same two-pixel gaps as segmented integrity. Dense grids already
        // have cell dividers, so cap the extra sprites across the whole bar.
        public static int PipCount(float width, int cells)
            => Math.Max(1, Math.Min(Math.Min(10, (int)(width / 8)), 1 + 128 / Math.Max(1, cells)));

        public static float DividerLeft(float width, int count, int index)
            => (width + 2) * index / count - 2;

        public static double HealthyFraction(int healthy, int total, int unknown)
            => unknown > 0 || total <= 0 ? double.NaN : (double)healthy / total;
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
