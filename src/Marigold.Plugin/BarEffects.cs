using System;
using System.Collections.Generic;

namespace Marigold
{
    internal static class BarEffects
    {
        // Keep 0.31.0 and 0.31.1 settings readable. Only the trail bit affects drawing.
        public static bool HasTrail(BarStyle style) => style == BarStyle.Trail || style == BarStyle.PipsTrail;

        public static bool TrailEnabled(HealthBarLayout layout, BarStyle defaultStyle)
            => HasTrail(layout.Style == BarStyle.Default ? defaultStyle : layout.Style);

        // Matching the parent again restores inheritance without a second control.
        // A combat override must stay independent of the global default until then.
        public static void SetTrail(HealthBarLayout layout, bool enabled, BarStyle defaultStyle, HealthBarLayout cruise = null)
        {
            var explicitStyle = enabled ? BarStyle.Trail : BarStyle.Solid;
            if (cruise == null)
                layout.Style = enabled == HasTrail(defaultStyle) ? BarStyle.Default : explicitStyle;
            else
            {
                layout.OwnStyle = enabled != TrailEnabled(cruise, defaultStyle);
                layout.Style = layout.OwnStyle ? explicitStyle : cruise.Style;
            }
        }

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
