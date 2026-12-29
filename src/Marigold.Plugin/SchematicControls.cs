using System;
using System.Globalization;

namespace Marigold
{
    [Flags]
    internal enum CombatTrigger
    {
        None = 0,
        Damage = 1,
        Target = 2,
        Weapons = 4,
        Turrets = 8,
        // WeaponCore sees a hostile grid, or reports projectiles locked on to you.
        Enemy = 16,
        Torpedoes = 32,
        All = Damage | Target | Weapons | Turrets | Enemy | Torpedoes,
        Default = All
    }

    internal sealed class CombatActivity
    {
        private double lastTarget, lastWeapons, lastTurrets, lastEnemy, lastTorpedoes;

        private bool? manual;
        private bool lastAutomatic;

        public bool ResolveView(bool enabled, bool automatic)
        {
            if (!enabled || automatic != lastAutomatic) manual = null;
            lastAutomatic = automatic;
            return enabled && (manual ?? automatic);
        }

        private double manualUntil, previousDamage;
        private CombatTrigger previousSignals;

        public void SetManualView(bool combat, double now = 0, int seconds = 30)
        {
            manual = combat;
            manualUntil = now + seconds;
        }

        public bool FlightView(SchematicControls settings, double now, double lastDamage)
        {
            // Bridge the monitor's 100 ms sample interval without treating a held lock as a new lock.
            var signals = Since(settings.CombatTriggers & ~CombatTrigger.Damage, now - .3, lastDamage);
            bool hit = (settings.CombatTriggers & CombatTrigger.Damage) != 0 && lastDamage > previousDamage;
            if (manual == false && (hit || (signals & ~previousSignals) != 0 || now >= manualUntil))
                manual = null;
            previousSignals = signals;
            previousDamage = lastDamage;
            return ResolveView(settings.CombatHud, Active(settings, now, lastDamage));
        }

        public CombatActivity() => Reset();

        public void Reset()
        {
            manual = null;
            previousDamage = double.NegativeInfinity;
            previousSignals = CombatTrigger.None;
            lastAutomatic = false;
            ClearSignals();
        }

        public void ClearSignals()
        {
            lastTarget = lastWeapons = lastTurrets = lastEnemy = lastTorpedoes = double.NegativeInfinity;
        }

        public void Observe(double now, CombatTrigger active)
        {
            if ((active & CombatTrigger.Target) != 0) lastTarget = now;
            if ((active & CombatTrigger.Weapons) != 0) lastWeapons = now;
            if ((active & CombatTrigger.Turrets) != 0) lastTurrets = now;
            if ((active & CombatTrigger.Enemy) != 0) lastEnemy = now;
            if ((active & CombatTrigger.Torpedoes) != 0) lastTorpedoes = now;
        }

        // True when any of the given signals was seen within the last few seconds.
        public bool Recent(CombatTrigger signals, double now, double seconds)
        {
            return ((signals & CombatTrigger.Enemy) != 0 && lastEnemy > now - seconds)
                || ((signals & CombatTrigger.Torpedoes) != 0 && lastTorpedoes > now - seconds);
        }

        public bool Active(SchematicControls settings, double now, double lastDamage)
        {
            return Since(settings.CombatTriggers, now - settings.CombatSeconds, lastDamage) != CombatTrigger.None;
        }

        private CombatTrigger Since(CombatTrigger enabled, double cutoff, double lastDamage)
        {
            var signals = CombatTrigger.None;
            if (lastDamage > cutoff) signals |= CombatTrigger.Damage;
            if (lastTarget > cutoff) signals |= CombatTrigger.Target;
            if (lastWeapons > cutoff) signals |= CombatTrigger.Weapons;
            if (lastTurrets > cutoff) signals |= CombatTrigger.Turrets;
            if (lastEnemy > cutoff) signals |= CombatTrigger.Enemy;
            if (lastTorpedoes > cutoff) signals |= CombatTrigger.Torpedoes;
            return signals & enabled;
        }
    }

    internal sealed class SchematicControls
    {
        public bool Visible = true, SchematicVisible = true, Spin = true;
        private bool planView;
        private bool rotatingView = true;

        public Point3 Project(Point3 cockpitPoint)
        {
            var result = SchematicGeometry.Rotate(cockpitPoint, Yaw, Pitch);
            // Plan views keep cockpit port/starboard fixed on screen, with the nose up.
            if (planView)
            {
                result.X = cockpitPoint.X;
                result.Y = -cockpitPoint.Z;
                result.Z = Pitch < 0 ? cockpitPoint.Y : -cockpitPoint.Y;
            }
            else if (rotatingView)
            {
                // Keep the wireframe's screen axes and use the corresponding near side for solid models.
                result.X = -result.X;
                result.Z = -result.Z;
            }
            return result;
        }

        public HealthBarSettings HealthBars = new HealthBarSettings();
        public HudAppearance Appearance = new HudAppearance();

        public void RotateView(double yaw, double pitch)
        {
            Spin = false;
            planView = false;
            rotatingView = true;
            Yaw += yaw;
            Pitch = Math.Max(-Math.PI / 2, Math.Min(Math.PI / 2, Pitch + pitch));
        }

        public int Detail = 2;
        public string Language = "en";
        public string SystemStyles = DisplayFilter.DefaultStyles;
        public string Mode = "compare", Category = "all", StateFilter = "all";
        public bool Expanded;
        public bool Station = false, AutoAssociate = true;
        public bool UseGpuTexturedShip = true;
        public BarStyle DefaultBarStyle = BarStyle.Solid;
        public int CombatSeconds = 30;
        public CombatTrigger CombatTriggers = CombatTrigger.Default;
        // Master switch. Off keeps the HUD unchanged in combat, whatever the options below say.
        public bool CombatHud;
        public bool IncludeNeutrals;
        public bool CountsAsThreat(bool hostile, bool neutral, bool friendly)
            => hostile || (IncludeNeutrals && neutral && !friendly);
        public bool ExpandInCombat;

        public bool ExpandedForFlight(bool combat) => Expanded || (CombatHud && ExpandInCombat && combat);
        // On by default, but it only matters once the combat HUD master switch is turned on.
        public bool UseCombatLayout = true;
        public bool CriticalAlerts;
        public bool GpuWireframe;
        // Warn when PDCs are turned off while enemies or torpedoes are near. Off by default.
        public bool PdcWarning;
        // Optional combat sounds. Off by default.
        public CombatSoundSettings Sounds = new CombatSoundSettings();
        public int GpuPreviewHz = 30;
        public bool CopyDiagnostics;
        public int Page = 1;

        public string GeometryOptions
        {
            get
            {
                return Detail + "/" + Mode + "/" + Category + "/" + StateFilter + "/" + Page + "/" + Station + "/"
                    + SystemStyles;
            }
        }

        public bool StatsRequested;
        public string ReferenceAction, ProfileArgument;

        public string DetailName
        {
            get
            {
                return Detail == 0 ? "low" : Detail == 1 ? "medium" : "high";
            }
        }

        public const double DefaultYaw = 0;
        public double Yaw = DefaultYaw, Pitch = -0.4, Zoom = 0.85;
        public const string Help = "/mg ui opens graphical controls. /mg quickstart opens setup. /mg show|hide|spin|reset|left|right|top|bottom|in|out. Help: /mg help display, /mg help profiles, /mg help blueprint. Diagnostics: /mg report or /mg stats. /mg station on|off; /mg auto on|off|status|retry.";

        public static bool Owns(string text)
        {
            if (text == null)
                return false;
            text = text.Trim();
            return Matches(text, "/mg") || Matches(text, "/marigold");
        }

        private static bool Matches(string text, string prefix)
        {
            return text.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                || (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && text.Length > prefix.Length
                && char.IsWhiteSpace(text[prefix.Length]));
        }

        internal static string[] CommandWords(string text)
        {
            var words = new System.Collections.Generic.List<string>();
            var word = new System.Text.StringBuilder();
            bool quoted = false;
            foreach (char c in text.Trim())
            {
                if (c == '"')
                {
                    quoted = !quoted;
                    continue;
                }

                if (char.IsWhiteSpace(c) && !quoted)
                {
                    if (word.Length > 0)
                    {
                        words.Add(word.ToString());
                        word.Clear();
                    }
                }
                else
                    word.Append(c);
            }

            if (quoted)
                return new string[0];
            if (word.Length > 0)
                words.Add(word.ToString());
            return words.ToArray();
        }

        public string Execute(string text)
        {
            StatsRequested = false;
            CopyDiagnostics = false;
            ReferenceAction = null;
            ProfileArgument = null;
            var args = CommandWords(text);
            if (args.Length == 0)
                return "Unclosed quotation mark. Put blueprint paths with spaces in double quotes.";
            if (args.Length == 3 && args[1].Equals("help", StringComparison.OrdinalIgnoreCase))
            {
                switch (args[2].ToLowerInvariant())
                {
                    case "display":
                        return "Display (comparison always on): /mg layout compact|expanded; /mg zoom 0.25..3; /mg detail low|medium|high.\n/mg isolate " + DisplayFilter.Categories + ".\n/mg filter " + DisplayFilter.States
                            + "; /mg page next|prev|N; /mg settings save|load|reset.";
                    case "profiles":
                        return "Sit in the anchor cockpit and /mg capture. /mg profiles lists profile numbers.\nAutomatic matching is on by default. /mg auto status|on|off|retry. Manual fallback: /mg profile suggest, then /mg profile load NUMBER.\n/mg clear clears the baseline; /mg profile detach keeps saved data; /mg profile delete ID removes it. /mg recover restores a pending backup. /mg recover versions NUMBER restores saved versions for one ship.";
                    case "blueprint":
                        return "Import: /mg blueprint load \"full path to bp.sbc\"; grids; grid N; anchors; preview N; accept or cancel. Repeat /mg blueprint before each step. Preview is unsaved until accept.";
                    default:
                        return Help;
                }
            }

            if (args.Length == 3
                && args[1].Equals("recovery", StringComparison.OrdinalIgnoreCase)
                && DisplayFilter.Contains("next accept cancel", args[2].ToLowerInvariant()))
            {
                ReferenceAction = "recovery " + args[2].ToLowerInvariant();
                return "Recovery requested.";
            }

            if (args.Length == 3 && args[1].Equals("settings", StringComparison.OrdinalIgnoreCase))
            {
                string action = args[2].ToLowerInvariant();
                if (action == "save" || action == "load" || action == "reset")
                {
                    ReferenceAction = "settings " + action;
                    return "Settings requested.";
                }

                return "Settings: save, load, reset.";
            }

            if (args.Length == 3)
            {
                string verb = args[1].ToLowerInvariant(), value = args[2].ToLowerInvariant();
                if (verb == "language" && (value == "en" || value == "es"))
                {
                    ReferenceAction = "language " + value;
                    return "Language requested.";
                }

                if (verb == "station" && (value == "on" || value == "off" || value == "status"))
                {
                    ReferenceAction = "station " + value;
                    return "Station mode requested.";
                }

                if (verb == "auto" && (value == "on" || value == "off" || value == "status" || value == "retry"))
                {
                    ReferenceAction = "auto " + value;
                    return "Reassociation requested.";
                }

                if (verb == "mode")
                {
                    if (!DisplayFilter.Contains("live reference compare", value))
                        return "Mode: live, reference or compare.";
                    Mode = "compare";
                    Page = 1;
                    return "Damage comparison is always enabled.";
                }

                if (verb == "isolate")
                {
                    if (!DisplayFilter.ValidCategories(value))
                        return "Categories: " + DisplayFilter.Categories;
                    Category = DisplayFilter.NormalizeCategories(value);
                    Page = 1;
                    return "Visible system: " + Category;
                }

                if (verb == "filter")
                {
                    if (!DisplayFilter.Contains(DisplayFilter.States, value))
                        return "States: " + DisplayFilter.States;
                    StateFilter = value;
                    Page = 1;
                    return "Marker filter: " + value;
                }

                if (verb == "layout")
                {
                    if (value != "compact" && value != "expanded")
                        return "Layout: compact or expanded.";
                    Expanded = value == "expanded";
                    return "Layout: " + value;
                }

                if (verb == "page")
                {
                    int page;
                    if (value == "next")
                        Page = Math.Min(2000, Page + 1);
                    else if (value == "prev")
                        Page = Math.Max(1, Page - 1);
                    else if (int.TryParse(value, out page) && page >= 1 && page <= 2000)
                        Page = page;
                    else
                        return "Marker page: next, prev or a number from 1 to 2000.";
                    return "Marker page: " + Page;
                }
            }

            if (args.Length >= 3 && args[1].Equals("blueprint", StringComparison.OrdinalIgnoreCase))
            {
                string verb = args[2].ToLowerInvariant();
                if ((args.Length == 4 && (verb == "load" || verb == "grid" || verb == "preview"))
                    || (args.Length == 3 && (verb == "grids" || verb == "anchors" || verb == "accept" || verb == "cancel")))
                {
                    ReferenceAction = "blueprint " + verb;
                    ProfileArgument = args.Length == 4 ? args[3] : null;
                    return "Blueprint command requested.";
                }

                return "Blueprint: load \"path to bp.sbc\", grids, grid N, anchors, preview N, accept, cancel.";
            }

            if (args.Length == 1)
                return Help;
            if (args.Length == 3 && args[1].Equals("zoom", StringComparison.OrdinalIgnoreCase))
            {
                double zoom;
                if (!double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out zoom)
                    || double.IsNaN(zoom)
                    || double.IsInfinity(zoom)
                    || zoom < 0.25
                    || zoom > 3)
                    return "Zoom must be a number from 0.25 to 3.";
                Zoom = zoom;
                return "Zoom: " + Zoom.ToString("0.00", CultureInfo.InvariantCulture);
            }

            if (args.Length == 3 && args[1].Equals("detail", StringComparison.OrdinalIgnoreCase))
            {
                switch (args[2].ToLowerInvariant())
                {
                    case "low":
                        Detail = 0;
                        break;
                    case "medium":
                        Detail = 1;
                        break;
                    case "high":
                        Detail = 2;
                        break;
                    default:
                        return "Detail must be low, medium or high.";
                }

                return "Detail: " + DetailName + " (rebuilding outline).";
            }

            if (args.Length == 4
                && args[1].Equals("profile", StringComparison.OrdinalIgnoreCase)
                && (args[2].Equals("select", StringComparison.OrdinalIgnoreCase)
                || args[2].Equals("load", StringComparison.OrdinalIgnoreCase)
                || args[2].Equals("force", StringComparison.OrdinalIgnoreCase)
                || args[2].Equals("delete", StringComparison.OrdinalIgnoreCase)))
            {
                ReferenceAction = "profile "
                    + (args[2].Equals("load", StringComparison.OrdinalIgnoreCase) ? "select" : args[2].ToLowerInvariant());
                ProfileArgument = args[3];
                return "Profile command requested.";
            }

            if (args.Length == 3
                && args[1].Equals("profile", StringComparison.OrdinalIgnoreCase)
                && (args[2].Equals("detach", StringComparison.OrdinalIgnoreCase)
                || args[2].Equals("suggest", StringComparison.OrdinalIgnoreCase)))
            {
                ReferenceAction = "profile " + args[2].ToLowerInvariant();
                return "Profile command requested.";
            }

            if (args.Length == 4 && args[1].Equals("recover", StringComparison.OrdinalIgnoreCase)
                && args[2].Equals("versions", StringComparison.OrdinalIgnoreCase))
            {
                ProfileArgument = args[3];
                ReferenceAction = "recover";
                return "Profile command requested.";
            }

            if (args.Length != 2)
                return Help;
            switch (args[1].ToLowerInvariant())
            {
                case "quickstart":
                case "ui":
                    ReferenceAction = args[1].ToLowerInvariant();
                    return "Open controls.";
                case "anchor":
                case "claim":
                    ReferenceAction = "anchor";
                    return "Anchor requested.";
                case "profiles":
                case "recover":
                    ReferenceAction = args[1].ToLowerInvariant();
                    return "Profile command requested.";
                case "capture":
                case "clear":
                case "report":
                    ReferenceAction = args[1].ToLowerInvariant();
                    return "Reference command requested.";
                case "diagnostics":
                    CopyDiagnostics = true;
                    return "Copying diagnostics.";
                case "stats":
                    StatsRequested = true;
                    return "Statistics requested.";
                case "show":
                    Visible = true;
                    return "Schematic shown.";
                case "hide":
                    Visible = false;
                    return "Schematic hidden.";
                case "spin":
                    Spin = !Spin;
                    planView = false;
                    rotatingView = true;
                    if (!Spin)
                    {
                        Yaw = Math.PI / 4;
                        Pitch = -Math.Atan(1 / Math.Sqrt(2));
                    }

                    return Spin ? "Automatic rotation on." : "Static isometric view.";
                case "reset":
                    rotatingView = true;
                    planView = false;
                    Yaw = DefaultYaw;
                    Pitch = -0.4;
                    Zoom = 0.85;
                    Spin = true;
                    return "Default view and automatic rotation restored.";
                case "left":
                    rotatingView = false;
                    planView = false;
                    Yaw = Math.PI / 2;
                    Pitch = 0;
                    Spin = false;
                    return "Cockpit-relative left view.";
                case "right":
                    rotatingView = false;
                    planView = false;
                    Yaw = -Math.PI / 2;
                    Pitch = 0;
                    Spin = false;
                    return "Cockpit-relative right view.";
                case "up":
                case "top":
                    rotatingView = false;
                    planView = true;
                    Yaw = Math.PI;
                    Pitch = -Math.PI / 2;
                    Spin = false;
                    return "Cockpit-relative top view.";
                case "down":
                case "bottom":
                    rotatingView = false;
                    planView = true;
                    Yaw = 0;
                    Pitch = Math.PI / 2;
                    Spin = false;
                    return "Cockpit-relative bottom view.";
                case "in":
                    Zoom = Math.Min(3, Zoom * 1.2);
                    break;
                case "out":
                    Zoom = Math.Max(0.25, Zoom / 1.2);
                    break;
                default:
                    return Help;
            }

            return "View updated.";
        }

        public bool TryHandle(string text, ref bool sendToOthers, out string response)
        {
            response = null;
            if (!Owns(text))
                return false;
            sendToOthers = false;
            response = Execute(text);
            return true;
        }
    }
}
