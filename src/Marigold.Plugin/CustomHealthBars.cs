using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Marigold
{
    // Patterns are evaluated only during a membership refresh, never during HUD drawing.
    internal sealed class BarNameMatch
    {
        private readonly Regex regex;
        private readonly string[][] alternatives;
        private readonly Stopwatch elapsed = new Stopwatch();

        public BarNameMatch(string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > 128)
                throw new InvalidOperationException("Enter a name pattern of 1 to 128 characters.");
            if (pattern.StartsWith("regex:", StringComparison.OrdinalIgnoreCase))
            {
                string expression = pattern.Substring(6).Trim();
                if (expression.Length == 0) throw new InvalidOperationException("Enter a regular expression after regex:.");
                try
                {
                    regex = new Regex(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                        TimeSpan.FromMilliseconds(5));
                }
                catch (ArgumentException) { throw new InvalidOperationException("Invalid regular expression."); }
                return;
            }
            string[] patterns = pattern.Split(';');
            alternatives = new string[patterns.Length][];
            for (int i = 0; i < patterns.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(patterns[i])) throw new InvalidOperationException("Remove the empty name pattern.");
                alternatives[i] = patterns[i].Trim().Split(new[] { '*', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            }
        }

        public bool Matches(string name)
        {
            if (name == null) return false;
            if (regex != null)
            {
                elapsed.Start();
                try
                {
                    bool match = regex.IsMatch(name);
                    if (elapsed.ElapsedMilliseconds >= 10) throw new RegexMatchTimeoutException();
                    return match;
                }
                catch (RegexMatchTimeoutException)
                {
                    throw new InvalidOperationException("Name match timed out. Simplify the expression.");
                }
                finally { elapsed.Stop(); }
            }
            foreach (var parts in alternatives)
            {
                int offset = 0;
                foreach (string part in parts)
                {
                    int at = name.IndexOf(part, offset, StringComparison.OrdinalIgnoreCase);
                    if (at < 0) { offset = -1; break; }
                    offset = at + part.Length;
                }
                if (offset >= 0) return true;
            }
            return false;
        }
    }

    internal static class LiveMembers
    {
        // A rename removes the member. A destroyed block keeps its slot until the session ends.
        public static CustomHealthBar Resolve(CustomHealthBar rule, CustomHealthBar previous,
            Dictionary<Point3, BlockSample> members, Func<Point3, bool> present)
        {
            if (previous != null && rule.Pattern == previous.Pattern && rule.GroupName == previous.GroupName)
                foreach (var old in previous.Members)
                    if (!present(old.Position) && members.Count < CustomHealthBars.MaximumMembers)
                        members[old.Position] = old;
            if (members.Count == 0) return null;
            var bar = rule.Copy();
            if (bar.Layout.Mode == BarMode.Individual && members.Count > CustomHealthBars.MaxIndividual)
                bar.Layout.Mode = BarMode.Combined;
            var ordered = new List<BlockSample>(members.Values);
            ordered.Sort((a, b) =>
            {
                int x = a.Position.X.CompareTo(b.Position.X);
                int y = a.Position.Y.CompareTo(b.Position.Y);
                return x != 0 ? x : y != 0 ? y : a.Position.Z.CompareTo(b.Position.Z);
            });
            bar.Members = ordered.ToArray();
            return bar;
        }
    }

    internal static class DefaultBars
    {
        public static IEnumerable<CustomHealthBar> Inherited(List<CustomHealthBar> templates,
            List<CustomHealthBar> own, bool shipLayout)
        {
            if (shipLayout) yield break;
            foreach (var bar in templates)
                if (!own.Exists(item => string.Equals(item.Name, bar.Name, StringComparison.OrdinalIgnoreCase)))
                    yield return bar;
        }

        public static int Merge(List<CustomHealthBar> defaults, IEnumerable<CustomHealthBar> sources)
        {
            int count = 0;
            foreach (var source in sources)
            {
                if (!source.Live && string.IsNullOrWhiteSpace(source.GroupName)) continue;
                var template = Template(source);
                int index = defaults.FindIndex(item => string.Equals(item.Name, template.Name, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    template.Id = defaults[index].Id;
                    defaults[index] = template;
                }
                else
                {
                    if (defaults.Count >= CustomHealthBars.MaximumBars) throw new InvalidOperationException("Limit: 16 default bars.");
                    defaults.Add(template);
                }
                count++;
            }
            return count;
        }

        public static CustomHealthBar Template(CustomHealthBar bar)
        {
            if ((!bar.Live && string.IsNullOrWhiteSpace(bar.GroupName)) || string.IsNullOrWhiteSpace(bar.Name)
                || bar.Name.Length > 128 || bar.GroupName.Length > 256 || bar.Live && bar.GroupName.Length > 0
                || bar.Layout.PowerMask != 0)
                throw new InvalidOperationException("Choose a named group or name match and enter a bar name.");
            if (bar.Live) new BarNameMatch(bar.Pattern);
            return new CustomHealthBar { Name = bar.Name.Trim(), GroupName = bar.GroupName,
                Pattern = bar.Pattern, Layout = bar.Layout.Copy() };
        }

        private static string Pack(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        private static string Unpack(string s) => Encoding.UTF8.GetString(Convert.FromBase64String(s));
        public static string Encode(List<CustomHealthBar> bars)
        {
            var lines = new List<string>();
            foreach (var bar in bars)
                lines.Add(string.Join("\t", bar.Id, Pack(bar.Name), Pack(bar.GroupName), Pack(bar.Pattern), bar.Layout.Encode()));
            return string.Join("\n", lines);
        }

        public static List<CustomHealthBar> Parse(string text)
        {
            var bars = new List<CustomHealthBar>();
            foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var a = line.Split('\t');
                if (a.Length != 5 || !Guid.TryParseExact(a[0], "N", out _) || bars.Count >= CustomHealthBars.MaximumBars)
                    throw new InvalidDataException("Invalid default bar list.");
                var bar = Template(new CustomHealthBar { Name = Unpack(a[1]), GroupName = Unpack(a[2]),
                    Pattern = Unpack(a[3]), Layout = HealthBarLayout.Parse(a[4]) });
                bar.Id = a[0];
                if (bars.Exists(b => b.Id == bar.Id || string.Equals(b.Name, bar.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Duplicate default bar.");
                bars.Add(bar);
            }
            return bars;
        }
    }

    // Members are expected baseline blocks, not the current contents of a terminal group.
    // Keeping that snapshot makes a destroyed member stay missing until it is repaired.
    internal sealed class CustomHealthBar
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "Custom bar";
        public string GroupName = "";
        public string Pattern = "";
        public bool Live => Pattern.Length != 0;
        // Only a new, unsaved duplicate borrows another bar's observations.
        public string PreviewSourceId;

        // Only set on a combat draft that inherited this bar from cruise. The snapshot
        // distinguishes an actual combat edit from a later move in the cruise editor.
        private string inheritedLayout;
        // Encode omits the ownership flags. After switching views an override
        // can match the original snapshot even though cruise has since changed.
        private bool HasOverrides => Layout.OwnStyle || Layout.OwnColumns || Layout.OwnPercent;
        public bool FollowsCruise => inheritedLayout != null && !HasOverrides && Layout.Encode() == inheritedLayout;

        // Cruise may temporarily match an existing combat setting. Editing another
        // bar must not drop that override when the two look the same.
        public bool NeedsCombatLayout(HealthBarLayout cruise)
            => HasOverrides || (!FollowsCruise && (cruise == null || Layout.Encode() != cruise.Encode()));

        public void InheritLayout(HealthBarLayout normal)
        {
            inheritedLayout = normal.Encode();
            Layout = HealthBarLayout.Parse(inheritedLayout);
        }
        // Transient, indexed by display slot. Never persisted or copied into a draft.
        public double[] FaultUntil = null;
        public HealthBarLayout Layout = new HealthBarLayout
        {
            Enabled = true,
            Y = .80
        };
        public BlockSample[] Members = new BlockSample[0];

        public Dictionary<int, string> Aliases = new Dictionary<int, string>();

        public string Caption(int index)
        {
            return Aliases.TryGetValue(index, out var alias) ? alias : Name + " " + (index + 1);
        }

        public void Swap(int a, int b)
        {
            var member = Members[a];
            Members[a] = Members[b];
            Members[b] = member;
            Aliases.TryGetValue(a, out var first);
            Aliases.TryGetValue(b, out var second);
            Aliases.Remove(a);
            Aliases.Remove(b);
            if (first != null) Aliases[b] = first;
            if (second != null) Aliases[a] = second;
        }

        public CustomHealthBar Copy()
        {
            return new CustomHealthBar
            {
                Id = Id,
                Name = Name,
                GroupName = GroupName,
                Pattern = Pattern,
                Layout = Layout.Copy(),
                Aliases = new Dictionary<int, string>(Aliases),
                Members = (BlockSample[])Members.Clone()
            };
        }
    }

    internal static class CustomHealthBars
    {
        public const int MaxIndividual = 100, MaxSegments = 512;
        public const int MaximumBars = 16;
        public const int MaximumMembers = 250000;

        public static ShipProfile WithLayouts(ShipProfile profile, List<CustomHealthBar> drafts)
        {
            ShipProfile updated = null;
            foreach (var draft in drafts)
            {
                int index = profile.CustomBars.FindIndex(bar => bar.Id == draft.Id);
                if (index < 0)
                    continue;
                string layout = draft.Layout.Encode();
                if (layout == profile.CustomBars[index].Layout.Encode())
                    continue;
                if (updated == null)
                    updated = profile.Copy();
                updated.CustomBars[index].Layout = HealthBarLayout.Parse(layout);
            }
            return updated;
        }

        public static CustomHealthBar Duplicate(CustomHealthBar original)
        {
            var copy = original.Copy();
            copy.PreviewSourceId = original.Id;
            copy.Id = Guid.NewGuid().ToString("N");
            int length = Math.Min(121, original.Name.Length);
            if (char.IsHighSurrogate(original.Name[length - 1])) length--;
            copy.Name = original.Name.Substring(0, length) + " (copy)";
            copy.Layout.Y += copy.Layout.Y > .9 ? -.06 : .06;
            return copy;
        }

        internal sealed class GroupImport
        {
            public int Added, Existing, Unmatched, Oversized, Full;
        }

        internal static GroupImport MatchGroups(ShipProfile destination, IEnumerable<CustomHealthBar> templates,
            Func<string, BlockSample[]> resolve, Action<CustomHealthBar> label)
        {
            var report = new GroupImport();
            int remaining = MaximumMembers;
            foreach (var saved in destination.CustomBars)
                remaining -= saved.Members.Length;

            foreach (var template in templates)
            {
                string group = template.GroupName;
                if (string.IsNullOrEmpty(group)) continue;
                if (destination.CustomBars.Exists(bar => bar.GroupName == group))
                {
                    report.Existing++;
                    continue;
                }
                if (destination.CustomBars.Count >= MaximumBars || remaining == 0)
                {
                    report.Full++;
                    continue;
                }
                var members = resolve(group);
                if (members == null || members.Length == 0)
                {
                    report.Unmatched++;
                    continue;
                }
                if ((template.Layout.Mode == BarMode.Individual && members.Length > MaxIndividual)
                    || (template.Layout.Mode == BarMode.Segmented && members.Length > MaxSegments))
                {
                    report.Oversized++;
                    continue;
                }
                if (members.Length > remaining)
                {
                    report.Full++;
                    continue;
                }
                var copy = MatchGroup(template, members);
                label?.Invoke(copy);
                destination.CustomBars.Add(copy);
                remaining -= members.Length;
                report.Added++;
            }
            return report;
        }

        public static CustomHealthBar MatchGroup(CustomHealthBar template, BlockSample[] members)
        {
            var bar = Create(template.Name, template.GroupName, members);
            // Member positions, order and aliases belong to the destination ship.
            bar.Layout = template.Layout.Copy();
            ValidateBar(bar);
            return bar;
        }

        public static CustomHealthBar Create(string name, string groupName, IEnumerable<BlockSample> members)
        {
            var bar = new CustomHealthBar
            {
                Name = (name ?? "").Trim(),
                GroupName = groupName ?? "",
                Members = CopyMembers(members)
            };
            bar.Layout.Mode = bar.GroupName.Length > 0 && bar.Members.Length <= MaxSegments
                ? BarMode.Segmented : BarMode.Combined;
            bar.Layout.SegmentPercent = bar.Layout.Mode == BarMode.Segmented;
            ValidateBar(bar);
            return bar;
        }

        // Deliberate refresh changes membership, while preserving the bar's identity and layout.
        public static CustomHealthBar Refresh(CustomHealthBar bar, IEnumerable<BlockSample> members)
        {
            if (bar == null)
                throw new ArgumentNullException("bar");
            var updated = bar.Copy();
            // Terminal group enumeration order can change after a reconnect.
            var incoming = CopyMembers(members);
            var pending = new Dictionary<Point3, BlockSample>();
            foreach (var item in incoming) pending.Add(item.Position, item);
            var ordered = new List<BlockSample>();
            updated.Aliases.Clear();
            for (int i = 0; i < bar.Members.Length; i++)
            {
                var old = bar.Members[i];
                if (!pending.TryGetValue(old.Position, out var item) || !SameMember(old, item))
                    continue;
                pending.Remove(old.Position);
                if (ordered.Count < MaxSegments && bar.Aliases.TryGetValue(i, out var alias))
                    updated.Aliases[ordered.Count] = alias;
                ordered.Add(item);
            }
            foreach (var item in incoming)
                if (pending.ContainsKey(item.Position))
                    ordered.Add(item);
            updated.Members = ordered.ToArray();
            ValidateBar(updated);
            return updated;
        }

        private static BlockSample[] CopyMembers(IEnumerable<BlockSample> members)
        {
            if (members == null)
                throw new ArgumentNullException("members");
            var result = new List<BlockSample>();
            var positions = new HashSet<Point3>();
            foreach (var member in members)
            {
                if (!positions.Add(member.Position))
                    throw new InvalidOperationException("A block can belong to a custom bar only once.");
                if (result.Count >= MaximumMembers)
                    throw new InvalidOperationException("Custom bars support at most 250,000 saved members.");
                result.Add(member);
            }
            if (result.Count == 0)
                throw new InvalidOperationException("Select at least one block from the saved baseline.");
            return result.ToArray();
        }

        // The supplied observations use the same baseline-relative frame as Members.
        // State order is shared with the standard bars: healthy, damaged, non-functional, missing, unknown.
        public static int[] Build(CustomHealthBar bar, BlockSample[] current)
        {
            var live = new Dictionary<Point3, BlockSample>();
            if (current != null)
                foreach (var block in current)
                    live[block.Position] = block;
            return Build(bar, live);
        }

        // Sharing one observation lookup across bars avoids rebuilding it for every selection.
        public static int[] Build(CustomHealthBar bar, IDictionary<Point3, BlockSample> current)
        {
            if (bar == null)
                throw new ArgumentNullException("bar");
            if (current == null)
                throw new ArgumentNullException("current");
            return Observe(bar, current).Counts;
        }

        internal sealed class Observation
        {
            public readonly int[] Counts = new int[5];
            public readonly IntegrityTotals Integrity = new IntegrityTotals();
            public Dictionary<Point3, MemberHealth> Details;
        }

        // The lowest readable member, as a one-member total. Segmented bars that show every segment's
        // percentage use it for their visibility rules, so one failing drive is never hidden by healthy ones.
        // Warnings do not use it: each segment warns on its own.
        public static IntegrityTotals Weakest(CustomHealthBar bar, Observation health)
        {
            var totals = new IntegrityTotals();
            if (bar == null || health?.Details == null) return totals;
            MemberHealth worst = default;
            bool found = false;
            foreach (var member in bar.Members)
                if (health.Details.TryGetValue(member.Position, out var item) && item.State != 4
                    && (!found || item.Fraction < worst.Fraction))
                {
                    worst = item;
                    found = true;
                }
            if (found) totals.Add(worst);
            return totals;
        }

        public static void ObserveWarnings(IntegrityAlerts alerts, CustomHealthBar bar,
            Observation health, HealthBarLayout layout, bool dynamicMembers)
        {
            if (layout.Mode == BarMode.Segmented && layout.AlertPercent > 0 && health.Details != null)
            {
                // Every segment warns on its own, so one failing block is never hidden by healthy ones.
                alerts.Observe(bar.Id, bar.Name, 0, health.Integrity);
                for (int slot = 0; slot < bar.Members.Length; slot++)
                {
                    var totals = new IntegrityTotals();
                    if (health.Details.TryGetValue(bar.Members[slot].Position, out var member) && member.State != 4)
                        totals.Add(member);
                    string key = bar.Id + "#" + slot;
                    if (dynamicMembers)
                    {
                        var p = bar.Members[slot].Position;
                        key = bar.Id + "#" + p.X + "/" + p.Y + "/" + p.Z;
                    }
                    alerts.Observe(key, bar.Caption(slot), layout.AlertPercent, totals);
                }
                return;
            }
            alerts.Observe(bar.Id, bar.Name, layout.AlertPercent, health.Integrity);
        }

        public static Observation Observe(CustomHealthBar aligned, IDictionary<Point3, BlockSample> current,
            CustomHealthBar saved = null)
        {
            var result = new Observation();
            if (aligned.Members.Length <= MaxSegments)
                result.Details = new Dictionary<Point3, MemberHealth>(aligned.Members.Length);
            for (int i = 0; i < aligned.Members.Length; i++)
            {
                var expected = aligned.Members[i];
                var health = new MemberHealth(expected,
                    current.TryGetValue(expected.Position, out var block) ? (BlockSample?)block : null);
                result.Counts[health.State]++;
                result.Integrity.Add(health);
                // Key the preview by baseline position so draft reordering never swaps damage.
                if (result.Details != null)
                    result.Details[(saved ?? aligned).Members[i].Position] = health;
            }
            return result;
        }

        public static int Validate(ShipProfile profile)
        {
            if (profile.CustomBars == null || profile.CustomBars.Count > MaximumBars)
                throw new InvalidOperationException("Limit: 16 custom bars per ship.");
            var baseline = new Dictionary<Point3, BlockSample>();
            if (profile.Blocks != null)
                foreach (var block in profile.Blocks)
                    baseline[block.Position] = block;
            var ids = new HashSet<Guid>();
            int total = 0;
            foreach (var bar in profile.CustomBars)
            {
                ValidateBar(bar);
                if (!ids.Add(Guid.ParseExact(bar.Id, "N")))
                    throw new InvalidOperationException("Custom bar identities must be unique.");
                total += bar.Members.Length;
                if (total > MaximumMembers)
                    throw new InvalidOperationException("Limit: 250,000 custom-bar members per ship.");
                var members = new HashSet<Point3>();
                foreach (var member in bar.Members)
                {
                    BlockSample expected;
                    if (!members.Add(member.Position)
                        || !baseline.TryGetValue(member.Position, out expected)
                        || !SameMember(member, expected))
                        throw new InvalidOperationException("Custom bar members must belong to this saved baseline.");
                }
            }
            return total;
        }

        private static void ValidateBar(CustomHealthBar bar)
        {
            Guid id;
            if (bar == null || !Guid.TryParseExact(bar.Id, "N", out id)
                || string.IsNullOrWhiteSpace(bar.Name) || bar.Name.Length > 128
                || bar.GroupName == null || bar.GroupName.Length > 256
                || bar.Members == null || bar.Pattern == null || bar.Pattern.Length > 128 || (bar.Live && (bar.GroupName.Length != 0 || bar.Members.Length != 0))
                || (!bar.Live && bar.Members.Length == 0) || bar.Members.Length > MaximumMembers
                || bar.Layout == null || bar.Layout.PowerMask != 0)
                throw new InvalidOperationException("Invalid custom health bar.");
            if (bar.Layout.Mode == BarMode.Individual && bar.Members.Length > MaxIndividual)
                throw new InvalidOperationException("Individual integrity supports up to 100 blocks. Choose another display type.");
            if (bar.Layout.Mode == BarMode.Segmented && bar.Members.Length > MaxSegments)
                throw new InvalidOperationException("Use Combined integrity for groups over 512 blocks.");
            foreach (var pair in bar.Aliases)
                if (pair.Key < 0 || pair.Key >= Math.Min(MaxSegments, bar.Members.Length)
                    || string.IsNullOrWhiteSpace(pair.Value) || pair.Value.Length > 64)
                    throw new InvalidOperationException("Invalid member label.");
            HealthBarLayout.Parse(bar.Layout.Encode());
        }

        internal static bool SameMember(BlockSample a, BlockSample b)
        {
            return a.Position.Equals(b.Position)
                && a.Definition == b.Definition
                && a.Forward == b.Forward
                && a.Up == b.Up
                && a.Bounds.Min.Equals(b.Bounds.Min)
                && a.Bounds.Max.Equals(b.Bounds.Max);
        }

        public static bool Same(IList<CustomHealthBar> a, IList<CustomHealthBar> b)
        {
            if (a == null || b == null || a.Count != b.Count)
                return a == b;
            for (int i = 0; i < a.Count; i++)
            {
                var first = a[i];
                var second = b[i];
                if (first.Id != second.Id || first.Name != second.Name || first.GroupName != second.GroupName || first.Pattern != second.Pattern
                    || first.Layout.Encode() != second.Layout.Encode() || first.Members.Length != second.Members.Length)
                    return false;
                if (first.Aliases.Count != second.Aliases.Count) return false;
                foreach (var pair in first.Aliases)
                    if (!second.Aliases.TryGetValue(pair.Key, out var name) || pair.Value != name)
                        return false;
                for (int member = 0; member < first.Members.Length; member++)
                    if (!SameMember(first.Members[member], second.Members[member]))
                        return false;
            }
            return true;
        }
    }
}
