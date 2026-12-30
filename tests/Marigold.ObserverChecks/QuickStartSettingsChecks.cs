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
        foreach (string key in new[] { "Quick start", "Ship only", "Weak GPU (CPU)", "Review changes", "Edit choices", "Skip", "Unbound",
            "Default damage trail", "Default damage trail on. Bars with their own setting keep it.",
            "Default damage trail off. Bars with their own setting keep it." })
            Check(UiText.Get("es", key) != key, "Spanish setup label " + key);

        string root = Path.GetFullPath(Path.Combine(".cache", "Setup-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        try
        {
            CheckRecommendations(Path.Combine(root, "setup", "display.txt"));
            for (int i = 0; i < 32; i++)
            {
                var choice = new QuickStartPreset
                {
                    Bars = (i & 1) != 0 ? QuickStartBars.Cruise : QuickStartBars.None,
                    UseGpu = (i & 2) != 0, Combat = (i & 4) != 0, Sounds = (i & 8) != 0,
                    DamageTrail = (i & 16) != 0
                };
                CheckPreset(Path.Combine(root, i.ToString(), "display.txt"), choice);
            }
            CheckReapply(Path.Combine(root, "existing", "display.txt"));
            CheckRollback(Path.Combine(root, "failure"), false);
            CheckRollback(Path.Combine(root, "existing-failure"), true);
        }
        finally
        {
            Directory.Delete(root, true);
        }
        Console.WriteLine("PASS: " + checks + " quick start mapping, persistence and rollback checks.");
    }

    private static void CheckRecommendations(string path)
    {
        var live = new SchematicControls();
        var draft = QuickStartPreset.Suggest(live, false);
        Check(draft.DamageTrail && draft.Bars == QuickStartBars.Cruise && draft.UseGpu
            && !draft.Combat && !draft.Sounds, "First setup recommends a visible trail with no combat opt-in");
        Check(live.DefaultBarStyle == BarStyle.Solid && !File.Exists(path)
            && !live.HealthBars.Bars[0].Enabled, "Opening setup alone changes nothing");
        DisplaySettings.ApplyQuickStart(path, draft, live, false, null);
        Check(BarEffects.TrailEnabled(live.HealthBars.Bars[0], live.DefaultBarStyle)
            && live.HealthBars.Bars[0].Enabled, "Fresh Apply enables the trail on Overall");

        live.HealthBars.Bars[0].Style = BarStyle.Solid;
        live.HealthBars.Bars[0].X = .2;
        DisplaySettings.Save(path, live);
        DisplaySettings.SaveBarStyle(path, BarStyle.Solid);
        DisplaySettings.SaveTexturedShipRenderer(path, false);
        DisplaySettings.SaveCombat(path, live, 15, false, useLayout: false, expand: true, hud: true);
        var cues = new CombatSoundSettings { Enemy = true, EnemyCue = 5, TorpedoCue = 4 };
        DisplaySettings.SaveCombatSounds(path, cues);
        DisplaySettings.LoadPreferences(path, live, error => throw new Exception(error));
        draft = QuickStartPreset.Suggest(live, true);
        Check(draft.Bars == QuickStartBars.Keep && draft.DamageTrail && !draft.UseGpu && draft.Combat
            && draft.Sounds && live.DefaultBarStyle == BarStyle.Solid, "Repeat setup recommends a trail without applying it");
        Check(DisplaySettings.ApplyQuickStart(path, draft, live, false, null) == null,
            "Expansion-only HUD needs no combat layout");
        var loaded = new SchematicControls();
        DisplaySettings.Load(path, loaded);
        Check(DisplaySettings.LoadPreferences(path, loaded, error => throw new Exception(error)) == null,
            "Repeat setup does not create a combat layout on disk");
        foreach (var state in new[] { live, loaded })
        {
            Check(state.DefaultBarStyle == BarStyle.Trail && !state.UseGpuTexturedShip
                && state.HealthBars.Bars[0].X == .2 && !BarEffects.TrailEnabled(state.HealthBars.Bars[0], state.DefaultBarStyle),
                "Apply changes only the trail default, respecting bar overrides and CPU preference");
            Check(state.Sounds.Encode() == cues.Encode() && state.CombatHud && state.ExpandInCombat
                && !state.UseCombatLayout && state.CombatSeconds == 15, "Keep one enabled alert, cue IDs and combat actions");
        }
        draft.Combat = false;
        Check(draft.ResolveSounds(cues).Encode() == cues.Encode(), "The master switch mutes without forgetting cues");
        draft.Combat = true;
        draft.Sounds = false;
        var silent = draft.ResolveSounds(cues);
        Check(!silent.Any && silent.EnemyCue == 5 && silent.TorpedoCue == 4, "Disabling alerts preserves cue IDs");
        draft.Sounds = true;
        var both = draft.ResolveSounds(silent);
        Check(both.Enemy && both.Torpedo && both.EnemyCue == 5 && both.TorpedoCue == 4, "Re-enabling alerts respects custom cue IDs");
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
            Check(state.DefaultBarStyle == (choice.DamageTrail ? BarStyle.Trail : BarStyle.Solid),
                "Apply and reload respect the trail checkbox");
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
        DisplaySettings.SaveCombatSounds(path, ship.Sounds);
        string original = DisplaySettings.Export(ship);
        var choice = new QuickStartPreset { Combat = true, Bars = QuickStartBars.Keep };
        Check(ReferenceEquals(combat, DisplaySettings.ApplyQuickStart(path, choice, ship, true, combat))
            && DisplaySettings.LoadCombatLayout(path).Zoom == 2, "Existing combat arrangement survives setup");
        Check(DisplaySettings.Export(ship) == original && ship.DefaultBarStyle == BarStyle.Trail,
            "The trail default applies even when a saved ship layout is active without editing that layout");
        var loaded = new SchematicControls();
        DisplaySettings.Load(path, loaded);
        DisplaySettings.LoadPreferences(path, loaded, error => throw new Exception(error));
        Check(loaded.Language == "es" && loaded.Zoom == 1.3 && !loaded.AutoAssociate
            && loaded.HealthBars.Encode() == defaults.HealthBars.Encode(), "Default display stays separate from the ship");
        Check(loaded.CombatSeconds == 60 && loaded.IncludeNeutrals && loaded.CombatTriggers == CombatTrigger.Damage
            && loaded.ExpandInCombat && loaded.CriticalAlerts && loaded.Sounds.EnemyCue == 4, "Keep advanced combat preferences");
        DisplaySettings.ApplyQuickStart(path, new QuickStartPreset { Bars = QuickStartBars.None }, loaded, false, combat);
        Check(!loaded.CombatHud && !loaded.HealthBars.Bars[1].Enabled && loaded.HealthBars.Bars[1].X == .23
            && DisplaySettings.LoadCombatLayout(path).Zoom == 2, "Ship only hides bars without erasing positions or combat layout");
    }

    private static void CheckRollback(string root, bool existing)
    {
        string path = Path.Combine(root, "display.txt");
        var live = new SchematicControls { UseGpuTexturedShip = false };
        DisplaySettings.Save(path, live);
        DisplaySettings.SaveTexturedShipRenderer(path, false);
        if (existing) DisplaySettings.SaveBarStyle(path, live.DefaultBarStyle = BarStyle.Pips);
        Directory.CreateDirectory(Path.Combine(root, "combat.txt"));
        bool failed = false;
        try
        {
            DisplaySettings.ApplyQuickStart(path, new QuickStartPreset { Combat = true, Sounds = true }, live, false, null);
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { failed = true; }
        Check(failed && !live.UseGpuTexturedShip && !live.CombatHud && !live.Sounds.Any
            && live.DefaultBarStyle == (existing ? BarStyle.Pips : BarStyle.Solid)
            && live.Appearance.Rendering == HudAppearance.HdWireframe, "Failed save keeps live settings");
        Check(File.ReadAllText(path) == DisplaySettings.Export(live)
            && File.ReadAllText(Path.Combine(root, "textured-renderer.txt")) == "CPU"
            && (!existing || File.ReadAllText(Path.Combine(root, "bar-style.txt")) == "Pips")
            && Directory.GetFiles(root).Length == (existing ? 3 : 2), "Failed save restores original files and removes new settings");
    }
}
