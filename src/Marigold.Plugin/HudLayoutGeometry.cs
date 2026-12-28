using System;
using VRageMath;

namespace Marigold
{
    // Use the same pixel bounds for drawing, hit testing, and dragging.
    internal static class HudLayoutGeometry
    {
        internal readonly struct ShipHudLayout
        {
            public readonly RectangleF Model, Background, Bounds;

            public ShipHudLayout(RectangleF model, RectangleF background, RectangleF bounds)
            {
                Model = model;
                Background = background;
                Bounds = bounds;
            }
        }

        private const float Inset = 8;
        private const float CompactHorizontalInsets = 24;
        private const float ExpandedHorizontalInsets = 16;
        private const float ShipCaptionInsets = 65;
        public const float BarLabelHeight = 24;
        private const float PowerLabelHeight = 18;

        public static RectangleF Ship(Vector2 screen, HudAppearance appearance, bool expanded)
        {
            return ShipLayout(screen, appearance, expanded).Bounds;
        }

        // Keep the original default footprint. Above it, use the whole slider travel
        // to reach the available screen edge instead of clipping half the range.
        private static float Dimension(float height, float limit, double value, bool expanded, bool ship = false)
        {
            if (!expanded) return Math.Min(limit, height * (float)value);
            float normal = Math.Min(height * .7f, limit * .8f);
            if (value <= .32) return normal * (float)(value / .32);
            // Only the ship may grow beyond the screen edge limit, up to half again at the top of its slider.
            if (ship && value > .7) return limit * (1 + .5f * (float)((value - .7) / (HudAppearance.MaxExpandedSize - .7)));
            return normal + (limit - normal) * (float)Math.Min(1, (value - .32) / .38);
        }

        public static ShipHudLayout ShipLayout(Vector2 screen, HudAppearance appearance, bool expanded)
        {
            float verticalInsets = ShipVerticalInsets(appearance);
            float horizontalInsets = expanded ? ExpandedHorizontalInsets : CompactHorizontalInsets;
            float limit = Math.Min(screen.X * .6f, Math.Max(1, screen.Y - verticalInsets));
            if (expanded)
                limit = Math.Min(Math.Max(1, screen.X - horizontalInsets), Math.Max(1, screen.Y - verticalInsets));
            var look = appearance.View(expanded);
            float side = Dimension(screen.Y, limit, look.Size, expanded, true);
            float backgroundWidth = Dimension(screen.Y, limit, look.BackgroundWidth, expanded);
            float backgroundHeight = Dimension(screen.Y, limit, look.BackgroundHeight, expanded);
            double x = look.X;
            // Anchor to the visible panel so unused space in the square projection can overhang the screen.
            float left = Inset + Travel(screen.X, backgroundWidth, horizontalInsets) * (float)x;
            float top = Inset + Travel(screen.Y, backgroundHeight, verticalInsets) * (float)look.Y;
            float centerX = left + backgroundWidth / 2, centerY = top + backgroundHeight / 2;
            var model = new RectangleF(centerX - side / 2, centerY - side / 2, side, side);
            float backgroundTop = top - Inset;
            var background = new RectangleF(left - Inset, backgroundTop,
                backgroundWidth + 2 * Inset, Math.Min(backgroundHeight + 2 * Inset, screen.Y - backgroundTop));
            return new ShipHudLayout(model, background, new RectangleF(left, top, backgroundWidth, backgroundHeight));
        }

        // Keep the editor's four decimal percentage places inside the legal range.
        private static double RoundDown(double value) => Math.Floor(value * 1000000) / 1000000;

        public static double MaxGap(Vector2 screen, bool horizontal, int count)
        {
            if (!horizontal || count <= 1 || screen.Y <= 0) return .05;
            // Leave at least half the usable width for bars even at maximum spacing.
            return Math.Max(0, Math.Min(.05, RoundDown((screen.X - 2 * Inset) / (2d * (count - 1) * screen.Y))));
        }

        public static void WidthLimits(Vector2 screen, HealthBarLayout layout, int count, out double min, out double max)
        {
            min = HealthBarLayout.MinWidth;
            max = HealthBarLayout.MaxWidth;
            if (layout.Mode == BarMode.Segmented || !layout.Horizontal || count <= 1 || screen.X <= 0) return;
            double usable = screen.X - 2 * Inset;
            double spacing = Gap(screen, layout, count) * (count - 1);
            // Reserve some travel even for a row created with the default 22% per bar.
            double fit = (.95 * usable - spacing) / (count * screen.X);
            max = Math.Min(max, RoundDown(fit));
            min = Math.Min(max, Math.Ceiling(Math.Max(min / count, Math.Min(12d / screen.X, fit / 2)) * 1000000) / 1000000);
        }

        public static RectangleF Bar(Vector2 screen, HealthBarLayout layout, bool split = false, int count = 1)
        {
            bool horizontal = layout.Horizontal && layout.Mode != BarMode.Segmented;
            int columns = horizontal ? count : 1, rows = horizontal ? 1 : count;
            float gap = Gap(screen, layout, count);
            WidthLimits(screen, layout, count, out double min, out double max);
            double memberWidth = Math.Max(min, Math.Min(max, layout.Width));
            float width = (float)(memberWidth * screen.X) * columns + gap * (columns - 1);
            float height = (float)(layout.Height * screen.Y) * rows + LabelHeight(layout, split) * (layout.Mode == BarMode.Segmented ? 1 : rows) + gap * (rows - 1);
            if (count > 1)
            {
                width = Math.Min(width, screen.X - 2 * Inset);
                height = Math.Min(height, screen.Y - 2 * Inset);
            }
            return new RectangleF(
                Inset + Travel(screen.X, width, 2 * Inset) * (float)layout.X,
                Inset + Travel(screen.Y, height, 2 * Inset) * (float)layout.Y,
                width, height
            );
        }

        public static float Gap(Vector2 screen, HealthBarLayout layout, int count)
        {
            if (count <= 1) return 0;
            if (layout.Mode == BarMode.Segmented) return 2;
            if (layout.Horizontal)
                return (float)(Math.Min(layout.Gap, MaxGap(screen, true, count)) * screen.Y);
            float extent = screen.Y - 2 * Inset;
            float minimum = LabelHeight(layout, false) + 4;
            float available = Math.Max(0, (extent - minimum * count) / (count - 1));
            return Math.Min(available, (float)(layout.Gap * screen.Y));
        }

        public static RectangleF Item(RectangleF bounds, bool horizontal, int index, int count, float gap)
        {
            float width = horizontal ? (bounds.Width - gap * (count - 1)) / count : bounds.Width;
            float height = horizontal ? bounds.Height : (bounds.Height - gap * (count - 1)) / count;
            return new RectangleF(bounds.X + (horizontal ? index * (width + gap) : 0),
                bounds.Y + (horizontal ? 0 : index * (height + gap)), width, height);
        }

        public static RectangleF SegmentCell(RectangleF body, int slot, int columns, int rows)
        {
            var row = Item(body, false, slot / columns, rows, Math.Min(2, body.Height / (2 * rows)));
            return Item(row, true, slot % columns, columns, 2);
        }

        // Minimum pixel width of one segment that still shows a readable "100%".
        public const float SegmentNumberWidth = 30;

        public static bool SegmentNumbersFit(float barWidth, int segments)
        {
            return segments > 0 && (barWidth - 2 * (segments - 1)) / segments >= SegmentNumberWidth;
        }

        public static float CaptionLeft(float screenWidth, float preferredLeft, float textWidth)
        {
            return Math.Max(0, Math.Min(preferredLeft, screenWidth - textWidth - 2));
        }

        public static void MoveShip(Vector2 screen, HudAppearance appearance, bool expanded, Vector2 position)
        {
            var bounds = Ship(screen, appearance, expanded);
            var look = appearance.View(expanded);
            look.X = Anchor(position.X, Travel(screen.X, bounds.Width, expanded ? ExpandedHorizontalInsets : CompactHorizontalInsets), look.X);
            look.Y = Anchor(position.Y, Travel(screen.Y, bounds.Height, ShipVerticalInsets(appearance)), look.Y);
        }

        private static float ShipVerticalInsets(HudAppearance appearance)
        {
            return appearance.ShowShipLabel ? ShipCaptionInsets : Inset;
        }

        public static void MoveBar(Vector2 screen, HealthBarLayout layout, bool split, Vector2 position, int count = 1)
        {
            var bounds = Bar(screen, layout, split, count);
            layout.X = Anchor(position.X, Travel(screen.X, bounds.Width, 2 * Inset), layout.X);
            layout.Y = Anchor(position.Y, Travel(screen.Y, bounds.Height, 2 * Inset), layout.Y);
        }

        public static void ResizeBar(Vector2 screen, HealthBarLayout layout, bool split, Vector2 position, Vector2 bodySize, int count = 1)
        {
            if (screen.X <= 0 || screen.Y <= 0)
                return;

            double availableWidth = (screen.X - Math.Max(Inset, position.X) - Inset) / screen.X;
            double availableHeight = (screen.Y - Math.Max(Inset, position.Y) - Inset - LabelHeight(layout, split)) / screen.Y;
            if (count > 1)
            {
                double spacing = Gap(screen, layout, count) * (count - 1);
                if (layout.Mode == BarMode.Segmented)
                    availableHeight = (availableHeight - spacing / screen.Y) / count;
                else if (layout.Horizontal)
                    availableWidth = (availableWidth - spacing / screen.X) / count;
                else
                    availableHeight = (availableHeight - (spacing + (count - 1) * LabelHeight(layout, split)) / screen.Y) / count;
            }
            WidthLimits(screen, layout, count, out double min, out double max);
            layout.Width = Math.Max(min, Math.Min(bodySize.X / (double)screen.X, Math.Min(max, availableWidth)));
            layout.Height = Math.Max(HealthBarLayout.MinHeight, Math.Min(bodySize.Y / (double)screen.Y,
                Math.Min(HealthBarLayout.MaxHeight, availableHeight)));
            MoveBar(screen, layout, split, position, count);
        }

        private static float LabelHeight(HealthBarLayout layout, bool split)
        {
            return layout.Label ? BarLabelHeight + (split ? PowerLabelHeight : 0) : 0;
        }

        private static float Travel(float extent, float size, float insets)
        {
            return Math.Max(0, extent - size - insets);
        }

        private static double Anchor(float position, float travel, double current)
        {
            return travel > 0 ? Math.Max(0d, Math.Min(1d, (position - Inset) / travel)) : current;
        }
    }
}
