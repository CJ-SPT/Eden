using Eden.Data.World.Characters;
using Eden.Data.World.Structures;
using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Protocol.Characters;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.Persistence;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class UpwellJumpCloneTests
{
    private const long Account = 1000001;
    private const int Origin = HomeStationTestData.Origin;
    private const int CloningCenter = 35894;
    private const int FuelBlock = 4051;
    private const long CloneBayTax = 23;
    private const long StationGroup = 15;
    private const long SolarSystemGroup = 5;
    private const double NpcQuote = 900_000;
    private const double InstallQuote = 400_000;
    private const double UpdatedQuote = 712_345;
    private const long InstallFee = (long)InstallQuote * MarketDefinitions.CentsPerIsk;
    private const long UpdatedFee = (long)UpdatedQuote * MarketDefinitions.CentsPerIsk;

    [Fact]
    public async Task NativeUpwellCloneFeesAndSwapsUseTheBoundLocationAndKeepTheirCooldown()
    {
        using Fixture f = new(liveWorld: true);
        var (structure, _) = Prepare(f);
        var services = f.Db.Services;
        var clones = services.GetRequiredService<IPilotJumpClones>();
        var wallet = services.GetRequiredService<IPilotWalletReader>();
        var corporation = services.GetRequiredService<ICorporationWallet>();
        long start = wallet.Balance(f.PilotId);
        long corpStart = corporation.Balance(f.PilotId, CorporationWalletRules.MasterKey);
        using NativeSession native = new(services);
        Assert.Same(
            PilotCallResult.Unsupported,
            native.Call("jumpCloneSvc", "MachoBindObject", [new object?[] { structure.Id, StationGroup }, null])
        );
        string bound = native.BindClone(Fixture.SystemId, SolarSystemGroup);
        Assert.Equal(NpcQuote, Reply(native.Bound(bound, "GetPriceForClone", [])));
        SaveFee(native, f.CorporationId, InstallQuote);
        Assert.Equal(InstallQuote, Reply(native.Bound(bound, "GetPriceForClone", [])));
        var servicesReply = Assert.IsType<Dictionary<long, object?>>(
            Reply(native.Call("structureSettings", "CharacterGetServices", [structure.Id]))
        );
        Assert.Equal(InstallQuote, servicesReply[(long)StructureService.Medical]);
        Assert.DoesNotContain((long)StructureService.JumpClone, servicesReply.Keys);
        var directory = Assert.IsType<Dictionary<long, object?>>(Reply(native.Call("structureDirectory", "GetMyCharacterStructures", [])));
        var servicePrices = Assert.IsType<Dictionary<long, object?>>(BlueRead.Fields(directory[structure.Id])["services"]);
        Assert.Equal(InstallQuote, servicePrices[(long)StructureService.Medical]);
        Assert.Empty(Assert.IsType<List<object?>>(Reply(native.Bound(bound, "ValidateInstallJumpClone", []))));
        Assert.False(native.Bound(bound, "InstallCloneInStructure", [structure.Id]) is PilotCallResult.Success);
        Assert.False(native.Bound(bound, "InstallCloneInStation", []) is PilotCallResult.Success);

        f.Structures.SetAccess(f.PilotId, structure.Id, false, [new(f.PilotId, false)]);
        var unavailable = Assert.IsType<List<object?>>(Reply(native.Bound(bound, "ValidateInstallJumpClone", [])));
        Assert.Equal("UI/Medical/Errors/UnknownValidationError", BlueMarshal.Text(Assert.Single(unavailable)));
        Assert.False(native.Bound(bound, "InstallCloneInStructure", []) is PilotCallResult.Success);
        Assert.Empty(clones.Read(f.PilotId).Clones);
        Assert.Equal(start, wallet.Balance(f.PilotId));
        f.Structures.SetAccess(f.PilotId, structure.Id, false, []);

        Assert.Null(Reply(native.Bound(bound, "InstallCloneInStructure", [])));
        Assert.Null(Reply(native.Bound(bound, "InstallCloneInStructure", [])));
        Assert.Equal(start - 2 * InstallFee, wallet.Balance(f.PilotId));
        Assert.Equal(corpStart + 2 * InstallFee, corporation.Balance(f.PilotId, CorporationWalletRules.MasterKey));
        var rows = CloneRows(native, bound);
        Assert.Equal(2, rows.Length);
        Assert.All(rows, row => Assert.Equal(structure.Id, Assert.IsType<long>(row[1])));
        long target = Assert.IsType<long>(rows[0][0]);
        long other = Assert.IsType<long>(rows[1][0]);
        native.Context.Notifications.Clear();
        Assert.Null(Reply(native.Bound(bound, "SetJumpCloneName", [target, new BlueUnicode("Éden")])));
        Assert.Equal("Éden", BlueMarshal.Text(CloneRows(native, bound)[0][2]));
        Assert.Equal(structure.Id, Assert.Single(native.Context.Notifications.OfType<StationJumpCloneCacheInvalidated>()).StationId);

        long hull = native.Context.Pilot.ShipId;
        Assert.Null(Reply(native.Call("ship", "LeaveShip", [hull])));
        long capsule = native.Context.Pilot.ShipId;
        Assert.NotEqual(hull, capsule);
        HomeStationTestData.Travel(f.Db, Origin);
        native.Context.ChangeShip(f.Db.Store.FindPilot(Account)!);
        Assert.Null(native.Context.ResolveReference(bound));
        bound = native.BindClone(Origin, StationGroup);
        Assert.Equal(NpcQuote, Reply(native.Bound(bound, "GetPriceForClone", [])));
        Assert.Equal(
            "JumpCheckIntoStructure",
            Assert.IsType<PilotCallResult.NamedFailure>(native.Bound(bound, "CloneJump", [structure.Id, target, NpcQuote, false])).Name
        );
        Assert.Equal(capsule, native.Context.Pilot.ShipId);
        Assert.Equal(start - 2 * InstallFee, wallet.Balance(f.PilotId));
        Assert.Null(clones.Read(f.PilotId).LastJump);
        native.Context.Notifications.Clear();
        Assert.Null(Reply(native.Bound(bound, "CloneJump", [structure.Id, target, NpcQuote, true])));
        Assert.Equal(structure.Id, native.Context.Pilot.DockedLocationId);
        Assert.True(native.Context.Pilot.InStructure);
        Assert.NotEqual(capsule, native.Context.Pilot.ShipId);
        Assert.Equal(2, native.Context.Notifications.OfType<ItemChanged>().Count());
        Assert.Null(native.Context.ResolveReference(bound));
        var arrived = clones.Read(f.PilotId);
        long cooldown = Assert.IsType<long>(arrived.LastJump);
        long npcClone = Assert.Single(arrived.Clones, clone => clone.LocationId == Origin).Id;
        Assert.Equal(start - 2 * InstallFee - JumpCloneRules.FeeCents, wallet.Balance(f.PilotId));

        bound = native.BindClone(Fixture.SystemId, SolarSystemGroup);
        SaveFee(native, f.CorporationId, UpdatedQuote);
        Assert.Equal(UpdatedQuote, Reply(native.Bound(bound, "GetPriceForClone", [])));
        capsule = native.Context.Pilot.ShipId;
        var fleet = services.GetRequiredService<IPilotFleet>();
        long[] ships = fleet.Ships(f.PilotId, structure.Id).Select(item => item.Id).Order().ToArray();
        native.Context.Notifications.Clear();
        Assert.False(native.Bound(bound, "CloneJump", [structure.Id, other, InstallQuote, true]) is PilotCallResult.Success);
        Assert.False(native.Bound(bound, "CloneJump", [(long)Origin, npcClone, UpdatedQuote, true]) is PilotCallResult.Success);
        Assert.Equal(capsule, native.Context.Pilot.ShipId);
        Assert.Equal(ships, fleet.Ships(f.PilotId, structure.Id).Select(item => item.Id).Order().ToArray());
        Assert.Empty(native.Context.Notifications.OfType<ItemChanged>());
        Assert.Equal(arrived.Clones, clones.Read(f.PilotId).Clones);
        Assert.Equal(start - 2 * InstallFee - JumpCloneRules.FeeCents, wallet.Balance(f.PilotId));
        Assert.Null(Reply(native.Bound(bound, "CloneJump", [structure.Id, other, UpdatedQuote, true])));
        Assert.Equal(cooldown, clones.Read(f.PilotId).LastJump);
        Assert.Equal(structure.Id, native.Context.Pilot.DockedLocationId);
        Assert.Equal(start - 2 * InstallFee - JumpCloneRules.FeeCents - UpdatedFee, wallet.Balance(f.PilotId));

        f.Clock.AdvanceWallTime(TimeSpan.FromHours(22));
        bound = native.BindClone(Fixture.SystemId, SolarSystemGroup);
        Assert.Null(Reply(native.Bound(bound, "CloneJump", [(long)Origin, npcClone, UpdatedQuote, true])));
        Assert.Equal(Origin, native.Context.Pilot.DockedLocationId);
        Assert.False(native.Context.Pilot.InStructure);
        Assert.Equal(f.Clock.Now, clones.Read(f.PilotId).LastJump);
        Assert.Equal(start - 2 * InstallFee - JumpCloneRules.FeeCents - 2 * UpdatedFee, wallet.Balance(f.PilotId));
        Assert.Equal(corpStart + 2 * InstallFee + 2 * UpdatedFee, corporation.Balance(f.PilotId, CorporationWalletRules.MasterKey));

        await services.GetRequiredService<LiveWorld>().FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        var payments = saved.Set<SavedJumpClonePayment>().Where(payment => payment.PilotId == f.PilotId).OrderBy(payment => payment.Id);
        Assert.Equal(
            new[] { InstallFee, InstallFee, JumpCloneRules.FeeCents, UpdatedFee, UpdatedFee },
            payments.Select(p => p.AmountCents)
        );
        Assert.Equal(new[] { structure.Id, structure.Id, Origin, structure.Id, structure.Id }, payments.Select(p => (long)p.StationId));
        Assert.Contains(saved.Set<SavedJumpClone>(), clone => !clone.Active && clone.LocationId == structure.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OfflineUpwellClonesSurviveButRemovingTheirCloningCenterDestroysStoredImplants(bool unanchor)
    {
        using Fixture f = new(liveWorld: true);
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(catalog, Fixture.SystemId, 0.6);
        }
        var (structure, module) = Prepare(f);
        var live = f.Db.Services.GetRequiredService<LiveWorld>();
        var clones = f.Db.Services.GetRequiredService<IPilotJumpClones>();
        using NativeSession native = new(f.Db.Services);
        string bound = native.BindClone(Fixture.SystemId, SolarSystemGroup);
        Assert.Null(Reply(native.Bound(bound, "InstallCloneInStructure", [])));
        long cloneId = Assert.IsType<long>(Assert.Single(CloneRows(native, bound))[0]);
        long implantId = PutStoredImplant(live, f.PilotId, cloneId);
        Assert.Null(Reply(native.Call("ship", "LeaveShip", [native.Context.Pilot.ShipId])));
        bound = native.BindClone(Fixture.SystemId, SolarSystemGroup);
        long capsule = native.Context.Pilot.ShipId;
        f.Structures.SetServiceOnline(f.PilotId, structure.Id, module, false);
        Assert.False(native.Bound(bound, "CloneJump", [structure.Id, cloneId, NpcQuote, true]) is PilotCallResult.Success);
        Assert.Equal(capsule, native.Context.Pilot.ShipId);
        Assert.Equal(cloneId, Assert.Single(clones.Read(f.PilotId).Clones).Id);
        Assert.Equal(implantId, Assert.Single(clones.Read(f.PilotId).Implants).ItemId);
        f.Structures.SetServiceOnline(f.PilotId, structure.Id, module, true);
        Assert.Equal(NpcQuote, Reply(native.Bound(bound, "GetPriceForClone", [])));
        Assert.Equal(cloneId, Assert.IsType<long>(Assert.Single(CloneRows(native, bound))[0]));
        native.AdvanceCloneNotices();
        native.Context.Notifications.Clear();

        if (unanchor)
        {
            var leaving = f.Structures.Unanchor(f.PilotId, structure.Id).Structure;
            Assert.Equal(cloneId, Assert.Single(clones.Read(f.PilotId).Clones).Id);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(leaving.UnanchorAt!.Value - f.Clock.Now));
            _ = f.Db.Services.GetRequiredService<IStructureContacts>().Contacts(Fixture.SystemId);
        }
        else
        {
            f.Structures.SetServiceOnline(f.PilotId, structure.Id, module, false);
            f.Structures.RemoveService(f.PilotId, structure.Id, module);
        }
        Assert.Empty(clones.Read(f.PilotId).Clones);
        Assert.Empty(clones.Read(f.PilotId).Implants);
        native.AdvanceCloneNotices();
        Assert.Single(native.Context.Notifications.OfType<JumpCloneCacheInvalidated>());
        Assert.Equal(structure.Id, Assert.Single(native.Context.Notifications.OfType<StationJumpCloneCacheInvalidated>()).StationId);
        await live.FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Null(saved.Set<SavedJumpClone>().Find(cloneId));
        Assert.Null(saved.Set<SavedPilotImplant>().Find(implantId));
    }

    [Fact]
    public async Task UpgradingVersion251PreservesStoredClonesAndEnforcesCloneFeeAccessGroups()
    {
        const long visitorAccount = 1000002;
        using Fixture f = new(liveWorld: true);
        var (structure, _) = Prepare(f);
        var live = f.Db.Services.GetRequiredService<LiveWorld>();
        var cloned = f.Db.Services.GetRequiredService<IPilotJumpClones>();
        var group = f.Db.Services.GetRequiredService<IPilotAccessGroups>().Create(f.PilotId, "Clone bay members", "");
        HomeStationTestData.Travel(f.Db, Origin);
        cloned.Install(f.PilotId);
        long cloneId = Assert.Single(cloned.Read(f.PilotId).Clones).Id;
        cloned.Rename(f.PilotId, cloneId, "Legacy clone");
        long implantId = PutStoredImplant(live, f.PilotId, cloneId);
        f.Structures.SetAccess(f.PilotId, structure.Id, publicAccess: true, []);
        var docking = f.Db.Services.GetRequiredService<IStationDocking>();
        var visitor = f.Db.Store.FindPilot(visitorAccount)!;
        f.Db.Store.SetPosition(f.ShipId, Fixture.Point, Fixture.SystemId);
        f.Db.Store.SetPosition(visitor.ShipId, Fixture.Point, Fixture.SystemId);
        docking.Dock(f.PilotId, f.ShipId, structure.Id);
        docking.Dock(visitor.PilotId, visitor.ShipId, structure.Id);
        await live.FlushAsync();
        f.Db.Services.Dispose();

        using (WorldDbContext saved = new(f.Db.Path))
        {
            saved.Database.ExecuteSqlRaw("DROP TABLE WorldStructureCloneFee; PRAGMA user_version=251;");
        }
        WorldDatabase database = new(f.Db.Path);
        WorldInitialization.Initialize(database, f.Clock);
        using var reopened = ServerServices.Build(database, f.Clock, liveWorld: true);
        using NativeSession owner = new(reopened);
        using NativeSession outsider = new(reopened, visitorAccount);
        var clones = reopened.GetRequiredService<IPilotJumpClones>();
        var original = clones.Read(f.PilotId);
        Assert.Equal(new JumpClone(cloneId, Origin, "Legacy clone"), Assert.Single(original.Clones));
        Assert.Equal(implantId, Assert.Single(original.Implants).ItemId);

        string ownerBound = owner.BindClone(Fixture.SystemId, SolarSystemGroup);
        string outsiderBound = outsider.BindClone(Fixture.SystemId, SolarSystemGroup);
        Assert.Equal(NpcQuote, Reply(owner.Bound(ownerBound, "GetPriceForClone", [])));
        Assert.Equal(
            true,
            Reply(outsider.Call("structureSettings", "CharacterHasService", [structure.Id, (long)StructureService.Docking]))
        );
        SaveFee(owner, f.CorporationId, InstallQuote, group.Id);
        var profile = Assert.IsType<Dictionary<long, object?>>(
            Reply(owner.Call("structureProfiles", "GetProfileSettings", [(long)f.CorporationId]))
        );
        var row = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(profile[CloneBayTax])));
        var settings = BlueRead.Fields(row.State);
        Assert.Equal(group.Id, settings["groupID"]);
        Assert.Equal((long)InstallQuote, settings["value"]);
        Assert.Equal(InstallQuote, Reply(owner.Bound(ownerBound, "GetPriceForClone", [])));
        Assert.Equal(
            false,
            Reply(outsider.Call("structureSettings", "CharacterHasService", [structure.Id, (long)StructureService.JumpClone]))
        );
        Assert.IsType<PilotCallResult.Failure>(outsider.Bound(outsiderBound, "GetPriceForClone", []));
        Assert.IsType<PilotCallResult.Failure>(outsider.Bound(outsiderBound, "InstallCloneInStructure", []));
        var wallet = reopened.GetRequiredService<IPilotWalletReader>();
        Assert.Empty(clones.Read(visitor.PilotId).Clones);
        Assert.Empty(wallet.Journal(visitor.PilotId).JumpClonePayments);
        Assert.IsType<PilotCallResult.Failure>(
            outsider.Call("structureProfiles", "SaveProfileSettings", [(long)f.CorporationId, new List<object?>()])
        );
        Assert.Equal(InstallQuote, Reply(owner.Bound(ownerBound, "GetPriceForClone", [])));

        reopened
            .GetRequiredService<IPilotAccessGroups>()
            .ChangeMembers(f.PilotId, group.Id, [new(visitor.PilotId, AccessGroupRole.Member)]);
        Assert.Equal(
            true,
            Reply(outsider.Call("structureSettings", "CharacterHasService", [structure.Id, (long)StructureService.JumpClone]))
        );
        Assert.Equal(InstallQuote, Reply(outsider.Bound(outsiderBound, "GetPriceForClone", [])));
        await reopened.GetRequiredService<LiveWorld>().FlushAsync();
        using WorldDbContext settled = new(f.Db.Path);
        Assert.Equal(WorldMigration.CurrentVersion, settled.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
        var fee = Assert.Single(settled.Set<SavedStructureCloneFee>());
        Assert.Equal(f.CorporationId, fee.CorporationId);
        Assert.Equal(group.Id, fee.GroupId);
        Assert.Equal((long)InstallQuote, fee.Isk);
    }

    private static (StructureSnapshot, long ModuleId) Prepare(Fixture f)
    {
        JumpCloneTestData.PrepareSkillsAndWallet(f.Db);
        var structure = f.Online();
        long module = f.Item(CloningCenter);
        f.Structures.FitService(f.PilotId, structure.Id, module, StructureRules.FirstServiceSlot);
        f.Structures.DepositFuel(f.PilotId, structure.Id, f.Item(FuelBlock, 4_000), 4_000);
        f.Structures.SetServiceOnline(f.PilotId, structure.Id, module, true);
        f.Db.Services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, structure.Id);
        return (structure, module);
    }

    private static long PutStoredImplant(LiveWorld live, long pilot, long cloneId)
    {
        using var world = live.Economy.Begin(new(pilots: [pilot]));
        long implantId = world.NextItemId();
        world.Add(
            new SavedPilotImplant
            {
                ItemId = implantId,
                CloneId = cloneId,
                TypeId = ImplantTestData.BasicOcular,
                Slot = 1,
                Attribute = DogmaAttributeId.Perception,
                Bonus = 3,
            }
        );
        world.Commit();
        return implantId;
    }

    private static void SaveFee(NativeSession native, long corporation, double fee, long group = 0) =>
        Assert.Null(
            Reply(
                native.Call(
                    "structureProfiles",
                    "SaveProfileSettings",
                    [corporation, new List<object?> { new object?[] { CloneBayTax, fee, group } }]
                )
            )
        );

    private static object?[][] CloneRows(NativeSession native, string bound)
    {
        var rowset = Assert.IsType<BlueInstance>(Reply(native.Bound(bound, "GetStationCloneState", [])));
        var fields = BlueRead.Fields(rowset.State);
        Assert.Equal(
            new[] { "jumpCloneID", "locationID", "cloneName" },
            Assert.IsType<List<object?>>(fields["header"]).Select(BlueMarshal.Text)
        );
        return Assert.IsType<List<object?>>(fields["lines"]).Select(line => Assert.IsType<object?[]>(line)).ToArray();
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private sealed class NativeSession : IDisposable
    {
        private readonly IServiceScope _scope;
        private readonly PilotCallRouter _router;
        public PilotCallContext Context { get; }

        public NativeSession(IServiceProvider host, long account = Account)
        {
            _scope = host.CreateScope();
            var services = _scope.ServiceProvider;
            _router = services.GetRequiredService<PilotCallRouter>();
            var pilot = services.GetRequiredService<SqliteWorld>().FindPilot(account)!;
            Context = new(
                account,
                pilot.Account,
                [pilot],
                services.GetRequiredService<FlightSessionFactory>().Create,
                account,
                SignedSettings.Empty
            );
            Context.Select(pilot);
        }

        internal PilotCallResult Call(string service, string method, object?[] args) =>
            _router.Call(Context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

        internal string BindClone(long location, long group) =>
            Assert
                .IsType<BoundPilotReply>(
                    Assert
                        .IsType<PilotCallResult.Success>(Call("jumpCloneSvc", "MachoBindObject", [new object?[] { location, group }, null]))
                        .Reply
                )
                .Reference.Id;

        internal PilotCallResult Bound(string reference, string method, object?[] args) =>
            Call(_router.ResolveService(Context, [1L, (long)PilotLogin.NodeId, null, null], reference), method, args);

        internal void AdvanceCloneNotices() => _scope.ServiceProvider.GetRequiredService<ShipCloneMonitor>().Advance(Context);

        public void Dispose()
        {
            Context.Dispose();
            _scope.Dispose();
        }
    }
}
