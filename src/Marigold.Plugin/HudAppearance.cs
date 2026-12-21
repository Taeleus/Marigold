using System;
using System.Globalization;
using System.IO;

namespace Marigold
{
    internal sealed class HudAppearance
    {
        public const int SdWireframe = 0;
        public const int Outlines = 1;
        public const int FaultsWithFills = 2;
        public const int FaultOutlines = 3;
        public const int HdWireframe = 4;
        public const int Textured = 5;
        public const int Monochrome = 6;
        public bool UsesShipModel => Rendering == Textured || Rendering == Monochrome;
        public const double MinBackgroundSize = .05, MaxBackgroundSize = .95;
        // The expanded ship can grow past the point where it fills the screen. The compact view stops at .7.
        public const double MaxExpandedSize = 1;

        private const double DefaultShipOpacity = .7;
        private const double DefaultExpandedX = .5;
        private const double DefaultSize = .32;
        public double Outline = 1, Fill = 1, Pulse = 1;
        private bool scaleBackgroundWithShip = true;

        // Where the ship display sits and how it looks in one view. Compact and expanded each keep their own.
        public sealed class ViewLook
        {
            public double X, Y = .12, Background = .75, ShipOpacity = DefaultShipOpacity;
            private double size = DefaultSize, backgroundWidth = DefaultSize, backgroundHeight = DefaultSize;
            internal double LinkedWidth, LinkedHeight;

            public ViewLook(double x)
            {
                X = x;
            }

            public double Size
            {
                get { return size; }
                set { size = value; LinkedWidth = 0; }
            }

            public double BackgroundWidth
            {
                get { return backgroundWidth; }
                set { backgroundWidth = value; LinkedWidth = 0; }
            }

            public double BackgroundHeight
            {
                get { return backgroundHeight; }
                set { backgroundHeight = value; LinkedWidth = 0; }
            }

            public ViewLook Copy()
            {
                return new ViewLook(X)
                {
                    Y = Y, Background = Background, ShipOpacity = ShipOpacity, size = size,
                    backgroundWidth = backgroundWidth, backgroundHeight = backgroundHeight,
                    LinkedWidth = LinkedWidth, LinkedHeight = LinkedHeight
                };
            }

            public void ResizeShip(double newSize, bool scaleBackground)
            {
                if (scaleBackground && newSize != Size)
                {
                    if (LinkedWidth == 0)
                    {
                        LinkedWidth = BackgroundWidth / Size;
                        LinkedHeight = BackgroundHeight / Size;
                    }
                    // Clamp the visible panel without changing its reference proportions.
                    double minimum = MinBackgroundSize / Math.Min(LinkedWidth, LinkedHeight);
                    double maximum = MaxBackgroundSize / Math.Max(LinkedWidth, LinkedHeight);
                    double factor = Math.Max(minimum, Math.Min(maximum, newSize));
                    backgroundWidth = ClampBackgroundSize(LinkedWidth * factor);
                    backgroundHeight = ClampBackgroundSize(LinkedHeight * factor);
                }
                size = newSize;
            }
        }

        public ViewLook Compact = new ViewLook(.98);
        public ViewLook Expanded = new ViewLook(DefaultExpandedX);

        public ViewLook View(bool expanded)
        {
            return expanded ? Expanded : Compact;
        }

        // The compact view, under the names older code and saved layouts use.
        public double X { get { return Compact.X; } set { Compact.X = value; } }
        public double Y { get { return Compact.Y; } set { Compact.Y = value; } }
        public double Background { get { return Compact.Background; } set { Compact.Background = value; } }
        public double Size { get { return Compact.Size; } set { Compact.Size = value; } }
        public double BackgroundWidth { get { return Compact.BackgroundWidth; } set { Compact.BackgroundWidth = value; } }
        public double BackgroundHeight { get { return Compact.BackgroundHeight; } set { Compact.BackgroundHeight = value; } }
        public double ShipOpacity { get { return Compact.ShipOpacity; } set { Compact.ShipOpacity = value; } }
        public double ExpandedX { get { return Expanded.X; } set { Expanded.X = value; } }
        public bool NewDamagePulse = true;
        public int Rendering = HdWireframe;
        public double ContextOpacity = .15;
        public string HealthyBarColor = "3296FF";
        public bool MatchHealthyBarColor;
        public bool ShowShipLabel = true;
        public bool ScaleBackgroundWithShip
        {
            get { return scaleBackgroundWithShip; }
            set
            {
                if (scaleBackgroundWithShip != value)
                    Compact.LinkedWidth = Expanded.LinkedWidth = 0;
                scaleBackgroundWithShip = value;
            }
        }

        public bool DrawFills
        {
            get
            {
                return Rendering != Outlines && Rendering != FaultOutlines;
            }
        }

        public bool DrawHull
        {
            get
            {
                return Rendering != FaultsWithFills && Rendering != FaultOutlines;
            }
        }

        public string Colors = "50DCDC,FF3737,DCCD41,DC64FF,5AFF78,BEBEBE,FF8214";

        private static string N(double x)
        {
            return x.ToString("R", CultureInfo.InvariantCulture);
        }

        public string Encode()
        {
            return string.Join(
                ";",
                new[]
                {
                    N(X),
                    N(Y),
                    N(Size),
                    N(Background),
                    N(Outline),
                    N(Fill),
                    N(Pulse),
                    Colors,
                    NewDamagePulse.ToString(),
                    Rendering.ToString(CultureInfo.InvariantCulture),
                    N(ContextOpacity),
                    HealthyBarColor,
                    MatchHealthyBarColor.ToString(),
                    N(ShipOpacity),
                    N(ExpandedX),
                    ShowShipLabel.ToString(),
                    N(BackgroundWidth),
                    N(BackgroundHeight),
                    ScaleBackgroundWithShip.ToString(),
                    N(Compact.LinkedWidth == 0 ? BackgroundWidth / Size : Compact.LinkedWidth),
                    N(Compact.LinkedWidth == 0 ? BackgroundHeight / Size : Compact.LinkedHeight),
                    // The expanded view's own look. X is the expanded horizontal position above.
                    N(Expanded.Y),
                    N(Expanded.Size),
                    N(Expanded.BackgroundWidth),
                    N(Expanded.BackgroundHeight),
                    N(Expanded.Background),
                    N(Expanded.ShipOpacity),
                    N(Expanded.LinkedWidth == 0 ? Expanded.BackgroundWidth / Expanded.Size : Expanded.LinkedWidth),
                    N(Expanded.LinkedWidth == 0 ? Expanded.BackgroundHeight / Expanded.Size : Expanded.LinkedHeight)
                }
            );
        }

        public static HudAppearance Parse(string text)
        {
            var a = text.Split(';');
            if (a.Length != 8 && a.Length != 9 && a.Length != 10 && a.Length != 13 && a.Length != 14 && a.Length != 15
                && a.Length != 16 && a.Length != 18 && a.Length != 19 && a.Length != 21 && a.Length != 29)
                throw new InvalidDataException("Invalid HUD appearance.");
            var n = new double[7];
            for (int i = 0; i < 7; i++)
                if (!double.TryParse(a[i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i])
                    || double.IsNaN(n[i])
                    || double.IsInfinity(n[i])
                    || n[i] < 0
                    || n[i] > (i == 2 ? .7 : 1))
                    throw new InvalidDataException("HUD values outside range.");
            if (n[2] < .12)
                throw new InvalidDataException("HUD size must be 0.12 to 0.7.");
            var colors = a[7].Split(',');
            if (colors.Length != 7)
                throw new InvalidDataException("Expected seven RGB colors.");
            foreach (var c in colors)
            {
                uint color;
                if (c.Length != 6 || !uint.TryParse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out color))
                    throw new InvalidDataException("Use six hex digits for colors.");
            }

            bool fresh = true;
            if (a.Length >= 9 && !bool.TryParse(a[8], out fresh))
                throw new InvalidDataException("Invalid damage pulse toggle.");
            int rendering = HdWireframe;
            // Earlier dev layouts stored a separate textured toggle before model opacity.
            bool texturedShip = false;
            bool legacyStyle = a.Length == 15 && bool.TryParse(a[13], out texturedShip);
            bool unifiedRendering = a.Length >= 14 && !legacyStyle;
            if (a.Length >= 10 && (!int.TryParse(a[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out rendering)
                || rendering < SdWireframe || rendering > (unifiedRendering ? Monochrome : FaultOutlines)))
                throw new InvalidDataException("Invalid rendering mode.");
            if (!unifiedRendering && rendering == SdWireframe)
                rendering = HdWireframe; // The earlier default Full display moves to HD Wireframe.
            if (rendering == FaultsWithFills)
                rendering = HdWireframe;
            else if (rendering == FaultOutlines)
                rendering = Outlines;
            double context = .15;
            string healthy = "3296FF";
            bool matchHealthy = false;
            if (a.Length >= 13)
            {
                uint color;
                if (!double.TryParse(a[10], NumberStyles.Float, CultureInfo.InvariantCulture, out context)
                    || double.IsNaN(context) || double.IsInfinity(context) || context < 0 || context > 1)
                    throw new InvalidDataException("Other systems opacity must be between 0 and 1.");
                healthy = a[11];
                if (healthy.Length != 6 || !uint.TryParse(healthy, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out color))
                    throw new InvalidDataException("Use six hex digits for the healthy bar color.");
                if (!bool.TryParse(a[12], out matchHealthy))
                    throw new InvalidDataException("Invalid healthy bar color link.");
            }
            double shipOpacity = DefaultShipOpacity;
            if (texturedShip)
                rendering = Textured;
            if (a.Length >= 14 && (!double.TryParse(a[legacyStyle ? 14 : 13], NumberStyles.Float, CultureInfo.InvariantCulture, out shipOpacity)
                || double.IsNaN(shipOpacity) || double.IsInfinity(shipOpacity) || shipOpacity < 0 || shipOpacity > 1))
                throw new InvalidDataException("Textured ship opacity must be between 0 and 1.");
            double expandedX = DefaultExpandedX;
            if (a.Length >= 15 && !legacyStyle
                && (!double.TryParse(a[14], NumberStyles.Float, CultureInfo.InvariantCulture, out expandedX)
                    || double.IsNaN(expandedX) || double.IsInfinity(expandedX) || expandedX < 0 || expandedX > 1))
                throw new InvalidDataException("Expanded horizontal position must be between 0 and 1.");
            bool showShipLabel = true;
            if (a.Length >= 16 && !bool.TryParse(a[15], out showShipLabel))
                throw new InvalidDataException("Invalid ship label visibility.");
            bool scaleBackgroundWithShip = false;
            if (a.Length >= 19 && !bool.TryParse(a[18], out scaleBackgroundWithShip))
                throw new InvalidDataException("Invalid background scale link.");
            var appearance = new HudAppearance
            {
                ContextOpacity = context,
                HealthyBarColor = healthy,
                MatchHealthyBarColor = matchHealthy,
                ShipOpacity = shipOpacity,
                Rendering = rendering,
                NewDamagePulse = fresh,
                X = n[0],
                ExpandedX = expandedX,
                ShowShipLabel = showShipLabel,
                Y = n[1],
                Size = n[2],
                BackgroundWidth = a.Length >= 18 ? ParseBackgroundSize(a[16]) : n[2],
                BackgroundHeight = a.Length >= 18 ? ParseBackgroundSize(a[17]) : n[2],
                ScaleBackgroundWithShip = scaleBackgroundWithShip,
                Background = n[3],
                Outline = n[4],
                Fill = n[5],
                Pulse = n[6],
                Colors = a[7]
            };
            if (a.Length >= 21)
            {
                appearance.Compact.LinkedWidth = ParseBackgroundRatio(a[19]);
                appearance.Compact.LinkedHeight = ParseBackgroundRatio(a[20]);
                CheckLinkedRatio(appearance.Compact);
            }
            // Layouts saved before the views were separated give both views the same look.
            var expandedView = appearance.Compact.Copy();
            expandedView.X = expandedX;
            if (a.Length == 29)
            {
                expandedView = new ViewLook(expandedX)
                {
                    Y = ParseUnit(a[21], "Expanded vertical position"),
                    Background = ParseUnit(a[25], "Expanded background opacity"),
                    ShipOpacity = ParseUnit(a[26], "Expanded textured ship opacity")
                };
                double expandedSize = double.TryParse(a[22], NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedSize)
                    && parsedSize >= .12 && parsedSize <= MaxExpandedSize ? parsedSize
                    : throw new InvalidDataException("Expanded HUD size must be 0.12 to 1.");
                expandedView.Size = expandedSize;
                expandedView.BackgroundWidth = ParseBackgroundSize(a[23]);
                expandedView.BackgroundHeight = ParseBackgroundSize(a[24]);
                expandedView.LinkedWidth = ParseBackgroundRatio(a[27]);
                expandedView.LinkedHeight = ParseBackgroundRatio(a[28]);
                CheckLinkedRatio(expandedView);
            }
            appearance.Expanded = expandedView;
            return appearance;
        }

        private static void CheckLinkedRatio(ViewLook view)
        {
            if (Math.Max(view.LinkedWidth, view.LinkedHeight) * MinBackgroundSize
                > Math.Min(view.LinkedWidth, view.LinkedHeight) * MaxBackgroundSize + 1e-12)
                throw new InvalidDataException("Linked background proportions exceed the size limits.");
        }

        private static double ParseUnit(string text, string name)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                || double.IsNaN(value) || double.IsInfinity(value) || value < 0 || value > 1)
                throw new InvalidDataException(name + " must be between 0 and 1.");
            return value;
        }

        private static double ParseBackgroundSize(string text)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double size)
                || !(size >= MinBackgroundSize && size <= MaxBackgroundSize))
                throw new InvalidDataException("Background width and height must be 0.05 to 0.95.");
            return size;
        }

        private static double ParseBackgroundRatio(string text)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double ratio)
                || !(ratio >= MinBackgroundSize / MaxExpandedSize && ratio <= MaxBackgroundSize / .12))
                throw new InvalidDataException("Invalid linked background proportions.");
            return ratio;
        }

        public void ResizeShip(double size)
        {
            Compact.ResizeShip(size, ScaleBackgroundWithShip);
        }

        internal static double ClampBackgroundSize(double size)
        {
            return Math.Max(MinBackgroundSize, Math.Min(MaxBackgroundSize, size));
        }

        private string cachedColors;
        private uint[] rgb;

        public uint Color(int kind)
        {
            if (cachedColors != Colors)
            {
                var values = Colors.Split(',');
                rgb = new uint[7];
                for (int i = 0; i < 7; i++)
                    rgb[i] = uint.Parse(values[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                cachedColors = Colors;
            }

            return rgb[kind];
        }

        public uint HealthBarColor(int state)
        {
            if (state == 0)
                return MatchHealthyBarColor
                    ? Color((int)ChangeKind.Hull)
                    : uint.Parse(HealthyBarColor, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var kind = state == 1 ? ChangeKind.Damaged
                : state == 2 ? ChangeKind.NonFunctional
                : state == 3 ? ChangeKind.Missing : ChangeKind.Unknown;
            return Color((int)kind);
        }

        public void Set(string field, string value)
        {
            var a = Encode().Split(';');
            int index = Array.IndexOf(new[]
            {
                "x",
                "y",
                "size",
                "background",
                "outline",
                "fill",
                "pulse",
                "colors",
                "fresh",
                "rendering",
                "context",
                "healthy",
                "matchhealthy",
                "shipopacity",
                "expandedx"
            }, field);
            if (index < 0)
                throw new InvalidOperationException("Unknown appearance setting.");
            a[index] = value;
            var parsed = Parse(string.Join(";", a));
            if (field == "size")
                ResizeShip(parsed.Size);
            X = parsed.X;
            ExpandedX = parsed.ExpandedX;
            Y = parsed.Y;
            Background = parsed.Background;
            Outline = parsed.Outline;
            Fill = parsed.Fill;
            Pulse = parsed.Pulse;
            Colors = parsed.Colors;
            NewDamagePulse = parsed.NewDamagePulse;
            Rendering = parsed.Rendering;
            ContextOpacity = parsed.ContextOpacity;
            HealthyBarColor = parsed.HealthyBarColor;
            MatchHealthyBarColor = parsed.MatchHealthyBarColor;
            ShipOpacity = parsed.ShipOpacity;
            ShowShipLabel = parsed.ShowShipLabel;
        }
    }
}
