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

    public static void Run()
    {
        var settings = new SchematicControls();
        var activity = new CombatActivity();
        Check(!settings.UseCombatLayout && !settings.ExpandInCombat && !settings.ExpandedForFlight(true),
            "Combat HUD changes are opt-in");
        activity.Observe(5, CombatTrigger.Turrets);
        Check(!activity.Active(settings, 6, -100), "Automatic fire is opt-in");
        activity.Observe(7, CombatTrigger.Target);
        activity.Observe(34, CombatTrigger.Target);
        Check(activity.Active(settings, 63, -100) && !activity.Active(settings, 64, -100), "Sustained lock extends duration");
        settings.ExpandInCombat = true;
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
        var flags = CombatTrigger.Default;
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
    }

    private sealed class Turret : MyCubeBlock, IMyLargeTurretBase
    {
        public bool IsUnderControl { get; set; }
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
