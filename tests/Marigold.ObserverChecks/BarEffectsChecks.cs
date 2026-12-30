using System;
using Marigold;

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
        var defaults = new SchematicControls();
        Check(!BarEffects.TrailEnabled(bar, defaults.DefaultBarStyle), "No trail without a saved preference or Apply");
        Check(BarEffects.TrailEnabled(bar, BarStyle.Trail), "Inherit an opted-in global trail");
        bar.Style = BarStyle.Solid;
        Check(!BarEffects.TrailEnabled(bar, BarStyle.PipsTrail), "Explicit off overrides legacy global trail");
        var combat = new CustomHealthBar();
        combat.InheritLayout(bar);
        Check(!combat.NeedsCombatLayout(bar), "Unedited combat bars still follow cruise");
        combat.Layout.Style = BarStyle.Default;
        combat.Layout.OwnStyle = true;
        bar.Style = BarStyle.Default;
        Check(combat.NeedsCombatLayout(bar), "Matching cruise temporarily must not discard an explicit combat style");
        bar.Style = BarStyle.Pips;
        Check(combat.Layout.FollowSegments(bar).Style == BarStyle.Default, "Explicit combat default stays independent");
        var cruise = new HealthBarLayout { Style = BarStyle.Trail };
        combat.InheritLayout(cruise);
        BarEffects.SetTrail(combat.Layout, false, BarStyle.Solid, cruise);
        BarEffects.SetTrail(cruise, false, BarStyle.Solid);
        BarEffects.SetTrail(combat.Layout, true, BarStyle.Solid, cruise);
        Check(!combat.FollowsCruise && combat.NeedsCombatLayout(cruise)
            && combat.Layout.FollowSegments(cruise).Style == BarStyle.Trail,
            "Combat edits matching the old cruise snapshot survive switching and Apply");
        combat.InheritLayout(cruise);
        combat.Layout.OwnPercent = true;
        Check(!combat.FollowsCruise && combat.NeedsCombatLayout(cruise), "Keep independent combat percentages");
        combat.Layout.OwnPercent = false;
        combat.Layout.OwnColumns = true;
        Check(!combat.FollowsCruise && combat.NeedsCombatLayout(cruise), "Keep independent combat columns");
        Check(BarEffects.HealthyFraction(3, 4, 0) == .75, "Block states follow healthy block count");
        Check(double.IsNaN(BarEffects.HealthyFraction(3, 4, 1)) && double.IsNaN(BarEffects.HealthyFraction(0, 0, 0)),
            "An unreadable or empty bar cannot signal damage");

        // Exercise every saved pre-0.31.2 combination, including global Pips
        // with a local trail and the inverse. Reading it must not rewrite it.
        foreach (var global in new[] { BarStyle.Solid, BarStyle.Trail, BarStyle.Pips, BarStyle.PipsTrail })
        foreach (BarStyle saved in Enum.GetValues(typeof(BarStyle)))
        {
            var original = new HealthBarLayout { Style = saved, Mode = BarMode.Segmented, SegmentPercent = true, SegmentColumns = 3 };
            var encoded = original.Encode();
            var current = HealthBarLayout.Parse(encoded);
            var expected = saved == BarStyle.Default ? global : saved;
            bool enabled = expected == BarStyle.Trail || expected == BarStyle.PipsTrail;
            Check(BarEffects.TrailEnabled(current, global) == enabled && encoded == current.Encode(),
                "Only explicit trail choices survive old fill settings");
            foreach (bool on in new[] { false, true })
            {
                var edited = current.Copy();
                BarEffects.SetTrail(edited, on, global);
                edited = HealthBarLayout.Parse(edited.Encode());
                Check(BarEffects.TrailEnabled(edited, global) == on && edited.Style <= BarStyle.Trail,
                    "Checkbox writes only default, solid or trail");
                Check((edited.Style == BarStyle.Default) == (on == BarEffects.HasTrail(global)),
                    "Matching the global setting resumes inheritance");
                Check(edited.Mode == BarMode.Segmented && edited.SegmentPercent && edited.RowsFor(12) == 4,
                    "Toggling a trail keeps the PDC percentage array intact");

                var flight = new CustomHealthBar();
                flight.InheritLayout(current);
                BarEffects.SetTrail(flight.Layout, on, global, current);
                Check(flight.Layout.OwnStyle == (on != enabled) && flight.NeedsCombatLayout(current) == (on != enabled),
                    "Only a different combat trail needs an override");
                Check(BarEffects.TrailEnabled(flight.Layout.FollowSegments(current), global) == on,
                    "Combat checkbox retains the requested value");
                BarEffects.SetTrail(flight.Layout, enabled, global, current);
                Check(!flight.Layout.OwnStyle && flight.FollowsCruise && current.Encode() == encoded,
                    "Matching cruise restores inheritance without changing cruise");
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
        Console.WriteLine("PASS: " + checks + " damage trail and legacy bar setting checks.");
    }
}
