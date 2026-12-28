using System;
using System.Collections.Generic;

namespace Marigold
{
    internal readonly struct MemberHealth
    {
        public readonly int State;
        public readonly double Remaining, Maximum;
        public double Fraction => Maximum > 0 ? Remaining / Maximum : 0;

        public MemberHealth(BlockSample expected, BlockSample? observed)
        {
            var kind = SnapshotComparison.Classify(expected, observed);
            State = kind == ChangeKind.Hull ? 0 : kind == ChangeKind.Damaged ? 1
                : kind == ChangeKind.NonFunctional ? 2 : kind == ChangeKind.Unknown ? 4 : 3;
            Maximum = State < 3 ? observed.Value.MaxIntegrity : expected.MaxIntegrity;
            if (!(Maximum > 0) || double.IsInfinity(Maximum))
                Maximum = 1;
            Remaining = State < 3 ? Math.Max(0, Math.Min(Maximum, observed.Value.Integrity)) : 0;
        }
    }

    // Aggregate on the observation worker. Unknown integrity must never read as destruction.
    internal sealed class IntegrityTotals
    {
        public readonly double[] Remaining = new double[5];
        public double Maximum, Missing, Unknown;
        public double KnownFraction => Unknown > 0 || Maximum <= 0 ? double.NaN : Sum / Maximum;
        public string Percent => Unknown > 0 || Maximum <= 0 ? "?" : Format(Sum / Maximum);
        public double Sum => Remaining[0] + Remaining[1] + Remaining[2];

        public static string Format(double fraction)
        {
            double rounded = Math.Round(100 * fraction, MidpointRounding.AwayFromZero);
            if (rounded == 0 && fraction > 0) return "<1%";
            if (rounded == 100 && fraction < 1) return ">99%";
            return rounded + "%";
        }

        public void Add(MemberHealth member)
        {
            Maximum += member.Maximum;
            Remaining[member.State] += member.Remaining;
            if (member.State == 3) Missing += member.Maximum;
            if (member.State == 4) Unknown += member.Maximum;
        }

        public void Merge(IntegrityTotals other)
        {
            Maximum += other.Maximum;
            Missing += other.Missing;
            Unknown += other.Unknown;
            for (int i = 0; i < 3; i++)
                Remaining[i] += other.Remaining[i];
        }
    }

    // Track each rule across samples. A cooldown limits chat messages, never observations.
    internal sealed class IntegrityAlerts
    {
        private sealed class Rule
        {
            public int Percent;
            public string Label;
            public bool Armed, Pending, Below, Seen;
        }

        private readonly Dictionary<string, Rule> rules = new Dictionary<string, Rule>();
        private readonly List<string> ready = new List<string>();
        private object baseline;
        private double nextMessage;

        public void Reset()
        {
            rules.Clear();
            baseline = null;
            nextMessage = 0;
        }

        public void Remove(string id) => rules.Remove(id);

        public void Begin(object reference)
        {
            if (!ReferenceEquals(baseline, reference))
            {
                Reset();
                baseline = reference;
            }
            foreach (var rule in rules.Values)
                rule.Seen = false;
        }

        // Only a complete observation can retire a rule. Frames between builds cannot.
        public void EndSample()
        {
            ready.Clear();
            foreach (var pair in rules)
                if (!pair.Value.Seen)
                    ready.Add(pair.Key);
            foreach (string id in ready)
                rules.Remove(id);
        }

        public void Observe(string id, string label, int percent, IntegrityTotals totals)
        {
            if (percent == 0 || totals.Maximum <= 0)
            {
                rules.Remove(id);
                return;
            }
            if (!rules.TryGetValue(id, out var rule) || rule.Percent != percent)
                rules[id] = rule = new Rule { Percent = percent };
            rule.Seen = true;
            rule.Label = label;
            double limit = totals.Maximum * (percent / 100d);
            // An unknown member can be anywhere between empty and full. Never guess
            // its integrity or announce a crossing until the upper bound confirms it.
            rule.Below = totals.Sum + totals.Unknown < limit;
            if (totals.Sum >= limit)
            {
                rule.Armed = true;
                rule.Pending = false;
            }
            else if (rule.Below && rule.Armed)
            {
                rule.Armed = false;
                rule.Pending = true;
            }
        }

        public string Drain(double now)
        {
            if (now < nextMessage) return null;
            ready.Clear();
            foreach (var rule in rules.Values)
            {
                if (!rule.Pending || !rule.Below) continue;
                ready.Add(rule.Label + " <" + rule.Percent + "%");
                rule.Pending = false;
            }
            if (ready.Count == 0) return null;
            nextMessage = now + 5;
            return string.Join(", ", ready);
        }
    }

    internal sealed class ShipHealth
    {
        public static readonly string[] Names =
        {
            "Overall",
            "Armor",
            "Power",
            "Thrusters",
            "Utility",
            "Cargo",
            "Offensive",
            "Tools"
        };
        // Blue, yellow, orange, red, gray. Replacements count as an absent expected block.
        public readonly int[, ] Counts = new int[Names.Length, 5];
        public readonly IntegrityTotals[] Integrity = Totals(Names.Length);
        public readonly IntegrityTotals[] PowerIntegrity = Totals(4);

        private static IntegrityTotals[] Totals(int size)
        {
            var totals = new IntegrityTotals[size];
            for (int i = 0; i < size; i++) totals[i] = new IntegrityTotals();
            return totals;
        }

        public bool HasBaseline;
        public static readonly string[] PowerNames =
        {
            "Reactors",
            "Batteries",
            "Solar",
            "Other"
        };
        public readonly int[, ] PowerCounts = new int[4, 5];

        public static int PowerType(string definition)
        {
            string type = (definition ?? "").Split('/')[0].ToLowerInvariant();
            return type.Contains("reactor") ? 0 : type.Contains("battery") ? 1 : type.Contains("solar") ? 2 : 3;
        }

        public int[, ] PowerSections(int mask)
        {
            var counts = new int[4, 5];
            for (int type = 0; type < 4; type++)
                for (int state = 0; state < 5; state++)
                    counts[type < 3 && (mask & (1 << type)) != 0 ? type : 3, state] += PowerCounts[type, state];
            return counts;
        }

        private int cachedMask = -1;
        private readonly IntegrityTotals[] powerSections = new IntegrityTotals[4];

        public IntegrityTotals PowerSection(int mask, int section)
        {
            if (cachedMask != mask)
            {
                for (int i = 0; i < 4; i++) powerSections[i] = new IntegrityTotals();
                for (int i = 0; i < 4; i++)
                    powerSections[i < 3 && (mask & (1 << i)) != 0 ? i : 3].Merge(PowerIntegrity[i]);
                cachedMask = mask;
            }
            return powerSections[section];
        }

        public int Total(int group)
        {
            int total = 0;
            for (int i = 0; i < 5; i++)
                total += Counts[group, i];
            return total;
        }

        public static int Group(string definition)
        {
            switch (DisplayFilter.Category(definition))
            {
                case "armor":
                    return 1;
                case "power":
                    return 2;
                case "thrusters":
                    return 3;
                case "cargo":
                    return 5;
                case "weapons":
                    return 6;
                case "tools":
                    return 7;
                default:
                    return 4;
            }
        }

        // Scope both lookups to this observation. Definition classifications can
        // change when the player switches worlds or mod sets.
        internal sealed class Observation
        {
            private readonly BlockSample[] blocks;
            private readonly Dictionary<Point3, int> indices;
            private readonly Dictionary<string, int> groups = new Dictionary<string, int>();

            public Observation(BlockSample[] observed)
            {
                blocks = observed;
                indices = new Dictionary<Point3, int>(blocks.Length);
                for (int i = 0; i < blocks.Length; i++)
                    indices[blocks[i].Position] = i;
            }

            public MemberHealth Health(BlockSample expected)
            {
                return new MemberHealth(expected, indices.TryGetValue(expected.Position, out int index)
                    ? (BlockSample?)blocks[index] : null);
            }

            public int GroupFor(string definition)
            {
                string key = definition ?? "";
                if (!groups.TryGetValue(key, out int group))
                    groups[key] = group = Group(definition);
                return group;
            }
        }

        public const int SegmentLimit = 100;
        private List<IntegrityTotals>[] segments;

        public int SegmentCount(int group)
        {
            if (!HasBaseline) return 0;
            if (group == 0) return Names.Length - 1;
            return Total(group) > SegmentLimit ? 0 : segments?[group]?.Count ?? 0;
        }

        public IntegrityTotals Segment(int group, int slot)
            => group == 0 ? Integrity[slot + 1] : segments[group][slot];

        public static ShipHealth Build(BlockSample[] reference, BlockSample[] current, int segmentMask = 0)
        {
            var result = new ShipHealth
            {
                HasBaseline = reference != null
            };
            if (reference == null)
                return result;
            var live = new Observation(current);
            foreach (var expected in reference)
            {
                var member = live.Health(expected);
                int state = member.State;
                result.Integrity[0].Add(member);
                result.Counts[0, state]++;
                int group = live.GroupFor(expected.Definition);
                result.Counts[group, state]++;
                result.Integrity[group].Add(member);
                if ((segmentMask & (1 << group)) != 0)
                {
                    if (result.segments == null) result.segments = new List<IntegrityTotals>[Names.Length];
                    var list = result.segments[group] ?? (result.segments[group] = new List<IntegrityTotals>());
                    if (list.Count < SegmentLimit)
                    {
                        var totals = new IntegrityTotals();
                        totals.Add(member);
                        list.Add(totals);
                    }
                }
                if (group == 2)
                {
                    int type = PowerType(expected.Definition);
                    result.PowerCounts[type, state]++;
                    result.PowerIntegrity[type].Add(member);
                }
            }

            return result;
        }
    }
}
