using System;
using System.Collections.Generic;
using System.Threading;
using Sandbox.Game.Entities;
using Sandbox.Game.Weapons;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace Marigold
{
    // Only attached to the controlled grid while a combat HUD feature needs weapons.
    internal sealed class CombatMonitor
    {
        private sealed class Gun
        {
            public MyGunBase Vanilla;
            public DateTime LastShot;
            public bool Turret;
            public int[] Parts;
            public bool Subscribed;
            public int Fired;

            public void OnEvent(int kind, bool active)
            {
                // WeaponCore EventTriggers.Firing. Retain short bursts between samples.
                if (kind == 1 && active) Interlocked.Exchange(ref Fired, 1);
            }
        }

        private readonly Dictionary<MyCubeBlock, Gun> guns = new Dictionary<MyCubeBlock, Gun>();
        private readonly Dictionary<string, int> map = new Dictionary<string, int>();
        private readonly HashSet<MyDefinitionId> turrets = new HashSet<MyDefinitionId>();
        private MyCubeGrid attached;
        private IReadOnlyDictionary<string, Delegate> api;
        private Func<MyEntity, int, MyEntity> focus;
        private Func<VRage.ModAPI.IMyEntity, int, VRage.ModAPI.IMyEntity> legacyFocus;
        private Func<IMyTerminalBlock, IDictionary<string, int>, bool> weaponMap;
        private Func<MyEntity, bool> hasWeapon;
        private Func<IMyTerminalBlock, int, bool> shooting;
        private Action<MyEntity, int, Action<int, bool>> subscribe, unsubscribe;
        private Func<MyEntity, MyTuple<bool, int, int>> inbound;
        private Action<MyEntity, ICollection<MyTuple<MyEntity, float>>> threats;
        private readonly List<MyTuple<MyEntity, float>> threatList = new List<MyTuple<MyEntity, float>>();
        // Decides whether a detected grid is hostile to the local player. Supplied by the overlay.
        public Func<MyEntity, bool> IsEnemy;
        private double nextSample;
        private bool warned;

        private static T Query<T>(IReadOnlyDictionary<string, Delegate> endpoints, string key) where T : class
        {
            return endpoints != null && endpoints.TryGetValue(key, out var value) ? value as T : null;
        }

        public static bool HasTargetQuery(IReadOnlyDictionary<string, Delegate> endpoints)
        {
            return Query<Func<MyEntity, int, MyEntity>>(endpoints, "GetAiFocusBase") != null
                || Query<Func<VRage.ModAPI.IMyEntity, int, VRage.ModAPI.IMyEntity>>(endpoints, "GetAiFocus") != null;
        }

        public static bool HasInboundQuery(IReadOnlyDictionary<string, Delegate> endpoints)
        {
            return Query<Func<MyEntity, MyTuple<bool, int, int>>>(endpoints, "GetProjectilesLockedOnBase") != null;
        }

        public static bool HasEnemyQuery(IReadOnlyDictionary<string, Delegate> endpoints)
        {
            return Query<Action<MyEntity, ICollection<MyTuple<MyEntity, float>>>>(endpoints, "GetSortedThreatsBase") != null;
        }

        private void Warn(Exception error)
        {
            if (warned) return;
            warned = true;
            MyLog.Default.WriteLineAndConsole("[Marigold] Combat signal unavailable: " + error.Message);
        }

        private void Bind(IReadOnlyDictionary<string, Delegate> endpoints)
        {
            api = endpoints;
            focus = Query<Func<MyEntity, int, MyEntity>>(api, "GetAiFocusBase");
            legacyFocus = Query<Func<VRage.ModAPI.IMyEntity, int, VRage.ModAPI.IMyEntity>>(api, "GetAiFocus");
            weaponMap = Query<Func<IMyTerminalBlock, IDictionary<string, int>, bool>>(api, "GetBlockWeaponMap");
            hasWeapon = Query<Func<MyEntity, bool>>(api, "HasCoreWeaponBase");
            shooting = Query<Func<IMyTerminalBlock, int, bool>>(api, "IsWeaponShooting");
            subscribe = Query<Action<MyEntity, int, Action<int, bool>>>(api, "RegisterEventMonitor");
            unsubscribe = Query<Action<MyEntity, int, Action<int, bool>>>(api, "UnRegisterEventMonitor");
            inbound = Query<Func<MyEntity, MyTuple<bool, int, int>>>(api, "GetProjectilesLockedOnBase");
            threats = Query<Action<MyEntity, ICollection<MyTuple<MyEntity, float>>>>(api, "GetSortedThreatsBase");
        }

        private void Add(MyCubeBlock block)
        {
            if (guns.ContainsKey(block) || !(block is IMyTerminalBlock terminal)) return;
            try
            {
                map.Clear();
                if (weaponMap != null && weaponMap(terminal, map) && map.Count > 0)
                {
                    var gun = new Gun { Turret = turrets.Contains(block.BlockDefinition.Id), Parts = new int[map.Count] };
                    map.Values.CopyTo(gun.Parts, 0);
                    guns.Add(block, gun);
                    return;
                }

                var vanilla = (block as IMyGunObject<MyGunBase>)?.GunBase;
                if (vanilla != null)
                    guns.Add(block, new Gun { Vanilla = vanilla, LastShot = vanilla.LastShootTime });
            }
            catch (Exception error) { Warn(error); }
        }

        private void Unsubscribe(MyCubeBlock block, Gun gun)
        {
            if (!gun.Subscribed) return;
            gun.Subscribed = false;
            foreach (int part in gun.Parts)
            {
                try { if (part >= 0) unsubscribe(block, part, gun.OnEvent); }
                catch (Exception error) { Warn(error); }
            }
        }

        private void Remove(MyCubeBlock block)
        {
            if (!guns.TryGetValue(block, out var gun)) return;
            guns.Remove(block);
            Unsubscribe(block, gun);
        }

        public void Stop()
        {
            if (attached != null)
            {
                attached.OnFatBlockAdded -= Add;
                attached.OnFatBlockRemoved -= Remove;
                attached = null;
                foreach (var pair in guns) Unsubscribe(pair.Key, pair.Value);
                guns.Clear();
                turrets.Clear();
                map.Clear();
            }
            if (api != null) Bind(null);
            threatList.Clear();
            nextSample = 0;
        }

        public CombatTrigger Sample(MyCubeGrid grid, IReadOnlyDictionary<string, Delegate> endpoints,
            CombatTrigger enabled, double now)
        {
            bool weapons = (enabled & (CombatTrigger.Weapons | CombatTrigger.Turrets)) != 0;
            if (!ReferenceEquals(api, endpoints) || !ReferenceEquals(attached, weapons ? grid : null))
            {
                Stop();
                Bind(endpoints);
                if (weapons)
                {
                    attached = grid;
                    try { Query<Action<ICollection<MyDefinitionId>>>(api, "GetCoreTurrets")?.Invoke(turrets); }
                    catch (Exception error) { Warn(error); }
                    attached.OnFatBlockAdded += Add;
                    attached.OnFatBlockRemoved += Remove;
                    foreach (var block in grid.GetFatBlocks()) Add(block);
                }
            }
            if (now < nextSample) return CombatTrigger.None;
            nextSample = now + .1;
            var active = CombatTrigger.None;
            if ((enabled & CombatTrigger.Target) != 0)
            {
                try
                {
                    // WeaponCore exposes construct focus, not a personal target.
                    var target = focus != null ? focus(grid, 0) : legacyFocus?.Invoke(grid, 0) as MyEntity;
                    if (target != null && target != grid && !target.Closed && !target.MarkedForClose)
                        active |= CombatTrigger.Target;
                }
                catch (Exception error) { Warn(error); }
            }

            // These two queries run only while their trigger is enabled.
            if ((enabled & CombatTrigger.Torpedoes) != 0 && inbound != null)
            {
                try
                {
                    // WeaponCore already counts projectiles locked on to this grid. Item1 is true while any are.
                    if (inbound(grid).Item1) active |= CombatTrigger.Torpedoes;
                }
                catch (Exception error) { Warn(error); }
            }
            if ((enabled & CombatTrigger.Enemy) != 0 && threats != null && IsEnemy != null)
            {
                try
                {
                    // WeaponCore's list holds every detected grid that is not yours or a friend's, neutrals included.
                    threatList.Clear();
                    threats(grid, threatList);
                    foreach (var threat in threatList)
                    {
                        var entity = threat.Item1;
                        if (entity != null && !entity.Closed && !entity.MarkedForClose && IsEnemy(entity))
                        {
                            active |= CombatTrigger.Enemy;
                            break;
                        }
                    }
                }
                catch (Exception error) { Warn(error); }
                finally { threatList.Clear(); }
            }

            foreach (var pair in guns)
            {
                var block = pair.Key;
                var gun = pair.Value;
                if (block.Closed || block.MarkedForClose || block.CubeGrid != grid) continue;
                try
                {
                    var turret = block as Sandbox.ModAPI.Ingame.IMyLargeTurretBase;
                    bool automatic = (gun.Turret || turret != null) && turret?.IsUnderControl != true;
                    var kind = automatic ? CombatTrigger.Turrets : CombatTrigger.Weapons;
                    bool fired = Interlocked.Exchange(ref gun.Fired, 0) != 0;
                    if (gun.Vanilla != null)
                    {
                        fired = gun.Vanilla.LastShootTime > gun.LastShot;
                        gun.LastShot = gun.Vanilla.LastShootTime;
                    }
                    if ((enabled & kind) == 0)
                    {
                        Unsubscribe(block, gun);
                        continue;
                    }
                    if (gun.Parts != null)
                    {
                        // The definition map can be available before the live component.
                        if (hasWeapon != null && !hasWeapon(block)) continue;
                        if (!gun.Subscribed && subscribe != null && unsubscribe != null)
                        {
                            gun.Subscribed = true;
                            foreach (int part in gun.Parts)
                                if (part >= 0) subscribe(block, part, gun.OnEvent);
                        }
                    }
                    if ((active & kind) != 0) continue;
                    if (!fired && gun.Parts != null && shooting != null)
                        foreach (int part in gun.Parts)
                            if (part >= 0 && shooting((IMyTerminalBlock)block, part)) { fired = true; break; }
                    if (fired) active |= kind;
                }
                catch (Exception error) { Warn(error); }
            }
            return active;
        }
    }
}
