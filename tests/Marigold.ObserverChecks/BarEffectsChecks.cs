using System;
using Marigold;
using VRageMath;

internal static class BarEffectsChecks
{
    public static void Run()
    {
        int checks = 0;
        void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            checks++;
        }

        var settings = new HealthBarSettings();
        var bar = settings.Bars[0];
        Check(BarEffects.Resolve(bar, new SchematicControls().DefaultBarStyle) == BarStyle.Solid, "Solid on first use");
        Check(BarEffects.Resolve(bar, BarStyle.Trail) == BarStyle.Trail, "Inherit global bar style");
        bar.Style = BarStyle.Solid;
        Check(BarEffects.Resolve(bar, BarStyle.Pips) == BarStyle.Solid, "Explicit solid overrides global pips");
        var combat = new CustomHealthBar();
        combat.InheritLayout(bar);
        Check(!combat.NeedsCombatLayout(bar), "Unedited combat bars still follow cruise");
        combat.Layout.Style = BarStyle.Default;
        combat.Layout.OwnStyle = true;
        bar.Style = BarStyle.Default;
        Check(combat.NeedsCombatLayout(bar), "Matching cruise temporarily must not discard an explicit combat style");
        bar.Style = BarStyle.Pips;
        Check(combat.Layout.FollowSegments(bar).Style == BarStyle.Default, "Explicit combat default stays independent");
        Check(BarEffects.HealthyFraction(3, 4, 0) == .75, "Block states follow healthy block count");
        Check(double.IsNaN(BarEffects.HealthyFraction(3, 4, 1)) && double.IsNaN(BarEffects.HealthyFraction(0, 0, 0)),
            "An unreadable or empty bar cannot signal damage");

        var body = new RectangleF(13.24f, 11.8f, 308.6f, 15.6f);
        Check(BarEffects.FillIndex(BarStyle.Default) == 0, "First fill option restores both defaults");
        foreach (var style in new[] { BarStyle.Solid, BarStyle.Trail, BarStyle.Pips, BarStyle.PipsTrail })
        {
            var paint = new BarPaint(style, body);
            bool pips = style == BarStyle.Pips || style == BarStyle.PipsTrail;
            Check(paint.Pips == (pips ? 10 : 0) && BarEffects.FillIndex(style) == (pips ? 2 : 1), "Fill choice");
            Check(paint.Trail == (style == BarStyle.Trail || style == BarStyle.PipsTrail), "Independent trail switch");
            Check(BarEffects.Compose(pips, paint.Trail) == style, "Checkbox and fill round trip");
        }

        Check(new BarPaint(BarStyle.Pips, new RectangleF(0, 0, 7, 10)).Pips == 1, "No gaps on tiny tracks");
        Check(new BarPaint(BarStyle.Pips, new RectangleF(0, 0, 48, 10)).Pips == 5, "Use fifths on a narrow bar");
        for (int cells = 1; cells <= CustomHealthBars.MaxSegments; cells++)
        {
            int pips = new BarPaint(BarStyle.Pips, body, cells).Pips;
            Check(pips >= 1 && pips <= 10 && (pips - 1) * cells <= 128, "Bound pip work on dense grids");
        }

        // Split power sources, adjacent state colors and the fading trail share a
        // single grid. A partial pip must neither grow a seam nor bridge a gutter.
        var grid = new BarPaint(BarStyle.PipsTrail, body);
        for (int i = 0; i < grid.Pips; i++)
        {
            var pip = grid.Slice(body, i);
            var cell = HudLayoutGeometry.SegmentCell(body, i, grid.Pips, 1);
            Check(Math.Abs(pip.X - cell.X) <= .501f && Math.Abs(pip.Right - cell.Right) <= .501f,
                "Pixel-snapped boundaries match segmented integrity");
            Check(i == 0 || pip.X - grid.Slice(body, i - 1).Right == 2, "Uniform two-pixel gutter");
            Check(pip.Y == 12 && pip.Bottom == 27 && pip.Width >= 29 && pip.Width <= 30, "Whole pixel extents");
            foreach (float fraction in new[] { 0f, 1f / 11, .1f, .42f, .5f, .68f, .999f, 1f })
            {
                float cut = body.X + body.Width * fraction;
                var fill = grid.Slice(new RectangleF(body.X, body.Y, cut - body.X, body.Height), i);
                var tail = grid.Slice(new RectangleF(cut, body.Y, body.Right - cut, body.Height), i);
                Check(fill.Width + tail.Width == pip.Width && (fill.Width == 0 || fill.X == pip.X)
                    && (tail.Width == 0 || tail.Right == pip.Right), "Adjacent fills cover exactly the pip");
            }
        }

        // The two- and three-column arrays in the reported Drives and PDC HUD.
        foreach (int columns in new[] { 2, 3 })
        {
            var array = new RectangleF(16.2f, 13.8f, 149.3f, 69.8f);
            for (int slot = 0; slot < columns * 4; slot++)
            {
                var cell = HudLayoutGeometry.SegmentCell(array, slot, columns, 4);
                var numbered = new BarPaint(BarStyle.PipsTrail, cell, columns * 4, true);
                var pip = numbered.Slice(cell, 0);
                Check(numbered.Pips == 1 && numbered.Trail && Math.Abs(pip.Width - cell.Width) < 1,
                    "One uninterrupted reading per numbered cell");
            }
        }

        bar.Style = BarStyle.Trail;
        var trails = new BarTrails(settings);
        object members = new object();
        double Loss(double time, double value, int slot = 0) => trails.Sample(bar, members, slot, 2, time, value);
        Check(Loss(0, 1) == 0 && Loss(0, .5, 1) == 0, "No ghost on first observation");
        trails.EndFrame();
        Check(Loss(1, .5) == .5 && Loss(1, .5, 1) == 0, "Damage is local to each member");
        Check(trails.Sample(settings.Bars[1], members, 0, 2, 1, .2) == 0, "No sharing between bars");
        trails.EndFrame();
        Check(Loss(1.1, .5) == .5, "Hold lost portion briefly");
        trails.EndFrame();
        Check(Math.Abs(Loss(1.7, .5) - .25) < 1e-6, "Drain by elapsed time");
        Check(Loss(1.7, .1, 1) == 0, "Hidden member restarts cleanly");
        trails.EndFrame();
        Check(Math.Abs(Loss(1.9, .25) - .4) < 1e-6, "Repeat hit starts from the remaining ghost");
        trails.EndFrame();
        Check(Loss(2, .4) == 0, "Repair clears remaining ghost");
        trails.EndFrame();
        Check(Loss(2.1, 0) == .4, "Destruction drains to zero");
        trails.EndFrame();
        Check(Loss(3.4, 0) == 0, "Ghost finishes even at low frame rates");
        trails.EndFrame();
        Check(Loss(4, double.NaN) == 0, "Unknown state clears history");
        trails.EndFrame();
        Check(Loss(4.1, .9) == 0, "Known reading after unknown starts cleanly");
        trails.EndFrame();
        members = new object();
        Check(Loss(4.2, .8) == 0, "Changed membership with the same count resets history");
        trails.EndFrame();
        bar.Mode = BarMode.Combined;
        Check(Loss(4.3, .7) == 0, "New display type cannot inherit old values");
        trails.EndFrame();
        bar.PowerMask = 1;
        Check(Loss(4.4, .6) == 0, "New power sections start cleanly");
        trails.EndFrame();
        Check(Loss(7, .5) == 0, "Long interruption clears the old value");
        trails.EndFrame();
        Check(trails.Sample(bar, members, 0, 1, 7.1, .2) == 0, "Combined fallback cannot reuse the first segment");
        Check(trails.EndFrame() && !trails.EndFrame(), "Release the cache when no trail bars are drawn");
        Check(Loss(7.2, .1) == 0, "Newly shown bar starts cleanly");
        Console.WriteLine("PASS: " + checks + " bar style and damage trail checks.");
    }
}
