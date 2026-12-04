using System.Reflection;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Chat;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Localization;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Redemption;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Server.Launcher;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Configuration;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Server;

internal static class ServerServices
{
    private static readonly Assembly[] ImplementationAssemblies =
    [
        typeof(ServerServices).Assembly,
        typeof(IPilotSession).Assembly,
        typeof(SqliteWorld).Assembly,
    ];
    private static readonly HashSet<Assembly> ContractAssemblies =
    [
        .. ImplementationAssemblies,
        typeof(IPilotHealth).Assembly,
        typeof(IPilotOperationScope).Assembly,
        typeof(Eden.Modding.IServerMod).Assembly,
    ];

    public static ServiceProvider Build(
        WorldDatabase database,
        TimeProvider? clock = null,
        LauncherOptions? options = null,
        INpcPopulationSeeder? population = null,
        bool liveWorld = false,
        bool combatObjects = true,
        bool residentReads = true,
        bool simulationObjects = true,
        bool loadConfiguration = true,
        SeasonalLoginSchedule? seasonalLogin = null,
        WarpathSchedule? warpath = null,
        Eden.Gameplay.Combat.PlayerBountyOptions? playerBounties = null,
        Eden.Gameplay.Combat.EncounterSurveillanceOptions? ess = null,
        ChatWordPolicy? wordPolicy = null,
        DailyLoginSchedule? dailyLogin = null,
        TournamentHostOptions? tournament = null,
        LocalizationTextOptions? localizationText = null,
        ResourceWarsOptions? resourceWars = null,
        Eden.Gameplay.Structures.StarbaseOptions? starbases = null,
        EncodedFragmentOptions? encodedFragments = null,
        Eden.Gameplay.Characters.PopulationRelocationOptions? populationRelocation = null,
        Eden.Gameplay.Exploration.VoidSpaceOptions? voidSpace = null,
        Eden.Gameplay.Characters.CharacterQaCohortOptions? characterQaCohorts = null,
        AnalysisBeaconOptions? analysisBeacons = null,
        Eden.Gameplay.Exploration.DungeonPlaytestOptions? dungeonPlaytest = null,
        Eden.Gameplay.NodeGraphs.QaNodeGraphOptions? qaNodeGraph = null,
        Eden.Gameplay.Exploration.AbyssalPlaytestOptions? abyssalPlaytest = null,
        NpcMiningFleetOptions? npcMiningFleets = null
    )
    {
        if (loadConfiguration)
        {
            WorldConfigurationStore.LoadActive(database);
            _ = database.Traffic;
        }
        IServiceCollection services = new ServiceCollection();
        services.AddSingleton(database);
        services.AddSingleton(
            qaNodeGraph ?? new Eden.Gameplay.NodeGraphs.QaNodeGraphOptions(Environment.GetEnvironmentVariable("EDEN_QA_NODE_GRAPH") == "1")
        );
        services.AddSingleton(
            localizationText ?? new LocalizationTextOptions(Environment.GetEnvironmentVariable("EDEN_LOCALIZATION_TEXT"))
        );
        services.AddSingleton(
            seasonalLogin ?? SeasonalLoginSchedule.Read(Environment.GetEnvironmentVariable("EDEN_BONUS_SKILL_POINT_WEEKEND_START"))
        );
        services.AddSingleton(dailyLogin ?? DailyLoginSchedule.Read(Environment.GetEnvironmentVariable("EDEN_DAILY_LOGIN_CAMPAIGN_START")));
        services.AddSingleton(
            warpath
                ?? WarpathSchedule.Read(
                    Environment.GetEnvironmentVariable("EDEN_WARPATH_START"),
                    Environment.GetEnvironmentVariable("EDEN_WARPATH_PRESENTATION"),
                    Environment.GetEnvironmentVariable("EDEN_WARPATH_REQUIRE_ENROLLMENT") == "1",
                    Environment.GetEnvironmentVariable("EDEN_WARPATH_OBSERVE_LANDMARK") == "1"
                )
        );
        services.AddSingleton(
            voidSpace ?? new Eden.Gameplay.Exploration.VoidSpaceOptions(Environment.GetEnvironmentVariable("EDEN_QA_VOID_SPACE") == "1")
        );
        services.AddSingleton(
            dungeonPlaytest
                ?? new Eden.Gameplay.Exploration.DungeonPlaytestOptions(
                    Environment.GetEnvironmentVariable("EDEN_QA_DUNGEON_PLAYTEST") == "1"
                )
        );
        services.AddSingleton(
            abyssalPlaytest
                ?? new Eden.Gameplay.Exploration.AbyssalPlaytestOptions(
                    Environment.GetEnvironmentVariable("EDEN_QA_ABYSSAL_PLAYTEST") == "1"
                )
        );
        services.AddSingleton(
            liveWorld
                ? tournament ?? TournamentHostOptions.Load(Environment.GetEnvironmentVariable("EDEN_TOURNAMENT_CONFIG"))
                : TournamentHostOptions.Disabled
        );
        var bounties = playerBounties ?? new(Environment.GetEnvironmentVariable("EDEN_HISTORICAL_PLAYER_BOUNTIES") == "1");
        services.AddSingleton(bounties with { Enabled = liveWorld && bounties.Enabled });
        var surveillance =
            ess
            ?? new(
                Environment.GetEnvironmentVariable("EDEN_ENABLE_ESS") == "1",
                Environment.GetEnvironmentVariable("EDEN_ENABLE_ESS_RESERVE") == "1"
            );
        services.AddSingleton(surveillance with { Enabled = liveWorld && surveillance.Enabled });
        services.AddSingleton(
            liveWorld ? resourceWars ?? ResourceWarsOptions.Read(Environment.GetEnvironmentVariable("EDEN_RESOURCE_WARS_SYSTEM")) : new()
        );
        services.AddSingleton(
            liveWorld ? analysisBeacons ?? new AnalysisBeaconOptions(Environment.GetEnvironmentVariable("EDEN_CRAB") == "1") : new()
        );
        services.AddSingleton(
            wordPolicy
                ?? ChatWordPolicy.Read(
                    Environment.GetEnvironmentVariable("EDEN_BLOCKED_WORDS"),
                    Environment.GetEnvironmentVariable("EDEN_BLOCKED_SEARCH_TERMS")
                )
        );
        services.AddSingleton(
            BrowserAccessPolicy.Read(
                Environment.GetEnvironmentVariable("EDEN_BROWSER_LOCKDOWN") == "1",
                Environment.GetEnvironmentVariable("EDEN_BROWSER_HOME_PAGE")
            )
        );
        services.AddSingleton(_ => CatalogProvider.Open(database.CatalogPath));
        var legacyTowers =
            starbases ?? new Eden.Gameplay.Structures.StarbaseOptions(Environment.GetEnvironmentVariable("EDEN_LEGACY_STARBASES") == "1");
        services.AddSingleton(legacyTowers with { Enabled = liveWorld && legacyTowers.Enabled });
        var miningFleets = npcMiningFleets ?? new(Environment.GetEnvironmentVariable("EDEN_NPC_MINING_FLEETS") == "1");
        services.AddSingleton(
            liveWorld
                ? (
                    populationRelocation
                    ?? Eden.Gameplay.Characters.PopulationRelocationOptions.Read(
                        Environment.GetEnvironmentVariable("EDEN_LOGIN_POPULATION_RELOCATION")
                    )
                ).Validate()
                : Eden.Gameplay.Characters.PopulationRelocationOptions.Disabled
        );
        services.AddSingleton(
            liveWorld
                ? characterQaCohorts
                    ?? Eden.Gameplay.Characters.CharacterQaCohortOptions.Read(
                        Environment.GetEnvironmentVariable("EDEN_CHARACTER_QA_COHORTS")
                    )
                : Eden.Gameplay.Characters.CharacterQaCohortOptions.Disabled
        );
        services.AddSingleton(
            new SessionDiagnostics(ServerLog.Console.Information, ServerLog.Console.Warning, ServerLog.Console.Trace)
            {
                Debug = ServerLog.Console.Debug,
            }
        );
        if (liveWorld)
        {
            bool? diskBackedWorld = database.Settings.Simulation.DiskBackedWorld ?? options?.DiskBackedWorld;
            services.AddSingleton<LiveWorld>(provider =>
                new(
                    database,
                    clock ?? TimeProvider.System,
                    combatObjects: combatObjects,
                    residentReads: residentReads,
                    simulationObjects: simulationObjects,
                    fleets: provider.GetRequiredService<Eden.Gameplay.Fleets.ICooperativeFleets>(),
                    targetLocks: provider.GetRequiredService<Eden.Gameplay.Targeting.IPilotTargetLocks>(),
                    diskCheckpointCapture: diskBackedWorld ?? Environment.GetEnvironmentVariable("EDEN_CHECKPOINT_CAPTURE_FILE") == "1",
                    missionExpiryEvents: provider.GetRequiredService<Eden.Gameplay.Agents.IMissionExpiryEvents>(),
                    inventoryEvents: provider.GetRequiredService<Eden.Gameplay.Flight.ICapitalInventoryEvents>(),
                    bountyPayoutEvents: provider.GetRequiredService<Eden.Gameplay.Combat.IBountyPayoutEvents>(),
                    jumpCloneLossEvents: provider.GetRequiredService<Eden.Gameplay.Characters.IJumpCloneLossEvents>(),
                    homeStationMoveEvents: provider.GetRequiredService<Eden.Gameplay.Characters.IHomeStationMoveEvents>(),
                    combatPresence: provider.GetRequiredService<Eden.Gameplay.Combat.IPilotCombatPresence>(),
                    playerBounties: bounties.Enabled,
                    ess: surveillance.Enabled ? provider.GetRequiredService<Eden.World.Combat.EssBankStore>() : null,
                    loginMilestones: provider.GetRequiredService<Eden.World.Redemption.AccountLoginMilestoneStore>(),
                    starbases: legacyTowers.Enabled,
                    npcMiningFleets: miningFleets.Enabled,
                    diskSqliteBacking: diskBackedWorld ?? Environment.GetEnvironmentVariable("EDEN_LIVE_SQLITE_FILE") == "1"
                )
            );
        }
        if (population is null)
        {
            services.AddSingleton<ResidentFitCache>(_ => new(database));
        }
        services.AddSingleton(new NpcProfileCatalog(cache: population is null));
        services.AddSingleton(clock ?? TimeProvider.System);
        services.AddSingleton<SessionFrameMonitor>();
        services.AddSingleton<HostPerformanceSampler>();
        var launcher = options ?? new LauncherOptions();
        services.AddSingleton(launcher);
        services.AddSingleton(launcher.HudDiagnostics());
        services.AddSingleton<ClientHudDiagnostics>();
        services.AddSingleton<IClientHudDiagnosticsReport>(provider => provider.GetRequiredService<ClientHudDiagnostics>());
        services.AddSingleton(launcher.InformationDiagnostics());
        services.AddSingleton<ClientInformationDiagnostics>();
        services.AddSingleton<IClientInformationDiagnosticsReport>(provider => provider.GetRequiredService<ClientInformationDiagnostics>());
        services.AddSingleton(new Eden.Protocol.Exploration.DiscoverySampleOrigin(launcher.ApiOrigin));
        services.AddSingleton(
            liveWorld
                ? encodedFragments ?? new EncodedFragmentOptions(Environment.GetEnvironmentVariable("EDEN_ENCODED_FRAGMENT_DIRECTORY"))
                : new EncodedFragmentOptions(null)
        );
        foreach (Assembly assembly in ImplementationAssemblies)
        {
            foreach (Type implementation in assembly.GetTypes())
            {
                if (implementation.GetCustomAttribute<InjectableAttribute>() is not { } attribute)
                {
                    continue;
                }
                ServiceLifetime lifetime = attribute.Lifetime switch
                {
                    InjectionType.Transient => ServiceLifetime.Transient,
                    InjectionType.Scoped => ServiceLifetime.Scoped,
                    InjectionType.Singleton => ServiceLifetime.Singleton,
                    _ => throw new InvalidOperationException($"Unknown service lifetime on {implementation}."),
                };
                services.Add(new ServiceDescriptor(implementation, implementation, lifetime));
                foreach (Type contract in implementation.GetInterfaces().Where(i => ContractAssemblies.Contains(i.Assembly)))
                {
                    services.Add(new ServiceDescriptor(contract, provider => provider.GetRequiredService(implementation), lifetime));
                }
            }
        }

        if (population is not null)
        {
            services.AddSingleton(population);
        }
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        _ = provider.GetRequiredService<CatalogLifetime>();
        _ = provider.GetRequiredService<ILocalizationText>();
        _ = provider.GetService<LiveWorld>();
        _ = provider.GetService<ResidentFitCache>();
        if (liveWorld)
        {
            // Build the immutable directory before admitting clients, so their first
            // GetAgents/owner lookup never pays the catalog materialization cost.
            _ = provider.GetRequiredService<INpcDirectory>().Agents();
            // Warm the immutable traffic graph. Pilot membership is loaded on system entry.
            using var operation = provider.GetRequiredService<IPilotOperationScope>().Begin();
            provider.GetRequiredService<CapsuleerScheduler>().Prepare();
        }
        return provider;
    }
}
