using System;
using System.IO;
using System.Linq;
using Marigold;

internal static partial class CustomHealthBarChecks
{
    private static void VerifyStabilization(string root)
    {
        Directory.CreateDirectory(root);
        VerifyCooldown();
        VerifyContinuousSamples();
        VerifyShipArchives(Path.Combine(root, "archive-test"));
        VerifyBackupRouting(Path.Combine(root, "routing"));
        VerifyFormatSix(Path.Combine(root, "upgrade"));

        var workshop = Directory.CreateDirectory(Path.Combine(root, "workshop")).FullName;
        for (int i = 0; i < 2001; i++)
            Directory.CreateDirectory(Path.Combine(workshop, "mod", i.ToString()));
        var ship = Directory.CreateDirectory(Path.Combine(workshop, "ship")).FullName;
        File.WriteAllText(Path.Combine(ship, "bp.sbc"), "<Definitions/>");
        var listing = BlueprintCatalog.Scan(workshop);
        Check(listing.Paths.Length == 1 && listing.Partial, "Workshop roots win over nested mod folders");
        Check(BlueprintCatalog.Merge(new[] { listing }, "absent").Partial, "Empty search still reports truncation");
        Check(!BlueprintCatalog.Scan(ship).Partial, "Complete search has no truncation warning");
        string nested = Directory.CreateDirectory(Path.Combine(workshop, "mod", "2000", "nested")).FullName;
        File.WriteAllText(Path.Combine(nested, "bp.sbc"), "<Definitions/>");
        var expanded = BlueprintCatalog.Scan(workshop, workshop: true);
        Check(!expanded.Partial && expanded.Paths.Length == 2, "Workshop searches beyond the old 2000-folder cap");
        Check(UiText.Get("es", "Partial results – some folders or files were skipped").StartsWith("Resultados parciales"),
            "Persistent partial results heading is translated");

        string layout = DisplaySettings.NamedLayoutPath(root, "hauler");
        Directory.CreateDirectory(Path.GetDirectoryName(layout));
        File.WriteAllText(layout, "original");
        DisplaySettings.ChangeNamedLayout(root, "hauler", "Hauler", false);
        Check(DisplaySettings.SavedLayoutNames(root).Single() == "Hauler"
            && File.ReadAllText(DisplaySettings.NamedLayoutPath(root, "Hauler")) == "original", "Case-only rename");
        Reject(() => DisplaySettings.ChangeNamedLayout(root, "Hauler", "hauler", true), "Reject case-only duplicate");

        foreach (var target in new[] { "Missing", "different" })
        {
            try
            {
                DisplaySettings.ChangeNamedLayout(root, "missing", target, false);
                throw new Exception("Missing layout was renamed");
            }
            catch (InvalidOperationException e)
            {
                Check(e.Message == "Saved layout not found." && UiText.Get("es", e.Message) != e.Message,
                    "Missing layout reports a translated message without a path");
            }
        }

        string[] keys = { "F6" }, next = { "F7" };
        Check(!KeyNames.TrySave(Path.Combine(root, "presets", "Hauler.txt", "keys"), keys, next, out string error)
            && !string.IsNullOrEmpty(error) && keys[0] == "F6", "Failed shortcut write preserves binding");
        Check(KeyNames.TrySave(Path.Combine(root, "keys"), keys, next, out _) && keys[0] == "F7", "Retry shortcut");

        string display = Path.Combine(root, "display.txt");
        var settings = new SchematicControls();
        File.WriteAllText(Path.Combine(root, "textured-renderer.txt"), "invalid");
        DisplaySettings.SaveGpuRate(display, 15);
        DisplaySettings.SaveGpuWireframe(display, true);
        DisplaySettings.SaveCombat(display, settings, 60, true, true);
        DisplaySettings.SaveCombatLayout(display, settings);
        var loaded = new SchematicControls();
        int errors = 0;
        var combat = DisplaySettings.LoadPreferences(display, loaded, _ => errors++);
        Check(errors == 1 && loaded.GpuPreviewHz == 15 && loaded.GpuWireframe
            && loaded.CombatSeconds == 60 && loaded.CriticalAlerts && combat != null, "Independent preferences");

        foreach (string key in new[] { "Healthy", "Zoom -", "Zoom +", "Block or terminal group", "Load or capture a profile first." })
            Check(UiText.Get("es", key) != key, "Spanish label " + key);
    }

    private static void VerifyCooldown()
    {
        var alerts = new IntegrityAlerts();
        var baseline = new object();
        void Observe(string id, int value, int unknown = 0)
        {
            var totals = new IntegrityTotals { Maximum = 100, Unknown = unknown };
            totals.Remaining[0] = value;
            alerts.Begin(baseline);
            alerts.Observe(id, id, 25, totals);
        }
        foreach (string id in new[] { "Power", "Armor", "Drives", "Repair" }) Observe(id, 100);
        Observe("Power", 24);
        Check(alerts.Drain(1).Contains("Power"), "First warning");
        Observe("Armor", 20);
        Observe("Repair", 0);
        Observe("Repair", 25);
        Observe("Drives", 10, 20);
        Check(alerts.Drain(5.99) == null, "Respect cooldown");
        Check(alerts.Drain(6) == "Armor <25%", "Deliver queued crossing without new hit, omit repaired or uncertain");
        Observe("Drives", 10, 5);
        Observe("Power", 25);
        Observe("Power", 24);
        string batch = alerts.Drain(11);
        Check(batch.Contains("Drives") && batch.Contains("Power") && alerts.Drain(16) == null, "Batch and rearm");
        Observe("Armor", 60);
        Observe("Armor", 0);
        alerts.Begin(new object());
        Check(alerts.Drain(21) == null, "Discard previous ship warnings");
        foreach (var mode in new[] { BarVisibility.Below25, BarVisibility.Below50, BarVisibility.Below75 })
        {
            var bar = new HealthBarLayout { Visibility = mode };
            Check(bar.ShouldShow(false, false, double.NaN, false, false, true)
                && !bar.ShouldShow(false, false, double.NaN, false, false), "Unknown vs empty bar");
        }
    }

    private static void VerifyContinuousSamples()
    {
        var alerts = new IntegrityAlerts();
        var baseline = new object();
        void Sample(int power, int? drives, int armor)
        {
            alerts.Begin(baseline);
            void Add(string id, int value)
            {
                var totals = new IntegrityTotals { Maximum = 100 };
                totals.Remaining[0] = value;
                alerts.Observe(id, id, 50, totals);
            }
            Add("Power", power);
            if (drives.HasValue) Add("Drives", drives.Value);
            Add("Armor", armor);
            alerts.EndSample();
        }
        Sample(100, 100, 100);
        Sample(40, 100, 100);
        Check(alerts.Drain(1) == "Power <50%", "Start cooldown");
        Sample(39, 10, 40);
        for (int i = 1; i < 50; i++)
        {
            Sample(39, null, 40 - i / 2);
            Check(alerts.Drain(1 + i / 10d) == null, "No early alert under sustained damage");
        }
        Sample(39, 10, 12);
        Check(alerts.Drain(6) == "Armor <50%", "Only continuously tracked crossings survive cooldown");
        Sample(39, 80, 10);
        Sample(39, 10, 9);
        Check(alerts.Drain(11) == "Drives <50%", "Returning bar can rearm");
    }

    private static void VerifyShipArchives(string root)
    {
        var main = new ProfileStore(root);
        var ship = Profile(new[] { Block(1) });
        var other = Profile(new[] { Block(2) });
        main.Put(ship);
        main.Put(other);
        var history = Path.Combine(root, "revisions", ship.Id);
        new ProfileStore(history, revisions: true).Put(ship.Copy());
        string layout = Path.Combine(root, "display-" + ship.Id + ".txt");
        string untouched = Path.Combine(root, "display-" + other.Id + ".txt");
        File.WriteAllText(untouched, "other");
        File.WriteAllText(layout, "original");
        File.WriteAllText(layout + ".bak", "previous");
        File.WriteAllText(layout + ".default", "");
        Reject(() => main.DeleteMany(new System.Collections.Generic.HashSet<string> { ship.Id, "absent" }),
            "Failed deletion preserves files");
        Check(File.Exists(layout) && Directory.Exists(history), "No premature archive");
        main.Delete(ship.Id);
        Check(!Directory.Exists(history) && !File.Exists(layout) && !File.Exists(layout + ".bak")
            && !File.Exists(layout + ".default") && File.ReadAllText(untouched) == "other", "Archive only deleted IDs");
        File.WriteAllBytes(Path.Combine(root, "profiles.bin"), new byte[] { 0 });
        main = new ProfileStore(root);
        Check(main.CanRecover && !File.Exists(layout), "Read-only backup does not move files");
        // Windows denies moves of exclusively opened files. Unix can rename an open file.
        if (OperatingSystem.IsWindows())
        {
            string marker = Path.Combine(root, "deleted-ships", ship.Id, "display.txt.default");
            using (File.Open(marker, FileMode.Open, FileAccess.Read, FileShare.None))
                main.Recover();
            Check(!File.Exists(layout) && File.Exists(marker), "Interrupted restore leaves layout pending");
            main = new ProfileStore(root);
            Check(!DisplaySettings.UsesShipLayout(layout) && !File.Exists(marker), "Retry restores default choice");
        }
        else main.Recover();
        Check(new ProfileStore(history, revisions: true).Find(ship.Id) != null && File.ReadAllText(layout) == "original"
            && File.ReadAllText(layout + ".bak") == "previous" && File.Exists(layout + ".default"), "Recover archived ship files");
        main.Delete(ship.Id);
        File.Copy(Path.Combine(root, "profiles.bin.bak"), Path.Combine(root, "profiles.bin"), true);
        File.WriteAllText(layout, "newer");
        main = new ProfileStore(root);
        Check(main.Find(ship.Id) != null && Directory.Exists(history) && File.ReadAllText(layout) == "newer"
            && !File.Exists(layout + ".default"), "Manual restore preserves newer display settings");

        string archives = Path.Combine(root, "deleted-ships");
        string saved = Path.Combine(archives, ship.Id);
        string past = Path.Combine(saved, "revisions");
        Directory.CreateDirectory(past);
        File.WriteAllText(Path.Combine(past, "profiles.bin"), "stale");
        File.WriteAllText(Path.Combine(past, "profiles.bin.bak"), "stale");
        main.Delete(ship.Id);
        Check(!File.Exists(layout) && !Directory.Exists(history)
            && File.ReadAllText(Path.Combine(saved, "display.txt")) == "newer"
            && !File.Exists(Path.Combine(saved, "display.txt.default"))
            && !File.Exists(Path.Combine(saved, "display.txt.bak")), "Second deletion replaces stale layout and flags");
        Check(new ProfileStore(past, revisions: true).Find(ship.Id) != null
            && !File.Exists(Path.Combine(past, "profiles.bin.bak")), "Second deletion replaces stale history");
        File.WriteAllBytes(Path.Combine(root, "profiles.bin"), new byte[] { 0 });
        main = new ProfileStore(root);
        main.Recover();
        Check(File.ReadAllText(layout) == "newer" && !File.Exists(layout + ".default")
            && new ProfileStore(history, revisions: true).Find(ship.Id) != null, "Recover the newest generation");

        main.Delete(ship.Id);
        var invalid = other.Copy();
        invalid.Name = "";
        Reject(() => main.Put(invalid), "Invalid database update");
        Check(Directory.Exists(saved), "Failed save does not rotate archives");
        main = new ProfileStore(root);
        Check(Directory.Exists(saved), "Reopening does not expire the rolling backup");
        main.Put(other.Copy());
        Check(!Directory.Exists(saved) && File.Exists(untouched), "Successful rotation expires only the old archive");

        for (int i = 0; i < 4; i++)
        {
            var temporary = Profile(new[] { Block(3) });
            main.Put(temporary);
            File.WriteAllText(Path.Combine(root, "display-" + temporary.Id + ".txt"), "current");
            main.Delete(temporary.Id);
            Check(Directory.GetDirectories(archives).Length == 1, "No archive buildup across deletions");
        }
        string expired = Directory.GetDirectories(archives).Single();
        File.WriteAllText(Path.Combine(expired, "personal.txt"), "keep");
        string unrelated = Directory.CreateDirectory(Path.Combine(archives, "personal")).FullName;
        File.WriteAllText(Path.Combine(unrelated, "display.txt"), "keep");
        main.Put(other.Copy());
        Check(File.Exists(Path.Combine(expired, "personal.txt")) && !File.Exists(Path.Combine(expired, "display.txt"))
            && File.Exists(Path.Combine(unrelated, "display.txt")), "Ignore unrelated files and folders");
    }

    private static void VerifyBackupRouting(string root)
    {
        var ship = Profile(new[] { Block(0) });
        ProfileStore Damage(string name, bool versions = false, bool recovery = false)
        {
            string folder = Path.Combine(root, name);
            var store = new ProfileStore(folder, versions, recovery);
            store.Put(ship.Copy());
            store.Put(ship.Copy());
            File.WriteAllBytes(Path.Combine(folder, "profiles.bin"), new byte[] { 0 });
            return new ProfileStore(folder, versions, recovery);
        }
        var main = Damage("main");
        var history = Damage("history", versions: true);
        var alignments = Damage("alignments", recovery: true);
        foreach (var store in new[] { main, history, alignments })
        {
            Check(ProfileStore.PendingBackup(main, history, alignments) == store && store.CanRecover, "Backup priority");
            Reject(() => ProfileStore.EnsureWritable(main, history, alignments), "Preflight damaged store");
            store.Recover();
            store.Put(ship.Copy());
            Check(store.Warning == null && store.Find(ship.Id) != null, "Restored writable backup");
        }
        Check(Directory.GetFiles(root, "*.unreadable-*", SearchOption.AllDirectories).Length == 3, "Keep damaged originals");
        var controls = new SchematicControls();
        controls.Execute("/mg recover versions 4");
        Check(controls.ReferenceAction == "recover" && controls.ProfileArgument == "4", "Recover unbound versions");
        var other = Profile(new[] { Block(1) });
        alignments.Put(other);
        alignments.PruneOrphans(main);
        Check(alignments.Profiles.Count == 1 && alignments.Find(ship.Id) != null, "Keep matching recovery only");
        main.Delete(ship.Id);
        alignments.PruneOrphans(main);
        Check(alignments.Profiles.Count == 0, "Deleted ship releases recovery slot");
        for (int i = 1; i < ProfileStore.MaxProfiles; i++) history.Put(Profile(new[] { Block(i) }));
        try
        {
            history.Put(other);
            throw new Exception("Full history accepted extra entry");
        }
        catch (InvalidOperationException e)
        {
            Check(e.Message.Contains("Ships > Saved versions") && history.Find(ship.Id) != null, "Explain full history safely");
        }
    }

    private static void VerifyFormatSix(string root)
    {
        // Actual 0.23.1 test data. Keep independent of the current profile writer.
        byte[] original = Convert.FromBase64String(
            "RlBHTQYAAAABAAAAAgAAAAEAAAAAIAAAADhhZTNiNTU5Yzc1MjQ3NDViYjRmMDllMWQ3OTZlMzNiFAAAAEN1c3RvbS1iYXIgdGVz" +
            "dCBzaGlwAAAAAAAABEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAADwPwAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "APA/AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA8D8eAAAATXlPYmplY3RCdWlsZGVyX0NvY2twaXQvQnJpZGdlBgAAAEJy" +
            "aWRnZSAAAABlMzZiZjlmYTQ4ZDU0NDFmODE5ODYxZmNkM2Q2OWY2ORwAAABCYXNlbGluZSAyMDI2LTEyLTIwIDE1OjE5OjM5BwAA" +
            "AGNhcHR1cmUAAAAAW3V3qqxe3wgDAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA4L8AAAAAAADgvwAAAAAAAOC/AAAA" +
            "AAAA4D8AAAAAAADgPwAAAAAAAOA/HQAAAE15T2JqZWN0QnVpbGRlcl9SZWFjdG9yL0xhcmdlAAAAAAQAAAABAQAAAAAAwHJAAAAA" +
            "AADAckAAAAAAAMByQAAAAAAAAPA/AAAAAAAAAAAAAAAAAAAAAAAAAAAAAOA/AAAAAAAA4L8AAAAAAADgvwAAAAAAAPg/AAAAAAAA" +
            "4D8AAAAAAADgPyIAAABNeU9iamVjdEJ1aWxkZXJfQmF0dGVyeUJsb2NrL0xhcmdlAAAAAAQAAAABAQAAAAAAAFlAAAAAAAAAWUAA" +
            "AAAAAABZQAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAPg/AAAAAAAA4L8AAAAAAADgvwAAAAAAAARAAAAAAAAA4D8AAAAA" +
            "AADgPyAAAABNeU9iamVjdEJ1aWxkZXJfU29sYXJQYW5lbC9MYXJnZQAAAAAEAAAAAQEAAAAAAABZQAAAAAAAAFlAAAAAAAAAWUAB" +
            "AAAAIAAAAGUzZDIyMmFiZDBjYTQ0MjU5ODQ3N2Y3OTFmMzM4NGY2BQAAAFBvd2VyCwAAAFBvd2VyIGdyb3VwNAAAAFRydWUsVHJ1" +
            "ZSwwLjc1LDAuOCwwLjIyLDAuMDE0LDEsMCxGYWxzZSwzLFRydWUsMC4wMTIBAAAAAAAAAAMAAABBZnQDAAAAAQAAAAAAAAACAAAA");
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, "profiles.bin");
        File.WriteAllBytes(file, original);
        var store = new ProfileStore(root);
        var profile = store.Profiles[0].Copy();
        var bar = profile.CustomBars[0];
        Check(bar.Caption(0) == "Aft" && bar.Layout.Horizontal && bar.Layout.Mode == BarMode.Individual
            && bar.Layout.Gap == .012 && bar.Layout.AlertPercent == 0, "Format 6 group metadata");
        bar.Layout.AlertPercent = 25;
        store.Put(profile);
        store.Put(profile.Copy());
        Check(File.ReadAllBytes(file + ".v6.bak").SequenceEqual(original)
            && new ProfileStore(root).Find(profile.Id).CustomBars[0].Layout.AlertPercent == 25, "Format 6 to 7 backup");
    }
}
