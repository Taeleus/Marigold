using System;
using System.Collections.Generic;
using System.IO;
using Marigold;

internal static partial class CustomHealthBarChecks
{
    private static int checks;

    private static void Check(bool value, string reason)
    {
        if (!value)
            throw new Exception(reason);
        checks++;
    }

    private static void Reject(Action action, string reason)
    {
        bool rejected = false;
        try
        {
            action();
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        catch (InvalidDataException)
        {
            rejected = true;
        }
        Check(rejected, reason);
    }

    private static void VerifyLiveBars(string root)
    {
        Check(new BarNameMatch("pdc improv").Matches("[CAP] PDC - Improv Far B Special [P1]"), "Terminal word search");
        var names = new BarNameMatch("Drives; PDC * Improv");
        Check(names.Matches("Port DRIVES 3") && names.Matches("PDC - Improv 2") && !names.Matches("PDC")
            && !names.Matches("Improv PDC"), "Substring, wildcard, case and alternative matches");
        Check(new BarNameMatch("regex:^drive [0-9]+$").Matches("Drive 3"), "Explicit regex");
        Reject(() => new BarNameMatch(" "), "Reject empty pattern");
        Reject(() => new BarNameMatch("A;;B"), "Reject empty alternative");
        Reject(() => new BarNameMatch("regex:("), "Reject invalid regex");
        Reject(() => new BarNameMatch(new string('a', 129)), "Pattern limit");
        Reject(() => new BarNameMatch("regex:^(a+)+$").Matches(new string('a', 4096) + "!"), "Regex timeout");

        var blocks = new BlockSample[ShipHealth.SegmentLimit];
        for (int i = 0; i < blocks.Length; i++) blocks[i] = Block(i);
        var profile = Profile(blocks);
        var group = CustomHealthBars.Create("PDCs", "PDC group", blocks);
        profile.CustomBars.Add(group);
        var store = new ProfileStore(root);
        store.Put(profile);
        string file = Path.Combine(root, "profiles.bin");
        var original = File.ReadAllBytes(file);
        DisplaySettings.SaveBarStyle(Path.Combine(root, "display.txt"), BarStyle.PipsTrail);
        Check(Convert.ToBase64String(File.ReadAllBytes(file)) == Convert.ToBase64String(original),
            "Global pips and trail preference leaves profiles untouched");
        Check(BitConverter.ToInt32(original, 4) == 7, "No format change for fixed bars");
        var live = new CustomHealthBar { Name = "Engines", Pattern = "Drives;Main*" };
        Check(group.Layout.SegmentPercent, "New segmented bars show percentages");
        var mergedDefaults = new List<CustomHealthBar>();
        Check(DefaultBars.Merge(mergedDefaults, new[] { live, group, CustomHealthBars.Create("Single", "", new[] { blocks[0] }) }) == 2,
            "Save default includes reusable bars only");
        var savedId = mergedDefaults[0].Id;
        live.Layout.X = .23;
        DefaultBars.Merge(mergedDefaults, new[] { live });
        Check(mergedDefaults.Count == 2 && mergedDefaults[0].Id == savedId && mergedDefaults[0].Layout.X == .23, "Update existing default");
        var found = new Dictionary<Point3, BlockSample> { [blocks[0].Position] = blocks[0] };
        var previous = LiveMembers.Resolve(live, null, found, p => true);
        found.Clear();
        found.Add(blocks[1].Position, blocks[1]);
        var renamed = LiveMembers.Resolve(live, previous, found, p => true);
        Check(renamed.Members.Length == 1 && renamed.Members[0].Position.Equals(blocks[1].Position),
            "New blocks join and renamed members leave");
        var lost = LiveMembers.Resolve(live, previous, found, p => false);
        Check(lost.Members.Length == 2 && CustomHealthBars.Observe(lost,
            new Dictionary<Point3, BlockSample> { [blocks[1].Position] = blocks[1] }).Counts[3] == 1,
            "Destroyed live member stays missing");
        profile = profile.Copy();
        profile.CustomBars.Add(live);
        store.Put(profile);
        var loaded = new ProfileStore(root).Find(profile.Id);
        Check(CustomHealthBars.Same(profile.CustomBars, loaded.CustomBars)
            && Convert.ToBase64String(File.ReadAllBytes(file + ".v7.bak")) == Convert.ToBase64String(original),
            "Live pattern survives restart and preserves pre-upgrade backup");
        var version8 = File.ReadAllBytes(file);
        Check(BitConverter.ToInt32(version8, 4) == 8 && loaded.CustomBars[1].Layout.Style == BarStyle.Default,
            "Unstyled live bars retain version 8 and follow the global style");
        var styled = loaded.Copy();
        styled.CustomBars[0].Layout.Style = BarStyle.Pips;
        styled.CustomBars[1].Layout.Style = BarStyle.Trail;
        store.Put(styled);
        var restored = new ProfileStore(root).Find(profile.Id);
        var version9 = File.ReadAllBytes(file);
        Check(BitConverter.ToInt32(version9, 4) == 9 && CustomHealthBars.Same(styled.CustomBars, restored.CustomBars),
            "Version 9 restores fixed and live bars with independent styles");
        var combined = restored.Copy();
        combined.CustomBars[0].Layout.Style = BarStyle.PipsTrail;
        store.Put(combined);
        Check(BitConverter.ToInt32(File.ReadAllBytes(file), 4) == 10, "One combined bar requires version 10");
        combined = combined.Copy();
        combined.CustomBars[1].Layout.Style = BarStyle.PipsTrail;
        store.Put(combined);
        var reloaded = new ProfileStore(root).Find(profile.Id);
        Check(BitConverter.ToInt32(File.ReadAllBytes(file), 4) == 10 && CustomHealthBars.Same(combined.CustomBars, reloaded.CustomBars),
            "Version 10 persists combined pips and damage trail on fixed and live bars");
        Check(Convert.ToBase64String(File.ReadAllBytes(file + ".v9.bak")) == Convert.ToBase64String(version9)
            && Convert.ToBase64String(File.ReadAllBytes(file + ".v8.bak")) == Convert.ToBase64String(version8)
            && Convert.ToBase64String(File.ReadAllBytes(file + ".v7.bak")) == Convert.ToBase64String(original),
            "Style migration preserves earlier databases across subsequent saves");
        store.Put(styled.Copy());
        Check(BitConverter.ToInt32(File.ReadAllBytes(file), 4) == 9, "Removing all combined overrides restores format 9");
        var templates = DefaultBars.Parse(DefaultBars.Encode(new List<CustomHealthBar>
            { DefaultBars.Template(restored.CustomBars[0]), DefaultBars.Template(restored.CustomBars[1]) }));
        Check(templates[0].Layout.Style == BarStyle.Pips && templates[1].Layout.Style == BarStyle.Trail,
            "Reusable custom bars retain per-bar styles");
        var combinedTemplate = DefaultBars.Template(reloaded.CustomBars[1]);
        Check(DefaultBars.Parse(DefaultBars.Encode(new List<CustomHealthBar> { combinedTemplate }))[0].Layout.Style == BarStyle.PipsTrail,
            "Reusable live bar template retains combined pips and damage trail");
        var defaults = DefaultBars.Parse(DefaultBars.Encode(new List<CustomHealthBar>
            { DefaultBars.Template(live), DefaultBars.Template(group) }));
        var own = new List<CustomHealthBar>();
        var inherited = new List<CustomHealthBar>(DefaultBars.Inherited(defaults, own, false));
        Check(inherited.Count == 2 && inherited[0].Layout.X == .23 && inherited[1].GroupName == group.GroupName
            && inherited[1].Members.Length == 0, "Reusable rules inherit position without other ships' coordinates");
        Check(!DefaultBars.Inherited(defaults, own, true).GetEnumerator().MoveNext(), "Ship layout opts out");
        own.Add(new CustomHealthBar { Name = "engines" });
        defaults.RemoveAt(1);
        Check(!DefaultBars.Inherited(defaults, own, false).GetEnumerator().MoveNext(), "Removed and overridden rules stay hidden");

        var thrusters = new BlockSample[100];
        for (int i = 0; i < thrusters.Length; i++)
        {
            thrusters[i] = Block(i);
            thrusters[i].Definition = "MyObjectBuilder_Thrust/Engine";
        }
        Check(ShipHealth.Build(thrusters, thrusters, 1 << 3).SegmentCount(3) == 100,
            "Thrusters support a full 100-block segmented system");
        int system = ShipHealth.Group(blocks[0].Definition);
        var normal = ShipHealth.Build(blocks, blocks);
        Check(normal.SegmentCount(system) == 0, "No per-block observations for unsegmented bars");
        var full = ShipHealth.Build(blocks, blocks, 1 << system);
        var damaged = (BlockSample[])blocks.Clone();
        damaged[1].Integrity = 5;
        var hit = ShipHealth.Build(blocks, damaged, 1 << system);
        Check(hit.SegmentCount(0) == 7 && hit.SegmentCount(system) == blocks.Length
            && hit.Segment(system, 1).Percent == "5%" && hit.Segment(0, system - 1).KnownFraction > .95,
            "Overall groups and individual integrity stay separate");
        var alerts = new IntegrityAlerts();
        alerts.Observe("segment", "PDC", 25, full.Segment(system, 1));
        alerts.Observe("segment", "PDC", 25, hit.Segment(system, 1));
        Check(alerts.Drain(10) != null, "One failing member warns while the group remains healthy");
        var large = new List<BlockSample>(blocks) { Block(blocks.Length) }.ToArray();
        Check(ShipHealth.Build(large, large, 1 << system).SegmentCount(system) == 0, "Segment cap");
        var bars = new HealthBarSettings();
        bars.Bars[system].Mode = BarMode.Segmented;
        bars.Bars[system].SegmentPercent = true;
        bars.Bars[system].AlertPercent = 25;
        Check(bars.SegmentMask(false) == 0, "Disabled segmented systems do not request member samples");
        bars.Bars[system].Enabled = true;
        bars.Bars[system].Visibility = BarVisibility.Combat;
        Check(bars.SegmentMask(false, true) == (1 << system), "Active segment warnings still need samples");
        bars.Bars[system].AlertPercent = 0;
        Check(bars.SegmentMask(false) == 0 && bars.SegmentMask(true) == (1 << system)
            && bars.SegmentMask(true, true) == 0, "Combat-only segments follow the active view");
        bars.Bars[system].AlertPercent = 25;
        var saved = HealthBarSettings.Parse(bars.Encode()).Bars[system];
        Check(saved.Mode == BarMode.Segmented && saved.SegmentPercent && saved.AlertPercent == 25, "System segments persist");
    }

    private static BlockSample Block(int x)
    {
        return new BlockSample
        {
            Position = new Point3(x, 0, 0),
            Bounds = new Box3(new Point3(x - .5, -.5, -.5), new Point3(x + .5, .5, .5)),
            Definition = "MyObjectBuilder_SmallGatlingGun/ModdedPdc",
            Forward = 0,
            Up = 4,
            Integrity = 100,
            BuildIntegrity = 100,
            MaxIntegrity = 100,
            HasFunctionalState = true,
            IsFunctional = true
        };
    }

    private static ShipProfile Profile(BlockSample[] blocks)
    {
        return new ShipProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = "Custom-bar test ship",
            GridSize = 2.5,
            Anchor = new AnchorFrame
            {
                Position = new Point3(0, 0, 0),
                Right = new Point3(1, 0, 0),
                Up = new Point3(0, 1, 0),
                Backward = new Point3(0, 0, 1),
                Definition = "MyObjectBuilder_Cockpit/Bridge",
                Name = "Bridge"
            },
            Blocks = blocks
        };
    }

    private static void VerifySegmentPercent()
    {
        // Existing layouts keep their exact stored form until the option is used.
        string plain = new HealthBarLayout { Mode = BarMode.Segmented, AlertPercent = 25 }.Encode();
        Check(plain.Split(',').Length == 14 && !plain.EndsWith(",True"), "Default layouts encode as before");
        var grid = new HealthBarLayout { Mode = BarMode.Segmented, SegmentColumns = 6 };
        grid = HealthBarLayout.Parse(grid.Encode());
        Check(grid.RowsFor(12) == 2 && grid.RowsFor(13) == 3 && !grid.SegmentPercent, "Array wraps and preserves percentage opt-out");
        grid.SegmentColumns = 4;
        Check(grid.RowsFor(12) == 3 && grid.ColumnsFor(3) == 3, "Array grows with members");
        var on = HealthBarLayout.Parse(new HealthBarLayout { Mode = BarMode.Segmented, SegmentPercent = true }.Encode());
        Check(on.SegmentPercent && on.AlertPercent == 0 && on.Visibility == BarVisibility.Always,
            "Segment percentages round-trip with no alert or visibility rule");
        var both = HealthBarLayout.Parse(new HealthBarLayout
        {
            Mode = BarMode.Segmented, SegmentPercent = true, AlertPercent = 50, Visibility = BarVisibility.Below75
        }.Encode());
        Check(both.SegmentPercent && both.AlertPercent == 50 && both.Visibility == BarVisibility.Below75,
            "Segment percentages keep alert and visibility rules");
        Check(!HealthBarLayout.Parse(plain).SegmentPercent, "Older layouts load with segment percentages off");
        Reject(() => HealthBarLayout.Parse(plain + ",maybe"), "Unknown segment setting is rejected");

        var blocks = new BlockSample[10];
        for (int i = 0; i < blocks.Length; i++)
        {
            blocks[i] = Block(i);
            blocks[i].Definition = "MyObjectBuilder_Reactor/Large";
            blocks[i].MaxIntegrity = blocks[i].BuildIntegrity = blocks[i].Integrity = 100;
        }
        var group = CustomHealthBars.Create("Drives", "Drives", blocks);
        var current = new Dictionary<Point3, BlockSample>();
        for (int i = 0; i < blocks.Length; i++)
        {
            var copy = blocks[i];
            if (i == 3) copy.Integrity = 5;
            current[copy.Position] = copy;
        }
        var seen = CustomHealthBars.Observe(group, current);
        var weakest = CustomHealthBars.Weakest(group, seen);
        Check(seen.Integrity.Percent == "91%" && weakest.Percent == "5%",
            "One failing drive among nine healthy ones is visible on its own, not averaged away");
        Check(weakest.Sum < weakest.Maximum * .25, "A weakest-member total falls under the warning threshold");
        Check(CustomHealthBars.Weakest(group, null).Maximum == 0, "No observation yields an empty weakest total");
        Check(HudLayoutGeometry.SegmentNumbersFit(400, 10) && !HudLayoutGeometry.SegmentNumbersFit(200, 10),
            "Segment numbers are drawn only when each segment is wide enough");
    }

    private static void VerifyIntegrity(string directory)
    {
        Check(IntegrityTotals.Format(0) == "0%" && IntegrityTotals.Format(1) == "100%",
            "Empty and fully repaired readings use exact endpoints");
        Check(IntegrityTotals.Format(.001) == "<1%" && IntegrityTotals.Format(.999) == ">99%",
            "Partial integrity never displays an exact endpoint");
        Check(IntegrityTotals.Format(.005) == "1%" && IntegrityTotals.Format(.995) == ">99%"
            && IntegrityTotals.Format(.994) == "99%" && IntegrityTotals.Format(.5) == "50%",
            "Rounding preserves ordinary readings and handles half-percent boundaries");
        var blocks = new[] { Block(0), Block(1), Block(2) };
        blocks[0].Definition = "MyObjectBuilder_Reactor/Large";
        blocks[1].Definition = "MyObjectBuilder_BatteryBlock/Large";
        blocks[2].Definition = "MyObjectBuilder_SolarPanel/Large";
        blocks[0].MaxIntegrity = blocks[0].BuildIntegrity = blocks[0].Integrity = 300;
        var group = CustomHealthBars.Create("Power", "Power group", blocks);
        Check(group.Layout.Mode == BarMode.Segmented, "New groups use segments");
        Check(CustomHealthBars.Create("Panel", "", new[] { blocks[2] }).Layout.Mode == BarMode.Combined,
            "Single blocks default to integrity");
        var battery = blocks[1];
        battery.Integrity = 50;
        battery.IsFunctional = false;
        var observed = new[] { blocks[0], battery };
        var ship = ShipHealth.Build(blocks, observed);
        Check(ship.Integrity[0].Percent == "70%" && ship.Integrity[2].Missing == 100,
            "Mixed capacities use summed integrity with missing blocks in the denominator");
        Check(ship.PowerSection(1, 0).Percent == "100%" && ship.PowerSection(1, 3).Percent == "25%"
            && ship.PowerSection(7, 1).Remaining[2] == 50 && ship.PowerSection(7, 2).Percent == "0%",
            "Power sections regroup and retain nonfunctional integrity");
        var current = new Dictionary<Point3, BlockSample>();
        foreach (var block in observed) current.Add(block.Position, block);
        var values = CustomHealthBars.Observe(group, current);
        Check(values.Integrity.Percent == "70%" && values.Details[battery.Position].Fraction == .5
            && values.Details[battery.Position].State == 2 && values.Details[blocks[2].Position].State == 3,
            "Custom and standard percentages agree and missing members retain their slots");
        battery.IsFunctional = true;
        current[battery.Position] = battery;
        Check(CustomHealthBars.Observe(group, current).Details[battery.Position].State == 1,
            "Equal integrity can have different operational states");
        battery.Integrity = double.NaN;
        current[battery.Position] = battery;
        Check(CustomHealthBars.Observe(group, current).Integrity.Percent == "?", "Unknown is not zero");
        current.Clear();
        Check(CustomHealthBars.Observe(group, current).Integrity.Percent == "0%", "Destroyed group reads zero");
        foreach (var block in blocks) current.Add(block.Position, block);
        Check(CustomHealthBars.Observe(group, current).Integrity.Percent == "100%", "Repairs restore integrity");

        group.Aliases[1] = "Aft";
        foreach (bool numbers in new[] { false, true })
        {
            var alerts = new IntegrityAlerts();
            var rule = new HealthBarLayout { Mode = BarMode.Segmented, SegmentPercent = numbers, AlertPercent = 25 };
            var aligned = group.Copy();
            var live = new Dictionary<Point3, BlockSample>();
            for (int i = 0; i < aligned.Members.Length; i++)
            {
                aligned.Members[i].Position = new Point3(100 + i, 0, 0);
                live.Add(aligned.Members[i].Position, aligned.Members[i]);
            }
            CustomHealthBars.ObserveWarnings(alerts, group, CustomHealthBars.Observe(aligned, live, group), rule, false);
            live.Remove(aligned.Members[1].Position);
            var loss = CustomHealthBars.Observe(aligned, live, group);
            CustomHealthBars.ObserveWarnings(alerts, group, loss, rule, false);
            Check(loss.Integrity.KnownFraction > .25 && alerts.Drain(10)?.Contains("Aft") == true,
                "Member warnings ignore number visibility and healthy group average");
        }
        group.Layout.Mode = BarMode.Individual;
        group.Layout.Gap = .012;
        group.Layout.Horizontal = true;
        var draft = group.Copy();
        draft.Swap(0, 1);
        Check(group.Caption(1) == "Aft" && draft.Caption(0) == "Aft"
            && values.Details[draft.Members[0].Position].State == 2, "Reordering keeps aliases and health together");
        var refreshed = CustomHealthBars.Refresh(draft, new[] { blocks[2], blocks[1], blocks[0] });
        Check(CustomHealthBars.Same(new[] { draft }, new[] { refreshed }), "Refresh preserves user order");
        var profile = Profile(blocks);
        profile.CustomBars.Add(refreshed);
        string path = Path.Combine(directory, "integrity");
        new ProfileStore(path).Put(profile);
        Check(CustomHealthBars.Same(profile.CustomBars, new ProfileStore(path).Find(profile.Id).CustomBars),
            "Alias, individual mode, spacing and order survive reload");
        var big = new List<BlockSample>();
        for (int i = 0; i < 513; i++) big.Add(Block(i));
        Reject(() => CustomHealthBars.Refresh(group, big.GetRange(0, 101)), "Individual limit enforced");
        group.Layout.Mode = BarMode.Segmented;
        Reject(() => CustomHealthBars.Refresh(group, big), "Segment limit enforced");
        group.Layout.Mode = BarMode.Combined;
        Check(CustomHealthBars.Observe(CustomHealthBars.Refresh(group, big), current).Details == null,
            "Large combined bars do not allocate per-member draw data");

        // A v4 file has only the member count and indices after the legacy layout.
        profile.CustomBars.Clear();
        var old = CustomHealthBars.Create("Old", "Old", blocks);
        old.Layout.Mode = BarMode.States;
        profile.CustomBars.Add(old);
        path = Path.Combine(directory, "legacy-states");
        new ProfileStore(path).Put(profile);
        string file = Path.Combine(path, "profiles.bin");
        var bytes = File.ReadAllBytes(file);
        var tail = sizeof(int) * (1 + blocks.Length);
        Array.Copy(bytes, bytes.Length - tail, bytes, bytes.Length - tail - 4, tail);
        Array.Resize(ref bytes, bytes.Length - 4);
        Array.Copy(BitConverter.GetBytes(4), 0, bytes, 4, 4);
        File.WriteAllBytes(file, bytes);
        var restored = new ProfileStore(path).Find(profile.Id);
        Check(restored.CustomBars[0].Layout.Mode == BarMode.States && restored.CustomBars[0].Aliases.Count == 0,
            "Legacy group does not silently switch to segmented integrity");
        restored.CustomBars[0].Layout.Visibility = BarVisibility.Combat;
        var upgraded = new ProfileStore(path);
        upgraded.Put(restored);
        upgraded.Put(restored);
        Check(Convert.ToBase64String(File.ReadAllBytes(file + ".v4.bak")) == Convert.ToBase64String(bytes)
            && new ProfileStore(path).Find(profile.Id).CustomBars[0].Layout.Visibility == BarVisibility.Combat,
            "Pre-upgrade database survives subsequent saves and combat rules reload");
    }

    private static void VerifyGroupImport()
    {
        var blocks = new BlockSample[513];
        for (int i = 0; i < blocks.Length; i++) blocks[i] = Block(i);
        var destination = Profile(blocks);
        for (int i = 0; i < 15; i++)
            destination.CustomBars.Add(CustomHealthBars.Create("Saved", "Group " + i, new[] { blocks[i] }));

        var individual = CustomHealthBars.Create("Too many drives", "Drives", new[] { blocks[0] });
        individual.Layout.Mode = BarMode.Individual;
        var segmented = CustomHealthBars.Create("Too many decoys", "Decoys", new[] { blocks[0] });
        var power = CustomHealthBars.Create("Power", "Reactors", new[] { blocks[0] });
        var unmatched = CustomHealthBars.Create("Tools", "Tools", new[] { blocks[0] });
        var full = CustomHealthBars.Create("Cargo", "Cargo", new[] { blocks[0] });
        var report = CustomHealthBars.MatchGroups(destination,
            new[] { destination.CustomBars[0], individual, segmented, unmatched, power, full },
            group =>
            {
                if (group == "Drives") return new List<BlockSample>(blocks).GetRange(0, 101).ToArray();
                if (group == "Decoys") return blocks;
                if (group == "Tools") return Array.Empty<BlockSample>();
                return new[] { blocks[42] };
            }, copy => copy.Aliases[0] = "Aft");
        Check(report.Existing == 1 && report.Unmatched == 1 && report.Oversized == 2
            && report.Added == 1 && report.Full == 1, "Group imports summarize each skip reason");
        Check(destination.CustomBars.Count == 16 && destination.CustomBars[15].GroupName == "Reactors"
            && destination.CustomBars[15].Caption(0) == "Aft" && CustomHealthBars.Validate(destination) == 16,
            "An incompatible match cannot prevent a later compatible group from using the final slot");
    }

    private static void MeasureDamage(BlockSample[] station, VRageMath.RectangleF viewport)
    {
        var live = (BlockSample[])station.Clone();
        var pulse = new DamagePulse();
        pulse.Observe(station, live, 0);
        const int iterations = 20;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 1; step <= iterations; step++)
        {
            for (int i = (step - 1) * 1000; i < step * 1000; i++)
                live[i].Integrity = 50;

            pulse.Observe(station, live, step);
            var health = ShipHealth.Build(station, live);
            var map = new InspectionMap(station, live);
            map.Project(viewport);
            Check(Math.Abs(health.Integrity[0].KnownFraction - (1 - step * .01)) < .000001,
                "Each damage batch reduces station integrity by one percentage point");
            Check(pulse.LastHit == step && pulse.Flashes.Count == 48 && map.Visible.Count <= 4096,
                "Sustained damage keeps combat active and bounds flash and overview counts");
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        timer.Stop();
        Console.WriteLine("STRESS 50k blocks, {0} batches of 1000 hits, health and inspection: {1:F1} ms and {2:N0} bytes per batch on test thread",
            iterations, timer.Elapsed.TotalMilliseconds / iterations, bytes / iterations);
    }

    public static void Run()
    {
        var map = new InspectionMap(new[] { Block(0), Block(1) }, new[] { Block(0) });
        var viewport = new VRageMath.RectangleF(0, 0, 200, 200);
        var middle = new VRageMath.Vector2(100, 100);
        map.SetAxis(0);
        map.Project(viewport);
        Check(map.Visible[map.Pick(middle)].Health.State == 3, "Front missing block wins depth picking");
        map.Slice = true;
        map.Layer = 0;
        map.Turns = 1;
        map.Project(viewport);
        Check(map.Visible.Count == 1 && map.Visible[map.Pick(middle)].Block.Position.X == 0,
            "Slicing removes the front block from both drawing and picking");
        map.Pan = new VRageMath.Vector2(300, 0);
        map.Project(viewport);
        Check(map.Pick(middle) == -1, "Off-screen blocks cannot be picked");
        var station = new BlockSample[50000];
        for (int i = 0; i < station.Length; i++)
        {
            var p = new Point3(i % 100, i / 10000, i / 100 % 100);
            station[i] = Block(i);
            station[i].Position = p;
            station[i].Bounds = new Box3(new Point3(p.X - .5, p.Y - .5, p.Z - .5),
                new Point3(p.X + .5, p.Y + .5, p.Z + .5));
        }
        if (Environment.GetEnvironmentVariable("MARIGOLD_STRESS") == "1")
            MeasureDamage(station, viewport);

        var large = new InspectionMap(station, station);
        large.Project(viewport);
        Check(large.Overview && large.Visible.Count <= 4096 && large.Visible[large.Pick(middle)].Block.Position.Y == 4,
            "50k station overview selects front layer and bounds submission count");
        large.ShowHull = large.Slice = true;
        large.Layer = 1;
        large.Zoom = 3;
        large.Project(viewport);
        Check(!large.Overview && large.Silhouette.Count > 0 && large.Visible[large.Pick(middle)].Block.Position.Y == 1,
            "Context is not pickable and zoom restores exact geometry");
        var baseline = new BlockSample[6];
        for (int i = 0; i < baseline.Length; i++)
            baseline[i] = Block(i);
        var bar = CustomHealthBars.Create("Port PDCs", "Port PDC group", baseline);
        VerifyGroupImport();
        var duplicate = CustomHealthBars.Duplicate(bar);
        Check(duplicate.PreviewSourceId == bar.Id && duplicate.Copy().PreviewSourceId == null,
            "Only the unsaved duplicate borrows the original observation");
        var previewBlocks = new Dictionary<Point3, BlockSample>();
        foreach (var sample in baseline) previewBlocks.Add(sample.Position, sample);
        var hit = baseline[0];
        hit.Integrity = 35;
        previewBlocks[hit.Position] = hit;
        duplicate.Swap(0, 1);
        var borrowed = CustomHealthBars.Observe(bar, previewBlocks);
        Check(borrowed.Details[duplicate.Members[1].Position].Fraction == .35
            && borrowed.Details[duplicate.Members[0].Position].Fraction == 1,
            "Reordered duplicate previews keep the live readings on the correct members");
        duplicate.Aliases[0] = "Local";
        duplicate.Layout.X = .11;
        Check(duplicate.Id != bar.Id && bar.Aliases.Count == 0 && bar.Layout.X != .11, "Duplicate is independent");
        var matched = CustomHealthBars.MatchGroup(duplicate, new[] { Block(100) });
        Check(matched.Id != duplicate.Id && matched.Aliases.Count == 0 && matched.Layout.X == .11
            && matched.Members[0].Position.X == 100, "Group match uses destination members and source layout");
        Check(bar.Layout.Enabled && bar.Layout.Y >= 0 && bar.Layout.Y <= 1, "A new custom bar is visible and on-screen");
        Check(bar.Members.Length == 6 && !ReferenceEquals(bar.Members, baseline), "Selection membership is copied");

        var live = new List<BlockSample>(baseline);
        var damaged = live[1];
        damaged.Integrity = 50;
        live[1] = damaged;
        var broken = live[2];
        broken.IsFunctional = false;
        live[2] = broken;
        live.RemoveAt(3);
        var replaced = live[3];
        replaced.Definition = "MyObjectBuilder_Decoy/Replacement";
        live[3] = replaced;
        var unknown = live[4];
        unknown.MaxIntegrity = double.NaN;
        live[4] = unknown;
        live.Add(Block(99));
        var counts = CustomHealthBars.Build(bar, live.ToArray());
        Check(
            counts[0] == 1 && counts[1] == 1 && counts[2] == 1 && counts[3] == 2 && counts[4] == 1,
            "Custom bars retain all five states, count replacements red and ignore added blocks"
        );
        IDictionary<Point3, BlockSample> lookup = new Dictionary<Point3, BlockSample>();
        foreach (var observed in live)
            lookup[observed.Position] = observed;
        var sharedCounts = CustomHealthBars.Build(bar, lookup);
        bool sameCounts = true;
        for (int state = 0; state < counts.Length; state++)
            sameCounts &= counts[state] == sharedCounts[state];
        Check(sameCounts, "Shared observation lookup produces the same custom-bar states as the array overload");
        Check(lookup.Count == live.Count, "Custom bar classification leaves the shared lookup intact");
        counts = CustomHealthBars.Build(bar, new BlockSample[0]);
        Check(counts[3] == 6, "Losing an entire group does not shrink the saved denominator");
        counts = CustomHealthBars.Build(bar, baseline);
        Check(counts[0] == 6 && counts[3] == 0, "Repairing expected members returns the full group to healthy");
        var orientation = (BlockSample[])baseline.Clone();
        orientation[0].Forward = 1;
        counts = CustomHealthBars.Build(bar, orientation);
        Check(counts[0] == 5 && counts[3] == 1, "Wrong block orientation remains a missing expected member");

        var moved = Profile(baseline).Anchor;
        moved.Position = new Point3(40, -12, 8);
        moved.Right = new Point3(0, 0, -1);
        moved.Backward = new Point3(1, 0, 0);
        var world = ProfileAlignment.Transform(baseline, moved, false);
        counts = CustomHealthBars.Build(bar, ProfileAlignment.Transform(world, moved, true));
        Check(counts[0] == 6, "Recovered alignment keeps custom membership in baseline coordinates");

        bar.Layout.X = .22;
        var refreshed = CustomHealthBars.Refresh(bar, new[] { baseline[1] });
        Check(
            refreshed.Id == bar.Id && refreshed.Name == bar.Name && refreshed.GroupName == bar.GroupName
                && refreshed.Layout.X == .22 && refreshed.Members.Length == 1 && bar.Members.Length == 6,
            "Explicit refresh preserves identity, label and layout while leaving the previous snapshot intact"
        );
        refreshed.Layout.X = .6;
        refreshed.Members[0] = baseline[3];
        Check(bar.Layout.X == .22 && bar.Members[0].Position.X == 0, "Refreshed layout and membership are independent copies");
        Reject(() => CustomHealthBars.Create("", "", baseline), "Unnamed custom bar rejected");
        Reject(() => CustomHealthBars.Create("Empty", "", new BlockSample[0]), "Empty custom selection rejected");
        Reject(() => CustomHealthBars.Create("Duplicate", "", new[] { baseline[0], baseline[0] }), "Duplicate selected member rejected");

        string directory = Path.Combine(Directory.GetCurrentDirectory(), ".cache", "CustomBars-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            VerifyLiveBars(Path.Combine(directory, "live-bars"));
            VerifyIntegrity(directory);
            VerifySegmentPercent();
            VerifyStabilization(Path.Combine(directory, "stabilization"));
            var profile = Profile(baseline);
            profile.CustomBars.Add(bar);
            profile.CustomBars.Add(CustomHealthBars.Create("Coilgun – proa", "", new[] { baseline[5] }));
            profile.CustomBars[1].Layout.Opacity = .65;
            var store = new ProfileStore(directory);
            store.Put(profile);
            var saved = new ProfileStore(directory).Find(profile.Id);
            Check(saved.CustomBars.Count == 2, "Custom bars survive profile reload");
            Check(
                saved.CustomBars[0].Name == "Port PDCs" && saved.CustomBars[0].GroupName == "Port PDC group"
                    && saved.CustomBars[1].Name == "Coilgun – proa" && saved.CustomBars[1].GroupName == "",
                "Single-block labels, group metadata and Unicode names persist"
            );
            Check(
                saved.CustomBars[0].Members.Length == 6 && saved.CustomBars[1].Members[0].Position.X == 5
                    && saved.CustomBars[1].Layout.Opacity == .65,
                "Per-bar layout and expected baseline membership persist"
            );
            counts = CustomHealthBars.Build(saved.CustomBars[0], new[] { baseline[0] });
            Check(counts[0] == 1 && counts[3] == 5, "Reloading a damaged group preserves its missing members");

            var copy = saved.Copy();
            copy.CustomBars[0].Name = "Changed";
            copy.CustomBars[0].Layout.Width = .4;
            copy.CustomBars[0].Members[0] = baseline[1];
            Check(
                saved.CustomBars[0].Name == "Port PDCs" && saved.CustomBars[0].Layout.Width == .22
                    && saved.CustomBars[0].Members[0].Position.X == 0,
                "Profile copies deeply isolate bar metadata, layout and members"
            );

            var revisions = new ProfileStore(Path.Combine(directory, "versions"));
            var named = ReferenceHistory.SaveNamed(revisions, saved, "Before refit");
            saved.CustomBars[0].Name = "Starboard PDCs";
            saved.CustomBars[0].Layout.Width = .3;
            Check(named.CustomBars[0].Name == "Port PDCs" && named.CustomBars[0].Layout.Width == .22,
                "Named revisions retain independent custom bars");
            var restored = new ProfileStore(Path.Combine(directory, "versions")).Find(named.Id).Copy();
            restored.Id = profile.Id;
            store.Put(restored);
            Check(new ProfileStore(directory).Find(profile.Id).CustomBars[0].Name == "Port PDCs",
                "Restoring a revision restores its saved bar definitions");

            var layoutDraft = restored.CustomBars[0].Copy();
            Check(CustomHealthBars.WithLayouts(restored, new List<CustomHealthBar> { layoutDraft }) == null,
                "Applying an unchanged custom layout needs no profile write");
            layoutDraft.Layout.X = .38;
            layoutDraft.Layout.Y = .64;
            layoutDraft.Layout.Width = .31;
            layoutDraft.Layout.Height = .021;
            layoutDraft.Layout.TitleOnly = true;
            layoutDraft.Name = "Draft only";
            layoutDraft.Members = new[] { baseline[5] };
            var arranged = CustomHealthBars.WithLayouts(restored, new List<CustomHealthBar> { layoutDraft });
            store.Put(arranged);
            var reloaded = new ProfileStore(directory).Find(profile.Id);
            Check(reloaded.CustomBars[0].Layout.Encode() == layoutDraft.Layout.Encode(),
                "Applied custom bar position, size and label style survive a fresh profile store");
            Check(reloaded.CustomBars[0].Copy().Layout.TitleOnly,
                "Copying a custom bar keeps its title-only setting");
            Check(reloaded.ReferenceId == restored.ReferenceId
                && reloaded.CustomBars[0].Id == restored.CustomBars[0].Id
                && reloaded.CustomBars[0].Name == "Port PDCs"
                && reloaded.CustomBars[0].Members.Length == 6
                && reloaded.CustomBars[1].Layout.Encode() == restored.CustomBars[1].Layout.Encode(),
                "Applying a layout preserves the baseline, tracked blocks and other bars");
            Check(restored.CustomBars[0].Layout.Width == .22 && named.CustomBars[0].Layout.Width == .22,
                "Applying a layout leaves prior profiles and named revisions intact");

            ReferenceHistory.Archive(revisions, saved);
            int archivedCount = revisions.Profiles.Count;
            var editedBar = saved.Copy();
            editedBar.CustomBars[0].Name = "New grouping";
            ReferenceHistory.Archive(revisions, editedBar);
            Check(revisions.Profiles.Count == archivedCount + 1, "Archive distinguishes changed custom-bar definitions");

            string before = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(directory, "profiles.bin")));
            var invalid = restored.Copy();
            invalid.CustomBars[0].Members[0] = Block(99);
            Reject(() => store.Put(invalid), "Off-baseline custom members cannot be persisted");
            Check(Convert.ToBase64String(File.ReadAllBytes(Path.Combine(directory, "profiles.bin"))) == before,
                "Rejected membership leaves the saved profile intact");
            invalid = restored.Copy();
            invalid.CustomBars[0].Layout.Opacity = double.NaN;
            Reject(() => store.Put(invalid), "Non-finite custom layout cannot be persisted");
            invalid = restored.Copy();
            invalid.CustomBars[0].Layout.PowerMask = 1;
            Reject(() => store.Put(invalid), "Power partitions do not apply to custom groups");
            invalid = restored.Copy();
            invalid.CustomBars[1].Id = invalid.CustomBars[0].Id;
            Reject(() => store.Put(invalid), "Duplicate custom bar IDs cannot be persisted");
            invalid = restored.Copy();
            invalid.CustomBars.Clear();
            for (int i = 0; i <= CustomHealthBars.MaximumBars; i++)
                invalid.CustomBars.Add(CustomHealthBars.Create("Bar " + i, "", new[] { baseline[0] }));
            Reject(() => store.Put(invalid), "Per-ship custom bar count is bounded");

            VerifyLegacy(directory, baseline);
            VerifyAlignment(directory, baseline);
            VerifyMalformed(directory, profile);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
        Console.WriteLine("PASS: " + checks + " custom health-bar persistence/membership checks.");
    }

    private static void VerifyAlignment(string directory, BlockSample[] source)
    {
        var baseline = new BlockSample[10];
        for (int i = 0; i < baseline.Length; i++)
        {
            baseline[i] = i < source.Length ? source[i] : Block(i);
            baseline[i].Definition = "MyObjectBuilder_SmallGatlingGun/Pdc" + i;
        }
        var profile = Profile(baseline);
        profile.Anchor.Position = new Point3(10, 2, 3);
        profile.Anchor.Right = new Point3(0, 0, -1);
        profile.Anchor.Backward = new Point3(1, 0, 0);
        profile.CustomBars.Add(CustomHealthBars.Create("Tracked trio", "PDC group", new[]
        {
            baseline[0],
            baseline[2],
            baseline[5]
        }));
        var store = new ProfileStore(Path.Combine(directory, "realigned"));
        store.Put(profile);
        var history = new ProfileStore(Path.Combine(directory, "realigned-versions"));
        var originalVersion = ReferenceHistory.SaveNamed(history, profile, "Original cockpit");

        var seat = profile.Anchor;
        seat.Position = new Point3(8, -5, -9);
        seat.Right = new Point3(-1, 0, 0);
        seat.Up = new Point3(0, 0, 1);
        seat.Backward = new Point3(0, 1, 0);
        seat.Definition = "MyObjectBuilder_Cockpit/ReplacementSeat";
        var grid = ProfileAlignment.Transform(baseline, profile.Anchor, false);
        var realigned = profile.Copy();
        realigned.Anchor = seat;
        realigned.Blocks = ProfileAlignment.Transform(grid, seat, true);
        foreach (var bar in realigned.CustomBars)
            bar.Members = ProfileAlignment.Transform(
                ProfileAlignment.Transform(bar.Members, profile.Anchor, false),
                seat,
                true
            );
        ProfileAlignment.Validate(realigned);
        Check(CustomHealthBars.Validate(realigned) == 3, "Reanchored custom members remain valid baseline identities");
        Check(!realigned.CustomBars[0].Members[0].Position.Equals(profile.CustomBars[0].Members[0].Position),
            "Changing the cockpit frame changes the saved member coordinates");
        store.Put(realigned);
        var loaded = new ProfileStore(Path.Combine(directory, "realigned")).Find(profile.Id);
        Check(CustomHealthBars.Build(loaded.CustomBars[0], loaded.Blocks)[0] == 3,
            "Reanchored membership persists and starts healthy");

        var observed = new List<BlockSample>(grid);
        var damaged = observed[0];
        damaged.Integrity = 35;
        observed[0] = damaged;
        var broken = observed[2];
        broken.IsFunctional = false;
        observed[2] = broken;
        observed.RemoveAt(5);
        var local = ProfileAlignment.Transform(observed.ToArray(), seat, true);
        var counts = CustomHealthBars.Build(loaded.CustomBars[0], local);
        Check(counts[1] == 1 && counts[2] == 1 && counts[3] == 1,
            "Damage, structural non-function and missing members remain correctly located after reanchoring");
        counts = CustomHealthBars.Build(loaded.CustomBars[0], ProfileAlignment.Transform(grid, seat, true));
        Check(counts[0] == 3 && counts[1] == 0 && counts[2] == 0 && counts[3] == 0,
            "Repairing all tracked members returns a reanchored custom bar to healthy");

        var restored = new ProfileStore(Path.Combine(directory, "realigned-versions")).Find(originalVersion.Id).Copy();
        restored.Id = profile.Id;
        store.Put(restored);
        loaded = new ProfileStore(Path.Combine(directory, "realigned")).Find(profile.Id);
        Check(ReferenceHistory.SameAnchor(loaded.Anchor, profile.Anchor)
            && CustomHealthBars.Same(loaded.CustomBars, profile.CustomBars),
            "Restoring an older cockpit revision restores its original membership frame");

        var signature = profile.Copy();
        signature.Anchor = ReferenceHistory.Relative(profile.Anchor, seat);
        signature.Blocks = ProfileAlignment.Transform(observed.ToArray(), seat, true);
        signature.CustomBars.Clear();
        for (int i = 0; i < signature.Blocks.Length; i++)
        {
            signature.Blocks[i].Integrity = signature.Blocks[i].BuildIntegrity = signature.Blocks[i].MaxIntegrity = 1;
            signature.Blocks[i].HasFunctionalState = false;
            signature.Blocks[i].IsFunctional = true;
        }
        var recoveries = new ProfileStore(Path.Combine(directory, "custom-recovery"));
        recoveries.Put(signature);
        var remembered = new ProfileStore(Path.Combine(directory, "custom-recovery")).Find(profile.Id);
        Check(remembered.Blocks.Length == baseline.Length - 1 && remembered.CustomBars.Count == 0,
            "A recovery signature with surviving blocks persists after clearing custom bars");
        Check(profile.CustomBars.Count == 1 && profile.CustomBars[0].Members.Length == 3,
            "Clearing recovery signature bars leaves the complete saved baseline membership intact");

        var nextSeat = seat;
        nextSeat.Position = new Point3(-30, 4, 10);
        // Signature health is intentionally discarded; drawing uses fresh live observations.
        var remnant = ProfileAlignment.Transform(local, nextSeat, false);
        var match = AutoMatcher.Find(remnant, new[] { nextSeat }, new[] { profile }, 2.5, new[] { remembered });
        Check(match.ProfileId == profile.Id && match.Recovered,
            "A saved remnant can reassociate to a profile that retains its custom bars");
        var expectedAnchor = ReferenceHistory.Compose(remembered.Anchor, nextSeat);
        Check(ReferenceHistory.SameAnchor(match.BindingAnchor, expectedAnchor),
            "Recovery restores the original baseline frame for custom-bar members");
        var alignedBar = profile.CustomBars[0].Copy();
        alignedBar.Members = ProfileAlignment.Transform(alignedBar.Members, match.BindingAnchor, false);
        counts = CustomHealthBars.Build(alignedBar, remnant);
        Check(counts[1] == 1 && counts[2] == 1 && counts[3] == 1,
            "Reassociated custom bars use live health and retain destroyed members from the original group");
        counts = CustomHealthBars.Build(alignedBar, ProfileAlignment.Transform(baseline, match.BindingAnchor, false));
        Check(counts[0] == 3 && counts[3] == 0,
            "Rebuilt members become healthy again after persistent recovery");
    }

    private static void VerifyLegacy(string directory, BlockSample[] baseline)
    {
        string legacyDirectory = Path.Combine(directory, "version3");
        var original = Profile(baseline);
        var store = new ProfileStore(legacyDirectory);
        store.Put(original);
        string path = Path.Combine(legacyDirectory, "profiles.bin");
        var bytes = File.ReadAllBytes(path);
        Array.Copy(BitConverter.GetBytes(3), 0, bytes, 4, 4);
        Array.Resize(ref bytes, bytes.Length - sizeof(int));
        File.WriteAllBytes(path, bytes);
        var legacy = new ProfileStore(legacyDirectory);
        Check(legacy.Warning == null && legacy.Find(original.Id).CustomBars.Count == 0,
            "Version 3 baselines load with no custom bars");
        legacy.Find(original.Id).CustomBars.Add(CustomHealthBars.Create("New bar", "", new[] { baseline[0] }));
        legacy.Put(legacy.Find(original.Id));
        Check(new ProfileStore(legacyDirectory).Find(original.Id).CustomBars.Count == 1,
            "An older profile can save custom bars in the current format");
    }

    private static void VerifyMalformed(string directory, ShipProfile profile)
    {
        string goodDirectory = Path.Combine(directory, "valid-members");
        var saved = profile.Copy();
        saved.CustomBars.Clear();
        saved.CustomBars.Add(CustomHealthBars.Create("Pair", "", new[] { profile.Blocks[0], profile.Blocks[1] }));
        var store = new ProfileStore(goodDirectory);
        store.Put(saved);
        byte[] bytes = File.ReadAllBytes(Path.Combine(goodDirectory, "profiles.bin"));

        string impossible = Path.Combine(directory, "impossible-member-count");
        Directory.CreateDirectory(impossible);
        var impossibleBytes = (byte[])bytes.Clone();
        Array.Copy(BitConverter.GetBytes(profile.Blocks.Length + 1), 0, impossibleBytes, impossibleBytes.Length - 12, 4);
        File.WriteAllBytes(Path.Combine(impossible, "profiles.bin"), impossibleBytes);
        string warning = new ProfileStore(impossible).Warning;
        Check(warning != null && warning.Contains("Invalid custom-bar member count."),
            "Impossible member counts are rejected before allocating or reading their index array");

        string outOfRange = Path.Combine(directory, "bad-member-index");
        Directory.CreateDirectory(outOfRange);
        Array.Copy(BitConverter.GetBytes(int.MaxValue), 0, bytes, bytes.Length - 4, 4);
        File.WriteAllBytes(Path.Combine(outOfRange, "profiles.bin"), bytes);
        var corrupt = new ProfileStore(outOfRange);
        Check(corrupt.Warning != null && corrupt.Profiles.Count == 0, "Out-of-range persisted member index is rejected");
        Reject(() => corrupt.Put(profile), "Unreadable custom-bar data cannot be overwritten implicitly");

        string duplicate = Path.Combine(directory, "duplicate-member-index");
        Directory.CreateDirectory(duplicate);
        Array.Copy(BitConverter.GetBytes(0), 0, bytes, bytes.Length - 4, 4);
        File.WriteAllBytes(Path.Combine(duplicate, "profiles.bin"), bytes);
        Check(new ProfileStore(duplicate).Warning != null, "Duplicate persisted membership is rejected");
    }
}
