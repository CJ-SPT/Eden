using Eden.Data.World.Corporations;
using Eden.Data.World.Structures;
using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Sovereignty;

public sealed class SovereigntySkyhookCleanupTests
{
    [Fact]
    public async Task NativeCleanupChargesOnceRefreshesContactsAndPreservesDelegatedCollection()
    {
        const long ownerId = SovereigntyCaptureFixture.PilotId;
        const long foreignId = SovereigntyCaptureFixture.OtherPilotId;
        const int system = SovereigntyCaptureFixture.SystemId;
        const long fee = SovereigntyResourceRules.SkyhookClaimFeeCents;
        using SovereigntyCaptureFixture fixture = new();
        long hub = SovereigntyUpgradeTests.Claim(fixture);
        var acquired = SovereigntyUpgradeTests.Deploy(fixture, workforce: false, pilot: foreignId);
        var retired = SovereigntyUpgradeTests.Deploy(fixture, workforce: true, pilot: foreignId);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(2));
        var structures = fixture.World.Services.GetRequiredService<IStructureContacts>();
        Assert.Equal(acquired.CorporationId, Assert.Single(structures.Contacts(system), row => row.Id == acquired.Id).OwnerId);
        var group = fixture.World.Services.GetRequiredService<IPilotAccessGroups>().Create(ownerId, "Reagent collectors", "");
        var foreignGroup = fixture.World.Services.GetRequiredService<IPilotAccessGroups>().Create(foreignId, "Foreign collection", "");
        fixture
            .World.Services.GetRequiredService<IPilotAccessGroups>()
            .ChangeMembers(ownerId, group.Id, [new(foreignId, AccessGroupRole.Member)]);
        fixture.World.Services.GetRequiredService<IStructureReinforcementDefaults>().SetHour(ownerId, 4);
        using (var action = fixture.Live.Economy.Begin(new(pilots: [ownerId])))
        {
            action.Set<SavedCorporation>().Find(fixture.CorporationId)!.BalanceCents = fee;
            action.Commit();
        }
        using (CorporationTestClient owner = new(fixture.World, 1000001))
        using (CorporationTestClient foreign = new(fixture.World, 1000002))
        {
            Assert.IsType<PilotCallResult.Failure>(foreign.CallService("sovMgr", "DestroySkyhooks", [new List<object?> { acquired.Id }]));
            Assert.IsType<PilotCallResult.Failure>(
                owner.CallService("sovMgr", "AcquireSkyhooks", [new List<object?> { acquired.Id }, foreignGroup.Id])
            );
            Assert.IsType<PilotCallResult.Failure>(
                owner.CallService("sovMgr", "AcquireSkyhooks", [new List<object?> { acquired.Id, retired.Id }, group.Id])
            );
            Assert.Equal(fee, Balance());
            Assert.Equal(acquired.CorporationId, Assert.Single(structures.Contacts(system), row => row.Id == acquired.Id).OwnerId);
            Assert.Equal(
                acquired.Id,
                Assert.Single(Ids(owner, "AcquireSkyhooks", [new List<object?> { hub, acquired.Id, acquired.Id }, group.Id]))
            );
            Assert.Empty(Ids(owner, "AcquireSkyhooks", [new List<object?> { acquired.Id }, group.Id]));
            Assert.Equal(0, Balance());
            var entry = fixture.Live.Economy.Inspect(world =>
                world
                    .Filter<SavedWalletLedger>(row =>
                        row.OwnerId == fixture.CorporationId && row.EntryType == WalletEntryType.SkyhookClaimFee
                    )
                    .AsEnumerable()
                    .Single()
            );
            Assert.Equal(-fee, entry.AmountCents);
            Assert.Equal(acquired.Id, entry.ReferenceId);
            Assert.Equal(fixture.CorporationId, Assert.Single(structures.Contacts(system), row => row.Id == acquired.Id).OwnerId);
            Assert.Equal(4, fixture.Live.Economy.Inspect(world => world.Set<SavedStructure>().Find(acquired.Id)!.ReinforceHour));

            long deadline = fixture.Claims.Read(system)!.ClaimedAt + SovereigntyResourceRules.SkyhookCleanupWindow;
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - fixture.Clock.Now));
            Assert.Equal(retired.Id, Assert.Single(Ids(owner, "DestroySkyhooks", [new List<object?> { retired.Id, acquired.Id }])));
            Assert.DoesNotContain(structures.Contacts(system), row => row.Id == retired.Id);
            Assert.Equal(0, Balance());
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Assert.IsType<PilotCallResult.Failure>(owner.CallService("sovMgr", "DestroySkyhooks", [new List<object?> { retired.Id }]));
        }

        var position = Assert.Single(structures.Contacts(system), row => row.Id == acquired.Id).Position;
        fixture.Position(position with { X = position.X + 1000 }, foreignId);
        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        using var reopened = Eden.Server.ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        using CorporationTestClient collector = new(reopened, 1000002);
        Assert.Equal(
            true,
            Reply(collector.CallService("beyonce", "CallComponentFromClient", [acquired.Id, "orbitalSkyhook", "IsCharacterAuthorised"]))
        );
        object?[] extract = [acquired.Id, "orbitalSkyhook", "ExtractReagentsToShip", (long)InventoryFlag.Cargo, 1L];
        Assert.Equal(1L, Reply(collector.CallService("beyonce", "CallComponentFromClient", extract)));
        reopened.GetRequiredService<IPilotAccessGroups>().Delete(ownerId, group.Id);
        Assert.IsType<PilotCallResult.Failure>(collector.CallService("beyonce", "CallComponentFromClient", extract));
        Assert.DoesNotContain(reopened.GetRequiredService<IStructureContacts>().Contacts(system), row => row.Id == retired.Id);

        long Balance() => fixture.Live.Economy.Inspect(world => world.Set<SavedCorporation>().Find(fixture.CorporationId)!.BalanceCents);

        static IEnumerable<long> Ids(CorporationTestClient client, string method, object?[] args) =>
            Assert.IsType<List<object?>>(Reply(client.CallService("sovMgr", method, args))).Select(value => Assert.IsType<long>(value));

        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
    }
}
