using Eden.Gameplay.Docking;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;
using Eden.Protocol.AccessGroups;
using Eden.Protocol.Agents;
using Eden.Protocol.Ammunition;
using Eden.Protocol.Bookmarks;
using Eden.Protocol.Calendar;
using Eden.Protocol.Characters;
using Eden.Protocol.Chat;
using Eden.Protocol.Combat;
using Eden.Protocol.Contracts;
using Eden.Protocol.Corporations;
using Eden.Protocol.Defenses;
using Eden.Protocol.Docking;
using Eden.Protocol.Drones;
using Eden.Protocol.Fittings;
using Eden.Protocol.Fleets;
using Eden.Protocol.Industry;
using Eden.Protocol.Information;
using Eden.Protocol.Mail;
using Eden.Protocol.Market;
using Eden.Protocol.Mining;
using Eden.Protocol.Notifications;
using Eden.Protocol.Propulsion;
using Eden.Protocol.Redemption;
using Eden.Protocol.Repair;
using Eden.Protocol.Skills;
using Eden.Protocol.Support;
using Eden.Protocol.Targeting;
using Eden.Protocol.Trading;

namespace Eden.Protocol.PilotSessions;

[Injectable(InjectionType.Scoped)]
internal sealed class PilotUpdateCoordinator(
    TargetingHandler targeting,
    MiningHandler mining,
    CombatHandler combat,
    ShieldBoostHandler shields,
    PropulsionHandler propulsion,
    IndustryHandler industry,
    NpcCombatHandler npcCombat,
    LocalRepairHandler repairs,
    HardenerHandler hardeners,
    CapacitorBoosterHandler capacitorBoosters,
    MissileHandler missiles,
    SupportModuleHandler support,
    TackleHandler tackle,
    PlayerEwarHandler electronicWarfare,
    DeferredRefitPrimes refits,
    StationGuestHandler guests,
    OnlineStatusHandler online,
    CalendarHandler calendar,
    InboxHandler inbox,
    MailHandler mail,
    MailingListHandler mailingLists,
    ContractHandler contracts,
    SecurityStatusHandler security,
    RedemptionHandler redemption,
    FreeSkillPointHandler freePoints,
    SkillInjectorHandler injectors,
    SkillExtractionHandler extraction,
    LoyaltyWalletHandler loyalty,
    ImplantHandler implants,
    BoosterHandler boosters,
    WalletBalanceMonitor walletBalance,
    ChatHandler chat,
    CorporationHandler corporations,
    CorporationWalletHandler corporationWallet,
    NpcEwarHandler npcEwar,
    DroneHandler drones,
    PersonalMarketMonitor personalMarket,
    CrimewatchHandler crimewatch,
    PilotDamageMonitor playerDamage,
    CooperativeFleetHandler fleets,
    RemoteRepairHandler remoteRepairs,
    CapacitorWarfareHandler capacitorWarfare,
    RemoteAssistanceHandler remoteAssistance,
    SignatureSuppressionHandler signatureSuppression,
    AssaultDamageControlHandler assaultDamageControl,
    NaniteRepairHandler naniteRepairs,
    ModuleBurnoutMonitor burnout,
    OverloadHandler overload,
    InformationHandler information,
    MissionTrackerHandler missionTracker,
    SavedFittingMonitor savedFittings,
    CorporationContactsMonitor corporationContacts,
    BookmarkMonitor bookmarks,
    AccessGroupMonitor accessGroups,
    PlayerTradeHandler trades,
    BountyPayoutMonitor bountyPayouts,
    Eden.Protocol.Exploration.HackingHandler? hacking = null,
    SpatialModuleHandler? spatial = null,
    SmartbombHandler? smartbombs = null,
    Eden.Protocol.Fleets.CommandBurstHandler? commandBursts = null,
    AutoMiningHandler? autoMining = null,
    InterdictionHandler? interdiction = null,
    AreaWeaponHandler? areaWeapons = null,
    Eden.Protocol.Structures.StructureControlHandler? structureControl = null,
    Eden.Protocol.Sovereignty.EntosisHandler? entosis = null,
    Eden.Protocol.Sovereignty.SovereigntyMonitor? sovereignty = null,
    Eden.Protocol.Sovereignty.SovereigntyGatewayUpdates? sovereigntyGateway = null,
    Eden.Protocol.Flight.CapitalTravelHandler? capital = null,
    Eden.Protocol.Structures.AssetSafetyHandler? assetSafety = null,
    Eden.Protocol.Fighters.FighterDeckHandler? fighterDeck = null,
    ShipCloneMonitor? shipClones = null,
    Eden.Protocol.Structures.StructureWeaponHandler? structureWeapons = null,
    Eden.Protocol.Exploration.IncursionAgencyMonitor? incursionAgency = null,
    CorporationWarMonitor? corporationWars = null,
    Eden.Protocol.Exploration.ProbeScanningHandler? probes = null,
    HomeStationMoveMonitor? homeStations = null,
    AccountEntitlementMonitor? entitlements = null,
    Eden.Protocol.Flight.TravelFilamentHandler? filaments = null,
    Eden.Protocol.Exploration.ProvingGroundsHandler? proving = null,
    HypernetMonitor? hypernet = null,
    Eden.Protocol.Structures.StructureProfileMonitor? structureProfiles = null,
    PetitionMonitor? petitions = null,
    ShipEmblemMonitor? shipEmblems = null,
    WarpathMonitor? warpath = null,
    Eden.Protocol.Exploration.EssMonitor? ess = null,
    Eden.Protocol.Redemption.LoginMilestoneMonitor? loginMilestone = null,
    Eden.Protocol.Tournaments.TournamentMonitor? tournament = null,
    Eden.Protocol.Tournaments.TournamentTravelHandler? tournamentTravel = null,
    Eden.Protocol.Structures.StarbaseFuelBayMonitor? starbaseFuel = null,
    HostedOperationsMonitor? hostedOperations = null,
    Eden.Protocol.Structures.StarbaseManualHandler? starbaseManual = null,
    Eden.Protocol.NodeGraphs.QaNodeGraphHandler? qaNodeGraph = null
)
{
    public bool IsAccountMonitoring => redemption.IsMonitoring || entitlements?.IsMonitoring == true;
    public bool IsMonitoring =>
        autoMining?.IsMonitoring == true
        || hacking?.IsMonitoring == true
        || ess?.HasLink == true
        || loginMilestone?.IsMonitoring == true
        || tournament?.Observing == true
        || hostedOperations?.Tracking == true
        || starbaseManual?.IsMonitoring == true
        || qaNodeGraph?.IsMonitoring == true
        || overload.IsMonitoring
        || capacitorBoosters.IsMonitoring
        || corporations.IsMonitoring
        || corporationWars?.IsMonitoring == true
        || fleets.IsMonitoring
        || bookmarks.IsMonitoring
        || accessGroups.IsMonitoring
        || corporationContacts.IsMonitoring
        || savedFittings.IsMonitoring
        || incursionAgency?.IsMonitoring == true
        || missionTracker.IsMonitoring
        || industry.IsMonitoring
        || guests.IsDocked
        || calendar.IsMonitoring
        || inbox.IsMonitoring
        || mail.IsMonitoring
        || mailingLists.IsMonitoring
        || contracts.IsMonitoring
        || security.IsMonitoring
        || freePoints.IsMonitoring
        || injectors.IsMonitoring
        || extraction.IsMonitoring
        || loyalty.IsMonitoring
        || implants.IsMonitoring
        || boosters.IsMonitoring
        || bountyPayouts.IsMonitoring
        || hypernet?.IsMonitoring == true
        || crimewatch.IsMonitoring
        || naniteRepairs.IsMonitoring
        || assetSafety?.IsMonitoring == true;

    internal bool AdoptConduit(PilotCallContext context)
    {
        if (
            tournamentTravel?.Adopt(context) != true
            && proving?.Adopt(context) != true
            && capital?.AdoptConduit(context) != true
            && filaments?.AdoptPassenger(context) != true
        )
        {
            return false;
        }
        Enter(context);
        return true;
    }

    public void Enter(PilotCallContext context)
    {
        // Warm the same resident views that subsequent RPCs and ticks will use.
        using var system = context.Flight.UseSystem();
        tournamentTravel?.Track(context);
        tournament?.Enter(context);
        bountyPayouts.Enter(context);
        missionTracker.Enter(context);
        naniteRepairs.Enter(context);
        playerDamage.Enter(context);
        remoteRepairs.Enter(context);
        capacitorWarfare.Enter(context);
        crimewatch.Enter(context);
        corporations.Enter(context);
        corporationWallet.Enter(context);
        structureProfiles?.Enter(context);
        fleets.Advance(context);
        capital?.Advance(context);
        filaments?.Advance(context);
        shipClones?.Advance(context);
        homeStations?.Advance(context);
        chat.Advance(context);
        guests.Advance(context);
        trades.Advance(context);
        calendar.Enter(context);
        inbox.Enter(context);
        mailingLists.Enter(context);
        mail.Enter(context);
        petitions?.Enter(context);
        contracts.Enter(context);
        security.Enter(context);
        freePoints.Enter(context);
        injectors.Enter(context);
        extraction.Enter(context);
        loyalty.Enter(context);
        // The selected-pilot loyalty monitor keeps frames scheduled for pending gateway confirmations.
        shipEmblems?.Enter(context);
        implants.Enter(context);
        boosters.Enter(context);
        walletBalance.Enter(context);
        personalMarket.Enter(context);
        hypernet?.Enter(context);
        repairs.Enter(context);
        npcCombat.Enter(context);
        missionTracker.Advance(context);
    }

    internal void Disconnect(PilotCallContext context)
    {
        qaNodeGraph?.Reset();
        starbaseManual?.ReleaseAll();
        starbaseFuel?.Dispose();
        tournamentTravel?.Leave(context);
        tournament?.Reset();
        hostedOperations?.Reset();
        loginMilestone?.Leave(context);
        ess?.Leave(context);
        crimewatch.Reset();
        autoMining?.Cancel(context);
    }

    public PilotNotification? Leave(PilotCallContext context)
    {
        var graphStop = qaNodeGraph?.Reset(context.ActiveFlight?.Pilot.PilotId);
        starbaseFuel?.Dispose();
        tournamentTravel?.Leave(context);
        tournament?.Reset();
        hostedOperations?.Reset();
        loginMilestone?.Leave(context);
        ess?.Leave(context);
        shipEmblems?.Dispose();
        hypernet?.Reset();
        sovereigntyGateway?.Forget(context.AccountId);
        bountyPayouts.Reset();
        ApplyPlayerDamage(context);
        context.ActiveFlight?.Checkpoint();
        context.ActiveFlight?.PrepareDisconnect();
        bookmarks.Reset();
        accessGroups.Reset();
        structureProfiles?.Reset();
        savedFittings.Reset();
        incursionAgency?.Reset();
        corporationWars?.Reset();
        corporationContacts.Reset();
        chat.Dispose();
        fleets.Dispose();
        missionTracker.Reset();
        PrepareTranslocation(context);
        return graphStop;
    }

    // Travel cancels old activities, but the selected pilot remains online.
    // Chat presence updates Local access after arrival without closing its transport.
    public void PrepareTranslocation(PilotCallContext context)
    {
        spatial?.Cancel(context);
        overload.Clear();
        naniteRepairs.Cancel(context);
        playerDamage.Dispose();
        crimewatch.Reset();
        corporations.Reset();
        corporationWallet.Reset();
        guests.Dispose();
        trades.Dispose();
        online.Reset();
        calendar.Reset();
        inbox.Reset();
        mailingLists.Reset();
        mail.Reset();
        petitions?.Reset();
        contracts.Reset();
        security.Reset();
        missionTracker.ResetTracking();
        freePoints.Reset();
        injectors.Reset();
        extraction.Reset();
        loyalty.Reset();
        implants.Reset();
        boosters.Reset();
        walletBalance.Reset();
        personalMarket.Reset();
        context.Flight.Checkpoint();
        autoMining?.Cancel(context);
        mining.Cancel(context);
        combat.Cancel(context);
        smartbombs?.Cancel(context);
        areaWeapons?.Cancel(context);
        commandBursts?.Cancel(context);
        interdiction?.Cancel(context);
        entosis?.Cancel(context);
        missiles.Cancel(context);
        shields.Cancel(context);
        repairs.Cancel(context);
        remoteRepairs.Cancel(context);
        capacitorWarfare.Cancel(context);
        remoteAssistance.Cancel(context);
        information.Cancel(context);
        hacking?.Cancel(context);
        hardeners.Cancel(context);
        signatureSuppression.Cancel(context);
        assaultDamageControl.Cancel(context);
        capacitorBoosters.Cancel(context);
        support.Cancel(context);
        tackle.Leave(context);
        electronicWarfare.Cancel(context);
        npcEwar.Leave(context);
        propulsion.Cancel(context);
        targeting.Reset();
        npcCombat.Leave();
        industry.Reset();
        refits.Clear();
        burnout.Reset();
    }

    public DockedPilot? Advance(PilotCallContext context)
    {
        DockedPilot? beforeAttack = context.ActiveFlight?.Pilot;
        ApplyPlayerDamage(context);
        spatial?.Advance(context);
        overload.Advance(context);
        burnout.Advance(context);
        naniteRepairs.Advance(context);
        crimewatch.Advance(context);
        npcEwar.Advance(context);
        areaWeapons?.Advance(context);
        electronicWarfare.Advance(context);
        redemption.Advance(context);
        entitlements?.Advance(context);
        shipEmblems?.Advance(context);
        warpath?.Advance(context);
        ess?.Advance(context);
        loginMilestone?.Advance(context);
        tournament?.Advance(context);
        hostedOperations?.Advance(context);
        qaNodeGraph?.Advance(context);
        starbaseManual?.Advance(context);
        using (SessionPerformance.Phase("update.targeting"))
        {
            targeting.Advance(context);
        }
        remoteRepairs.Advance(context);
        capacitorWarfare.Advance(context);
        remoteAssistance.Advance(context);
        information.Advance(context);
        hacking?.Advance(context);
        capacitorBoosters.Advance(context);
        drones.Advance(context, fighterDeck?.FighterMotionDue(context) == true);
        fighterDeck?.Advance(context);
        hardeners.Advance(context);
        signatureSuppression.Advance(context);
        assaultDamageControl.Advance(context);
        support.Advance(context);
        using (SessionPerformance.Phase("update.tackle"))
        {
            tackle.Advance(context);
            interdiction?.Advance(context);
            entosis?.Advance(context);
        }
        autoMining?.CheckFlight(context);
        mining.Advance(context);
        using (SessionPerformance.Phase("update.combat"))
        {
            combat.Advance(context);
            smartbombs?.Advance(context);
            commandBursts?.Advance(context);
        }
        using (SessionPerformance.Phase("update.missiles"))
        {
            structureWeapons?.Advance(context);
            missiles.Advance(context);
        }
        ApplyPlayerDamage(context);
        shields.Advance(context);
        using (SessionPerformance.Phase("update.repairs"))
        {
            repairs.Advance(context);
        }
        propulsion.Advance(context);
        spatial?.Advance(context);
        overload.Advance(context);
        burnout.Advance(context);
        industry.Advance(context);
        sovereignty?.Advance(context);
        sovereigntyGateway?.Advance(context);
        using (SessionPerformance.Phase("update.npcCombat"))
        {
            npcCombat.Advance(context);
        }
        bountyPayouts.Advance(context);
        missionTracker.Advance(context);
        autoMining?.Advance(context);
        using (SessionPerformance.Phase("update.targeting"))
        {
            targeting.Advance(context);
        }
        using (SessionPerformance.Phase("update.background"))
        {
            corporations.Advance(context);
            corporationWars?.Poll(context);
            structureControl?.Advance(context);
            structureProfiles?.Advance(context);
            assetSafety?.Advance(context);
            corporationWallet.Advance(context);
            bookmarks.Advance(context);
            accessGroups.Advance(context);
            savedFittings.Advance(context);
            corporationContacts.Advance(context);
            fleets.Advance(context);
            capital?.Advance(context);
            if (context.Selected && context.Pilot.Position is null)
            {
                probes?.Enter(context);
            }
            shipClones?.Advance(context);
            homeStations?.Advance(context);
            chat.Advance(context);
            guests.Advance(context);
            trades.Advance(context);
            online.Advance(context);
            calendar.Advance(context);
            inbox.Advance(context);
            mailingLists.Advance(context);
            mail.Advance(context);
            petitions?.Advance(context);
            contracts.Advance(context);
            security.Advance(context);
            freePoints.Advance(context);
            injectors.Advance(context);
            extraction.Advance(context);
            loyalty.Advance(context);
            implants.Advance(context);
            boosters.Advance(context);
            personalMarket.Advance(context);
            hypernet?.Advance(context);
            starbaseFuel?.Advance(context);
            walletBalance.Advance(context);
        }
        return beforeAttack;
    }

    internal void ReleaseStarbaseFuelReferences(PilotCallContext context, IReadOnlyDictionary<string, object?> references) =>
        starbaseFuel?.Release(context, references);

    public void ApplyPlayerDamage(PilotCallContext context)
    {
        long previous = context.ActiveFlight?.Pilot.ShipId ?? 0;
        playerDamage.Advance(context);
        if (context.Selected && context.Pilot.ShipId != previous)
        {
            // Clear both lock directions before the early capsule session delta
            // flushes the destroyed hull's removal.
            targeting.Advance(context);
        }
    }
}
