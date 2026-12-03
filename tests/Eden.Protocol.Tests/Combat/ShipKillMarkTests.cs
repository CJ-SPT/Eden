using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Combat;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

public sealed class ShipKillMarkTests
{
    private const long Killer = 90000001;
    private const long Victim = 90000002;
    private const int Merlin = 603;
    private const int Ibis = 601;

    [Theory]
    [InlineData(Merlin, false, 1)]
    [InlineData(Merlin, true, 0)]
    [InlineData(Ibis, false, 0)]
    public async Task NativeKillCounterUsesRecordedFinalBlowAndRepackagingClearsTheHull(int type, bool corporationMate, int expected)
    {
        TestClock clock = new();
        using TestWorld db = new(clock: clock, liveWorld: true);
        WorldDatabase database = new(db.Path);
        PassiveCatalogFixture.LoadStarterProduction(database.CatalogPath);
        var live = db.Services.GetRequiredService<LiveWorld>();
        var killer = db.Store.FindPilot(1000001)!;
        var victim = db.Store.FindPilot(1000002)!;
        db.Store.SetPosition(victim.ShipId, SpacePosition.Zero, victim.SystemId);
        using (var action = live.Economy.Begin(TransactionParticipants.None))
        {
            action.Ships.Find(killer.ShipId)!.TypeId = Merlin;
            action.Ships.Find(victim.ShipId)!.TypeId = type;
            action.Pilots.Find(Victim)!.CorporationId = corporationMate ? killer.CorpId : 1000035;
            action.Commit();
        }

        var settlement = db.Services.GetRequiredService<PilotLossSettlement>();
        using (var action = live.Economy.Begin(TransactionParticipants.None))
        using (CatalogDbContext catalog = new(database.CatalogPath))
        {
            var attackingPilot = action.Pilots.Find(Killer)!;
            var losingPilot = action.Pilots.Find(Victim)!;
            var report = PilotInteractionHistoryStore.Player(action, attackingPilot, killer.ShipId);
            var position = losingPilot.ActiveShip.Position!;
            settlement.Apply(
                action,
                catalog,
                losingPilot,
                victim.ShipId,
                victim.SystemId,
                position,
                clock.Now,
                report,
                suppressWreck: true
            );
            Assert.Throws<InvalidDataException>(() =>
                settlement.Apply(
                    action,
                    catalog,
                    losingPilot,
                    victim.ShipId,
                    victim.SystemId,
                    position,
                    clock.Now,
                    report,
                    suppressWreck: true
                )
            );
            action.Commit();
        }

        var counters = db.Services.GetRequiredService<IShipKillMarks>();
        Assert.Equal(expected, counters.Count(killer.ShipId));
        using var scope = db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext gm = Context(PilotRole.GameMasterLow);
        using PilotCallContext ordinary = Context(PilotRole.Player);
        gm.Select(killer);
        ordinary.Select(killer);
        Assert.Same(PilotCallResult.Unsupported, Call(ordinary, killer.ShipId));
        Assert.IsType<PilotCallResult.Failure>(Call(gm, 0));
        var reply = Assert.IsType<ShipKillCountReply>(Assert.IsType<PilotCallResult.Success>(Call(gm, killer.ShipId)).Reply);
        var envelope = BlueRead.Tuple(Assert.IsType<BlueInstance>(reply.ToBlue()).State, 3);
        Assert.Equal("charid", BlueRead.Fields(envelope[0])["sessionInfo"]);
        Assert.Equal((long)expected, BlueMarshal.Decode(BlueRead.Bytes(envelope[1])));
        Assert.Equal(clock.Now, BlueRead.Tuple(envelope[2], 2)[0]);

        await live.FlushAsync();
        string snapshot = Path.Combine(Path.GetDirectoryName(db.Path)!, "killmark-checkpoint.sqlite");
        File.Copy(db.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), clock, population: new TestNpcPopulationSeeder(), liveWorld: true);
        Assert.Equal(expected, reopened.GetRequiredService<IShipKillMarks>().Count(killer.ShipId));
        if (expected == 0)
        {
            return;
        }

        using (var action = live.Economy.Begin(TransactionParticipants.None))
        {
            var active = action.Pilots.Find(Killer)!;
            long replacement = InventoryPersistence.NextId(action);
            var spare = action
                .Add(
                    new Ship
                    {
                        Id = replacement,
                        OwnerId = Killer,
                        TypeId = Ibis,
                        StationId = killer.StationId,
                        Name = "Spare Ibis",
                    }
                )
                .Entity;
            active.ActiveShipId = spare.Id;
            active.ActiveShip = spare;
            action.Commit();
        }
        var repackaging = db.Services.GetRequiredService<IPilotRepackaging>();
        Assert.Contains(
            repackaging.Repackage(Killer, killer.StationId, [new(killer.ShipId, killer.StationId)]),
            change => change.Item.Id == killer.ShipId
        );
        Assert.Equal(0, counters.Count(killer.ShipId));
        Assert.Contains(
            killer.ShipId,
            db.Services.GetRequiredService<IPilotFleet>().Assemble(Killer, [killer.ShipId], "Reassembled").ShipIds
        );
        Assert.Equal(0, counters.Count(killer.ShipId));
        Assert.NotEmpty(db.Services.GetRequiredService<IPilotInteractionHistory>().Combat(Killer, 10, null));

        PilotCallContext Context(PilotRole role) =>
            new(1000001, killer.Account, [killer], p => new(db.Store, p, clock, new(), db.Objects), 1, SignedSettings.Empty)
            {
                Roles = (long)role,
            };

        PilotCallResult Call(PilotCallContext context, long ship) =>
            router.Call(context, "shipKillCounter", "GetItemKillCountPlayer", new object?[] { ship }, _ => { });
    }
}
