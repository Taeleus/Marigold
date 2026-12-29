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

        Check(BarEffects.PipCount(7, 1) == 1 && BarEffects.PipCount(80, 1) == 10, "Adapt pips to available width");
        var body = new RectangleF(13, 11, 165, 20);
        for (int cells = 1; cells <= 100; cells++)
        {
            int pips = BarEffects.PipCount(body.Width, cells);
            Check(pips >= 2 && pips <= 10 && (pips - 1) * cells <= 128, "Bound pip work on dense grids");
            for (int i = 1; i < pips; i++)
            {
                float gap = body.X + BarEffects.DividerLeft(body.Width, pips, i);
                var left = HudLayoutGeometry.SegmentCell(body, i - 1, pips, 1);
                var right = HudLayoutGeometry.SegmentCell(body, i, pips, 1);
                Check(Math.Abs(left.Right - gap) < .001 && Math.Abs(right.X - gap - 2) < .001,
                    "Pip gaps must match segmented integrity cells");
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
