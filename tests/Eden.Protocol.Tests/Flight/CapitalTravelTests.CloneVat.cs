using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    [Fact]
    public void CloneVatArrivalUsesTheUpwellSourceQuoteAndPaysItsOperator()
    {
        using Fixture f = new(UtilityDroneRules.Rorqual, Oxygen, structures: true);
        var host = f.Db.Store.FindPilot(1000001)!;
        var guest = f.Db.Store.FindPilot(1000002)!;
        const int corporation = CorporationRules.FirstCorporationId;
        const int astrahus = 35832;
        const int cloningCenter = 35894;
        const int fuelBlock = 4051;
        const long quote = 412_000;
        const long fee = quote * MarketDefinitions.CentsPerIsk;
        long vat = f.FitCapitalModule(CapitalModeRules.CloneVat);
        f.PutInCapitalCargo(LiquidOzone, 2);
        var sourcePoint = new SpacePosition(80_000_000, 0, 0);
        using (var world = f.Live.Economy.Begin(new(pilots: [guest.PilotId])))
        {
            world.Add(
                new SavedCorporation
                {
                    Id = corporation,
                    Name = "Clone Facility Operator",
                    Ticker = "CFO",
                    CeoId = guest.PilotId,
                    CreatorId = guest.PilotId,
                    StationId = guest.StationId,
                    SystemId = Jita,
                    CreatedAt = f.Clock.Now,
                    DetailsJson = System.Text.Json.JsonSerializer.Serialize(
                        PlayerCorporationTests.Details("Clone Facility Operator", "CFO")
                    ),
                }
            );
            world.Add(new InventoryOwner { Id = corporation });
            world.Pilots.Find(guest.PilotId)!.CorporationId = corporation;
            var wallet = world.Set<PilotWallet>().Find(guest.PilotId) ?? world.Add(new PilotWallet { PilotId = guest.PilotId }).Entity;
            wallet.Cents = 2 * fee;
            world.Add(
                new SavedStructureCloneFee
                {
                    CorporationId = corporation,
                    GroupId = 0,
                    Isk = quote,
                }
            );
            world.Commit();
        }
        long source = f.AddUpwell(astrahus, Jita, sourcePoint, corporation);
        f.Db.Store.SetPosition(guest.ShipId, sourcePoint + new SpacePosition(4000, 0, 0), Jita);
        long service = f.Grant(guest.PilotId, guest.ShipId, InventoryFlag.Cargo, cloningCenter, 1);
        f.Structures.FitService(guest.PilotId, source, service, StructureRules.FirstServiceSlot);
        f.Structures.DepositFuel(guest.PilotId, source, f.Grant(guest.PilotId, guest.ShipId, InventoryFlag.Cargo, fuelBlock, 4000));
        f.Structures.SetServiceOnline(guest.PilotId, source, service, true);
        f.Db.Services.GetRequiredService<IStationDocking>().Dock(guest.PilotId, guest.ShipId, source);
        var pod = f.Db.Services.GetRequiredService<IPilotFleet>().Leave(guest.PilotId, guest.ShipId).Pilot;
        f.Db.Store.SetPosition(host.ShipId, new(10_000_000, 0, 0), Jan);
        using Client operatorSession = f.Select(1000001);
        Assert.Same(PilotCallResult.None, operatorSession.Call("dogmaIM", "Activate", vat, "cloneJumpAccepting", null, 0L));
        using (var world = f.Live.Economy.Begin(new(pilots: [guest.PilotId])))
        {
            world.Add(
                new SavedJumpClone
                {
                    PilotId = guest.PilotId,
                    InShip = true,
                    LocationId = host.ShipId,
                }
            );
            world.Commit();
        }
        var clones = f.Db.Services.GetRequiredService<IPilotJumpClones>();
        long body = Assert.Single(clones.Read(guest.PilotId).Clones).Id;
        var corporateWallet = f.Db.Services.GetRequiredService<ICorporationWallet>();
        long before = corporateWallet.Balance(guest.PilotId, CorporationWalletRules.MasterKey);
        using Client traveler = f.Select(1000002);
        Assert.Equal(
            (double)quote,
            Assert.IsType<PilotCallResult.Success>(traveler.Call("jumpCloneSvc", "GetPriceForClone")).Reply.ToBlue()
        );
        Assert.IsType<PilotCallResult.Failure>(traveler.Call("jumpCloneSvc", "CloneJump", host.ShipId, body, 900_000d, true));
        Assert.Equal(pod.ShipId, traveler.Pilot.ShipId);
        Assert.Same(PilotCallResult.None, traveler.Call("jumpCloneSvc", "CloneJump", host.ShipId, body, (double)quote, true));
        Assert.Equal(Jan, traveler.Pilot.SystemId);
        Assert.Equal(source, Assert.Single(clones.Read(guest.PilotId).Clones).LocationId);
        Assert.Equal(before + fee, corporateWallet.Balance(guest.PilotId, CorporationWalletRules.MasterKey));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InstalledRorqualCloneSurvivesRestartUntilUsedOrHostDestroyed(bool destroyHost)
    {
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen);
        const int overclocker = 46004;
        const int glamourex = 64724;
        PassiveCatalogFixture.LoadCombatBoosters(
            new WorldDatabase(fixture.Db.Path).CatalogPath,
            new HashSet<int> { overclocker, glamourex }
        );
        long vat = fixture.FitCapitalModule(CapitalModeRules.CloneVat);
        fixture.PutInCapitalCargo(LiquidOzone, 2);
        var owner = fixture.Db.Store.FindPilot(1000001)!;
        var guest = fixture.Db.Store.FindPilot(1000002)!;
        using (var world = fixture.Live.Economy.Begin(new(pilots: [guest.PilotId])))
        {
            world.Set<Account>().Find(1000002)!.CloneGrade = AccountCloneGrade.Omega;
            world.Commit();
        }
        FundGuest(0);
        fixture.Train(guest.PilotId, ((int)InfomorphSkill.Psychology, 2));
        var origin = new SpacePosition(10_000_000, 0, 0);
        fixture.Db.Store.SetPosition(owner.ShipId, origin, Jan);
        fixture.Db.Store.SetPosition(guest.ShipId, origin + new SpacePosition(1000, 0, 0), Jan);
        using Client host = fixture.Select(1000001);
        using Client miner = fixture.Select(1000002);
        Assert.IsType<PilotCallResult.Failure>(Offer());
        Assert.Same(PilotCallResult.None, host.Call("dogmaIM", "Activate", vat, "cloneJumpAccepting", null, 0L));
        var offer = Offer();
        Assert.True(offer is PilotCallResult.Success, offer.ToString());
        await miner.TickAsync();
        Assert.Contains(miner.Packets, packet => ContainsText(packet, "OnShipJumpCloneInstallationOffered"));
        Assert.Equal(900_000d, Assert.IsType<PilotCallResult.Success>(miner.Call("jumpCloneSvc", "GetPriceForClone")).Reply.ToBlue());
        Assert.Same(PilotCallResult.None, host.Call("jumpCloneSvc", "CancelShipCloneInstallation"));
        Assert.IsType<PilotCallResult.Failure>(Accept());
        Assert.Same(PilotCallResult.None, Offer());
        Assert.IsType<PilotCallResult.Failure>(Accept());
        Assert.Empty(Clones());
        long fee = JumpCloneRules.FeeCents;
        FundGuest(3 * fee);
        long ownerBalance = Balance(owner.PilotId);
        Assert.Same(PilotCallResult.None, Accept());
        Assert.IsType<PilotCallResult.Failure>(Accept());
        Assert.Equal(2 * fee, Balance(guest.PilotId));
        Assert.Equal(ownerBalance + fee, Balance(owner.PilotId));
        var body = Assert.Single(Clones());
        Assert.Equal(owner.ShipId, body.ShipId);
        var rows = Assert.IsType<CompatibilityRowset>(
            Assert.IsType<PilotCallResult.Success>(host.Call("jumpCloneSvc", "GetShipCloneState")).Reply
        );
        Assert.Equal(["jumpCloneID", "ownerID", "locationID"], rows.Header);
        Assert.Equal(new object?[] { body.Id, guest.PilotId, owner.ShipId }, Assert.IsType<object?[]>(Assert.Single(rows.Rows).ToBlue()));
        await host.TickAsync();
        Assert.Contains(host.Packets, packet => ContainsText(packet, "OnShipJumpCloneInstallationDone"));
        host.Dispose();
        miner.Dispose();

        fixture.Db.Store.SetPosition(guest.ShipId, null);
        var pod = fixture.Db.Services.GetRequiredService<IPilotFleet>().Leave(guest.PilotId, guest.ShipId).Pilot;
        Assert.Equal(Jita, pod.SystemId);
        var boosters = fixture.Db.Services.GetRequiredService<IPilotBoosters>();
        boosters.Consume(guest.PilotId, GrantBooster(overclocker, pod.StationId), pod.StationId);
        boosters.Consume(guest.PilotId, GrantBooster(glamourex, pod.StationId), pod.StationId);
        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        Assert.Equal(body, Assert.Single(Clones()));
        using Client hostAfterRestart = fixture.Select(1000001);
        using Client traveler = fixture.Select(1000002);
        Assert.IsType<PilotCallResult.Success>(traveler.Call("@skills", "GetBoosters"));
        Assert.Equal(2, boosters.Read(guest.PilotId).Boosters.Count);
        if (destroyHost)
        {
            hostAfterRestart.Dispose();
            using (var world = fixture.Live.Economy.Begin(new(pilots: [owner.PilotId], ships: [owner.ShipId])))
            using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath))
            {
                var pilot = world.Pilots.Find(owner.PilotId)!;
                ShipLossPersistence.Apply(
                    world,
                    catalog,
                    pilot,
                    null,
                    owner.ShipId,
                    Jan,
                    pilot.ActiveShip.Position!,
                    fixture.Clock.Now,
                    new FixedCapitalLootRoll(false),
                    new CombatParty(90000003, null, 1000035, null, 601, null, 0, 1000)
                );
                world.Commit();
            }
            Assert.IsType<PilotCallResult.Failure>(Jump(true));
            Assert.Equal(2 * fee, Balance(guest.PilotId));
            Assert.Equal(2, boosters.Read(guest.PilotId).Boosters.Count);
            traveler.Dispose();
            await fixture.Live.FlushAsync();
            fixture.Reopen(restart: true);
            Assert.Empty(Clones());
            return;
        }
        Assert.Equal("JumpCheckIntoShip", Assert.IsType<PilotCallResult.NamedFailure>(Jump(false)).Name);
        Assert.Equal(2 * fee, Balance(guest.PilotId));
        var active = Assert.IsType<CapitalModeCycle>(fixture.Travel.Mode(owner.ShipId));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(active.EndsAt - fixture.Clock.Now));
        Assert.IsType<PilotCallResult.Failure>(Jump(true));
        Assert.Equal(2 * fee, Balance(guest.PilotId));
        Assert.Same(PilotCallResult.None, hostAfterRestart.Call("dogmaIM", "Activate", vat, "cloneJumpAccepting", null, 0L));
        var jump = Jump(true);
        Assert.True(jump is PilotCallResult.Success, jump.ToString());
        Assert.Equal(Jan, traveler.Pilot.SystemId);
        Assert.NotEqual(pod.ShipId, traveler.Pilot.ShipId);
        Assert.InRange(traveler.Pilot.Position!.DistanceTo(origin), 5000, 10_000);
        Assert.Equal(fee, Balance(guest.PilotId));
        Assert.Equal(pod.StationId, Assert.Single(Clones()).StationId);
        Assert.Equal(glamourex, Assert.Single(boosters.Read(guest.PilotId).Boosters).TypeId);
        await traveler.TickAsync();
        Assert.Contains(traveler.Packets, packet => ContainsText(packet, "OnServerBoostersChanged"));
        Assert.IsType<PilotCallResult.Failure>(Jump(true));

        PilotCallResult Offer() => host.Call("jumpCloneSvc", "OfferShipCloneInstallation", guest.PilotId);
        PilotCallResult Accept() => miner.Call("jumpCloneSvc", "AcceptShipCloneInstallation");
        PilotCallResult Jump(bool confirm) => traveler.Call("jumpCloneSvc", "CloneJump", owner.ShipId, body.Id, 900_000d, confirm);
        IReadOnlyList<JumpClone> Clones() => fixture.Db.Services.GetRequiredService<IPilotJumpClones>().Read(guest.PilotId).Clones;
        long Balance(long pilot) => fixture.Live.Economy.Inspect(world => world.Set<PilotWallet>().Find(pilot)?.Cents ?? 0);
        long GrantBooster(int typeId, long station)
        {
            using var world = fixture.Live.Economy.Begin(new(pilots: [guest.PilotId]));
            long id = world.NextItemId();
            world.Add(
                new OwnedItem
                {
                    Id = id,
                    TypeId = typeId,
                    OwnerId = guest.PilotId,
                    LocationId = station,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 1,
                }
            );
            world.Commit();
            return id;
        }
        void FundGuest(long cents)
        {
            using var world = fixture.Live.Economy.Begin(new(pilots: [guest.PilotId]));
            var wallet = world.Set<PilotWallet>().Find(guest.PilotId) ?? world.Add(new PilotWallet { PilotId = guest.PilotId }).Entity;
            wallet.Cents = cents;
            world.Commit();
        }
    }

    [Fact]
    public async Task RorqualCloneVatPaysOzoneAndCompletesItsImmobilizingCycleAfterRestart()
    {
        using Fixture fixture = new(UtilityDroneRules.Rorqual, Oxygen);
        long vat = fixture.FitCapitalModule(CapitalModeRules.CloneVat);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Db.Store.SetPosition(pilot.ShipId, new(10_000_000, 0, 0), Jan);
        using Client rorqual = fixture.Select(1000001);
        var fitting = fixture.Db.Services.GetRequiredService<IPilotFitting>();
        fixture.Train(pilot.PilotId, (CapitalModeRules.CloningFacilityOperation, 5));
        Assert.Equal(10.5, fitting.ShipAttributes(pilot.PilotId)[DogmaAttributeId.MaxJumpClones], 6);
        double velocity = fitting.ShipAttributes(pilot.PilotId)[DogmaAttributeId.MaxVelocity];
        Assert.IsType<PilotCallResult.Failure>(Activate());
        Assert.Null(fixture.Travel.Mode(pilot.ShipId));
        fixture.PutInCapitalCargo(LiquidOzone, 2);
        var paid = Activate();
        Assert.True(paid is PilotCallResult.Success, paid.ToString());
        var active = Assert.IsType<CapitalModeCycle>(fixture.Travel.Mode(pilot.ShipId));
        Assert.Equal(DogmaEffect.CloneJumpAccepting, active.Effect);
        Assert.Equal(TimeSpan.FromMinutes(5).Ticks, active.EndsAt - active.StartedAt);
        Assert.Equal(1, Quantity(fixture, rorqual, LiquidOzone));
        Assert.Equal(0, fitting.ShipAttributes(pilot.PilotId)[DogmaAttributeId.MaxVelocity]);
        Assert.IsType<PilotCallResult.Failure>(Activate());
        Assert.Same(PilotCallResult.None, rorqual.Call("dogmaIM", "Deactivate", vat, "cloneJumpAccepting"));
        var docking = fixture.Db.Services.GetRequiredService<IStationDocking>();
        Assert.Throws<InvalidDataException>(() => docking.Dock(pilot.PilotId, pilot.ShipId, JanStation));
        await rorqual.TickAsync();
        Assert.Contains(rorqual.Packets, packet => ContainsText(packet, "OnGodmaShipEffect"));
        rorqual.Dispose();
        await fixture.Live.FlushAsync();
        fixture.Reopen(restart: true);
        Assert.Equal(active, fixture.Travel.Mode(pilot.ShipId));
        using Client returned = fixture.Select(1000001);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(active.EndsAt - fixture.Clock.Now));
        await returned.TickAsync();
        Assert.Null(fixture.Travel.Mode(pilot.ShipId));
        Assert.Equal(1, Quantity(fixture, returned, LiquidOzone));
        Assert.Equal(velocity, fitting.ShipAttributes(pilot.PilotId)[DogmaAttributeId.MaxVelocity]);

        PilotCallResult Activate() => rorqual.Call("dogmaIM", "Activate", vat, "cloneJumpAccepting", null, 0L);
    }
}
