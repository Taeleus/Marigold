using System;
using System.Collections.Generic;
using Marigold;
using Sandbox.Game.Entities;
using Sandbox.Game.Weapons;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Ingame;
using VRage.Game.Entity;

internal static class CombatChecks
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void VerifySounds()
    {
        var off = new CombatSoundSettings();
        Check(off.EnemyCue == 1 && off.TorpedoCue == 3, "Default cues are Notification 2 and Lock acquired");
        Check(!off.Enemy && !off.Torpedo && !off.Any, "Combat sounds are off by default");
        var round = CombatSoundSettings.Parse(new CombatSoundSettings { Enemy = true, EnemyCue = 3, Torpedo = true, TorpedoCue = 5 }.Encode());
        Check(round.Enemy && round.EnemyCue == 3 && round.Torpedo && round.TorpedoCue == 5, "Combat sound settings survive a save and load");
        foreach (string bad in new[] { "", "1,2,3", "2,0,0,0", "1,9,0,0", "1,0,0,-1", "x,0,0,0" })
        {
            bool rejected = false;
            try { CombatSoundSettings.Parse(bad); }
            catch (System.IO.InvalidDataException) { rejected = true; }
            Check(rejected, "A bad combat sound setting is rejected: " + bad);
        }
        var edge = new SoundEdge(15, 5);
        Check(!new SoundEdge(15, 5).Observe(0, true), "Something already present when watching starts does not play");
        Check(!edge.Observe(0, false), "Silence plays nothing");
        Check(edge.Observe(1, true), "The first sighting after silence plays");
        Check(!edge.Observe(2, true) && !edge.Observe(30, true), "A continuing signal never plays again");
        Check(!edge.Observe(31, false), "Silence plays nothing");
        Check(!edge.Observe(40, true), "A signal after a short gap does not play");
        edge.Observe(41, false);
        Check(edge.Observe(60, true), "A signal after a quiet spell plays again");
        edge.Observe(61, false);
        Check(!edge.Observe(62, true), "A repeat inside the quiet spell stays silent");
        edge.Reset();
        edge.Observe(100, false);
        Check(edge.Observe(101, true), "Turning a sound off and on starts fresh");
    }

    public static void Run()
    {
        VerifySounds();
        var flight = new CombatActivity();
        var hud = new SchematicControls { CombatHud = true, CombatSeconds = 15 };
        flight.Observe(5, CombatTrigger.Target);
        Check(flight.FlightView(hud, 5, -100), "Lock activates combat");
        flight.SetManualView(false, 5, 15);
        flight.Observe(5.1, CombatTrigger.Target);
        Check(!flight.FlightView(hud, 5.1, -100), "Held lock respects manual cruise");
        flight.Observe(6, CombatTrigger.Weapons);
        Check(flight.FlightView(hud, 6, -100), "Fresh fire resumes combat inside the lock timer");
        flight.SetManualView(false, 6, 15);
        Check(flight.FlightView(hud, 6.1, 6), "Damage resumes combat inside the firing timer");
        flight.SetManualView(false, 6.1, 15);
        flight.Observe(21.2, CombatTrigger.Weapons);
        Check(flight.FlightView(hud, 21.2, 6), "Sustained combat outlasts manual cruise");
        var settings = new SchematicControls();
        var activity = new CombatActivity();
        Check(settings.UseCombatLayout && !settings.ExpandInCombat && !settings.ExpandedForFlight(true),
            "Combat HUD changes are opt-in");
        activity.SetManualView(true);
        activity.ClearSignals();
        Check(activity.ResolveView(true, false), "Manual view works with only damage enabled");
        activity.Reset();
        Check(!activity.ResolveView(true, false), "New grid starts without manual view");
        activity.SetManualView(true);
        Check(!activity.ResolveView(false, false) && !activity.ResolveView(true, false), "Disabling clears manual view");
        activity.SetManualView(false);
        Check(activity.ResolveView(true, true), "Automatic transition ends manual override");
        activity.Observe(5, CombatTrigger.Turrets);
        Check(activity.Active(settings, 6, -100) && !activity.ResolveView(settings.CombatHud, true),
            "Automatic turret fire is selected but the disabled master keeps combat bars hidden");
        activity.Observe(7, CombatTrigger.Target);
        activity.Observe(34, CombatTrigger.Target);
        Check(activity.Active(settings, 63, -100) && !activity.Active(settings, 64, -100), "Sustained lock extends duration");
        Check(!settings.CombatHud, "The combat HUD master switch is off by default");
        settings.ExpandInCombat = true;
        Check(!settings.ExpandedForFlight(true), "A saved expansion option does nothing while the master switch is off");
        settings.CombatHud = true;
        Check(settings.ExpandedForFlight(true) && !settings.ExpandedForFlight(false), "Temporary expansion");
        activity.Reset();
        Check(!activity.Active(settings, 35, -100) && activity.Active(settings, 35, 34), "Seat change clears lock");
        settings.CombatTriggers = CombatTrigger.Weapons;
        Check(!activity.Active(settings, 35, 34), "Damage can be disabled independently");

        var monitor = new CombatMonitor();
        var grid = new MyCubeGrid();
        var gun = new MyCubeBlock { GunBase = new MyGunBase { LastShootTime = DateTime.Today } };
        grid.AddGun(gun);
        var turret = new Turret { GunBase = new MyGunBase() };
        var flags = CombatTrigger.Target | CombatTrigger.Weapons | CombatTrigger.Damage;
        Check(monitor.Sample(grid, null, flags, 0) == 0, "Old shots ignored");
        grid.AddGun(turret);
        turret.GunBase.LastShootTime = DateTime.Today;
        Check(monitor.Sample(grid, null, flags, 1) == 0, "Ignore autonomous turrets");
        turret.IsUnderControl = true;
        turret.GunBase.LastShootTime = DateTime.Today.AddSeconds(1);
        Check(monitor.Sample(grid, null, flags, 2) == CombatTrigger.Weapons, "Manually controlled turret");
        turret.IsUnderControl = false;
        turret.GunBase.LastShootTime = DateTime.Today.AddSeconds(2);
        Check(monitor.Sample(grid, null, CombatTrigger.All, 3) == CombatTrigger.Turrets, "Automatic turret enabled");
        gun.GunBase.LastShootTime = DateTime.Today.AddSeconds(1);
        Check(monitor.Sample(grid, null, flags, 4) == CombatTrigger.Weapons && grid.Scans == 1, "Cached fixed gun");

        var core = new MyCubeBlock();
        grid.AddGun(core);
        var callbacks = new Dictionary<int, Action<int, bool>>();
        bool firing = false, ready = false;
        var api = new Dictionary<string, Delegate>
        {
            ["HasCoreWeaponBase"] = new Func<MyEntity, bool>(b => ready),
            ["GetAiFocusBase"] = new Func<MyEntity, int, MyEntity>((g, i) => new MyEntity()),
            ["GetBlockWeaponMap"] = new Func<IMyTerminalBlock, IDictionary<string, int>, bool>((b, parts) =>
            {
                if (b != core) return false;
                parts.Add("first", 0);
                parts.Add("second", 2);
                return true;
            }),
            ["IsWeaponShooting"] = new Func<IMyTerminalBlock, int, bool>((b, i) => firing && i == 2),
            ["RegisterEventMonitor"] = new Action<MyEntity, int, Action<int, bool>>((b, i, cb) => callbacks.Add(i, cb)),
            ["UnRegisterEventMonitor"] = new Action<MyEntity, int, Action<int, bool>>((b, i, cb) => callbacks.Remove(i))
        };
        Check(monitor.Sample(grid, api, CombatTrigger.Target, 5) == CombatTrigger.Target && grid.Scans == 1
            && grid.OnFatBlockAdded == null, "Target-only mode detaches guns");
        Check(monitor.Sample(grid, api, flags, 5.5) == CombatTrigger.Target && callbacks.Count == 0, "Wait for component");
        ready = true;
        Check(monitor.Sample(grid, api, flags, 6) == CombatTrigger.Target && callbacks.Count == 2, "WeaponCore parts");
        callbacks[2](1, true);
        callbacks[2](1, false);
        Check(monitor.Sample(grid, api, CombatTrigger.Weapons, 7) == CombatTrigger.Weapons, "Brief burst");
        Check(monitor.Sample(grid, api, CombatTrigger.Weapons, 8) == 0, "Burst consumed once");
        firing = true;
        Check(monitor.Sample(grid, api, CombatTrigger.Weapons, 9) == CombatTrigger.Weapons, "Continuous fire");
        grid.OnFatBlockRemoved(core);
        Check(callbacks.Count == 0 && monitor.Sample(grid, api, CombatTrigger.Weapons, 10) == 0, "Removed weapon");
        grid.OnFatBlockAdded(core);
        monitor.Sample(grid, api, flags, 11);
        Check(callbacks.Count == 2, "Reattached after new gun");
        monitor.Stop();
        Check(callbacks.Count == 0 && grid.OnFatBlockAdded == null && grid.OnFatBlockRemoved == null, "Detached on stop");
        api["GetAiFocusBase"] = new Func<MyEntity, int, MyEntity>((g, i) => throw new Exception());
        Check(monitor.Sample(grid, api, CombatTrigger.Target, 11) == 0, "Failed optional query");

        // Enemy detection and inbound torpedoes are opt-in and only queried while enabled.
        int inboundCalls = 0, threatCalls = 0;
        bool locked = false, hostile = false;
        var neutral = new MyEntity();
        var enemy = new MyEntity();
        var closed = new MyEntity { Closed = true };
        var combat = new Dictionary<string, Delegate>
        {
            ["GetProjectilesLockedOnBase"] = new Func<MyEntity, VRage.MyTuple<bool, int, int>>(g =>
            {
                inboundCalls++;
                return new VRage.MyTuple<bool, int, int>(locked, locked ? 3 : 0, locked ? 5 : -1);
            }),
            ["GetSortedThreatsBase"] = new Action<MyEntity, ICollection<VRage.MyTuple<MyEntity, float>>>((g, list) =>
            {
                threatCalls++;
                list.Add(new VRage.MyTuple<MyEntity, float>(closed, 1));
                list.Add(new VRage.MyTuple<MyEntity, float>(neutral, 1));
                if (hostile) list.Add(new VRage.MyTuple<MyEntity, float>(enemy, 1));
            })
        };
        var fresh = new CombatMonitor { IsEnemy = e => ReferenceEquals(e, enemy) };
        Check(CombatMonitor.HasInboundQuery(combat) && CombatMonitor.HasEnemyQuery(combat)
            && !CombatMonitor.HasInboundQuery(api) && !CombatMonitor.HasEnemyQuery(null), "Both new queries are detected only when present");
        locked = hostile = true;
        Check(fresh.Sample(grid, combat, flags, 20) == 0 && inboundCalls == 0 && threatCalls == 0,
            "Disabling both threat triggers avoids querying WeaponCore for torpedoes or enemies");
        Check(fresh.Sample(grid, combat, CombatTrigger.Torpedoes, 21) == CombatTrigger.Torpedoes && inboundCalls == 1 && threatCalls == 0,
            "Torpedoes inbound trigger on WeaponCore's lock count without asking for enemies");
        locked = false;
        Check(fresh.Sample(grid, combat, CombatTrigger.Torpedoes, 22) == 0, "No torpedoes inbound means no trigger");
        Check(fresh.Sample(grid, combat, CombatTrigger.Enemy, 23) == CombatTrigger.Enemy && threatCalls == 1 && inboundCalls == 2,
            "A hostile grid triggers combat, skipping closed grids");
        hostile = false;
        Check(fresh.Sample(grid, combat, CombatTrigger.Enemy, 24) == 0, "Neutral grids never trigger combat");
        hostile = true;
        locked = true;
        Check(fresh.Sample(grid, combat, CombatTrigger.Enemy | CombatTrigger.Torpedoes, 25) == (CombatTrigger.Enemy | CombatTrigger.Torpedoes),
            "Either new trigger can be active together");
        var unknownSide = new CombatMonitor();
        Check(unknownSide.Sample(grid, combat, CombatTrigger.Enemy, 26) == 0, "Without a hostility test the enemy trigger stays off");
        var failing = new Dictionary<string, Delegate>
        {
            ["GetSortedThreatsBase"] = new Action<MyEntity, ICollection<VRage.MyTuple<MyEntity, float>>>((g, list) => throw new Exception())
        };
        var broken = new CombatMonitor { IsEnemy = e => true };
        Check(broken.Sample(grid, failing, CombatTrigger.Enemy, 27) == 0, "A failing threat query leaves the trigger off");
        var activity2 = new CombatActivity();
        var chosen = new SchematicControls { CombatTriggers = CombatTrigger.Enemy };
        activity2.Observe(30, CombatTrigger.Enemy);
        Check(activity2.Active(chosen, 40, -100) && !activity2.Active(chosen, 61, -100), "Enemy detection extends combat for the return time");
        chosen.CombatTriggers = CombatTrigger.Torpedoes;
        Check(!activity2.Active(chosen, 40, -100), "A trigger that is off does not keep combat active");
        activity2.Observe(100, CombatTrigger.Torpedoes);
        Check(activity2.Recent(CombatTrigger.Enemy | CombatTrigger.Torpedoes, 103, 4) && !activity2.Recent(CombatTrigger.Enemy | CombatTrigger.Torpedoes, 105, 4)
            && !activity2.Recent(CombatTrigger.Enemy, 103, 4) && !new CombatActivity().Recent(CombatTrigger.Enemy | CombatTrigger.Torpedoes, 1, 4),
            "The PDC warning follows the enemy and torpedo signals for a few seconds");
        VerifyPdcMonitor();
        Check(!new SchematicControls().PdcWarning, "The PDC warning is off by default");
        Check((int)new SchematicControls().CombatTriggers == 63, "All six combat triggers start selected");
    }

    private static void VerifyPdcClassification()
    {
        Check(PdcMonitor.IsPointDefense(new List<string> { "Projectiles" })
            && PdcMonitor.IsPointDefense(new List<string> { "Projectiles", "Meteors" }), "A projectile-only turret is point defense");
        Check(PdcMonitor.IsPointDefense(new List<string> { "Projectiles", "Grids" }),
            "A PDC that is also allowed to target grids is still point defense");
        Check(!PdcMonitor.IsPointDefense(new List<string> { "Grids", "Projectiles" }),
            "A weapon that lists grids before projectiles is not point defense");
        Check(!PdcMonitor.IsPointDefense(new List<string> { "Grids" }) && !PdcMonitor.IsPointDefense(new List<string>()),
            "A turret that cannot target projectiles is not point defense");

        var grid = new MyCubeGrid();
        var twin = new MyCubeBlock();
        var railgun = new MyCubeBlock();
        grid.AddGun(twin);
        grid.AddGun(railgun);
        var api = new Dictionary<string, Delegate>
        {
            ["GetBlockWeaponMap"] = new Func<IMyTerminalBlock, IDictionary<string, int>, bool>((b, parts) =>
            {
                if (b == twin) { parts.Add("main gun", 5); parts.Add("point defense", 6); }
                else parts.Add("gun", 1);
                return true;
            }),
            ["GetTurretTargetTypesBase"] = new Func<MyEntity, ICollection<string>, int, bool>((b, types, part) =>
            {
                if (b == twin) { if (part == 5) types.Add("Grids"); else { types.Add("Projectiles"); types.Add("Grids"); } }
                else { types.Add("Grids"); types.Add("Projectiles"); }
                return true;
            })
        };
        var monitor = new PdcMonitor { IsOn = b => true };
        Check(monitor.Sample(grid, api, 1).Total == 1 && monitor.Tracked == 1,
            "A block counts when any of its weapon parts is point defense, and a turret that lists grids first does not");
        monitor.Stop();
    }

    private static void VerifyPdcMonitor()
    {
        var grid = new MyCubeGrid();
        var pdcA = new MyCubeBlock();
        var pdcB = new MyCubeBlock();
        var pdcC = new MyCubeBlock();
        var railgun = new MyCubeBlock();
        var plain = new MyCubeBlock();
        foreach (var block in new[] { pdcA, pdcB, pdcC, railgun, plain }) grid.AddGun(block);
        var on = new Dictionary<MyCubeBlock, bool> { [pdcA] = true, [pdcB] = false, [pdcC] = true };
        bool ready = true;
        int mapCalls = 0;
        var api = new Dictionary<string, Delegate>
        {
            ["GetBlockWeaponMap"] = new Func<IMyTerminalBlock, IDictionary<string, int>, bool>((b, parts) =>
            {
                mapCalls++;
                if (b == plain) return false;
                parts.Add("gun", 3);
                return true;
            }),
            ["GetTurretTargetTypesBase"] = new Func<MyEntity, ICollection<string>, int, bool>((b, types, part) =>
            {
                if (!ready && b == pdcC) return false;
                types.Add(b == railgun ? "Grids" : "Projectiles");
                if (part != 3) throw new Exception("The weapon part from the weapon map is used");
                return true;
            })
        };
        var monitor = new PdcMonitor { IsOn = b => on[b] };
        Check(PdcMonitor.HasQuery(api) && !PdcMonitor.HasQuery(null) && !PdcMonitor.HasQuery(new Dictionary<string, Delegate>()),
            "The PDC check needs both WeaponCore queries");
        Check(monitor.Sample(null, api, 0).Total == 0 && monitor.Sample(grid, null, 0).Total == 0, "No grid or API means nothing to report");
        Check(mapCalls == 0 && monitor.Tracked == 0, "Nothing is scanned until a sample is requested");
        var status = monitor.Sample(grid, api, 1);
        Check(status.Total == 3 && monitor.Tracked == 3 && status.Off == 1,
            "Only turrets that can target projectiles count, and an off PDC is reported once");
        ready = false;
        monitor.Stop();
        status = monitor.Sample(grid, api, 2);
        Check(status.Total == 2 && grid.OnFatBlockAdded != null, "A weapon that is not ready yet is left out");
        ready = true;
        Check(monitor.Sample(grid, api, 3).Total == 2, "It is not asked again before the retry delay");
        status = monitor.Sample(grid, api, 5);
        Check(status.Total == 3 && status.Off == 1, "It is picked up after the retry delay");
        on[pdcB] = true;
        Check(monitor.Sample(grid, api, 6).Ready, "A PDC that is on is ready, whatever its Projectiles switch says");
        var added = new MyCubeBlock();
        on[added] = false;
        grid.AddGun(added);
        status = monitor.Sample(grid, api, 9);
        Check(status.Total == 4 && status.Off == 1, "A new PDC is found after the grid changes");
        added.Closed = true;
        Check(monitor.Sample(grid, api, 10).Total == 3, "A closed PDC no longer counts");
        monitor.Stop();
        Check(monitor.Tracked == 0 && grid.OnFatBlockAdded == null && grid.OnFatBlockRemoved == null,
            "Stopping drops the PDC list and detaches from the grid");
        VerifyPdcClassification();
        int before = mapCalls;
        monitor.Stop();
        Check(mapCalls == before, "Stopping while idle does nothing");
    }

    private sealed class Turret : MyCubeBlock, IMyLargeTurretBase
    {
        public bool IsUnderControl { get; set; }
    }
}

namespace VRage
{
    public struct MyTuple<T1, T2, T3>
    {
        public T1 Item1; public T2 Item2; public T3 Item3;
        public MyTuple(T1 a, T2 b, T3 c) { Item1 = a; Item2 = b; Item3 = c; }
    }

    public struct MyTuple<T1, T2>
    {
        public T1 Item1; public T2 Item2;
        public MyTuple(T1 a, T2 b) { Item1 = a; Item2 = b; }
    }
}
namespace VRage.ModAPI { public interface IMyEntity { } }
namespace VRage.Game.Entity { public class MyEntity : VRage.ModAPI.IMyEntity { public bool Closed, MarkedForClose; } }
namespace VRage.Game.ModAPI { public interface IMyGunObject<out T> { T GunBase { get; } } }
namespace Sandbox.ModAPI { public interface IMyTerminalBlock { } }
namespace Sandbox.ModAPI.Ingame { public interface IMyLargeTurretBase { bool IsUnderControl { get; } } }
namespace Sandbox.Game.Weapons { public sealed class MyGunBase { public DateTime LastShootTime; } }

namespace Sandbox.Game.Entities
{
    public sealed partial class MyCubeGrid : MyEntity
    {
        private readonly List<MyCubeBlock> guns = new List<MyCubeBlock>();
        public Action<MyCubeBlock> OnFatBlockAdded, OnFatBlockRemoved;
        public int Scans;
        public List<MyCubeBlock> GetFatBlocks() { Scans++; return guns; }
        public void AddGun(MyCubeBlock gun)
        {
            guns.Add(gun);
            gun.CubeGrid = this;
            OnFatBlockAdded?.Invoke(gun);
        }
    }

    public class MyCubeBlock : MyEntity, IMyTerminalBlock, VRage.Game.ModAPI.IMyGunObject<MyGunBase>
    {
        public MyCubeGrid CubeGrid;
        public MyGunBase GunBase { get; set; }
        public Sandbox.Definitions.MyCubeBlockDefinition BlockDefinition = new Sandbox.Definitions.MyCubeBlockDefinition();
    }
}
