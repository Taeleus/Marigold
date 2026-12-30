using System;
using System.IO;
using Marigold;

internal static class DisplayChecks
{
    private static int count;

    private static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
        count++;
    }

    private static void CheckNamedLayouts(string folder)
    {
        DisplaySettings.Save(DisplaySettings.NamedLayoutPath(folder, "Flight1"), new SchematicControls { Zoom = 1 });
        DisplaySettings.Save(DisplaySettings.NamedLayoutPath(folder, "Flight.1"), new SchematicControls { Zoom = 2 });
        var names = DisplaySettings.SavedLayoutNames(folder);
        Check(names.Length == 2 && Array.IndexOf(names, "Flight1") >= 0 && Array.IndexOf(names, "Flight.1") >= 0,
            "Named layout list preserves periods");
        foreach (string name in names)
        {
            var loaded = new SchematicControls();
            DisplaySettings.Load(DisplaySettings.NamedLayoutPath(folder, name), loaded);
            Check(loaded.Zoom == (name == "Flight1" ? 1 : 2), "Independent saved layout " + name);
        }
        DisplaySettings.ChangeNamedLayout(folder, "Flight.1", "Copy", true);
        DisplaySettings.ChangeNamedLayout(folder, "Copy", "Backup", false);
        bool collision = false;
        try { DisplaySettings.ChangeNamedLayout(folder, "Backup", "Flight1", false); }
        catch (InvalidOperationException) { collision = true; }
        Check(collision, "Rename cannot overwrite a layout");
        DisplaySettings.DeleteNamedLayout(folder, "Flight.1");
        var copy = new SchematicControls();
        DisplaySettings.Load(DisplaySettings.NamedLayoutPath(folder, "Backup"), copy);
        Check(copy.Zoom == 2 && DisplaySettings.SavedLayoutNames(folder).Length == 2,
            "Delete affects only the selected layout and duplicate retains original settings");
        foreach (string invalid in new[] { ".", "..", "../Flight", @"..\Flight", "NUL.1", new string('A', 41) })
        {
            bool rejected = false;
            try { DisplaySettings.NamedLayoutPath(folder, invalid); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Invalid layout name rejected: " + invalid);
        }
    }

    public static void Run()
    {
        foreach (var pair in new[]
        {
            "ShipDrill:tools",
            "ShipWelder:tools",
            "ShipGrinder:tools",
            "ToolCore:tools",
            "Thrust:thrusters",
            "LargeGatlingTurret:weapons",
            "BatteryBlock:power",
            "OxygenTank:tanks",
            "MotorStator:other",
            "PistonBase:other",
            "Assembler:production",
            "CargoContainer:cargo",
            "Cockpit:control",
            "ConveyorSorter:conveyors",
            "CubeBlock:armor",
            "Unrecognized:other"
        })
        {
            var a = pair.Split(':');
            Check(DisplayFilter.Category("MyObjectBuilder_" + a[0] + "/ModdedSubtype") == a[1], "Category " + a[0]);
        }

        Check(
            DisplayFilter.Category("MyObjectBuilder_CubeBlock/DeepWelderTypeIIToolcoreSmall") == "tools",
            "CubeBlock ToolCore subtype is classified as a tool"
        );
        Check(
            !DisplayFilter.Contains(DisplayFilter.Categories, "mechanical")
                && DisplayFilter.Category("MyObjectBuilder_MotorStator/ModdedSubtype") == "other",
            "Mechanical blocks are included in Utility rather than a separate system"
        );
        Check(
            DisplayFilter.ValidCategories("gas,mechanical")
                && DisplayFilter.NormalizeCategories("gas,mechanical") == "tanks,other",
            "Legacy category settings map to Tanks and Utility"
        );
        Check(!DisplayFilter.Contains(DisplayFilter.Categories, "armor conveyors"), "Multiple category tokens rejected");
        foreach (ChangeKind kind in Enum.GetValues(typeof(ChangeKind)))
        {
            Check(
                DisplayFilter.StateMatches(kind, "broken") == (kind == ChangeKind.NonFunctional),
                "Only nonfunctional is broken"
            );
            Check(DisplayFilter.StateMatches(kind, "missing") == (kind == ChangeKind.Missing), "Only absent is missing");
        }

        var block = new BlockSample
        {
            Position = new Point3(0, 0, 0),
            Bounds = new Box3(new Point3(-.5, -.5, -.5), new Point3(.5, .5, .5)),
            Definition = "MyObjectBuilder_ShipDrill/Test",
            Forward = 0,
            Up = 4,
            Integrity = 100,
            BuildIntegrity = 100,
            MaxIntegrity = 100,
            HasFunctionalState = true,
            IsFunctional = true
        };
        var original = new[]
        {
            block
        };
        Check(ObservationCache.Same(original, new[] { block }), "Unchanged sample reused");
        block.Integrity = 90;
        Check(!ObservationCache.Same(original, new[] { block }), "Damage invalidates cache");
        Check(ProfileSuggestions.Score(original, new[] { block }) == 1, "Suggestion ignores damage");
        block.IsFunctional = false;
        Check(!ObservationCache.Same(original, new[] { block }), "Function invalidates cache");
        block.Definition = "Replacement";
        Check(ProfileSuggestions.Score(original, new[] { block }) == 0, "Replacement cannot imply identity");
        Check(ProfileSuggestions.Score(original, new BlockSample[0]) == 0, "Empty suggestion");
        Check(!ObservationCache.Same(original, new BlockSample[0]), "Removal invalidates cache");
        var c = new SchematicControls();
        c.Execute("/mg isolate tools");
        c.Execute("/mg filter broken");
        c.Execute("/mg layout expanded");
        c.Execute("/mg mode reference");
        c.Execute("/mg zoom 2");
        Check(
            c.Category == "tools" && c.StateFilter == "broken" && c.Expanded && c.Mode == "compare" && c.Zoom == 2,
            "Display commands applied"
        );
        c.Execute("/mg page next");
        Check(c.Page == 2, "Next page");
        c.Execute("/mg filter all");
        Check(c.Page == 1, "Filter resets page");
        c.Execute("/mg profile suggest");
        Check(c.ReferenceAction == "profile suggest", "Suggestion command routed");
        string folder = Path.Combine(Directory.GetCurrentDirectory(), ".cache", "DisplayTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string file = Path.Combine(folder, "display.txt");
            DisplaySettings.Save(file, c);
            var restored = new SchematicControls();
            DisplaySettings.Load(file, restored);
            Check(
                restored.Category == "tools" && restored.Expanded && restored.Zoom == 2 && restored.Mode == "compare",
                "Saved display round trip"
            );
            c.Zoom = 1;
            DisplaySettings.Save(file, c);
            Check(File.Exists(file + ".bak"), "Previous settings backed up");
            File.WriteAllText(file, "broken");
            bool rejected = false;
            try
            {
                DisplaySettings.Load(file, restored);
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }

            Check(
                rejected && restored.Zoom == 2 && restored.Category == "tools",
                "Invalid file preserves all current options"
            );
            DisplaySettings.Reset(restored);
            Check(
                restored.Mode == "compare" && restored.Category == "all" && restored.Zoom == .85 && !restored.Expanded,
                "Defaults restored"
            );
            var power = new SchematicControls();
            power.HealthBars.Bars[2].Mode = BarMode.Combined;
            power.HealthBars.Bars[2].PowerMask = 5;
            DisplaySettings.Save(file, power);
            DisplaySettings.Load(file, restored);
            Check(restored.HealthBars.Bars[2].Mode == BarMode.Combined && restored.HealthBars.Bars[2].PowerMask == 5,
                "Combined power bar survives display serialization");
            CheckNamedLayouts(folder);
            CheckDisplaySources(folder);
            VerifyBarStyles(Path.Combine(folder, "styles"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }

        var defaults = new SchematicControls();
        Check(defaults.Appearance.Rendering == HudAppearance.HdWireframe && defaults.Appearance.DrawFills
            && defaults.Appearance.DrawHull, "New layouts default to HD Wireframe with full damage shading");
        var wireframe = DisplaySettings.Export(defaults);
        var styled = new SchematicControls();
        styled.Appearance.Rendering = HudAppearance.Textured;
        styled.Appearance.ShipOpacity = .48;
        styled.Appearance.ExpandedX = .23;
        styled.Appearance.ShowShipLabel = false;
        styled.Appearance.BackgroundWidth = .43;
        styled.Appearance.BackgroundHeight = .16;
        styled.Appearance.ScaleBackgroundWithShip = false;
        DisplaySettings.Import(DisplaySettings.Export(styled), c);
        Check(c.Appearance.Rendering == HudAppearance.Textured && c.Appearance.ShipOpacity == .48
            && c.Appearance.DrawFills && c.Appearance.DrawHull, "Textured style and opacity round-trip with the layout");
        Check(c.Appearance.ExpandedX == .23 && c.Appearance.X == .98,
            "Expanded horizontal placement round-trips independently of compact placement");
        Check(!c.Appearance.ShowShipLabel && c.SchematicVisible, "A layout can hide the label while keeping the schematic visible");
        Check(c.Appearance.BackgroundWidth == .43 && c.Appearance.BackgroundHeight == .16 && c.Appearance.Size == .32
            && !c.Appearance.ScaleBackgroundWithShip, "Independent background dimensions and link state round-trip");
        c.Appearance.Set("size", "0.5");
        Check(c.Appearance.Rendering == HudAppearance.Textured && c.Appearance.ShipOpacity == .48,
            "Resizing retains textured style and opacity");
        Check(c.Appearance.ExpandedX == .23, "Other appearance edits retain expanded horizontal placement");
        Check(!c.Appearance.ShowShipLabel, "Other appearance edits retain a hidden ship label");
        Check(c.Appearance.BackgroundWidth == .43 && c.Appearance.BackgroundHeight == .16,
            "Changing ship scale leaves background dimensions intact");
        DisplaySettings.Import(wireframe, c);
        Check(c.Appearance.Rendering == HudAppearance.HdWireframe && c.Appearance.ShipOpacity == .7
            && c.Appearance.ExpandedX == .5, "HD Wireframe round-trips with default model opacity and centered expanded view");
        Check(c.Appearance.ShowShipLabel, "New layouts show the ship label by default");
        Check(defaults.Appearance.ScaleBackgroundWithShip && c.Appearance.ScaleBackgroundWithShip,
            "New layouts link the background by default and preserve the link when shared");
        string oldAppearance = string.Join(";", styled.Appearance.Encode().Split(';'), 0, 18);
        DisplaySettings.Import(DisplaySettings.Export(styled).Replace(styled.Appearance.Encode(), oldAppearance), c);
        Check(!c.Appearance.ScaleBackgroundWithShip && c.Appearance.BackgroundWidth == .43 && c.Appearance.BackgroundHeight == .16,
            "Older saved layouts keep their independent background dimensions");
        var firstDisplay = wireframe.Split('\n');
        firstDisplay[0] = "Marigold display 1";
        DisplaySettings.Import(string.Join("\n", firstDisplay, 0, 8), c);
        Check(!c.Appearance.ScaleBackgroundWithShip, "Saved layouts from before the appearance record remain independent");

        VerifyViewLooks();
        VerifyCombatBars(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marigold-combat-bars-" + System.Guid.NewGuid().ToString("N"), "settings.txt"));

        var explicitSd = new HudAppearance { Rendering = HudAppearance.SdWireframe, Size = .5 }.Encode();
        Check(HudAppearance.Parse(explicitSd).Rendering == HudAppearance.SdWireframe,
            "Explicit SD Wireframe remains selected after saving");
        string oldSquare = string.Join(";", explicitSd.Split(';'), 0, 16);
        var monochrome = new SchematicControls();
        monochrome.Appearance.Rendering = HudAppearance.Monochrome;
        monochrome.Appearance.Colors = "123456,FF3737,DCCD41,DC64FF,5AFF78,BEBEBE,FF8214";
        var restoredMonochrome = new SchematicControls();
        DisplaySettings.Import(DisplaySettings.Export(monochrome), restoredMonochrome);
        Check(restoredMonochrome.Appearance.Rendering == HudAppearance.Monochrome
            && restoredMonochrome.Appearance.UsesShipModel
            && restoredMonochrome.Appearance.Colors == monochrome.Appearance.Colors,
            "Monochrome mode and selected color survive layout sharing");
        var migratedSquare = HudAppearance.Parse(oldSquare);
        Check(!migratedSquare.ScaleBackgroundWithShip && migratedSquare.BackgroundWidth == .5 && migratedSquare.BackgroundHeight == .5,
            "Older layouts retain their saved square background dimensions");
        var positionedSd = oldSquare.Substring(0, oldSquare.LastIndexOf(';'));
        Check(HudAppearance.Parse(positionedSd).ShowShipLabel, "Saved layouts from before the label toggle keep showing the label");
        var unifiedSd = positionedSd.Substring(0, positionedSd.LastIndexOf(';'));
        var oldFullDisplay = unifiedSd.Substring(0, unifiedSd.LastIndexOf(';'));
        Check(HudAppearance.Parse(unifiedSd).Rendering == HudAppearance.SdWireframe
            && HudAppearance.Parse(unifiedSd).ExpandedX == .5, "Saved unified mode keeps explicit SD and centers expanded view");
        Check(HudAppearance.Parse(oldFullDisplay).Rendering == HudAppearance.HdWireframe,
            "Saved Full display migrates to HD Wireframe");
        var oldTextured = HudAppearance.Parse(oldFullDisplay + ";True;0.48");
        Check(oldTextured.Rendering == HudAppearance.Textured && oldTextured.ShipOpacity == .48 && oldTextured.ExpandedX == .5,
            "Saved separate textured toggle maps to the unified rendering mode");

        Console.WriteLine("PASS: " + count + " display/settings/profile-suggestion checks.");
    }

    private static void VerifyBarStyles(string folder)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "display.txt");
        var controls = new SchematicControls();
        var warnings = new System.Collections.Generic.List<string>();
        DisplaySettings.LoadPreferences(path, controls, warnings.Add);
        Check(controls.DefaultBarStyle == BarStyle.Solid && warnings.Count == 0 && Directory.GetFiles(folder).Length == 0,
            "Missing bar style uses Solid without writing preferences");
        const string legacy = "True,True,0.75,0.48,0.22,0.014,1,0";
        var original = HealthBarLayout.Parse(legacy);
        Check(original.Style == BarStyle.Default && original.Encode() == legacy, "Legacy bars follow the default without a format change");
        int code = 0;
        foreach (var style in new[] { BarStyle.Solid, BarStyle.Trail, BarStyle.Pips, BarStyle.PipsTrail })
        {
            string stored = legacy + ",False,0,False,0.005,0,0,False,0," + ++code;
            Check(HealthBarLayout.Parse(stored).Style == style && HealthBarLayout.Parse(stored).Encode() == stored,
                "Stable saved bar style code " + code);
            DisplaySettings.SaveBarStyle(path, style);
            controls = new SchematicControls();
            DisplaySettings.LoadPreferences(path, controls, warnings.Add);
            original.Style = style;
            Check(controls.DefaultBarStyle == style && warnings.Count == 0 && HealthBarLayout.Parse(original.Encode()).Style == style,
                "Global and per-bar style round trip " + style);
        }
        bool rejected = false;
        try { DisplaySettings.SaveBarStyle(path, BarStyle.Default); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        Check(rejected, "The global style cannot inherit from itself");
        DisplaySettings.SaveGpuRate(path, 15);
        File.WriteAllText(Path.Combine(folder, "bar-style.txt"), "Unexpected");
        DisplaySettings.LoadPreferences(path, controls, warnings.Add);
        Check(warnings.Count == 1 && controls.DefaultBarStyle == BarStyle.Solid && controls.GpuPreviewHz == 15,
            "Damaged style preference falls back independently");

        var layout = new SchematicControls { Category = DisplayFilter.Categories.Substring(4).Replace(' ', ',') };
        const double fraction = 1.2345678901234567e-112;
        foreach (var view in new[] { layout.Appearance.Compact, layout.Appearance.Expanded })
        {
            view.X = view.Y = view.Background = view.ShipOpacity = fraction;
            view.Size = .32123456789012345;
            view.BackgroundHeight = view.BackgroundWidth = .4567890123456789;
        }
        layout.Appearance.Outline = layout.Appearance.Fill = layout.Appearance.Pulse = layout.Appearance.ContextOpacity = fraction;
        foreach (var bar in layout.HealthBars.Bars)
        {
            bar.Mode = BarMode.Segmented;
            bar.Style = BarStyle.PipsTrail;
            bar.AlertPercent = 50;
            bar.SegmentColumns = 100;
            bar.SegmentPercent = true;
            bar.X = bar.Y = bar.Opacity = bar.Gap = fraction;
            bar.Width = .12345678901234567;
            bar.Height = .012345678901234567;
        }
        string text = DisplaySettings.Export(layout);
        controls.DefaultBarStyle = BarStyle.Pips;
        DisplaySettings.Import(text, controls);
        Check(text.Length > 2048 && controls.HealthBars.Encode() == layout.HealthBars.Encode() && controls.DefaultBarStyle == BarStyle.Pips,
            "Full precision styled display imports without replacing the global style");
        DisplaySettings.Save(path, layout);
        controls = new SchematicControls();
        DisplaySettings.Load(path, controls);
        Check(controls.HealthBars.Encode() == layout.HealthBars.Encode(), "Full precision styled display reloads from disk");
        rejected = false;
        string encoded = original.Encode();
        try { HealthBarLayout.Parse(encoded.Substring(0, encoded.LastIndexOf(',') + 1) + "5"); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "Unknown per-bar style rejected");
    }

    private static void VerifyCombatBars(string settingsPath)
    {
        Check(DisplaySettings.LoadCombatBars(settingsPath).Count == 0, "No custom bar looks exist until the combat layout sets one");
        var bars = new System.Collections.Generic.Dictionary<string, HealthBarLayout>
        {
            ["abc123"] = new HealthBarLayout { Enabled = true, Y = .33, X = .4 },
            ["def456"] = new HealthBarLayout { Enabled = false, Y = .5 }
        };
        DisplaySettings.SaveCombatBars(settingsPath, bars);
        var loaded = DisplaySettings.LoadCombatBars(settingsPath);
        Check(loaded.Count == 2 && loaded["abc123"].Y == .33 && loaded["abc123"].X == .4 && loaded["abc123"].Enabled
            && !loaded["def456"].Enabled, "Combat custom bar looks save and load by bar id");
        bars.Remove("abc123");
        DisplaySettings.SaveCombatBars(settingsPath, bars);
        Check(DisplaySettings.LoadCombatBars(settingsPath).Count == 1, "A bar that follows its normal look is dropped from the file");
        string file = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(settingsPath), "combat-bars.txt");
        var cruise = new HealthBarLayout { Mode = BarMode.Segmented, SegmentColumns = 6, SegmentPercent = true };
        var old = new HealthBarLayout { Mode = BarMode.Segmented, X = .7, SegmentPercent = false };
        System.IO.File.WriteAllText(file, "pdc\t" + old.Encode());
        bars = DisplaySettings.LoadCombatBars(settingsPath);
        var combat = bars["pdc"].FollowSegments(cruise);
        Check(combat.SegmentColumns == 6 && !combat.SegmentPercent && combat.X == .7,
            "Legacy combat position inherits wrapping without losing percentage preference");
        combat.OwnColumns = true;
        combat.SegmentColumns = 0;
        combat.OwnPercent = false;
        DisplaySettings.SaveCombatBars(settingsPath, bars);
        combat = DisplaySettings.LoadCombatBars(settingsPath)["pdc"].FollowSegments(cruise);
        Check(combat.RowsFor(12) == 1 && combat.SegmentPercent && cruise.RowsFor(12) == 2,
            "Explicit single combat row survives reload independently of percentages");
        cruise.Style = BarStyle.Trail;
        Check(combat.FollowSegments(cruise).Style == BarStyle.Trail && !combat.OwnStyle,
            "Pre-style combat overrides inherit cruise style");
        bars["pdc"] = combat;
        DisplaySettings.SaveCombatBars(settingsPath, bars);
        Check(DisplaySettings.LoadCombatBars(settingsPath)["pdc"].Style == BarStyle.Default && combat.Style == BarStyle.Trail,
            "Saving a resolved combat position does not freeze or change its inherited style");
        combat.OwnStyle = true;
        combat.Style = BarStyle.Default;
        DisplaySettings.SaveCombatBars(settingsPath, bars);
        combat = DisplaySettings.LoadCombatBars(settingsPath)["pdc"].FollowSegments(cruise);
        Check(combat.OwnStyle && combat.Style == BarStyle.Default && combat.SegmentPercent && combat.RowsFor(12) == 1,
            "Combat can follow the global style independently of cruise and segment settings");
        bars["pdc"].Style = BarStyle.PipsTrail;
        DisplaySettings.SaveCombatBars(settingsPath, bars);
        combat = DisplaySettings.LoadCombatBars(settingsPath)["pdc"].FollowSegments(cruise);
        Check(combat.OwnStyle && combat.Style == BarStyle.PipsTrail && cruise.Style == BarStyle.Trail,
            "Combat can combine pips and trail without changing the cruise style");
        bool rejected = false;
        System.IO.File.WriteAllText(file, "no tab here");
        try { DisplaySettings.LoadCombatBars(settingsPath); }
        catch (System.IO.InvalidDataException) { rejected = true; }
        Check(rejected, "A damaged combat bar file is rejected");
        System.IO.File.Delete(file);
    }

    private static void VerifyViewLooks()
    {
        var screen = new VRageMath.Vector2(1920, 1080);
        var a = new HudAppearance { Rendering = HudAppearance.Textured };
        var compactBefore = HudLayoutGeometry.ShipLayout(screen, a, false);
        var expanded = a.View(true);
        expanded.Y = .5;
        expanded.ResizeShip(.6, true);
        expanded.Background = .2;
        expanded.ShipOpacity = .3;
        expanded.X = .1;
        var compactAfter = HudLayoutGeometry.ShipLayout(screen, a, false);
        Check(compactBefore.Model.Equals(compactAfter.Model) && compactBefore.Background.Equals(compactAfter.Background)
            && a.X == .98 && a.Y == .12 && a.Size == .32 && a.Background == .75 && a.ShipOpacity == .7
            && a.BackgroundWidth == .32, "Editing the expanded view leaves compact untouched");
        var expandedBefore = HudLayoutGeometry.ShipLayout(screen, a, true);
        a.Y = .9;
        a.Size = .2;
        a.Background = .4;
        a.ShipOpacity = .9;
        HudLayoutGeometry.MoveShip(screen, a, false, new VRageMath.Vector2(300, 700));
        var expandedAfter = HudLayoutGeometry.ShipLayout(screen, a, true);
        Check(expandedBefore.Model.Equals(expandedAfter.Model) && expanded.Y == .5 && expanded.Size == .6 && expanded.Background == .2
            && expanded.ShipOpacity == .3 && expanded.X == .1, "Editing the compact view leaves expanded untouched");
        double compactX = a.X, compactY = a.Y;
        HudLayoutGeometry.MoveShip(screen, a, true, new VRageMath.Vector2(200, 100));
        Check(a.X == compactX && a.Y == compactY && expanded.Y != .5 && expanded.X != .1, "Dragging moves only the view being dragged");

        var loaded = HudAppearance.Parse(a.Encode());
        Check(loaded.Compact.Y == a.Compact.Y && loaded.Expanded.Y == a.Expanded.Y && loaded.Expanded.Size == a.Expanded.Size
            && loaded.Expanded.Background == .2 && loaded.Expanded.ShipOpacity == .3 && loaded.Compact.ShipOpacity == .9
            && loaded.Expanded.BackgroundWidth == a.Expanded.BackgroundWidth && loaded.Expanded.BackgroundHeight == a.Expanded.BackgroundHeight
            && loaded.Expanded.X == a.Expanded.X && loaded.Compact.X == a.Compact.X, "Both views save and load their own values");
        loaded.Expanded.ResizeShip(.65, true);
        Check(loaded.Encode() != a.Encode() && loaded.Compact.Size == .2, "Resizing one loaded view leaves the other alone");

        // A layout saved before the views were separated gives both views the same look.
        var old = new HudAppearance { X = .4, Y = .3, Size = .5, Background = .6, ShipOpacity = .45, ExpandedX = .7, BackgroundWidth = .5, BackgroundHeight = .4 };
        string[] fields = old.Encode().Split(';');
        var legacy = HudAppearance.Parse(string.Join(";", fields, 0, 21));
        Check(legacy.Expanded.Y == .3 && legacy.Expanded.Size == .5 && legacy.Expanded.Background == .6 && legacy.Expanded.ShipOpacity == .45
            && legacy.Expanded.BackgroundWidth == .5 && legacy.Expanded.BackgroundHeight == .4 && legacy.Expanded.X == .7 && legacy.Compact.X == .4,
            "A layout saved before the split loads with both views matching, keeping each horizontal position");
        var shortLegacy = HudAppearance.Parse(string.Join(";", fields, 0, 16));
        Check(shortLegacy.Expanded.Y == .3 && shortLegacy.Expanded.Size == .5 && shortLegacy.Expanded.Background == .6,
            "Older layouts without background fields also match in both views");
        legacy.Expanded.Y = .8;
        Check(legacy.Compact.Y == .3, "Editing one view of a migrated layout leaves the other as it was");
        var copy = legacy.Compact.Copy();
        copy.Y = .01;
        Check(legacy.Compact.Y == .3, "A copied look is independent");

        foreach (int index in new[] { 21, 22, 23, 24, 25, 26, 27, 28 })
        foreach (string bad in new[] { "NaN", "-1", "9", "x" })
        {
            string[] broken = a.Encode().Split(';');
            broken[index] = bad;
            bool rejected = false;
            try { HudAppearance.Parse(string.Join(";", broken)); }
            catch (System.IO.InvalidDataException) { rejected = true; }
            Check(rejected, "An invalid expanded value at field " + index + " is rejected");
        }

        var controls = new SchematicControls { Appearance = a };
        var imported = new SchematicControls();
        DisplaySettings.Import(DisplaySettings.Export(controls), imported);
        Check(imported.Appearance.Expanded.Y == a.Expanded.Y && imported.Appearance.Compact.Y == a.Compact.Y
            && imported.Appearance.Expanded.ShipOpacity == .3, "Copy and paste layouts carry both views");
    }

    private static void CheckDisplaySources(string folder)
    {
        string defaultsPath = Path.Combine(folder, "defaults.txt");
        string shipPath = Path.Combine(folder, "display-ship.txt");
        var defaults = new SchematicControls();
        var defaultPower = defaults.HealthBars.Bars[2];
        defaultPower.Enabled = true;
        defaultPower.X = .999;
        defaultPower.Y = .57;
        defaultPower.Width = .28;
        defaultPower.Height = .02;
        defaultPower.PowerMask = 3;
        DisplaySettings.Save(defaultsPath, defaults);

        var savedShip = new SchematicControls();
        savedShip.HealthBars.Bars[2].Enabled = true;
        savedShip.HealthBars.Bars[2].X = .75;
        DisplaySettings.Save(shipPath, savedShip);
        string savedShipFile = File.ReadAllText(shipPath);

        var current = new SchematicControls();
        DisplaySettings.Load(defaultsPath, current);
        current.Station = true;
        DisplaySettings.LoadShipLayout(defaultsPath, shipPath, current);
        Check(DisplaySettings.UsesShipLayout(shipPath) && current.HealthBars.Bars[2].X == .75,
            "An existing ship setup still loads over the default by default");

        DisplaySettings.SelectShipLayout(defaultsPath, shipPath, current, false);
        Check(!DisplaySettings.UsesShipLayout(shipPath) && current.HealthBars.Bars[2].X == .999,
            "Using the default for this ship restores the intended Power bar position");
        Check(File.ReadAllText(shipPath) == savedShipFile,
            "Using the default leaves the saved ship setup available");

        var reconnected = new SchematicControls();
        DisplaySettings.Load(defaultsPath, reconnected);
        reconnected.Station = true;
        DisplaySettings.LoadShipLayout(defaultsPath, shipPath, reconnected);
        Check(reconnected.HealthBars.Bars[2].X == .999 && reconnected.Station,
            "Reconnecting honors the default selection and retains station mode");

        File.WriteAllText(shipPath, "invalid display");
        string before = DisplaySettings.Export(reconnected);
        bool rejected = false;
        try
        {
            DisplaySettings.SelectShipLayout(defaultsPath, shipPath, reconnected, true);
        }
        catch (InvalidDataException)
        {
            rejected = true;
        }
        Check(rejected && !DisplaySettings.UsesShipLayout(shipPath) && DisplaySettings.Export(reconnected) == before,
            "An invalid saved ship setup cannot switch the active layout or reconnect source");

        File.WriteAllText(shipPath, savedShipFile);
        DisplaySettings.SelectShipLayout(defaultsPath, shipPath, reconnected, true);
        Check(DisplaySettings.UsesShipLayout(shipPath) && reconnected.HealthBars.Bars[2].X == .75,
            "Selecting the saved ship setup restores its bar and reconnect preference");

        reconnected.Language = "es";
        reconnected.AutoAssociate = false;
        DisplaySettings.SavePreferences(defaultsPath, reconnected);
        var preferences = new SchematicControls();
        DisplaySettings.Load(defaultsPath, preferences);
        Check(preferences.Language == "es" && !preferences.AutoAssociate
            && preferences.HealthBars.Encode() == defaults.HealthBars.Encode(),
            "Saving preferences while a ship setup is active keeps the default bar positions, sizes, and sections");
        preferences.Station = true;
        DisplaySettings.LoadShipLayout(defaultsPath, shipPath, preferences);
        Check(preferences.HealthBars.Bars[2].X == .75 && preferences.Language == "es"
            && !preferences.AutoAssociate && preferences.Station,
            "Loading the saved ship layout preserves global preferences and station mode");

        DisplaySettings.SelectShipLayout(defaultsPath, shipPath, preferences, false);
        preferences.HealthBars.Bars[2].X = .9;
        DisplaySettings.Save(shipPath, preferences);
        DisplaySettings.EnableShipLayout(shipPath);
        var nextGrid = new SchematicControls();
        DisplaySettings.Load(defaultsPath, nextGrid);
        DisplaySettings.LoadShipLayout(defaultsPath, shipPath, nextGrid);
        Check(DisplaySettings.UsesShipLayout(shipPath) && nextGrid.HealthBars.Bars[2].X == .9,
            "Saving and enabling a ship layout replaces its earlier default selection");

        string missingShipPath = Path.Combine(folder, "display-absent.txt");
        nextGrid.HealthBars.Bars[2].X = .8;
        DisplaySettings.LoadShipLayout(defaultsPath, missingShipPath, nextGrid);
        Check(nextGrid.HealthBars.Bars[2].X == .8 && !DisplaySettings.UsesShipLayout(missingShipPath),
            "Attaching a ship without a saved layout preserves unsaved adjustments");
        nextGrid.Station = true;
        DisplaySettings.SelectShipLayout(Path.Combine(folder, "absent-default.txt"), missingShipPath, nextGrid, false);
        Check(nextGrid.HealthBars.Bars[2].X == .75 && nextGrid.Language == "es"
            && !nextGrid.AutoAssociate && nextGrid.Station,
            "Selecting defaults with no file restores built-in placement and preserves preferences");

        var renderer = new SchematicControls();
        DisplaySettings.Load(defaultsPath, renderer);
        DisplaySettings.LoadTexturedShipRenderer(defaultsPath, renderer);
        Check(renderer.UseGpuTexturedShip && renderer.Appearance.Rendering == defaults.Appearance.Rendering,
            "A saved display without a renderer preference defaults Textured Ship to GPU and retains its display mode");
        string defaultLayout = File.ReadAllText(defaultsPath);
        var combat = new SchematicControls();
        combat.Expanded = true;
        combat.HealthBars.Bars[0].X = .27;
        var alternate = DisplaySettings.SaveCombatLayout(defaultsPath, combat);
        combat.HealthBars.Bars[0].X = .8;
        Check(alternate.HealthBars.Bars[0].X == .27 && DisplaySettings.LoadCombatLayout(defaultsPath).Expanded,
            "Combat snapshot is independent of current layout");
        DisplaySettings.SaveCombat(defaultsPath, combat, 60, true, true);
        var restarted = new SchematicControls();
        DisplaySettings.LoadCombat(defaultsPath, restarted);
        Check(restarted.CombatSeconds == 60 && restarted.CriticalAlerts && restarted.UseCombatLayout, "Combat preferences survive restart");
        string preference = Path.Combine(Path.GetDirectoryName(defaultsPath), "combat.txt");
        foreach (bool expand in new[] { true, false })
        foreach (bool layout in new[] { true, false })
        {
            string old = $"60,True,{layout},{expand},12";
            File.WriteAllText(preference, old);
            var migrated = new SchematicControls();
            DisplaySettings.LoadCombat(defaultsPath, migrated);
            Check(migrated.CombatHud == (layout || expand) && migrated.ExpandInCombat == expand
                && migrated.UseCombatLayout == layout && migrated.CriticalAlerts && migrated.CombatSeconds == 60
                && migrated.CombatTriggers == (CombatTrigger.Weapons | CombatTrigger.Turrets)
                && File.ReadAllText(preference) == old, "Preserve 0.29.7 preferences without writing on load");
        }
        File.WriteAllText(preference, "30,False,True,False,63,True");
        var detection = new SchematicControls();
        DisplaySettings.LoadCombat(defaultsPath, detection);
        Check(detection.CombatHud && !detection.IncludeNeutrals && !detection.CountsAsThreat(false, true, false)
            && detection.CountsAsThreat(true, false, false), "Older settings retain hostile-only detection");
        DisplaySettings.SaveCombat(defaultsPath, detection, 30, false, neutrals: true);
        detection = new SchematicControls();
        DisplaySettings.LoadCombat(defaultsPath, detection);
        Check(detection.CountsAsThreat(false, true, false) && !detection.CountsAsThreat(false, false, false)
            && !detection.CountsAsThreat(false, true, true) && !detection.CountsAsThreat(false, false, true),
            "Neutral opt-in persists and excludes ownerless and friendly grids");
        var normalBar = new CustomHealthBar();
        var inherited = new CustomHealthBar();
        inherited.InheritLayout(normalBar.Layout);
        normalBar.Layout.X = .42;
        Check(inherited.FollowsCruise && inherited.Layout.X != .42, "Cruise edits do not create combat overrides");
        inherited.InheritLayout(normalBar.Layout);
        inherited.Layout.X = .23;
        Check(!inherited.FollowsCruise && normalBar.Layout.X == .42, "Combat edits are independent");
        inherited.Layout.X = .42;
        Check(inherited.FollowsCruise && !normalBar.FollowsCruise, "Undo restores inheritance without affecting explicit layouts");
        foreach (string unsupported in new[] { "0,True", "60,False", "60,False,True", "15,True,False,True,16", "15,True,False,True,64,True", "15,True,False,True,3,maybe" })
        {
            File.WriteAllText(preference, unsupported);
            var ignored = new SchematicControls();
            DisplaySettings.LoadCombat(defaultsPath, ignored);
            Check(!ignored.CombatHud && !ignored.ExpandInCombat && ignored.UseCombatLayout && ignored.CombatSeconds == 30
                && !ignored.ExpandedForFlight(true), "Unsupported combat files never turn combat HUD changes on: " + unsupported);
        }
        File.Delete(preference);
        var fresh = new SchematicControls();
        DisplaySettings.LoadCombat(defaultsPath, fresh);
        Check(!fresh.CombatHud && !fresh.ExpandInCombat && fresh.UseCombatLayout && fresh.CombatSeconds == 30,
            "A profile with no combat file starts with the combat HUD and expansion off");
        DisplaySettings.SaveCombat(defaultsPath, fresh, 120, false, true, false, CombatTrigger.Weapons, hud: true);
        var reloaded = new SchematicControls();
        DisplaySettings.LoadCombat(defaultsPath, reloaded);
        Check(reloaded.CombatHud && reloaded.UseCombatLayout && !reloaded.ExpandedForFlight(true) && reloaded.CombatSeconds == 120
            && reloaded.CombatTriggers == CombatTrigger.Weapons, "Switching layouts need not expand the schematic");
        DisplaySettings.SaveCombat(defaultsPath, fresh, 60, true, hud: false);
        Check(!fresh.CombatHud && fresh.UseCombatLayout, "The master switch can be saved off with its options kept");
        DisplaySettings.SaveCombat(defaultsPath, fresh, 30, true);
        Check(!fresh.CombatHud, "Other combat changes never switch the HUD back on");
        DisplaySettings.SaveCombat(defaultsPath, fresh, 30, true, expand: true);
        Check(!fresh.CombatHud && fresh.ExpandInCombat, "Changing an action does not opt into combat");
        DisplaySettings.SaveCombat(defaultsPath, fresh, 30, true, hud: true);
        reloaded = new SchematicControls();
        DisplaySettings.LoadCombat(defaultsPath, reloaded);
        Check(reloaded.CombatHud && reloaded.ExpandInCombat && reloaded.CombatSeconds == 30, "Combat preferences survive restart");
        File.Delete(preference);
        // Arrange HUD edits the combat layout directly, without touching the live HUD.
        var live = new SchematicControls();
        live.Appearance.X = .31;
        live.HealthBars.Bars[0].X = .52;
        var arranged = HudAppearance.Parse(live.Appearance.Encode());
        arranged.X = .66;
        var arrangedBars = HealthBarSettings.Parse(live.HealthBars.Encode());
        arrangedBars.Bars[0].X = .12;
        var savedCombat = DisplaySettings.SaveCombatArrangement(defaultsPath, live, arranged, arrangedBars, false);
        var storedCombat = DisplaySettings.LoadCombatLayout(defaultsPath);
        Check(savedCombat.Appearance.X == .66 && storedCombat.Appearance.X == .66 && storedCombat.HealthBars.Bars[0].X == .12
            && !storedCombat.SchematicVisible, "The arranged combat layout is saved");
        Check(live.Appearance.X == .31 && live.HealthBars.Bars[0].X == .52 && live.SchematicVisible,
            "Arranging the combat layout leaves the cruise HUD alone");
        arranged.X = .2;
        Check(storedCombat.Appearance.X == .66 && savedCombat.Appearance.X == .66, "The saved combat layout does not share editable settings");
        Check(!DisplaySettings.LoadPdcWarning(defaultsPath), "The PDC warning is opt-in");
        DisplaySettings.SavePdcWarning(defaultsPath, true);
        Check(DisplaySettings.LoadPdcWarning(defaultsPath), "The PDC warning preference survives restart");
        DisplaySettings.SavePdcWarning(defaultsPath, false);
        Check(!DisplaySettings.LoadPdcWarning(defaultsPath), "The PDC warning can be turned back off");
        Check(!DisplaySettings.LoadGpuWireframe(defaultsPath), "GPU wireframe is opt-in");
        DisplaySettings.SaveGpuWireframe(defaultsPath, true);
        restarted.GpuWireframe = DisplaySettings.LoadGpuWireframe(defaultsPath);
        Check(restarted.GpuWireframe, "GPU wireframe preference survives restart");
        DisplaySettings.SaveGpuWireframe(defaultsPath, false);
        restarted.GpuWireframe = DisplaySettings.LoadGpuWireframe(defaultsPath);
        Check(!restarted.GpuWireframe, "GPU wireframe can be turned off again");
        var overrides = new SchematicControls { SystemStyles = "14" + DisplayFilter.DefaultStyles.Substring(2) };
        var imported = new SchematicControls();
        DisplaySettings.Import(DisplaySettings.Export(overrides), imported);
        Check(imported.SystemStyles == overrides.SystemStyles, "Explicit wireframe category survives sharing");
        Check(DisplaySettings.LoadGpuRate(defaultsPath) == 30, "Original preview rate by default");
        DisplaySettings.SaveGpuRate(defaultsPath, 15);
        Check(DisplaySettings.LoadGpuRate(defaultsPath) == 15, "Local GPU limit round trips");
        DisplaySettings.SaveTexturedShipRenderer(defaultsPath, true);
        DisplaySettings.LoadTexturedShipRenderer(defaultsPath, renderer);
        Check(renderer.UseGpuTexturedShip && File.ReadAllText(defaultsPath) == defaultLayout,
            "GPU preference reloads without changing the default layout file");

        DisplaySettings.LoadShipLayout(defaultsPath, shipPath, renderer);
        DisplaySettings.Import(DisplaySettings.Export(defaults), renderer);
        DisplaySettings.Reset(renderer);
        Check(renderer.UseGpuTexturedShip,
            "Ship layouts, shared layouts, and display reset keep the global renderer preference");

        DisplaySettings.SaveTexturedShipRenderer(defaultsPath, false);
        renderer = new SchematicControls();
        DisplaySettings.Load(defaultsPath, renderer);
        DisplaySettings.LoadTexturedShipRenderer(defaultsPath, renderer);
        Check(!renderer.UseGpuTexturedShip, "An explicit CPU preference overrides the GPU default on restart");
        DisplaySettings.LoadShipLayout(defaultsPath, shipPath, renderer);
        DisplaySettings.Import(DisplaySettings.Export(defaults), renderer);
        DisplaySettings.Reset(renderer);
        Check(!renderer.UseGpuTexturedShip, "Ship layouts, shared layouts, and display reset keep a saved CPU preference");
    }
}
