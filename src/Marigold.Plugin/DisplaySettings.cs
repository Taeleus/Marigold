using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Marigold
{
    // Explicit save avoids disk writes on animation frames or transient view commands.
    internal static partial class DisplaySettings
    {
        // Eight full bar layouts and both schematic views can exceed 2 KiB at round-trip precision.
        private const int MaxDisplayLength = 4096;

        private static bool IsLayoutName(string name)
        {
            // Only the final .txt is a file extension. Keep periods in the display name.
            return !string.IsNullOrEmpty(name) && name == name.Trim()
                && Regex.IsMatch(name, @"\A[a-zA-Z0-9 _.-]{1,40}\z")
                && name.Trim('.', ' ').Length > 0
                && !Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]) *(?:\.|$)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        public static string NamedLayoutPath(string root, string name)
        {
            name = name?.Trim();
            if (!IsLayoutName(name))
                throw new InvalidOperationException("Use 1–40 letters, digits, spaces, periods, hyphens or underscores. Avoid reserved file names.");
            return Path.Combine(root, "presets", name + ".txt");
        }

        public static void ChangeNamedLayout(string root, string current, string destination, bool duplicate)
        {
            string from = NamedLayoutPath(root, current);
            if (!File.Exists(from))
                throw new InvalidOperationException("Saved layout not found.");
            try
            {
                MoveOrCopyLayout(from, NamedLayoutPath(root, destination), duplicate);
            }
            catch (IOException e) when (e is FileNotFoundException || e is DirectoryNotFoundException)
            {
                // The source can disappear after the layout list was opened.
                throw new InvalidOperationException("Saved layout not found.");
            }
        }

        private static void MoveOrCopyLayout(string from, string to, bool duplicate)
        {
            if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
            {
                if (duplicate || from == to)
                    throw new InvalidOperationException("Choose an unused layout name.");
                string temp = Path.Combine(Path.GetDirectoryName(from), Guid.NewGuid().ToString("N") + ".tmp");
                File.Move(from, temp);
                try { File.Move(temp, to); }
                catch
                {
                    File.Move(temp, from);
                    throw;
                }
                return;
            }
            if (File.Exists(to))
                throw new InvalidOperationException("Choose an unused layout name.");
            if (duplicate)
                File.Copy(from, to);
            else
                File.Move(from, to);
        }

        public static void DeleteNamedLayout(string root, string name)
        {
            File.Delete(NamedLayoutPath(root, name));
        }

        public static string[] SavedLayoutNames(string root)
        {
            string directory = Path.Combine(root, "presets");
            if (!Directory.Exists(directory))
                return Array.Empty<string>();

            return Directory.EnumerateFiles(directory, "*.txt")
                .Where(path => string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFileNameWithoutExtension)
                .Where(IsLayoutName)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        public static void Reset(SchematicControls c)
        {
            ApplyLayout(new SchematicControls(), c);
            c.Station = false;
            c.AutoAssociate = true;
            c.Language = "en";
        }

        public static void Load(string path, SchematicControls c)
        {
            if (File.Exists(path))
                Apply(ReadSettings(path), c);
        }

        private static string[] ReadSettings(string path)
        {
            if (new FileInfo(path).Length > MaxDisplayLength)
                throw new InvalidDataException("Display settings are too large.");
            return File.ReadAllLines(path);
        }

        public static bool UsesShipLayout(string shipPath)
        {
            return File.Exists(shipPath) && !File.Exists(DefaultMarker(shipPath));
        }

        public static void LoadShipLayout(string defaultPath, string shipPath, SchematicControls c)
        {
            if (File.Exists(shipPath))
                ApplyLayout(ReadLayout(defaultPath, shipPath, UsesShipLayout(shipPath)), c);
        }

        public static void SelectShipLayout(string defaultPath, string shipPath, SchematicControls c, bool useSaved)
        {
            if (useSaved && !File.Exists(shipPath))
                throw new InvalidOperationException("This ship has no saved display layout.");

            // Validate the display before changing what this ship loads on reconnect.
            var selected = ReadLayout(defaultPath, shipPath, useSaved);
            if (useSaved)
                EnableShipLayout(shipPath);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(shipPath));
                File.WriteAllText(DefaultMarker(shipPath), string.Empty);
            }
            ApplyLayout(selected, c);
        }

        public static void EnableShipLayout(string shipPath)
        {
            File.Delete(DefaultMarker(shipPath));
        }

        private static string DefaultMarker(string shipPath)
        {
            return shipPath + ".default";
        }

        private static SchematicControls ReadLayout(string defaultPath, string shipPath, bool useSaved)
        {
            var selected = new SchematicControls();
            if (useSaved)
                Apply(ReadSettings(shipPath), selected);
            else
                Load(defaultPath, selected);
            return selected;
        }

        public static void SavePreferences(string path, SchematicControls c)
        {
            var defaults = new SchematicControls();
            Load(path, defaults);
            defaults.AutoAssociate = c.AutoAssociate;
            defaults.Language = c.Language;
            Save(path, defaults);
        }

        private static string CombatPath(string path) => Path.Combine(Path.GetDirectoryName(path), "combat.txt");

        public static void LoadCombat(string path, SchematicControls controls, Action<string> log = null)
        {
            string file = CombatPath(path);
            if (!File.Exists(file)) return;
            if (new FileInfo(file).Length > 64)
            {
                log?.Invoke("Combat settings: ignored a combat.txt that is too large.");
                return;
            }
            var parts = File.ReadAllText(file).Trim().Split(',');
            // 0.29.7 stored the two actions independently, before there was a master switch.
            bool previous = parts.Length == 5;
            bool hud = false, neutrals = false;
            var allowed = previous
                ? CombatTrigger.Damage | CombatTrigger.Target | CombatTrigger.Weapons | CombatTrigger.Turrets
                : CombatTrigger.All;
            if ((!previous && parts.Length != 6 && parts.Length != 7) || !int.TryParse(parts[0], out int seconds) || !bool.TryParse(parts[1], out bool alerts)
                || !bool.TryParse(parts[2], out bool layout) || !bool.TryParse(parts[3], out bool expand)
                || !int.TryParse(parts[4], out int mask) || (mask & ~(int)allowed) != 0
                || (!previous && !bool.TryParse(parts[5], out hud)) || (parts.Length == 7 && !bool.TryParse(parts[6], out neutrals)) || !ValidDuration(seconds))
            {
                log?.Invoke("Combat settings: ignored a combat.txt in an old or invalid format.");
                return;
            }
            if (previous) hud = layout || expand;
            controls.IncludeNeutrals = neutrals;
            controls.CombatHud = hud;
            controls.ExpandInCombat = expand;
            controls.UseCombatLayout = layout;
            controls.CombatSeconds = seconds;
            controls.CombatTriggers = (CombatTrigger)mask;
            controls.CriticalAlerts = alerts;
        }

        private static bool ValidDuration(int seconds) => seconds == 15 || seconds == 30 || seconds == 60 || seconds == 120;

        public static void SaveCombat(string path, SchematicControls controls, int seconds, bool alerts,
            bool? useLayout = null, bool? expand = null, CombatTrigger? triggers = null, bool? hud = null, bool? neutrals = null)
        {
            if (!ValidDuration(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            bool enabled = useLayout ?? controls.UseCombatLayout;
            bool enlarge = expand ?? controls.ExpandInCombat;
            var mask = triggers ?? controls.CombatTriggers;
            if ((mask & ~CombatTrigger.All) != 0) throw new ArgumentOutOfRangeException(nameof(triggers));
            // Only the master switch opts the player into combat behavior.
            bool master = hud ?? controls.CombatHud;
            SaveText(CombatPath(path), seconds + "," + alerts + "," + enabled + "," + enlarge + "," + (int)mask + "," + master + "," + (neutrals ?? controls.IncludeNeutrals));
            controls.IncludeNeutrals = neutrals ?? controls.IncludeNeutrals;
            controls.CombatHud = master;
            controls.UseCombatLayout = enabled;
            controls.ExpandInCombat = enlarge;
            controls.CombatTriggers = mask;
            controls.CombatSeconds = seconds;
            controls.CriticalAlerts = alerts;
        }

        private static string CombatLayoutPath(string path) => Path.Combine(Path.GetDirectoryName(path), "combat-display.txt");

        public static SchematicControls LoadCombatLayout(string path)
        {
            string file = CombatLayoutPath(path);
            if (!File.Exists(file)) return null;
            var copy = new SchematicControls();
            Load(file, copy);
            return copy;
        }

        // Arrange HUD edits the combat layout directly. Start from the current combat layout, or the live HUD
        // when none exists, and keep the arranged schematic, system bars and visibility.
        public static SchematicControls SaveCombatArrangement(string path, SchematicControls source,
            HudAppearance appearance, HealthBarSettings bars, bool schematicVisible)
        {
            var copy = new SchematicControls();
            Import(Export(source), copy);
            copy.Appearance = HudAppearance.Parse(appearance.Encode());
            copy.HealthBars = HealthBarSettings.Parse(bars.Encode());
            copy.SchematicVisible = schematicVisible;
            return SaveCombatLayout(path, copy);
        }

        private static string CombatBarsPath(string path) => Path.Combine(Path.GetDirectoryName(path), "combat-bars.txt");

        // Custom bars that look different in the combat layout, by bar id. A bar not listed here uses its normal layout.
        public static Dictionary<string, HealthBarLayout> LoadCombatBars(string path)
        {
            var bars = new Dictionary<string, HealthBarLayout>();
            string file = CombatBarsPath(path);
            if (!File.Exists(file)) return bars;
            if (new FileInfo(file).Length > 1024 * 1024)
                throw new InvalidDataException("Combat bar layouts are too large.");
            foreach (string line in File.ReadAllLines(file))
            {
                if (line.Length == 0) continue;
                int split = line.IndexOf('\t');
                if (split <= 0 || split > 64) throw new InvalidDataException("Invalid combat bar layout.");
                var parts = line.Substring(split + 1).Split('\t');
                var layout = HealthBarLayout.Parse(parts[0]);
                // Older combat looks stored the percentage toggle but had no explicit single-row choice.
                layout.OwnColumns = layout.SegmentColumns != 0;
                layout.OwnPercent = true;
                if (parts.Length > 1 && ((parts.Length != 3 && parts.Length != 4)
                    || !bool.TryParse(parts[1], out layout.OwnColumns)
                    || !bool.TryParse(parts[2], out layout.OwnPercent)
                    || (parts.Length == 4 && !bool.TryParse(parts[3], out layout.OwnStyle))))
                    throw new InvalidDataException("Invalid combat bar settings.");
                bars[line.Substring(0, split)] = layout;
            }
            return bars;
        }

        public static void SaveCombatBars(string path, Dictionary<string, HealthBarLayout> bars)
        {
            var lines = new List<string>();
            foreach (var pair in bars)
            {
                // FollowSegments resolves the live cruise style in place. Save only explicit overrides.
                var layout = pair.Value;
                if (!layout.OwnStyle && layout.Style != BarStyle.Default)
                {
                    layout = layout.Copy();
                    layout.Style = BarStyle.Default;
                }
                lines.Add(pair.Key + "\t" + layout.Encode() + "\t" + layout.OwnColumns + "\t" + layout.OwnPercent
                    + (layout.OwnStyle ? "\tTrue" : ""));
            }
            SaveText(CombatBarsPath(path), string.Join("\n", lines));
        }

        public static SchematicControls SaveCombatLayout(string path, SchematicControls current)
        {
            // Never share mutable settings with the editable flight layout.
            var copy = new SchematicControls();
            Import(Export(current), copy);
            Save(CombatLayoutPath(path), copy);
            return copy;
        }

        private static string WireframePath(string path) => Path.Combine(Path.GetDirectoryName(path), "gpu-wireframe.txt");

        public static bool LoadGpuWireframe(string path)
        {
            string file = WireframePath(path);
            return File.Exists(file) && new FileInfo(file).Length <= 8 && File.ReadAllText(file).Trim() == "on";
        }

        public static void SaveGpuWireframe(string path, bool enabled)
        {
            SaveText(WireframePath(path), enabled ? "on" : "off");
        }

        private static string PdcPath(string path) => Path.Combine(Path.GetDirectoryName(path), "pdc-warning.txt");

        public static bool LoadPdcWarning(string path)
        {
            string file = PdcPath(path);
            return File.Exists(file) && new FileInfo(file).Length <= 8 && File.ReadAllText(file).Trim() == "on";
        }

        public static void SavePdcWarning(string path, bool enabled)
        {
            SaveText(PdcPath(path), enabled ? "on" : "off");
        }

        private static string SoundsPath(string path) => Path.Combine(Path.GetDirectoryName(path), "combat-sounds.txt");

        public static CombatSoundSettings LoadCombatSounds(string path)
        {
            string file = SoundsPath(path);
            if (!File.Exists(file) || new FileInfo(file).Length > 32) return new CombatSoundSettings();
            return CombatSoundSettings.Parse(File.ReadAllText(file));
        }

        public static void SaveCombatSounds(string path, CombatSoundSettings sounds)
        {
            SaveText(SoundsPath(path), sounds.Encode());
        }

        private static string BarStylePath(string path) => Path.Combine(Path.GetDirectoryName(path), "bar-style.txt");

        private static BarStyle LoadBarStyle(string path)
        {
            string file = BarStylePath(path);
            if (!File.Exists(file)) return BarStyle.Solid;
            if (new FileInfo(file).Length <= 16)
            {
                switch (File.ReadAllText(file).Trim())
                {
                    case "Solid": return BarStyle.Solid;
                    case "Trail": return BarStyle.Trail;
                    case "Pips": return BarStyle.Pips;
                    case "PipsTrail": return BarStyle.PipsTrail;
                }
            }
            throw new InvalidDataException("Invalid default health bar style.");
        }

        public static void SaveBarStyle(string path, BarStyle style)
        {
            if (style < BarStyle.Solid || style > BarStyle.PipsTrail)
                throw new ArgumentOutOfRangeException(nameof(style));
            SaveText(BarStylePath(path), style.ToString());
        }

        private static string RatePath(string path) => Path.Combine(Path.GetDirectoryName(path), "gpu-preview-hz.txt");

        public static int LoadGpuRate(string path)
        {
            string file = RatePath(path);
            if (!File.Exists(file) || new FileInfo(file).Length > 8) return 30;
            string value = File.ReadAllText(file).Trim();
            return value == "15" ? 15 : value == "24" ? 24 : 30;
        }

        public static void SaveGpuRate(string path, int rate)
        {
            if (rate != 15 && rate != 24 && rate != 30) throw new ArgumentOutOfRangeException(nameof(rate));
            SaveText(RatePath(path), rate.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public static SchematicControls LoadPreferences(string path, SchematicControls controls, Action<string> log)
        {
            void Read(string name, Action load)
            {
                try { load(); }
                catch (Exception e) { log(name + ": " + e.Message); }
            }

            SchematicControls layout = null;
            controls.DefaultBarStyle = BarStyle.Solid;
            Read("Default health bar style", () => controls.DefaultBarStyle = LoadBarStyle(path));
            Read("Textured Ship renderer", () => LoadTexturedShipRenderer(path, controls));
            Read("GPU preview rate", () => controls.GpuPreviewHz = LoadGpuRate(path));
            Read("GPU wireframe", () => controls.GpuWireframe = LoadGpuWireframe(path));
            Read("PDC warning", () => controls.PdcWarning = LoadPdcWarning(path));
            Read("Combat sounds", () => controls.Sounds = LoadCombatSounds(path));
            Read("Combat layout", () => layout = LoadCombatLayout(path));
            Read("Combat settings", () => LoadCombat(path, controls, log));
            return layout;
        }

        public static void LoadTexturedShipRenderer(string displaySettingsPath, SchematicControls c)
        {
            string path = TexturedShipRendererPath(displaySettingsPath);
            if (!File.Exists(path))
                return;
            if (new FileInfo(path).Length > 32)
                throw new InvalidDataException("Invalid Textured Ship renderer setting.");

            string renderer = File.ReadAllText(path).Trim();
            if (renderer == "CPU")
                c.UseGpuTexturedShip = false;
            else if (renderer == "GPU")
                c.UseGpuTexturedShip = true;
            else
                throw new InvalidDataException("Invalid Textured Ship renderer setting.");
        }

        public static void SaveTexturedShipRenderer(string displaySettingsPath, bool useGpu)
        {
            SaveText(TexturedShipRendererPath(displaySettingsPath), useGpu ? "GPU" : "CPU");
        }

        private static string TexturedShipRendererPath(string displaySettingsPath)
        {
            return Path.Combine(Path.GetDirectoryName(displaySettingsPath), "textured-renderer.txt");
        }

        public static string Export(SchematicControls c)
        {
            return string.Join(
                "\n",
                new[]
                {
                    "Marigold display 7",
                    c.Detail.ToString(CultureInfo.InvariantCulture),
                    c.Mode,
                    c.Category,
                    c.StateFilter,
                    c.Expanded.ToString(),
                    c.Zoom.ToString("R", CultureInfo.InvariantCulture),
                    c.Visible.ToString(),
                    c.Station.ToString(),
                    c.AutoAssociate.ToString(),
                    c.Language,
                    c.Appearance.Encode(),
                    c.SystemStyles,
                    c.HealthBars.Encode(),
                    c.SchematicVisible.ToString()
                }
            );
        }

        public static void Import(string text, SchematicControls c)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxDisplayLength)
                throw new InvalidDataException("Clipboard does not contain a valid Marigold display config.");
            Apply(text.Trim().Replace("\r", "").Split('\n'), c);
        }

        private static void Apply(string[] a, SchematicControls c)
        {
            bool schematicVisible = true;
            if (a.Length == 15 && a[0] == "Marigold display 7")
            {
                if (!bool.TryParse(a[14], out schematicVisible))
                    throw new InvalidDataException("Invalid schematic visibility.");
                Array.Resize(ref a, 14);
                a[0] = "Marigold display 6";
            }

            int detail;
            double zoom;
            bool expanded, visible;
            bool station = false, auto = true;
            bool version1 = a.Length == 8 && a[0] == "Marigold display 1",
                version2 = a.Length == 10 && a[0] == "Marigold display 2",
                version3 = a.Length == 11 && a[0] == "Marigold display 3",
                version4 = a.Length == 12 && a[0] == "Marigold display 4",
                version5 = a.Length == 13 && a[0] == "Marigold display 5",
                version6 = a.Length == 14 && a[0] == "Marigold display 6";
            var appearance = (version4 || version5 || version6)
                ? HudAppearance.Parse(a[11])
                : new HudAppearance { ScaleBackgroundWithShip = false };
            if ((!version1 && !version2 && !version3 && !version4 && !version5 && !version6)
                || !int.TryParse(a[1], out detail)
                || detail < 0
                || detail > 2
                || !DisplayFilter.Contains("live reference compare", a[2])
                || !DisplayFilter.ValidCategories(a[3])
                || !DisplayFilter.Contains(DisplayFilter.States, a[4])
                || !bool.TryParse(a[5], out expanded)
                || !double.TryParse(a[6], NumberStyles.Float, CultureInfo.InvariantCulture, out zoom)
                || double.IsNaN(zoom)
                || zoom < .25
                || zoom > 3
                || !bool.TryParse(a[7], out visible)
                || ((version2 || version3 || version4 || version5 || version6)
                && (!bool.TryParse(a[8], out station) || !bool.TryParse(a[9], out auto)))
                || ((version3 || version4 || version5 || version6) && a[10] != "en" && a[10] != "es"))
                throw new InvalidDataException("Invalid display settings; existing settings were kept.");
            if ((version5 || version6) && !DisplayFilter.ValidStyles(a[12]))
                throw new InvalidDataException("Invalid system styles.");
            ApplyLayout(new SchematicControls
            {
                SchematicVisible = schematicVisible,
                HealthBars = version6 ? HealthBarSettings.Parse(a[13]) : new HealthBarSettings(),
                SystemStyles = (version5 || version6) ? DisplayFilter.NormalizeStyles(a[12]) : DisplayFilter.DefaultStyles,
                Appearance = appearance,
                Detail = detail,
                Category = DisplayFilter.NormalizeCategories(a[3]),
                StateFilter = a[4],
                Expanded = expanded,
                Zoom = zoom,
                Visible = visible
            }, c);
            c.Station = false;
            c.AutoAssociate = auto;
            c.Language = (version3 || version4 || version5 || version6) ? a[10] : "en";
        }

        private static void ApplyLayout(SchematicControls source, SchematicControls target)
        {
            target.HealthBars = source.HealthBars;
            target.Appearance = source.Appearance;
            target.SystemStyles = source.SystemStyles;
            target.Detail = source.Detail;
            target.Mode = source.Mode;
            target.Category = source.Category;
            target.StateFilter = source.StateFilter;
            target.Expanded = source.Expanded;
            target.Zoom = source.Zoom;
            target.Visible = source.Visible;
            target.SchematicVisible = source.SchematicVisible;
            target.Page = source.Page;
        }

        public static void Save(string path, SchematicControls c)
        {
            SaveText(path, Export(c));
        }

        internal static void SaveText(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, text);
                if (File.Exists(path))
                    File.Replace(temp, path, path + ".bak");
                else
                    File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
    }
}
