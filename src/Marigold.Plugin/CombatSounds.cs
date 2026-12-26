using System;
using System.Globalization;
using System.IO;

namespace Marigold
{
    // Optional sounds for combat events. Everything is off by default.
    internal sealed class CombatSoundSettings
    {
        public const int CueCount = 7;
        public bool Enemy, Torpedo;
        public int EnemyCue = 1, TorpedoCue = 3;

        public bool Any => Enemy || Torpedo;

        public string Encode()
        {
            return string.Join(",", Enemy ? "1" : "0", EnemyCue.ToString(CultureInfo.InvariantCulture),
                Torpedo ? "1" : "0", TorpedoCue.ToString(CultureInfo.InvariantCulture));
        }

        public static CombatSoundSettings Parse(string text)
        {
            var a = (text ?? "").Trim().Split(',');
            if (a.Length != 4
                || (a[0] != "0" && a[0] != "1") || (a[2] != "0" && a[2] != "1")
                || !int.TryParse(a[1], NumberStyles.None, CultureInfo.InvariantCulture, out int enemy) || enemy >= CueCount
                || !int.TryParse(a[3], NumberStyles.None, CultureInfo.InvariantCulture, out int torpedo) || torpedo >= CueCount)
                throw new InvalidDataException("Invalid combat sound settings.");
            return new CombatSoundSettings { Enemy = a[0] == "1", EnemyCue = enemy, Torpedo = a[2] == "1", TorpedoCue = torpedo };
        }
    }

    // Fires once when a signal appears after it has been quiet for a while, never continuously.
    internal sealed class SoundEdge
    {
        private readonly double quietSeconds, cooldownSeconds;
        private bool active, started;
        private double quietSince = double.NegativeInfinity, lastPlayed = double.NegativeInfinity;

        public SoundEdge(double quietSeconds, double cooldownSeconds)
        {
            this.quietSeconds = quietSeconds;
            this.cooldownSeconds = cooldownSeconds;
        }

        public void Reset()
        {
            active = false;
            started = false;
            quietSince = double.NegativeInfinity;
        }

        public bool Observe(double now, bool signal)
        {
            if (!started)
            {
                // Whatever is already there when watching starts is not news. Silence counts as long quiet.
                started = true;
                active = signal;
                return false;
            }
            if (!signal)
            {
                if (active) quietSince = now;
                active = false;
                return false;
            }
            if (active) return false;
            active = true;
            if (now - quietSince < quietSeconds || now - lastPlayed < cooldownSeconds) return false;
            lastPlayed = now;
            return true;
        }
    }
}
