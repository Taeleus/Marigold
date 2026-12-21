using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.Entity;
using VRage.Utils;

namespace Marigold
{
    // Finds point-defense turrets on the controlled grid and reports how many are not ready.
    // A PDC is ready when it is on. Its Projectiles switch is deliberately ignored, because players turn it off
    // to let a PDC cool down. It only exists while the warning is enabled.
    internal sealed class PdcMonitor
    {
        public readonly struct Readiness
        {
            public readonly int Total, Off;

            public Readiness(int total, int off)
            {
                Total = total;
                Off = off;
            }

            public bool Ready => Off == 0;
        }

        private const double RetrySeconds = 2, MinimumRebuildSeconds = 1;
        private bool warned;
        private readonly List<MyCubeBlock> pdcs = new List<MyCubeBlock>();
        private readonly Dictionary<string, int> map = new Dictionary<string, int>();
        private readonly List<string> types = new List<string>();
        private MyCubeGrid attached;
        private IReadOnlyDictionary<string, Delegate> api;
        private Func<IMyTerminalBlock, IDictionary<string, int>, bool> weaponMap;
        private Func<MyEntity, ICollection<string>, int, bool> targetTypes;
        private bool dirty;
        private double retryAt;

        // Reads from the game.
        public Func<MyCubeBlock, bool> IsOn;

        public static bool HasQuery(IReadOnlyDictionary<string, Delegate> endpoints)
        {
            return endpoints != null
                && endpoints.TryGetValue("GetBlockWeaponMap", out var a) && a is Func<IMyTerminalBlock, IDictionary<string, int>, bool>
                && endpoints.TryGetValue("GetTurretTargetTypesBase", out var b) && b is Func<MyEntity, ICollection<string>, int, bool>;
        }

        public int Tracked => pdcs.Count;

        public void Stop()
        {
            if (attached != null)
            {
                attached.OnFatBlockAdded -= Changed;
                attached.OnFatBlockRemoved -= Changed;
                attached = null;
            }
            pdcs.Clear();
            api = null;
            weaponMap = null;
            targetTypes = null;
            dirty = false;
        }

        private void Changed(MyCubeBlock block) => dirty = true;

        public Readiness Sample(MyCubeGrid grid, IReadOnlyDictionary<string, Delegate> endpoints, double now)
        {
            if (grid == null || !HasQuery(endpoints)) return default;
            if (!ReferenceEquals(attached, grid) || !ReferenceEquals(api, endpoints))
            {
                Stop();
                api = endpoints;
                weaponMap = (Func<IMyTerminalBlock, IDictionary<string, int>, bool>)endpoints["GetBlockWeaponMap"];
                targetTypes = (Func<MyEntity, ICollection<string>, int, bool>)endpoints["GetTurretTargetTypesBase"];
                attached = grid;
                attached.OnFatBlockAdded += Changed;
                attached.OnFatBlockRemoved += Changed;
                dirty = true;
            }
            if (dirty && now >= retryAt)
                Rebuild(now);

            int total = 0, off = 0;
            foreach (var block in pdcs)
            {
                if (block.Closed || block.MarkedForClose || block.CubeGrid != grid) continue;
                total++;
                if (IsOn != null && !IsOn(block)) off++;
            }
            return new Readiness(total, off);
        }

        // WeaponCore has no point-defense flag. Its own "projectiles first" rule is that Projectiles is the first
        // entry in a weapon's target list, which is how it prioritizes incoming projectiles. A PDC may also be allowed
        // to target grids after that, but a railgun or launcher lists grids first and is not point defense.
        internal static bool IsPointDefense(IList<string> allowed)
        {
            return allowed.Count > 0 && allowed[0] == "Projectiles";
        }

        private void Rebuild(double now)
        {
            pdcs.Clear();
            bool waiting = false;
            foreach (var block in attached.GetFatBlocks())
            {
                if (!(block is IMyTerminalBlock terminal)) continue;
                try
                {
                    map.Clear();
                    if (!weaponMap(terminal, map) || map.Count == 0) continue;
                    // A block can carry several weapon parts. It is a PDC if any part is point defense.
                    foreach (int part in map.Values)
                    {
                        types.Clear();
                        // False means the weapon is not ready yet. Ask again shortly.
                        if (!targetTypes(block, types, Math.Max(0, part))) { waiting = true; continue; }
                        if (IsPointDefense(types)) { pdcs.Add(block); break; }
                    }
                }
                catch (Exception error)
                {
                    waiting = true;
                    if (!warned)
                    {
                        warned = true;
                        MyLog.Default.WriteLineAndConsole("[Marigold] PDC check unavailable for a block: " + error.Message);
                    }
                }
            }
            dirty = waiting;
            // Blocks come and go constantly in a fight. Rescan at most about once a second.
            retryAt = now + (waiting ? RetrySeconds : MinimumRebuildSeconds);
        }
    }
}
