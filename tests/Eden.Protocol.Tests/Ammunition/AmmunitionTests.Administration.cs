using Eden.Data.World.Fittings;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Ammunition;

public sealed partial class AmmunitionTests
{
    [Fact]
    public async Task NativeGmClearChargesDiscardsOnlyTheActiveShipBankAfterPreflight()
    {
        using Fixture f = new(liveWorld: true);
        using var scope = f.Db.Services.CreateScope();
        using var ordinary = f.Context();
        using var gm = f.Context(PilotRole.GameMasterLow);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var live = scope.ServiceProvider.GetRequiredService<LiveWorld>();
        long pilot = f.Pilot.PilotId;
        long ship = f.Pilot.ShipId;
        int station = f.Pilot.StationId;
        const int railgun = 561;
        const int charge = (int)HybridChargeType.AntimatterSmall;
        long second = f.Buy(railgun, 1);
        f.Fitting.Fit(pilot, [second], station, (int)InventoryFlag.AutoFit);
        f.Fitting.SetOnline(pilot, ship, second, true);
        var bankStore = scope.ServiceProvider.GetRequiredService<IPilotWeaponBanks>();
        bankStore.Change(pilot, ship, WeaponBankOperation.LinkAll, 0, 0);
        Assert.Single(bankStore.Read(pilot, ship));
        var loaded = f.Load(charge, 460);
        Assert.Equal(2, loaded.Magazines.Count);

        var binding = Assert.IsType<BlueObjectReference>(
            Assert.IsType<PilotCallResult.Success>(Call(gm, "invbroker", "GetInventoryFromId", [ship])).Reply.ToBlue()
        );
        string bound = router.ResolveService(gm, [1L, (long)PilotLogin.NodeId, null, 0L], binding.Id);
        Assert.Equal($"@ship:{ship}", bound);
        object?[] flag = [(long)InventoryFlag.HighSlot0];
        Assert.Same(PilotCallResult.Unsupported, Call(ordinary, bound, "ClearCharges", flag));
        Assert.IsType<PilotCallResult.Failure>(Call(gm, $"@ship:{ship + 1}", "ClearCharges", flag));
        Assert.Same(PilotCallResult.Unsupported, Call(gm, "@hangar", "ClearCharges", flag));
        Assert.IsType<PilotCallResult.Failure>(Call(gm, bound, "ClearCharges", [(long)InventoryFlag.Cargo]));
        Assert.IsType<PilotCallResult.Failure>(Call(gm, bound, "ClearCharges", flag));
        Assert.Equal(2, f.Ammo.Read(pilot, ship).Count);
        f.Clock.Milliseconds += (long)loaded.ReloadMilliseconds;

        using (var activation = live.Economy.Begin(new(pilots: [pilot], ships: [ship])))
        {
            activation.Add(new ActiveFittedModule { ModuleId = second, ShipId = ship });
            activation.Commit();
        }
        Assert.IsType<PilotCallResult.Failure>(Call(gm, bound, "ClearCharges", flag));
        Assert.Equal(2, f.Ammo.Read(pilot, ship).Count);
        using (var deactivation = live.Economy.Begin(new(pilots: [pilot], ships: [ship])))
        {
            deactivation.Remove(deactivation.Set<ActiveFittedModule>().Find(second)!);
            deactivation.Commit();
        }

        Assert.Same(PilotCallResult.None, Call(gm, bound, "ClearCharges", flag));
        Assert.Empty(f.Ammo.Read(pilot, ship));
        Assert.Single(bankStore.Read(pilot, ship));
        Assert.Equal(60, Assert.Single(f.Inventory.List(pilot, station), item => item.TypeId == charge).Quantity);
        var cleared = gm
            .Notifications.Where(notice => notice.Name == "OnModuleAttributeChanges")
            .SelectMany(notice => Assert.IsType<List<object?>>(notice.Arguments[0]).Cast<object?[]>())
            .Where(change => change[2] is object?[] && Equals(change[3], (int)DogmaAttributeId.Quantity) && Equals(change[5], 0d))
            .ToArray();
        Assert.Equal(2, cleared.Length);
        gm.Notifications.Clear();
        Assert.Same(PilotCallResult.None, Call(gm, "@ship", "ClearCharges", flag));
        Assert.Empty(gm.Notifications);
        await live.FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(60, Assert.Single(saved.Set<OwnedItem>(), item => item.OwnerId == pilot && item.TypeId == charge).Quantity);

        PilotCallResult Call(PilotCallContext context, string service, string method, object?[] arguments) =>
            router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(arguments)), _ => { });
    }
}
