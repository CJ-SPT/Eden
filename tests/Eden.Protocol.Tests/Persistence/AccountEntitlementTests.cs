using Eden.Data.World.Characters;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Redemption;
using Eden.Gameplay.Skills;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.World.Characters;
using Eden.World.Inventory;
using Eden.World.Redemption;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class AccountEntitlementTests
{
    private const long AccountId = 1000001;
    private const long OtherAccount = 1000002;
    private const long Pilot = 90000001;
    private const long OtherPilot = 90000002;
    private const int Skill = 3327;
    private const int OmegaOffer = 9200001;
    private const int TrainingOffer = 9200002;
    private static readonly TrainingTarget[] s_targets = [new(Skill, 4)];

    [Fact]
    public async Task OmegaPurchasesRenewAndLapseAcrossCheckpointAtExactBoundary()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        PilotTrainingStore training = new(database, clock);
        AccountEntitlementStore entitlements = new(database, clock, training);
        PlexVaultStore vault = new(database, clock);
        long expiry;
        TrainingEntry entry;
        using (var live = new LiveWorld(database, clock, combatObjects: false, simulationObjects: false))
        {
            using (var setup = new WorldActionScope(database))
            {
                setup.World.Set<Account>().Find(AccountId)!.PlexBalance = 1000;
                setup.Commit();
            }
            Assert.Equal(AccountCloneGrade.Alpha, entitlements.Read(AccountId).CloneGrade);
            Assert.Throws<AccountEntitlementRejected>(() => entitlements.Purchase(AccountId, OtherPilot, OmegaOffer, 1));
            Assert.Equal(new(500, 500), entitlements.Purchase(AccountId, Pilot, OmegaOffer, 1));
            Assert.Equal(clock.UtcNow.AddDays(30).ToFileTime(), entitlements.Read(AccountId).OmegaExpiresAt);
            long firstStart = clock.Now;
            clock.AdvanceWallTime(TimeSpan.FromDays(1));
            Assert.Equal(new(500, 0), entitlements.Purchase(AccountId, Pilot, OmegaOffer, 1));
            var second = entitlements.Read(AccountId);
            expiry = firstStart + TimeSpan.FromDays(60).Ticks;
            Assert.Equal(expiry, second.OmegaExpiresAt);
            Assert.Equal(clock.Now, second.OmegaChangedAt);
            Assert.False(second.PermanentOmega);
            Assert.Equal(AccountCloneGrade.Omega, second.CloneGrade);
            Assert.Throws<AccountEntitlementRejected>(() => entitlements.Purchase(AccountId, Pilot, OmegaOffer, 1));
            Assert.Equal(2, vault.History(AccountId).Count);
            Assert.Equal(0, vault.Balance(AccountId));
            Assert.Equal(AccountCloneGrade.Alpha, entitlements.Read(OtherAccount).CloneGrade);

            clock.UtcNow = DateTimeOffset.FromFileTime(expiry) - TimeSpan.FromMinutes(1);
            var active = training.Save(Pilot, s_targets, true);
            entry = Assert.Single(active.Queue);
            Assert.Equal(expiry, active.EntitlementDeadline);
            await live.FlushAsync();
        }
        clock.UtcNow = DateTimeOffset.FromFileTime(expiry);
        using var reopened = new LiveWorld(database, clock, combatObjects: false, simulationObjects: false);
        var paid = entitlements.Read(AccountId);
        Assert.True(paid.OmegaLapsed);
        Assert.Equal(expiry, paid.OmegaExpiresAt);
        Assert.Equal(0, vault.Balance(AccountId));
        var stopped = training.Advance(Pilot);
        Assert.True(stopped.EntitlementPaused);
        Assert.Equal(entry.PointsAt(expiry), Assert.Single(stopped.Queue).StartPoints);
        Assert.Null(stopped.Queue[0].StartTime);
        Assert.Equal(expiry, Assert.Single(training.History(Pilot, 10), row => row.EventId == 38).Time);
        var resumed = training.Save(Pilot, s_targets, true);
        Assert.Null(resumed.EntitlementDeadline);
        Assert.NotNull(Assert.Single(resumed.Queue).StartTime);
        Assert.False(training.Advance(Pilot).EntitlementPaused);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task PurchasedCertificatesExpireWithoutStoppingQueuesThatFitRemainingCapacity(bool freePrimary, bool biomassWinner)
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        PilotTrainingStore training = new(database, clock);
        AccountEntitlementStore entitlements = new(database, clock, training);
        AccountRedemptionStore redemption = new(database, clock, fixture.Services.GetRequiredService<PilotExpertSystemsStore>());
        var deletion = fixture.Services.GetRequiredService<ICharacterDeletion>();
        long extraExpiry;
        TrainingEntry originalPrimary;
        using (var live = new LiveWorld(database, clock, combatObjects: false, simulationObjects: false))
        {
            using (var setup = new WorldActionScope(database))
            {
                setup.World.Set<Account>().Find(AccountId)!.PlexBalance = 485;
                setup.World.Pilots.Find(OtherPilot)!.AccountId = AccountId;
                setup.World.Set<PilotSkill>().Find(OtherPilot, Skill)!.Points = 9000;
                setup.Commit();
            }
            training.Save(Pilot, s_targets, true);
            Assert.Throws<InvalidTrainingQueue>(() => training.Save(OtherPilot, s_targets, true));
            Assert.Null(Assert.Single(training.Save(OtherPilot, s_targets, false).Queue).StartTime);
            training.Pause(Pilot);

            entitlements.Purchase(AccountId, Pilot, TrainingOffer, 1);
            var token = Assert.Single(redemption.Read(AccountId));
            Assert.Equal(AccountEntitlementRules.AccountBoundTrainingCertificateType, token.TypeId);
            RedeemSelection[] selected = [new(token.Id, token.TypeId)];
            Assert.Empty(redemption.Claim(AccountId, Pilot, selected, false).Items);
            Assert.Throws<AccountEntitlementRejected>(() => entitlements.ActivateTraining(OtherAccount, OtherPilot, selected, null));
            entitlements.ActivateTraining(AccountId, OtherPilot, selected, null);
            Assert.Empty(redemption.Read(AccountId));
            Assert.Throws<AccountEntitlementRejected>(() => entitlements.ActivateTraining(AccountId, OtherPilot, selected, null));
            extraExpiry = clock.UtcNow.AddDays(30).ToFileTime();
            Assert.Equal(extraExpiry, Assert.Single(entitlements.Read(AccountId).ActiveTrainingSlots).Value);
            if (biomassWinner)
            {
                deletion.Prepare(AccountId, OtherPilot);
            }

            clock.UtcNow = DateTimeOffset.FromFileTime(extraExpiry) - TimeSpan.FromMinutes(1);
            var first = training.Save(Pilot, s_targets, true);
            originalPrimary = Assert.Single(first.Queue);
            Assert.Equal(extraExpiry, first.EntitlementDeadline);
            Assert.Equal(extraExpiry, training.Save(OtherPilot, s_targets, true).EntitlementDeadline);
            if (freePrimary)
            {
                training.Pause(Pilot);
            }
            await live.FlushAsync();
        }
        clock.UtcNow = DateTimeOffset.FromFileTime(extraExpiry) + TimeSpan.FromMinutes(1);
        using (var reopened = new LiveWorld(database, clock, combatObjects: false, simulationObjects: false))
        {
            Assert.Empty(entitlements.Read(AccountId).ActiveTrainingSlots);
            if (biomassWinner)
            {
                deletion.Delete(AccountId, OtherPilot);
                Assert.Empty(training.Advance(OtherPilot).Queue);
            }
            else
            {
                var survivor = training.Advance(OtherPilot);
                Assert.NotNull(Assert.Single(survivor.Queue).StartTime);
                Assert.Null(survivor.EntitlementDeadline);
            }
            await reopened.FlushAsync();
        }
        using var settled = new LiveWorld(database, clock, combatObjects: false, simulationObjects: false);
        var stopped = training.Advance(Pilot);
        Assert.Equal(!freePrimary, stopped.EntitlementPaused);
        var parked = Assert.Single(stopped.Queue);
        Assert.Null(parked.StartTime);
        Assert.Equal(freePrimary ? originalPrimary.StartPoints : originalPrimary.PointsAt(extraExpiry), parked.StartPoints);
        if (!biomassWinner)
        {
            Assert.Throws<InvalidTrainingQueue>(() => training.Save(Pilot, s_targets, true));
            training.Pause(OtherPilot);
        }
        Assert.Null(training.Save(Pilot, s_targets, true).EntitlementDeadline);
    }

    [Fact]
    public void NativeAccountRoutesPublishCommittedSubscriptionAndTrainingChangesBeforeSelection()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, liveWorld: true);
        using (var setup = new WorldActionScope(new(fixture.Path)))
        {
            setup.World.Set<Account>().Find(AccountId)!.PlexBalance = 985;
            setup.Commit();
        }
        using var scope = fixture.Services.CreateScope();
        var provider = scope.ServiceProvider;
        var router = provider.GetRequiredService<PilotCallRouter>();
        var entitlements = provider.GetRequiredService<IAccountEntitlements>();
        var redemption = provider.GetRequiredService<IAccountRedemption>();
        var monitor = provider.GetRequiredService<AccountEntitlementMonitor>();
        using PilotCallContext context = new(
            AccountId,
            fixture.Store.ReadAccount(AccountId),
            fixture.Store.ListPilots(AccountId),
            _ => throw new InvalidOperationException("This call must stay at character selection."),
            42,
            SignedSettings.Empty
        );
        Assert.Equal(0L, Decode(Call("subscriptionMgr", "GetSubscriptionTime", [])));
        Assert.IsType<PilotCallResult.Failure>(Call("userSvc", "InvalidateMultiCharacterTrainingCache", [OtherAccount]));
        entitlements.Purchase(AccountId, Pilot, OmegaOffer, 1);
        entitlements.Purchase(AccountId, Pilot, TrainingOffer, 1);
        long expiry = clock.UtcNow.AddDays(30).ToFileTime();
        Assert.Equal(expiry, Decode(Call("subscriptionMgr", "GetSubscriptionTime", [])));
        Assert.Equal((long)AccountCloneGrade.Omega, Decode(Call("subscriptionMgr", "GetCloneGrade", [])));
        var subscription = Assert.Single(context.Notifications.OfType<SubscriptionTimeUpdated>());
        Assert.Equal(expiry, subscription.Expiry);

        var token = Assert.Single(redemption.Read(AccountId));
        List<object?> certificates = [new object?[] { token.Id, null }];
        Dictionary<string, object?> options = new() { ["trainingID"] = null, ["useHomeStation"] = true };
        Assert.IsType<PilotCallResult.Failure>(Call("userSvc", "ActivateSoulboundMultiTraining", [OtherPilot, certificates], options));
        Assert.Equal(token, Assert.Single(redemption.Read(AccountId)));
        var slots = Assert.IsType<List<object?>>(Decode(Call("userSvc", "ActivateSoulboundMultiTraining", [Pilot, certificates], options)));
        Assert.Equal(new object?[] { 2L, expiry }, Assert.IsType<object?[]>(Assert.Single(slots)));
        var active = Assert.IsType<Dictionary<long, object?>>(Decode(Call("userSvc", "GetMultiCharactersTrainingSlots", [])));
        Assert.Equal(expiry, active[2]);
        Assert.IsType<List<object?>>(Decode(Call("userSvc", "GetUpdatedMultiCharacterTraining", [true])));
        Assert.Single(context.Notifications.OfType<MultipleTrainingUpdated>());
        Assert.Contains(context.Notifications, notice => notice.Name == "OnRedeemingQueueUpdated");
        Assert.Empty(redemption.Read(AccountId));

        context.Notifications.Clear();
        clock.UtcNow = DateTimeOffset.FromFileTime(expiry);
        monitor.Advance(context);
        monitor.Advance(context);
        Assert.Equal(0, Assert.Single(context.Notifications.OfType<SubscriptionTimeUpdated>()).Expiry);
        Assert.Single(context.Notifications.OfType<MultipleTrainingUpdated>());
        Assert.Equal(0L, Decode(Call("subscriptionMgr", "GetSubscriptionTime", [])));
        Assert.False(context.Selected);

        PilotCallResult Call(string service, string method, object?[] arguments, Dictionary<string, object?>? options = null) =>
            router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(arguments)), _ => { }, options);

        static object? Decode(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
    }
}
