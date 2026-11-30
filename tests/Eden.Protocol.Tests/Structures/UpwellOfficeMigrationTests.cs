using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Protocol.Tests.Persistence;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class UpwellOfficeMigrationTests
{
    [Fact]
    public async Task Version253KeepsNpcOfficesAndCloneFeesWhenAddingUpwellOfficeFees()
    {
        using Fixture fixture = new(liveWorld: true);
        var structure = fixture.Online();
        HomeStationTestData.Travel(fixture.Db, HomeStationTestData.Origin);
        var services = fixture.Db.Services;
        var live = services.GetRequiredService<LiveWorld>();
        var storage = services.GetRequiredService<ICorporationStorage>();
        long quote = storage.Quote(fixture.PilotId);
        using (var setup = live.Economy.Begin(new(pilots: [fixture.PilotId])))
        {
            setup.Set<SavedCorporation>().Find(fixture.CorporationId)!.BalanceCents = quote;
            setup.Commit();
        }
        var npcOffice = storage.Rent(fixture.PilotId, quote);
        Assert.Equal(HomeStationTestData.Origin, npcOffice.StationId);
        UpwellCloneFee cloneFee = new(0, 21_345);
        services.GetRequiredService<IUpwellCloneFees>().Save(fixture.PilotId, fixture.CorporationId, [cloneFee]);
        await live.FlushAsync();
        services.Dispose();

        using (WorldDbContext old = new(fixture.Db.Path))
        {
            old.Database.ExecuteSqlRaw("DROP TABLE WorldStructureOfficeFee; PRAGMA user_version=253;");
        }
        WorldDatabase database = new(fixture.Db.Path);
        WorldInitialization.Initialize(database, fixture.Clock);
        using (WorldDbContext upgraded = new(fixture.Db.Path))
        {
            Assert.Equal(WorldMigration.CurrentVersion, upgraded.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
        }
        UpwellOfficeFee officeFee = new(0, 14_250);
        using (var migrated = ServerServices.Build(database, fixture.Clock, liveWorld: true))
        {
            Assert.Equal(npcOffice, Assert.Single(migrated.GetRequiredService<ICorporationStorage>().Offices(fixture.PilotId)));
            var clones = migrated.GetRequiredService<IUpwellCloneFees>();
            Assert.Equal(cloneFee, Assert.Single(clones.Read(fixture.PilotId, fixture.CorporationId)));
            var offices = migrated.GetRequiredService<IUpwellOfficeFees>();
            Assert.Empty(offices.Read(fixture.PilotId, fixture.CorporationId));
            offices.Save(fixture.PilotId, fixture.CorporationId, [officeFee]);
            Assert.Equal(officeFee.Isk * MarketDefinitions.CentsPerIsk, offices.Quote(fixture.PilotId, structure.Id));
            await migrated.GetRequiredService<LiveWorld>().FlushAsync();
        }
        using var reopened = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        Assert.Equal(
            officeFee,
            Assert.Single(reopened.GetRequiredService<IUpwellOfficeFees>().Read(fixture.PilotId, fixture.CorporationId))
        );
        Assert.Equal(cloneFee, Assert.Single(reopened.GetRequiredService<IUpwellCloneFees>().Read(fixture.PilotId, fixture.CorporationId)));
    }
}
