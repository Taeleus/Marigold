using System;
using Marigold;
using VRageMath;

internal static class HudLayoutChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static bool Near(double a, double b)
    {
        return Math.Abs(a - b) < .001;
    }

    public static void Run()
    {
        foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(3440, 1440) })
        foreach (bool expanded in new[] { false, true })
        {
            if (expanded)
            {
                float previous = 0;
                foreach (double scale in new[] { .32, .3466, .45, .55, .65, .70 })
                {
                    var large = new HudAppearance();
                    large.Expanded.ResizeShip(scale, true);
                    var model = HudLayoutGeometry.ShipLayout(screen, large, true).Model;
                    Check(model.Width > previous && model.Height <= screen.Y, "Expanded scale remains responsive");
                    previous = model.Width;
                }
                foreach (double scale in new[] { .85, 1.0 })
                {
                    var larger = new HudAppearance();
                    larger.Expanded.ResizeShip(scale, true);
                    var model = HudLayoutGeometry.ShipLayout(screen, larger, true).Model;
                    Check(model.Width > previous, "The expanded ship keeps growing above 70 percent");
                    previous = model.Width;
                    var saved = HudAppearance.Parse(larger.Encode());
                    Check(Math.Abs(saved.Expanded.Size - scale) < 1e-9, "An expanded ship scale above 70 percent is saved and loaded");
                }
            }
            var appearance = new HudAppearance { ShowShipLabel = false };
            var look = appearance.View(expanded);
            look.Y = 1;
            var square = HudLayoutGeometry.ShipLayout(screen, appearance, expanded);
            Check(Near(square.Bounds.Y, screen.Y - square.Model.Height), "Square layouts retain their bottom position");

            look.BackgroundWidth = .17;
            look.BackgroundHeight = .10;
            var shortPanel = HudLayoutGeometry.ShipLayout(screen, appearance, expanded);
            Check(shortPanel.Bounds.Width < square.Bounds.Width && shortPanel.Bounds.Height < square.Bounds.Height,
                "Selection bounds follow both background dimensions");
            Check(Near(shortPanel.Background.Bottom, screen.Y) && shortPanel.Model.Y > square.Model.Y,
                "A short background reaches the bottom and moves the ship down");
            Check(Near(shortPanel.Model.Width, square.Model.Width), "The ship retains its projection scale");

            var position = new Vector2(120, 560);
            HudLayoutGeometry.MoveShip(screen, appearance, expanded, position);
            var moved = HudLayoutGeometry.Ship(screen, appearance, expanded);
            Check(Near(moved.X, position.X) && Near(moved.Y, position.Y), "Dragging uses the same bounds as selection");

            look.Y = 1;
            appearance.ShowShipLabel = true;
            var labeled = HudLayoutGeometry.ShipLayout(screen, appearance, expanded);
            Check(Near(labeled.Background.Bottom, screen.Y - 49) && labeled.Model.Bottom > labeled.Background.Bottom,
                "The background reserves space for its caption even when the model viewport extends below it");

            appearance.X = appearance.ExpandedX = 1;
            look.BackgroundWidth = .05;
            var rightPanel = HudLayoutGeometry.ShipLayout(screen, appearance, expanded).Background;
            float captionLeft = HudLayoutGeometry.CaptionLeft(screen.X, rightPanel.X, 320);
            Check(captionLeft < rightPanel.X && Near(captionLeft + 320 + 2, screen.X),
                "Long captions move left at the right edge");
            Check(Near(HudLayoutGeometry.CaptionLeft(screen.X, rightPanel.X, 20), rightPanel.X),
                "Short captions retain their background alignment");
        }
        var linked = new HudAppearance { Size = .3, BackgroundWidth = .4, BackgroundHeight = .2 };
        linked.ScaleBackgroundWithShip = false;
        linked.ResizeShip(.4);
        Check(linked.BackgroundWidth == .4 && linked.BackgroundHeight == .2, "Unlinked resizing changes only ship scale");
        linked.ScaleBackgroundWithShip = true;
        Check(linked.BackgroundWidth == .4 && linked.BackgroundHeight == .2, "Enabling the link keeps the current dimensions");
        linked.ResizeShip(.6);
        Check(Near(linked.BackgroundWidth, .6) && Near(linked.BackgroundHeight, .3), "Linked resizing keeps custom proportions");
        linked.BackgroundWidth = .8;
        linked.BackgroundHeight = .2;
        linked.Set("size", "0.7");
        Check(Near(linked.BackgroundWidth, .8 * .7 / .6) && Near(linked.BackgroundHeight, .2 * .7 / .6),
            "Manually edited dimensions are the basis for the next linked resize");
        linked.ResizeShip(.5);
        linked.BackgroundWidth = .85;
        linked.BackgroundHeight = .34;
        linked.ResizeShip(.7);
        Check(linked.Size == .7 && linked.BackgroundWidth <= HudAppearance.MaxBackgroundSize
            && Near(linked.BackgroundWidth / linked.BackgroundHeight, 2.5),
            "The background respects its size limit and aspect ratio while the ship can keep growing");
        linked.Set("outline", "0.4");
        linked = HudAppearance.Parse(linked.Encode());
        linked.ResizeShip(.5);
        Check(Near(linked.BackgroundWidth, .85) && Near(linked.BackgroundHeight, .34),
            "Returning from the upper size limit restores both dimensions after a saved-layout round trip");

        var narrow = new HudAppearance { BackgroundWidth = .1, BackgroundHeight = .05, Size = .4 };
        narrow.ResizeShip(.12);
        narrow = HudAppearance.Parse(narrow.Encode());
        narrow.ResizeShip(.4);
        Check(Near(narrow.BackgroundWidth, .1) && Near(narrow.BackgroundHeight, .05),
            "Returning from the lower size limit restores dimensions regardless of initializer order");

        linked.ResizeShip(.7);
        linked.BackgroundWidth = .7;
        linked.ResizeShip(.5);
        Check(Near(linked.BackgroundWidth, .5) && Near(linked.BackgroundHeight, .38 * .5 / .7),
            "Editing a background dimension establishes new linked proportions");

        var toggled = new HudAppearance { Size = .5, BackgroundWidth = .85, BackgroundHeight = .34 };
        toggled.ResizeShip(.7);
        toggled.ScaleBackgroundWithShip = false;
        toggled.ScaleBackgroundWithShip = true;
        toggled.ResizeShip(.5);
        Check(Near(toggled.BackgroundWidth, .95 * .5 / .7) && Near(toggled.BackgroundHeight, .38 * .5 / .7),
            "Relinking keeps the current visible background as its new sizing reference");

        var legacy = HudAppearance.Parse(string.Join(";", linked.Encode().Split(';'), 0, 19));
        double savedWidth = legacy.BackgroundWidth, savedHeight = legacy.BackgroundHeight;
        legacy.ResizeShip(.6);
        Check(legacy.ScaleBackgroundWithShip && Near(legacy.BackgroundWidth, savedWidth * .6 / .5)
            && Near(legacy.BackgroundHeight, savedHeight * .6 / .5),
            "A pre-reference linked layout starts with its saved dimensions");

        foreach (var ratios in new[] { new[] { "NaN", "1" }, new[] { "0", "1" }, new[] { "7", "0.1" } })
        {
            var values = linked.Encode().Split(';');
            values[19] = ratios[0];
            values[20] = ratios[1];
            bool rejected = false;
            try { HudAppearance.Parse(string.Join(";", values)); }
            catch (System.IO.InvalidDataException) { rejected = true; }
            Check(rejected, "Invalid or impossible linked proportions are rejected on import");
        }
        foreach (bool horizontal in new[] { false, true })
        {
            var screen = new Vector2(1920, 1080);
            var array = new HealthBarLayout { Mode = BarMode.Segmented, Label = true, SegmentColumns = 4, Horizontal = horizontal };
            var box = HudLayoutGeometry.Bar(screen, array, false, array.RowsFor(12));
            box = new VRageMath.RectangleF(box.X, box.Y + HudLayoutGeometry.BarLabelHeight,
                box.Width, box.Height - HudLayoutGeometry.BarLabelHeight);
            var firstCell = HudLayoutGeometry.SegmentCell(box, 0, 4, 3);
            var lastCell = HudLayoutGeometry.SegmentCell(box, 11, 4, 3);
            Check(Near(firstCell.Height, array.Height * screen.Y) && Near(lastCell.Bottom, box.Bottom)
                && Near(lastCell.X + lastCell.Width, box.X + box.Width), "Array shares one label and fills the selection");
            var layout = new HealthBarLayout { Mode = BarMode.Individual, Horizontal = horizontal, Gap = .01 };
            HudLayoutGeometry.MoveBar(screen, layout, false, new Vector2(110, 130), 3);
            var bounds = HudLayoutGeometry.Bar(screen, layout, false, 3);
            Check(Near(bounds.X, 110) && Near(bounds.Y, 130), "Drag moves all members together");
            var last = HudLayoutGeometry.Item(bounds, horizontal, 2, 3, HudLayoutGeometry.Gap(screen, layout, 3));
            Check(Near(last.X + last.Width, bounds.X + bounds.Width) && Near(last.Bottom, bounds.Bottom),
                "Selection follows the last item");
            HudLayoutGeometry.ResizeBar(screen, layout, false, new Vector2(110, 130), new Vector2(240, 12), 3);
            bounds = HudLayoutGeometry.Bar(screen, layout, false, 3);
            Check(Near(bounds.Width, horizontal ? 741.6 : 240) && Near(bounds.Height, horizontal ? 36 : 129.6),
                "Per-member resize includes caption and spacing");
            bounds = HudLayoutGeometry.Bar(screen, layout, false, CustomHealthBars.MaxIndividual);
            Check(bounds.X + bounds.Width <= screen.X && bounds.Bottom <= screen.Y, "Full stack stays on screen");
        }
        foreach (var screen in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(3440, 1440) })
        foreach (double spacing in new[] { 0, .005, .05 })
        foreach (int count in new[] { 32, CustomHealthBars.MaxIndividual })
        {
            var layout = new HealthBarLayout { Mode = BarMode.Individual, Horizontal = true, X = 0, Gap = spacing };
            HudLayoutGeometry.WidthLimits(screen, layout, count, out double min, out double max);
            Check(min > 0 && min < max && max < HealthBarLayout.MinWidth, "A full row has a usable width range");
            var left = HudLayoutGeometry.Bar(screen, layout, false, count);
            HudLayoutGeometry.MoveBar(screen, layout, false, new Vector2(screen.X, left.Y), count);
            var right = HudLayoutGeometry.Bar(screen, layout, false, count);
            Check(right.X > left.X && right.X + right.Width <= screen.X, "Default row moves across the screen");
            HudLayoutGeometry.ResizeBar(screen, layout, false, new Vector2(right.X, right.Y),
                new Vector2(0, 12), count);
            var small = HudLayoutGeometry.Bar(screen, layout, false, count);
            Check(Near(layout.Width, min) && small.Width < right.Width && Near(small.X, right.X),
                "Dragging a large stack smaller preserves its left edge");
            var saved = HealthBarLayout.Parse(layout.Encode());
            Check(saved.Width == layout.Width && Near(HudLayoutGeometry.Bar(screen, saved, false, count).Width, small.Width),
                "Narrow individual bars survive layout reload");
            layout.Width = (min + max) / 2;
            var middle = HudLayoutGeometry.Bar(screen, layout, false, count);
            Check(middle.Width > small.Width && middle.Width < left.Width, "Intermediate widths resize the row");
        }
        Console.WriteLine("PASS: HUD layout checks for background scaling, anchoring, stacks, drag and captions.");
    }
}

namespace VRageMath
{
    internal readonly struct Vector2
    {
        public readonly float X, Y;

        public static Vector2 Zero => default;
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.X + b.X, a.Y + b.Y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.X - b.X, a.Y - b.Y);
        public static Vector2 operator *(Vector2 a, float k) => new Vector2(a.X * k, a.Y * k);

        public Vector2(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    internal readonly struct RectangleF
    {
        public readonly float X, Y, Width, Height;
        public float Right => X + Width;
        public float Bottom => Y + Height;

        public RectangleF(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }
}
