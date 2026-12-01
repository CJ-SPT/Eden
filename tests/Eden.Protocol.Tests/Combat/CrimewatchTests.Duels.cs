using Eden.Data.World.Combat;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Combat;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Propulsion;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;
using StructureFixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Combat;

public sealed partial class CrimewatchTests
{
    [Fact]
    public async Task NativeDuelBindsPublishesAndPersistsBilateralGreenSafety()
    {
        using Fixture f = TackleTests.Prepare(526);
        long module = f.Fit(526);
        Security(f, 1);
        Space(f);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        live.Economy.Warm();
        using var source = Client(f, 1000001);
        using var target = Client(f, 1000002);
        using var sourceScope = f.Db.Services.CreateScope();
        using var targetScope = f.Db.Services.CreateScope();
        var sourceRouter = sourceScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var sourceHandler = sourceScope.ServiceProvider.GetRequiredService<CrimewatchHandler>();
        var targetHandler = targetScope.ServiceProvider.GetRequiredService<CrimewatchHandler>();
        sourceHandler.Enter(source);
        targetHandler.Enter(target);

        long expires = f.Clock.Now + CrimewatchRules.EngagementDuration.Ticks;
        using (var measured = SessionPerformance.Begin("resident duel", _ => { }, force: true)!)
        {
            var bound = Assert.IsType<object?[]>(
                sourceRouter.CallWire(
                    source,
                    "crimewatch",
                    "MachoBindObject",
                    new object?[]
                    {
                        new object[] { (long)SystemId, 5L },
                        new object?[] { "StartDuelChallenge", new object[] { WingPilot } },
                    },
                    _ => { }
                )
            );
            Assert.IsType<BlueObjectReference>(bound[0]);
            Assert.Null(bound[1]);
            Assert.Null(targetHandler.CallWire(target, "crimewatch", "StartDuelChallenge", [source.Pilot.PilotId]));
            targetHandler.Advance(target);
            var challenge = Assert.Single(target.Notifications.OfType<DuelChallenged>());
            Assert.Equal(WingPilot, challenge.BroadcastCharacterId);
            long responseToken = f.Clock.Now + DuelRules.OfferDuration.Ticks;
            Assert.Equal(
                new object?[] { source.Pilot.PilotId, (long)source.Pilot.CorpId, null, responseToken },
                Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(challenge.Arguments)))
            );
            Assert.Empty(Store(f).Read(source.Pilot.PilotId, SystemId).Engagements);
            Assert.Null(
                targetHandler.CallWire(target, "crimewatch", "RespondToDuelChallenge", [source.Pilot.PilotId, responseToken, true])
            );
            sourceHandler.Advance(source);
            targetHandler.Advance(target);
            Assert.Empty(source.Notifications.OfType<DuelChallenged>());
            Assert.Equal(new object?[] { WingPilot, expires }, Assert.Single(source.Notifications.OfType<EngagementChanged>()).Arguments);
            Assert.Equal(
                new object?[] { source.Pilot.PilotId, expires },
                Assert.Single(target.Notifications.OfType<EngagementChanged>()).Arguments
            );
            foreach (var context in new[] { source, target })
            {
                var parkNotice = Assert.Single(context.Notifications.OfType<DuelAcceptedNearby>());
                Assert.Equal("DuelChallengeAcceptedParkNotify", parkNotice.Arguments[0]);
                Assert.Equal(new DuelMessageValues(WingPilot, source.Pilot.PilotId), parkNotice.Arguments[1]);
            }
            Assert.Equal(CrimewatchTimers.Empty, Store(f).Read(source.Pilot.PilotId, SystemId).Timers);
            Assert.Equal(0, measured.Commands);
            Assert.Equal(0, measured.Connections);
            Assert.Equal(0, measured.FittingCalculations);
        }
        await live.FlushAsync();
        using (var disk = WorldConnections.FileConnection(f.Db.Path))
        using (WorldDbContext reopened = new(disk))
        {
            var engagement = await reopened.Set<SavedEngagement>().SingleAsync();
            Assert.Equal(
                (source.Pilot.PilotId, WingPilot, 0L, expires),
                (engagement.LowerPilotId, engagement.HigherPilotId, engagement.ActiveUntil, engagement.ExpiresAt)
            );
        }
        var attack = Attack(f, module);
        Assert.Equal(CrimewatchFlag.None, Store(f).Read(source.Pilot.PilotId, SystemId).Timers.Flag(f.Clock.Now));
        Assert.Equal(
            attack.ReadyAt + CrimewatchRules.EngagementDuration.Ticks,
            Assert.Single(Store(f).Read(WingPilot, SystemId).Engagements).ExpiresAt
        );
        Assert.Empty(f.Db.Services.GetRequiredService<IPilotKillRights>().Mine(WingPilot));
    }

    [Fact]
    public void NativeDuelRejectsBlockedStaleExpiredAndMovedOffers()
    {
        using Fixture f = new();
        Security(f, .3);
        Space(f);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        live.Economy.Warm();
        using var source = Client(f, 1000001);
        using var target = Client(f, 1000002);
        using var sourceScope = f.Db.Services.CreateScope();
        using var targetScope = f.Db.Services.CreateScope();
        var sourceHandler = sourceScope.ServiceProvider.GetRequiredService<CrimewatchHandler>();
        var targetHandler = targetScope.ServiceProvider.GetRequiredService<CrimewatchHandler>();
        sourceHandler.Enter(source);
        Assert.Equal("DuelChallengeFailNoSesssionForTarget", Assert.IsType<PilotCallResult.NamedFailure>(Offer()).Name);
        targetHandler.Enter(target);
        var settings = f.Db.Services.GetRequiredService<IPilotCharacterSettings>();
        settings.Save(WingPilot, new(DuelRules.AutoRejectSetting, new CharacterSettingValue.Text("1")));
        Assert.Equal("DuelChallengeFailBlockedByTarget", Assert.IsType<PilotCallResult.NamedFailure>(Offer()).Name);
        settings.Save(WingPilot, new(DuelRules.AutoRejectSetting, new CharacterSettingValue.Text("0")));
        var contacts = f.Db.Services.GetRequiredService<IPilotContacts>();
        contacts.SetBlocked(WingPilot, [source.Pilot.PilotId], true);
        Assert.Equal("DuelChallengeFailBlockedByTarget", Assert.IsType<PilotCallResult.NamedFailure>(Offer()).Name);
        contacts.SetBlocked(WingPilot, [source.Pilot.PilotId], false);

        Assert.Same(PilotCallResult.None, Offer());
        Assert.Equal("DuelChallengeFailTooManyOutgoingRequests", Assert.IsType<PilotCallResult.NamedFailure>(Offer()).Name);
        long first = TakeOffer();
        Assert.Same(PilotCallResult.None, Respond(first, false));
        sourceHandler.Advance(source);
        Assert.Single(source.Notifications.OfType<DuelDeclined>());
        Assert.Same(PilotCallResult.None, Offer());
        long second = TakeOffer();
        Assert.True(second > first);
        Assert.Same(PilotCallResult.None, Respond(first, true));
        Assert.Empty(Store(f).Read(WingPilot, SystemId).Engagements);
        f.Clock.AdvanceWallTime(DuelRules.OfferDuration);
        Assert.Same(PilotCallResult.None, Respond(second, true));
        Assert.Empty(Store(f).Read(WingPilot, SystemId).Engagements);

        Assert.Same(PilotCallResult.None, Offer());
        long moved = TakeOffer();
        f.Db.Store.SetPosition(WingShip, null);
        Assert.Equal("DuelChallengeAcceptFail", Assert.IsType<PilotCallResult.NamedFailure>(Respond(moved, true)).Name);
        Assert.Empty(Store(f).Read(WingPilot, SystemId).Engagements);

        f.Db.Store.SetPosition(WingShip, new(10_001_000, 0, 0));
        Assert.Same(PilotCallResult.None, Offer());
        long disconnected = TakeOffer();
        sourceHandler.Reset();
        sourceHandler.Enter(source);
        Assert.Same(PilotCallResult.None, Respond(disconnected, true));
        Assert.Empty(Store(f).Read(WingPilot, SystemId).Engagements);

        PilotCallResult Offer() => sourceHandler.Call(source, "crimewatch", "StartDuelChallenge", [WingPilot]);
        PilotCallResult Respond(long token, bool accept) =>
            targetHandler.Call(target, "crimewatch", "RespondToDuelChallenge", [source.Pilot.PilotId, token, accept]);
        long TakeOffer()
        {
            target.Notifications.Clear();
            targetHandler.Advance(target);
            return Assert.Single(target.Notifications.OfType<DuelChallenged>()).Challenge.Expiry;
        }
    }

    [Fact]
    public void NativeDuelCanBeAcceptedInTheSameUpwellStructure()
    {
        using StructureFixture f = new();
        var structure = f.Online();
        string catalogPath = new WorldDatabase(f.Db.Path).CatalogPath;
        using (CatalogDbContext catalog = new(catalogPath, writable: true))
        {
            const string securityJson = """{"securityStatus":0.3}""";
            catalog.Database.ExecuteSql(
                $"INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems',{StructureFixture.SystemId.ToString()},{securityJson})"
            );
        }
        f.Structures.SetAccess(f.PilotId, structure.Id, true, []);
        f.Db.Store.SetPosition(WingShip, StructureFixture.Point, StructureFixture.SystemId);
        var docking = f.Db.Services.GetRequiredService<IStationDocking>();
        docking.Dock(f.PilotId, f.ShipId, structure.Id);
        docking.Dock(WingPilot, WingShip, structure.Id);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        live.Economy.Warm();
        var duels = f.Db.Services.GetRequiredService<IPilotDuels>();
        Guid source = Guid.NewGuid();
        Guid target = Guid.NewGuid();
        duels.Connect(f.PilotId, source);
        duels.Connect(WingPilot, target);

        Assert.Equal(DuelRejection.None, duels.Challenge(f.PilotId, source, new(WingPilot)).Rejection);
        var challenge = Assert.IsType<DuelEvent.Challenged>(Assert.Single(duels.Drain(WingPilot, target)));
        Assert.Equal(DuelRejection.None, duels.Respond(WingPilot, target, new(f.PilotId, challenge.Expiry, true)).Rejection);
        Assert.Empty(duels.Drain(f.PilotId, source));
        Assert.Empty(duels.Drain(WingPilot, target));
        var engagement = Assert.Single(
            f.Db.Services.GetRequiredService<IPilotCrimewatch>().Read(WingPilot, StructureFixture.SystemId).Engagements
        );
        Assert.Equal(f.PilotId, engagement.OtherPilotId);
        Assert.Equal(f.Clock.Now + CrimewatchRules.EngagementDuration.Ticks, engagement.ExpiresAt);
    }
}
