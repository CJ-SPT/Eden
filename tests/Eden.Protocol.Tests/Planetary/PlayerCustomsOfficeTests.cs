using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Corporations;
using Eden.Data.World.Economy;
using Eden.Data.World.Market;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Market;
using Eden.Gameplay.Planetary;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Planetary;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Planetary.PlanetaryIndustryTests;

namespace Eden.Protocol.Tests.Planetary;

public sealed class PlayerCustomsOfficeTests
{
    [Fact]
    public async Task GantryUpgradeTaxSettlementAndOwnershipPersistThroughCheckpoint()
    {
        const int owner = 98001201;
        const int recipient = 98001202;
        using var f = Prepare();
        int system = f.Db.Store.FindPilot(1000001)!.SystemId;
        TestCatalog.AddSchool(f.CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        long newCeo = f
            .Db.Services.GetRequiredService<ICharacterCreation>()
            .Create(1000001, new("Other Orbital Owner", 1, 1, 1, 64, [1], [2], 18));
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSql(
                $"""
                INSERT OR IGNORE INTO ItemGroup(Id,CategoryId,Name) VALUES(1106,46,'Orbital Construction Platforms');
                INSERT INTO ItemType(Id,GroupId,Name,Radius) VALUES(3962,1106,'Customs Office Gantry',50);
                INSERT INTO SourceRecord VALUES('client/types','3962',json_object('published',1,'volume',7600));
                INSERT OR REPLACE INTO SourceRecord VALUES(
                    'client/solarsystemcontent',{system.ToString(
                    System.Globalization.CultureInfo.InvariantCulture
                )},json_object('security',0.9)
                );
                """
            );
        }
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Pilots.Find(f.PilotId)!.CorporationId = owner;
            world.Pilots.Find(newCeo)!.CorporationId = recipient;
            world.Add(
                new SavedCorporation
                {
                    Id = owner,
                    CeoId = f.PilotId,
                    CreatorId = f.PilotId,
                    Name = "Orbital Works",
                    Ticker = "ORBIT",
                }
            );
            world.Add(
                new SavedCorporation
                {
                    Id = recipient,
                    CeoId = newCeo,
                    CreatorId = newCeo,
                    Name = "New Operators",
                    Ticker = "NEW",
                    DetailsJson = JsonSerializer.Serialize(PlayerCorporationTests.Details()),
                }
            );
            world.SaveChanges();
        }
        f.Train(PlanetaryCustomsRules.AnchoringSkill, 1);
        f.Train(PlanetaryRules.CustomsExpertiseSkill, 3);
        long gantry = f.Grant(PlanetaryCustomsRules.GantryType, cargo: true);
        var materials = PlanetaryCustomsRules.UpgradeMaterials.Select(i => f.Grant(i.TypeId, i.Quantity, cargo: true)).ToArray();
        long water = f.Grant(Water, 3, cargo: true);
        long office = PlanetaryRules.OfficeId(PlanetId);
        WorldDatabase database = new(f.Db.Path);
        var industry = PlanetaryIndustryTests.Industry(f);
        var customs = f.Db.Services.GetRequiredService<IPlanetaryCustomsOffices>();
        var wrecks = f.Db.Services.GetRequiredService<IWrecks>();
        var policy = new PlanetaryOfficeSettings(15, new(0.12, 0.08, 0.7, 0.5, 0.25, 0.1, 0.05), 5, true, true);
        using (LiveWorld live = new(database, f.Clock, _ => { }))
        {
            using var context = PlanetaryProtocolTests.Context(f, wrecks);
            using var services = f.Db.Services.CreateScope();
            var router = services.ServiceProvider.GetRequiredService<PilotCallRouter>();
            context.Flight.Snapshot();
            var result = router.Call(
                context,
                "ship",
                "Drop",
                new object?[]
                {
                    new List<object?> { new object?[] { gantry, 1L } },
                    (long)owner,
                    false,
                },
                _ => { }
            );
            Assert.True(result is PilotCallResult.Success, result.ToString());
            var drop = Assert.IsType<PilotCallResult.Success>(result);
            var launched = Assert.IsType<Dictionary<long, object?>>(BlueMarshal.Decode(BlueMarshal.Encode(drop.Reply)));
            Assert.Equal(office, Assert.Single(Assert.IsType<List<object?>>(launched[gantry])));
            Assert.Equal(PlanetaryCustomsRules.GantryType, Assert.Single(wrecks.List(system, f.Clock.Now)).TypeId);
            var bound = router.Call(
                context,
                "posMgr",
                "MachoBindObject",
                new object?[] { (long)system, new object?[] { "AnchorOrbital", new object?[] { office }, null } },
                _ => { }
            );
            Assert.True(bound is PilotCallResult.Success, bound.ToString());
            var anchor = Assert.IsType<PilotCallResult.Success>(bound);
            Assert.IsType<BoundPilotReply>(anchor.Reply);
            f.Clock.Seconds += 29;
            Assert.Throws<InvalidDataException>(() => DepositMaterials());
            f.Clock.Seconds++;
            Assert.Throws<InvalidDataException>(() => customs.ManageGantry(f.PilotId, office, PlanetaryGantryAction.Online));
            DepositMaterials();
            Assert.Equal(4, industry.OrbitInventory(f.PilotId, office).Items.Count);
            Assert.Equal(4, customs.ManageGantry(f.PilotId, office, PlanetaryGantryAction.Online).Count);
            Assert.Null(industry.CustomsTaxQuote(f.PilotId, office));
            f.Clock.Seconds += 15 * 60;
            var handler = new PlanetaryInventoryHandler(industry, customs);
            var settingsWire = (object?[])new PlanetaryOfficeSettingsReply(policy).ToBlue();
            Assert.Same(
                PilotCallResult.None,
                handler.Call(context, "planetOrbitalRegistryBroker", "UpdateSettings", [office, 15L, .. settingsWire[1..]])
            );
            var read = Assert.IsType<PilotCallResult.Success>(
                handler.Call(context, "planetOrbitalRegistryBroker", "GetSettingsInfo", [office])
            );
            Assert.IsType<BlueInstance>(Assert.IsType<object?[]>(read.Reply.ToBlue())[1]);
            Assert.Equal(0.19, industry.CustomsTaxRate(f.PilotId, office), 12);
            var colony = Deploy(f);
            long pad = colony.Pins.Single(pin => pin.TypeId == Launchpad).Id;
            industry.MoveOrbitCargo(f.PilotId, office, true, new([water], f.ShipId, (int)InventoryFlag.Hangar, null));
            var stack = Assert.Single(industry.OrbitInventory(f.PilotId, office).Items);
            long balance = WorldActionScope.Inspect(database, world => world.Set<PilotWallet>().Find(f.PilotId)!.Cents);
            Assert.Throws<PlanetaryTaxChangedException>(() => industry.ImportExport(f.PilotId, office, pad, [new(stack.Id, 3)], [], 0.17));
            Assert.Equal(balance - 11_400, industry.ImportExport(f.PilotId, office, pad, [new(stack.Id, 3)], [], 0.19).BalanceCents);
            WorldActionScope.Inspect(
                database,
                world =>
                {
                    var fees = world.Filter<SavedServicePayment>(p => p.Kind == WalletEntryType.PlanetaryImportTax).ToArray();
                    Assert.Equal(new long[] { -7200, -4200 }, fees.Select(fee => fee.AmountCents).Order().ToArray());
                    Assert.Equal(7200, world.Set<SavedCorporation>().Find(owner)!.BalanceCents);
                }
            );
            await live.FlushAsync();
        }

        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            Assert.Equal(policy, customs.ReadSettings(f.PilotId, office));
            Assert.Throws<InvalidDataException>(() => customs.Transfer(f.PilotId, office, owner, recipient));
            Assert.Equal(owner, Assert.Single(wrecks.List(system, f.Clock.Now)).CorporationId);
            f.Db.Services.GetRequiredService<ICorporationAdministration>().SetAcceptStructureTransfers(newCeo, true);
            customs.Transfer(f.PilotId, office, owner, recipient);
            Assert.Null(industry.CustomsTaxQuote(f.PilotId, office));
            Assert.Equal(recipient, Assert.Single(wrecks.List(system, f.Clock.Now)).CorporationId);
            Assert.Throws<InvalidDataException>(() => customs.Configure(f.PilotId, office, policy));
            await live.FlushAsync();
        }

        void DepositMaterials() =>
            industry.MoveOrbitCargo(f.PilotId, office, true, new(materials, f.ShipId, (int)InventoryFlag.SpecializedMaterialBay, null));
    }
}
