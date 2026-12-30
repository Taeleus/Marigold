using System;
using System.IO;
using Marigold;

internal static class QuickStartOfferChecks
{
    private static int checks;

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }

    public static void Run()
    {
        string sandbox = Path.GetFullPath(Path.Combine(".cache", "QuickStart-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(sandbox);
        try
        {
            string root = DataPaths.Initialize(sandbox).Root;
            Check(QuickStartOffer.ShouldOffer(root) && !Directory.Exists(root), "Fresh install probe writes nothing");
            Check(QuickStartOffer.TryMarkSeen(root), "Show quick start without applying a preset");
            string[] entries = Directory.GetFileSystemEntries(root);
            Check(entries.Length == 1 && entries[0] == Path.Combine(root, "quick-start.seen")
                && new FileInfo(entries[0]).Length == 0, "Skip leaves only the marker");
            Check(!QuickStartOffer.ShouldOffer(DataPaths.Initialize(sandbox).Root), "Skip survives restart");
            Check(QuickStartOffer.TryMarkSeen(root) && Directory.GetFileSystemEntries(root).Length == 1,
                "Reopening does not create additional files");

            string other = DataPaths.Initialize(Path.Combine(sandbox, "Other")).Root;
            Directory.CreateDirectory(other);
            Check(QuickStartOffer.ShouldOffer(other), "A different empty game data folder gets its own offer");
            int index = 0;
            foreach (string previous in new[] {
                "display.txt", "hotkeys.txt", "combat.txt", "textured-renderer.txt", "default-bars.txt", "bar-style.txt",
                "display-123.txt.default", "profiles.bin", "profiles.bin.bak", "presets/layout.txt",
                "revisions/123/profiles.bin", "deleted-ships/123/display.txt", "recovery/profiles.bin"
            })
            {
                string upgrade = DataPaths.Initialize(Path.Combine(sandbox, "Upgrade" + index++)).Root;
                string path = Path.Combine(upgrade, previous);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "original");
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                    Check(!QuickStartOffer.ShouldOffer(upgrade), "Existing data suppresses offer: " + previous);
                Check(File.ReadAllText(path) == "original" && Directory.GetFiles(upgrade, "*", SearchOption.AllDirectories).Length == 1,
                    "Upgrade probe preserves existing data: " + previous);
            }

            string blocked = Path.Combine(sandbox, "Blocked");
            File.WriteAllText(blocked, "original");
            Check(!QuickStartOffer.ShouldOffer(blocked) && !QuickStartOffer.TryMarkSeen(blocked)
                && File.ReadAllText(blocked) == "original", "An occupied path is preserved and suppresses automatic setup");
        }
        finally
        {
            Directory.Delete(sandbox, true);
        }
        Console.WriteLine("PASS: " + checks + " quick start offer and skip checks.");
    }
}
