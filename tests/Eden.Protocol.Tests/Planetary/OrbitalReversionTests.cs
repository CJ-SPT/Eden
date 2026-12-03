using System.Text.Json;
using Eden.Data.World.Corporations;
using Eden.Data.World.Economy;
using Eden.Data.World.Inventory;
using Eden.Data.World.Planetary;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Market;
using Eden.Gameplay.Planetary;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Planetary;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Planetary.PlanetaryIndustryTests;

namespace Eden.Protocol.Tests.Planetary;

public sealed class OrbitalReversionTests
{
    [Fact]
    public async Task ProgrammerRestoresOnlyStrandedOfficesWithPrivateCargoAndInterBusTariffsAcrossCheckpoint()
    {
        const int closedOwner = 98001201;
        const int activeOwner = 98001202;
        const int closedWallet = 20_000;
        using var f = Prepare();
        WorldDatabase database = new(f.Db.Path);
        int system = f.Db.Store.FindPilot(1000001)!.SystemId;
        int otherSystem = database.Catalog.Systems.Keys.First(id => id != system);
        const int activePlanet = PlanetId + 1;
        const int destroyedPlanet = PlanetId + 2;
        long stranded = PlanetaryRules.OfficeId(PlanetId);
        long active = PlanetaryRules.OfficeId(activePlanet);
        long destroyed = PlanetaryRules.OfficeId(destroyedPlanet);
        long water = f.Grant(Water, 4, cargo: true);
        long now = f.Clock.Now;
        string combat;
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.AddRange(
                new SavedCorporation
                {
                    Id = closedOwner,
                    CeoId = f.PilotId,
                    CreatorId = f.PilotId,
                    Name = "Former Orbital Works",
                    Ticker = "FOW",
                    ClosedAt = now - TimeSpan.TicksPerDay,
                    BalanceCents = closedWallet,
                },
                new SavedCorporation
                {
                    Id = activeOwner,
                    CeoId = f.PilotId,
                    CreatorId = f.PilotId,
                    Name = "Current Orbital Works",
                    Ticker = "COW",
                }
            );
            var oldOffice = Office(PlanetId, closedOwner);
            oldOffice.PolicyJson = JsonSerializer.Serialize(PlanetaryOfficeSettings.Default with { ReinforceHour = 18 });
            oldOffice.ReinforceHour = 18;
            PlanetaryOfficeCombat.SaveHealth(oldOffice, new(25, 400, 500), now);
            combat = oldOffice.CombatJson;
            world.AddRange(
                oldOffice,
                Office(activePlanet, activeOwner),
                Office(destroyedPlanet, closedOwner, PlanetaryOfficeStage.Destroyed)
            );
            var item = world.Set<OwnedItem>().Find(water)!;
            item.LocationId = stranded;
            item.FlagId = (int)InventoryFlag.Hangar;
            world.SaveChanges();
        }

        var industry = PlanetaryIndustryTests.Industry(f);
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            using var scope = f.Db.Services.CreateScope();
            using var player = PlanetaryProtocolTests.Context(f);
            using var programmer = PlanetaryProtocolTests.Context(f, roles: PilotRole.Programmer);
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            Assert.Equal(closedOwner, Contact().CorporationId);
            Assert.Null(industry.CustomsTaxQuote(f.PilotId, stranded));
            Assert.IsType<PilotCallResult.Failure>(Call(player, Map(system, stranded)));
            Assert.IsType<PilotCallResult.Failure>(Call(programmer, Map(otherSystem, stranded)));
            Assert.IsType<PilotCallResult.Failure>(Call(programmer, Map(system, stranded, stranded)));
            Assert.IsType<PilotCallResult.Failure>(Call(programmer, Map(system, stranded, active)));
            Assert.IsType<PilotCallResult.Failure>(Call(programmer, Map(system, stranded, destroyed)));
            Assert.Equal(closedOwner, Contact().CorporationId);
            Assert.Empty(programmer.Notifications);

            Assert.Same(PilotCallResult.None, Call(programmer, Map(system, stranded)));
            Assert.Equal(PlanetaryOrbitStore.InterbusCorporation, Contact().CorporationId);
            Assert.Equal(PlanetaryOrbitStore.InterbusCorporation, Contact().OwnerId);
            Assert.Equal(activeOwner, wrecks.List(system, f.Clock.Now).Single(contact => contact.Id == active).CorporationId);
            Assert.DoesNotContain(wrecks.List(system, f.Clock.Now), contact => contact.Id == destroyed);
            Assert.Equal(0.17, industry.CustomsTaxRate(f.PilotId, stranded), 12);
            var stack = Assert.Single(industry.OrbitInventory(f.PilotId, stranded).Items);
            Assert.Equal((water, f.PilotId, stranded, 4), (stack.Id, stack.OwnerId, stack.LocationId, stack.Quantity));

            f.Clock.Seconds++;
            Assert.Same(PilotCallResult.None, Call(programmer, Map(system, stranded)));
            var colony = Deploy(f);
            var pad = colony.Pins.Single(pin => pin.TypeId == Launchpad);
            Assert.Throws<PlanetaryTaxChangedException>(() =>
                industry.ImportExport(f.PilotId, stranded, pad.Id, [new(water, 1)], [], 0.12)
            );
            industry.ImportExport(f.PilotId, stranded, pad.Id, [new(water, 1)], [], 0.17);
            await live.FlushAsync();

            PilotCallResult Call(PilotCallContext context, object payload) =>
                router.Call(
                    context,
                    "planetOrbitalRegistryBroker",
                    "RevertOrbitalsToInterBus",
                    BlueMarshal.Decode(BlueMarshal.Encode(new object?[] { payload })),
                    _ => { }
                );
        }

        using (LiveWorld reopened = new(database, f.Clock, _ => { }))
        {
            Assert.Equal(PlanetaryOrbitStore.InterbusCorporation, Contact().CorporationId);
            Assert.Equal(3, Assert.Single(industry.OrbitInventory(f.PilotId, stranded).Items).Quantity);
            WorldActionScope.Inspect(
                database,
                world =>
                {
                    var office = world.Set<SavedPlanetaryOffice>().Find(PlanetId)!;
                    Assert.Equal(now, office.OwnershipStartedAt);
                    Assert.Equal(combat, office.CombatJson);
                    Assert.Equal(0, office.ReinforceHour);
                    Assert.Empty(office.PolicyJson);
                    Assert.Equal(closedWallet, world.Set<SavedCorporation>().Find(closedOwner)!.BalanceCents);
                    var fee = Assert.Single(world.Filter<SavedServicePayment>(p => p.Kind == WalletEntryType.PlanetaryImportTax));
                    Assert.Equal(PlanetaryOrbitStore.InterbusCorporation, fee.CounterpartyId);
                }
            );
        }

        SavedPlanetaryOffice Office(int planet, int corporation, PlanetaryOfficeStage stage = PlanetaryOfficeStage.Online) =>
            new()
            {
                PlanetId = planet,
                SystemId = system,
                X = 10_000_000,
                CorporationId = corporation,
                Stage = stage,
                OwnershipStartedAt = now - 2 * TimeSpan.TicksPerDay,
            };

        WreckContact Contact() => wrecks.List(system, f.Clock.Now).Single(contact => contact.Id == stranded);
    }

    private static Dictionary<long, object?> Map(int system, params long[] offices) =>
        new() { [system] = offices.Cast<object?>().ToList() };
}
