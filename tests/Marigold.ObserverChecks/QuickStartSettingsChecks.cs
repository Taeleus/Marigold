using System;
using System.IO;
using Marigold;

internal static class QuickStartSettingsChecks
{
    private static int checks;

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }

    public static void Run()
    {
        var controls = new SchematicControls();
        bool send = true;
        Check(controls.TryHandle("/mg quickstart", ref send, out _) && !send
            && controls.ReferenceAction == "quickstart", "Quick start stays local");
        controls.Execute("/marigold QuickStart unexpected");
        Check(controls.ReferenceAction == null, "Unexpected arguments cannot apply a preset");
        foreach (string key in new[] { "Quick start", "Ship only", "Weak GPU (CPU)", "Review changes", "Edit choices", "Skip", "Unbound" })
            Check(UiText.Get("es", key) != key, "Spanish setup label " + key);

        string root = Path.GetFullPath(Path.Combine(".cache", "Setup-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        try
        {
            for (int i = 0; i < 16; i++)
            {
                var choice = new QuickStartPreset
                {
                    Bars = (i & 1) != 0 ? QuickStartBars.Cruise : QuickStartBars.None,
                    UseGpu = (i & 2) != 0, Combat = (i & 4) != 0, Sounds = (i & 8) != 0
                };
                CheckPreset(Path.Combine(root, i.ToString(), "display.txt"), choice);
            }
            CheckReapply(Path.Combine(root, "existing", "display.txt"));
            CheckRollback(Path.Combine(root, "failure"));
        }
        finally
        {
            Directory.Delete(root, true);
        }
        Console.WriteLine("PASS: " + checks + " quick start mapping, persistence and rollback checks.");
    }

    private static void CheckPreset(string path, QuickStartPreset choice)
    {
        var live = new SchematicControls { Visible = false, SchematicVisible = false };
        var combat = DisplaySettings.ApplyQuickStart(path, choice, live, false, null);
        var loaded = new SchematicControls();
        DisplaySettings.Load(path, loaded);
        var savedCombat = DisplaySettings.LoadPreferences(path, loaded, error => throw new Exception(error));
        bool bars = choice.Bars == QuickStartBars.Cruise;
        foreach (var state in new[] { live, loaded })
        {
            Check(state.Visible && state.SchematicVisible && state.Appearance.Rendering == HudAppearance.Textured
                && state.UseGpuTexturedShip == choice.UseGpu, "Renderer applies to a visible model");
            var systems = state.HealthBars.Bars;
            Check(systems[0].Enabled == bars && systems[3].Enabled == bars
                && (!bars || (systems[0].Mode == BarMode.Combined && systems[0].Visibility == BarVisibility.Always
                && systems[3].Visibility == BarVisibility.RecentFault)), "Cruise system bars");
            Check(state.CombatHud == choice.Combat && (!choice.Combat || state.UseCombatLayout), "Combat opt-in");
            bool sound = choice.Combat && choice.Sounds;
            Check(state.Sounds.Enemy == sound && state.Sounds.Torpedo == sound
                && state.Sounds.EnemyCue == 1 && state.Sounds.TorpedoCue == 3, "Optional default cues need combat");
        }
        Check((combat != null) == choice.Combat && (savedCombat != null) == choice.Combat, "Create a combat layout only on request");
        if (choice.Combat)
            Check(!ReferenceEquals(live.HealthBars, combat.HealthBars)
                && savedCombat.HealthBars.Bars[3].Enabled == bars
                && savedCombat.HealthBars.Bars[3].Visibility == BarVisibility.Always
                && savedCombat.Appearance.Rendering == HudAppearance.Textured, "Independent combat layout and thruster visibility");
    }

    private static void CheckReapply(string path)
    {
        var defaults = new SchematicControls { Language = "es", Zoom = 1.3, AutoAssociate = false };
        defaults.HealthBars.Bars[1].Enabled = true;
        defaults.HealthBars.Bars[1].X = .23;
        DisplaySettings.Save(path, defaults);
        var combat = DisplaySettings.SaveCombatLayout(path, new SchematicControls { Zoom = 2 });
        var ship = new SchematicControls { Zoom = .5, CombatSeconds = 60, IncludeNeutrals = true,
            CombatTriggers = CombatTrigger.Damage, CriticalAlerts = true, ExpandInCombat = true };
        ship.Sounds.EnemyCue = 4;
        string original = DisplaySettings.Export(ship);
        var choice = new QuickStartPreset { Combat = true, Bars = QuickStartBars.Keep };
        Check(ReferenceEquals(combat, DisplaySettings.ApplyQuickStart(path, choice, ship, true, combat))
            && DisplaySettings.LoadCombatLayout(path).Zoom == 2, "Existing combat arrangement survives setup");
        Check(DisplaySettings.Export(ship) == original, "Ship layout unchanged");
        var loaded = new SchematicControls();
        DisplaySettings.Load(path, loaded);
        DisplaySettings.LoadPreferences(path, loaded, error => throw new Exception(error));
        Check(loaded.Language == "es" && loaded.Zoom == 1.3 && !loaded.AutoAssociate
            && loaded.HealthBars.Encode() == defaults.HealthBars.Encode(), "Default display stays separate from the ship");
        Check(loaded.CombatSeconds == 60 && loaded.IncludeNeutrals && loaded.CombatTriggers == CombatTrigger.Damage
            && loaded.ExpandInCombat && loaded.CriticalAlerts && loaded.Sounds.EnemyCue == 4, "Keep advanced combat preferences");
        DisplaySettings.ApplyQuickStart(path, new QuickStartPreset(), loaded, false, combat);
        Check(!loaded.CombatHud && !loaded.HealthBars.Bars[1].Enabled && loaded.HealthBars.Bars[1].X == .23
            && DisplaySettings.LoadCombatLayout(path).Zoom == 2, "Ship only hides bars without erasing positions or combat layout");
    }

    private static void CheckRollback(string root)
    {
        string path = Path.Combine(root, "display.txt");
        var live = new SchematicControls { UseGpuTexturedShip = false };
        DisplaySettings.Save(path, live);
        DisplaySettings.SaveTexturedShipRenderer(path, false);
        Directory.CreateDirectory(Path.Combine(root, "combat.txt"));
        bool failed = false;
        try
        {
            DisplaySettings.ApplyQuickStart(path, new QuickStartPreset { Combat = true, Sounds = true }, live, false, null);
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { failed = true; }
        Check(failed && !live.UseGpuTexturedShip && !live.CombatHud && !live.Sounds.Any
            && live.Appearance.Rendering == HudAppearance.HdWireframe, "Failed save keeps live settings");
        Check(File.ReadAllText(path) == DisplaySettings.Export(live)
            && File.ReadAllText(Path.Combine(root, "textured-renderer.txt")) == "CPU"
            && Directory.GetFiles(root).Length == 2, "Failed save restores original files and removes new settings");
    }
}
