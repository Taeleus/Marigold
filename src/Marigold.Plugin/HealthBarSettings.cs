using System;
using System.Globalization;
using System.IO;

namespace Marigold
{
    internal enum BarVisibility { Always, Fault, Disabled, Below75, Below50, Below25, RecentFault, Combat }

    internal enum BarMode { States, Combined, Segmented, Individual }

    // These values are stored in layouts, profiles and the clipboard.
    internal enum BarStyle { Default = 0, Solid = 1, Trail = 2, Pips = 3, PipsTrail = 4 }

    internal sealed class HealthBarLayout
    {
        public const double MinWidth = .05, MaxWidth = .8, MinHeight = .005, MaxHeight = .08;

        public bool Enabled, Label = true, TitleOnly;
        // Segmented bars only: show every segment's own percentage instead of a group total.
        public bool SegmentPercent;
        public int SegmentColumns; // Zero keeps the original single row.
        public int ColumnsFor(int members) => Math.Max(1, SegmentColumns == 0 ? members : Math.Min(members, SegmentColumns));
        public int RowsFor(int members) => Mode != BarMode.Segmented || members <= 0 || members > CustomHealthBars.MaxSegments
            ? 1 : 1 + (members - 1) / ColumnsFor(members);
        // Combat custom bars can inherit these independently of their position and visibility.
        public bool OwnColumns, OwnPercent, OwnStyle;
        public HealthBarLayout FollowSegments(HealthBarLayout cruise)
        {
            if (!OwnColumns) SegmentColumns = cruise.SegmentColumns;
            if (!OwnPercent) SegmentPercent = cruise.SegmentPercent;
            if (!OwnStyle) Style = cruise.Style;
            return this;
        }

        public int PowerMask;
        public BarMode Mode;
        public BarStyle Style;
        public BarVisibility Visibility;
        public int AlertPercent;

        public bool CrossedThreshold(double before, double after)
        {
            return AlertPercent > 0 && before >= AlertPercent / 100d && after < AlertPercent / 100d;
        }

        public bool ShouldShow(bool fault, bool disabled, double fraction, bool combat, bool recent, bool unreadable = false)
        {
            switch (Visibility)
            {
                case BarVisibility.Fault: return fault;
                case BarVisibility.Disabled: return disabled;
                case BarVisibility.Below75: return unreadable || fraction < .75;
                case BarVisibility.Below50: return unreadable || fraction < .50;
                case BarVisibility.Below25: return unreadable || fraction < .25;
                case BarVisibility.RecentFault: return fault || recent;
                case BarVisibility.Combat: return combat;
                default: return true;
            }
        }
        public bool Horizontal;
        public double Gap = .005;
        public double X = .75, Y = .48, Width = .22, Height = .014, Opacity = 1;

        public HealthBarLayout Copy() => (HealthBarLayout)MemberwiseClone();

        public string Encode()
        {
            string layout = string.Join(
                ",",
                new[]
                {
                    Enabled.ToString(),
                    Label.ToString(),
                    N(X),
                    N(Y),
                    N(Width),
                    N(Height),
                    N(Opacity),
                    PowerMask.ToString(CultureInfo.InvariantCulture)
                }
            );
            // Preserve the original short forms unless a later field is required.
            bool columns = SegmentColumns != 0 || Style != BarStyle.Default;
            bool percent = SegmentPercent || columns;
            bool alert = AlertPercent != 0 || percent;
            bool visibility = Visibility != BarVisibility.Always || alert;
            if (Mode != BarMode.States || Horizontal || Gap != .005 || visibility)
                return layout + "," + TitleOnly + "," + (int)Mode + "," + Horizontal + "," + N(Gap)
                    + (visibility ? "," + (int)Visibility : "")
                    + (alert ? "," + AlertPercent : "")
                    + (percent ? "," + SegmentPercent : "")
                    + (columns ? "," + SegmentColumns : "")
                    + (Style == BarStyle.Default ? "" : "," + (int)Style);
            return TitleOnly ? layout + ",True" : layout;
        }

        private static string N(double n)
        {
            return n.ToString("R", CultureInfo.InvariantCulture);
        }

        public static HealthBarLayout Parse(string text)
        {
            var a = text.Split(',');
            bool enabled, label;
            if (a.Length < 7 || (a.Length > 9 && (a.Length < 12 || a.Length > 17)) || !bool.TryParse(a[0], out enabled) || !bool.TryParse(a[1], out label))
                throw new InvalidDataException("Invalid health bar settings.");
            var n = new double[5];
            for (int i = 0; i < 5; i++)
                if (!double.TryParse(a[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i])
                    || double.IsNaN(n[i])
                    || double.IsInfinity(n[i])
                    || n[i] < 0
                    || n[i] > 1)
                    throw new InvalidDataException("Health bar values must be between 0 and 1.");
            int mask = 0;
            if (a.Length >= 8 && (!int.TryParse(a[7], out mask) || mask < 0 || mask > 7))
                throw new InvalidDataException("Invalid power sections.");
            bool titleOnly = false;
            if (a.Length >= 9 && !bool.TryParse(a[8], out titleOnly))
                throw new InvalidDataException("Invalid health bar settings.");
            int mode = 0;
            bool horizontal = false;
            double gap = .005;
            if (a.Length >= 12 && (!int.TryParse(a[9], out mode) || mode < 0 || mode > 3
                || !bool.TryParse(a[10], out horizontal)
                || !double.TryParse(a[11], NumberStyles.Float, CultureInfo.InvariantCulture, out gap)
                || !(gap >= 0 && gap <= .05)))
                throw new InvalidDataException("Invalid health bar display type or spacing.");
            int visibility = 0;
            if (a.Length >= 13 && (!int.TryParse(a[12], out visibility) || visibility < 0 || visibility > (int)BarVisibility.Combat))
                throw new InvalidDataException("Unknown bar visibility rule.");
            int alert = 0;
            if (a.Length >= 14 && (!int.TryParse(a[13], out alert) || (alert != 25 && alert != 50 && alert != 75 && !(alert == 0 && a.Length >= 15))))
                throw new InvalidDataException("Unknown integrity alert threshold.");
            bool segmentPercent = false;
            if (a.Length >= 15 && !bool.TryParse(a[14], out segmentPercent))
                throw new InvalidDataException("Invalid segment percentage setting.");
            int columns = 0;
            if (a.Length >= 16 && (!int.TryParse(a[15], out columns) || columns < 0 || columns > CustomHealthBars.MaxSegments))
                throw new InvalidDataException("Invalid segment column count.");
            int style = 0;
            if (a.Length == 17 && (!int.TryParse(a[16], out style) || style < 0 || style > (int)BarStyle.PipsTrail))
                throw new InvalidDataException("Unknown bar style.");
            double minWidth = mode == (int)BarMode.Individual && horizontal
                ? MinWidth / CustomHealthBars.MaxIndividual : MinWidth;
            if (n[2] < minWidth || n[2] > MaxWidth || n[3] < MinHeight || n[3] > MaxHeight)
                throw new InvalidDataException("Invalid health bar dimensions.");
            return new HealthBarLayout
            {
                AlertPercent = alert,
                Visibility = (BarVisibility)visibility,
                Mode = (BarMode)mode,
                Style = (BarStyle)style,
                Horizontal = horizontal,
                Gap = gap,
                PowerMask = mask,
                Enabled = enabled,
                Label = label,
                TitleOnly = titleOnly,
                SegmentPercent = segmentPercent, SegmentColumns = columns,
                X = n[0],
                Y = n[1],
                Width = n[2],
                Height = n[3],
                Opacity = n[4]
            };
        }

        public void Set(string field, string value)
        {
            int i = Array.IndexOf(new[]
            {
                "x",
                "y",
                "width",
                "height",
                "opacity"
            }, field);
            if (i < 0)
                throw new InvalidDataException("Unknown bar setting.");
            var a = Encode().Split(',');
            a[i + 2] = value;
            var updated = Parse(string.Join(",", a));
            X = updated.X;
            Y = updated.Y;
            Width = updated.Width;
            Height = updated.Height;
            Opacity = updated.Opacity;
        }
    }

    internal sealed class HealthBarSettings
    {
        public readonly HealthBarLayout[] Bars = new HealthBarLayout[ShipHealth.Names.Length];

        // Overall uses existing system totals. Only individual systems need member samples.
        public int SegmentMask(bool inCombat, bool alertsOnly = false)
        {
            int mask = 0;
            for (int i = 1; i < Bars.Length; i++)
            {
                var bar = Bars[i];
                if (bar.Enabled && bar.Mode == BarMode.Segmented &&
                    (bar.AlertPercent > 0 || (!alertsOnly && (bar.Visibility != BarVisibility.Combat || inCombat))))
                    mask |= 1 << i;
            }
            return mask;
        }

        public HealthBarSettings()
        {
            for (int i = 0; i < Bars.Length; i++)
                Bars[i] = new HealthBarLayout
                {
                    Y = .48 + i * .055
                };
        }

        public static HealthBarSettings Starter(bool combat)
        {
            var bars = new HealthBarSettings();
            for (int i = 0; i < bars.Bars.Length; i++)
            {
                var bar = bars.Bars[i];
                bar.Enabled = true;
                bar.Mode = BarMode.Combined;
                bar.TitleOnly = !combat && i != 0;
                if (i != 0 && (!combat || (i != 2 && i != 3 && i != 6)))
                    bar.Visibility = BarVisibility.RecentFault;
            }
            return bars;
        }

        public string Encode()
        {
            var a = new string[ShipHealth.Names.Length];
            for (int i = 0; i < Bars.Length; i++)
                a[i] = Bars[i].Encode();
            return string.Join(";", a);
        }

        public static HealthBarSettings Parse(string text)
        {
            var a = text.Split(';');
            if (a.Length != 6 && (a.Length != 7 && a.Length != 8) && a.Length != ShipHealth.Names.Length)
                throw new InvalidDataException("Invalid health bar layout count.");
            var result = new HealthBarSettings();
            for (int i = 0; i < a.Length; i++)
            {
                result.Bars[i] = HealthBarLayout.Parse(a[i]);
                if (result.Bars[i].Mode > BarMode.Segmented)
                    throw new InvalidDataException("Unsupported system bar type.");
            }
            return result;
        }
    }
}
