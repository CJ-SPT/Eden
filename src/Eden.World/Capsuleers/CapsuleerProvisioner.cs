using System.Security.Cryptography;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Mining;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Mining;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Capsuleers;

[Injectable]
internal sealed partial class CapsuleerProvisioner(WorldDatabase database, TimeProvider clock) : ICapsuleerProvisioning, IDisposable
{
    private TrafficProvisioning.Reservations? _startupReservations;
    private CapsuleerShipBlueprints? _startupBlueprints;
    private bool _requirePreparedBlueprints;

    public CapsuleerProvisioningTurn Reconcile(
        int maximumCommunities = int.MaxValue,
        CancellationToken cancellationToken = default,
        Action<CapsuleerPreparationProgress>? progress = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumCommunities);
        cancellationToken.ThrowIfCancellationRequested();
        if (LiveWorld.Find(database.Path) is not null)
        {
            throw new InvalidOperationException("Global pilot preparation requires a stopped world.");
        }
        using (database.EnterMovement())
        {
            // Pin one catalog generation and reuse its read connection throughout offline preparation.
            using var catalogScope = new CatalogReadScope().Begin();
            using CatalogDbContext catalog = new(database.CatalogPath);
            using WorldDbContext world = new(database.Path);
            world.Database.OpenConnection();
            var state = world.Set<SavedCapsuleerProvisioning>().SingleOrDefault();
            if (state is null)
            {
                state = new() { Id = 1, WorldSeed = BitConverter.ToInt64(RandomNumberGenerator.GetBytes(sizeof(long))) & long.MaxValue };
                world.Add(state);
                world.SaveChanges();
            }
            // Reuse eligible saved pilots before creating any new roster slots.
            CapsuleerPopulationActivation.Apply(database, clock);
            world.ChangeTracker.Clear();
            var policy = world.Settings.Capsuleers;
            var definitions = catalog.Definitions;
            string fingerprint = Fingerprint(database, catalog, state.WorldSeed, policy);
            var prepared = world
                .Set<SavedCapsuleerSystem>()
                .AsNoTracking()
                .Where(row => row.PolicyVersion == CapsuleerProvisioningRules.Version);
            var completed =
                policy.RegionRosterOverrides.Count == 0 && policy.SystemRosterOverrides.Count == 0
                    ? prepared.Where(row => row.CatalogFingerprint == fingerprint).Select(row => row.SystemId).ToHashSet()
                    : prepared
                        .Select(row => new { row.SystemId, row.CatalogFingerprint })
                        .AsEnumerable()
                        .Where(row =>
                            row.CatalogFingerprint == RosterFingerprint(fingerprint, policy, policy.HomeRoster(definitions, row.SystemId))
                        )
                        .Select(row => row.SystemId)
                        .ToHashSet();
            var eligible = definitions.Systems.Values.Where(system => CapsuleerPopulationRules.AllowsTransit(system.RegionId));
            var systems = eligible.Select(system => system.Id).Where(system => !completed.Contains(system)).Order().ToArray();
            int total = eligible.Count();
            int cached = total - systems.Length;
            progress?.Invoke(new(cached, total, 0));
            if (systems.Length == 0 || maximumCommunities == 0)
            {
                return new(total, 0, systems.Length);
            }
            int processed = 0;
            int created = 0;
            int deferred = 0;
            _startupReservations = TrafficProvisioning.Reservations.Load(world);
            try
            {
                foreach (int system in systems.Take(maximumCommunities))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var turn = Provision(system, catalog, world, globalStartup: true);
                        created += turn.CreatedCommunities;
                        deferred += turn.PendingCommunities;
                        processed++;
                        // Provision returns only after the community transaction commits.
                        progress?.Invoke(new(cached + processed, total, deferred));
                    }
                    finally
                    {
                        // Keep startup memory bounded to one community's tracked assets.
                        world.ChangeTracker.Clear();
                    }
                }
            }
            finally
            {
                _startupReservations = null;
                _startupBlueprints?.Dispose();
                _startupBlueprints = null;
            }
            return new(total, created, systems.Length - processed + deferred);
        }
    }

    internal CapsuleerProvisioningTurn EnsureSystem(int systemId)
    {
        using (database.EnterMovement())
        {
            return Provision(systemId);
        }
    }

    private CapsuleerProvisioningTurn Provision(int systemId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (LiveWorld.Find(database.Path) is not null)
        {
            using WorldActionScope action = new(database, new(systems: [systemId]));
            var result = Provision(systemId, catalog, action.World);
            action.Commit();
            return result;
        }
        using WorldDbContext world = new(database.Path);
        return Provision(systemId, catalog, world);
    }

    internal CapsuleerProvisioningTurn Provision(
        int systemId,
        CatalogDbContext catalog,
        WorldDbContext world,
        bool globalStartup = false,
        int maximumFounders = int.MaxValue
    )
    {
        using var transaction = world.Database.BeginTransaction();
        var policy = world.Settings.Capsuleers;
        if (!policy.CanWork(catalog.Definitions, systemId))
        {
            return new(1, 0, 0);
        }
        if (policy.ActivePilotCap > 0)
        {
            int admitted = world.Set<SavedCapsuleerAgent>().Count() - world.Set<SavedCapsuleerSuspension>().Count();
            maximumFounders = Math.Min(maximumFounders, CapsuleerPopulationRules.AvailableSlots(policy.ActivePilotCap, admitted));
            if (maximumFounders == 0)
            {
                return new(1, 0, 1);
            }
        }
        var state = world.Set<SavedCapsuleerProvisioning>().SingleOrDefault();
        if (state is null)
        {
            state = new() { Id = 1, WorldSeed = BitConverter.ToInt64(RandomNumberGenerator.GetBytes(sizeof(long))) & long.MaxValue };
            world.Add(state);
        }
        long seed = state.WorldSeed;
        var summary = world.Set<SavedCapsuleerSystem>().Find(systemId);
        var roster = policy.HomeRoster(catalog.Definitions, systemId);
        string fingerprint = RosterFingerprint(Fingerprint(database, catalog, seed, policy), policy, roster);
        if (summary?.PolicyVersion == CapsuleerProvisioningRules.Version && summary.CatalogFingerprint == fingerprint)
        {
            return new(1, 0, 0);
        }
        var mining = CapsuleerProvisioningCatalog.Mining(catalog, systemId);
        var traffic = CapsuleerTrafficRoutes.Read(catalog, systemId, policy);
        var origins = CapsuleerProvisioningCatalog.Origins(catalog);
        bool hasRoute = traffic.Routes.Length > 0;
        bool canHaul =
            hasRoute && (database.Traffic.Profiles.Count > 0 || CapsuleerFreight.Available(catalog, database.Settings.Capsuleers.Freight));
        int count = canHaul
            ? CapsuleerEncounterRules.Haulers(seed, systemId, traffic.GateCount, traffic.StationCount, policy, roster.TrafficMultiplier)
            : 0;
        var agents = world
            .Set<SavedCapsuleerAgent>()
            .Where(a => a.CommunitySystemId == systemId)
            .Select(a => new { a.Career, a.Slot })
            .ToArray();
        bool addMiner =
            policy.Enabled
            && policy.Miners
            && roster.MiningCrewSize > 0
            && origins.Length > 0
            && mining.Eligibility == CapsuleerEligibility.Eligible
            && !agents.Any(a => a.Career == CapsuleerCareer.Mining);
        bool awaitingOre = false;
        if (addMiner)
        {
            AsteroidFieldStore.Populate(world, catalog, systemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            world.SaveChanges();
            addMiner = world
                .Set<WorldAsteroid>()
                .Where(a => a.SystemId == systemId && a.BeltId > 0 && a.Quantity > 0)
                .Select(a => a.TypeId)
                .Distinct()
                .AsEnumerable()
                .Any(id => CapsuleerProvisioningCatalog.SupportedOre(catalog, id));
            if (!addMiner)
            {
                awaitingOre = true;
                mining = mining with { Eligibility = CapsuleerEligibility.NoUsableOre };
            }
        }

        if (summary is null)
        {
            summary = new() { SystemId = systemId };
            world.Add(summary);
        }
        var first = traffic.Routes.FirstOrDefault();
        summary.Eligibility =
            !policy.Enabled ? CapsuleerEligibility.Disabled
            : origins.Length == 0 ? CapsuleerEligibility.MissingOrigin
            : canHaul || mining.Eligibility == CapsuleerEligibility.Eligible ? CapsuleerEligibility.Eligible
            : hasRoute ? CapsuleerEligibility.MissingEquipment
            : CapsuleerEligibility.NoReciprocalRoute;
        summary.HomeStationId = mining.HomeStationId ?? first?.SourceStationId;
        summary.DestinationStationId = first?.DestinationStationId;
        // A depleted saved field must retry after renewal even with an unchanged catalog.
        summary.CatalogFingerprint = awaitingOre ? "" : fingerprint;
        summary.PolicyVersion = CapsuleerProvisioningRules.Version;
        var newSlots = Enumerable
            .Range(0, count)
            .Where(slot => !agents.Any(a => a.Career == CapsuleerCareer.Hauling && a.Slot == slot))
            .ToArray();
        if (origins.Length == 0 || !addMiner && newSlots.Length == 0)
        {
            world.SaveChanges();
            transaction.Commit();
            return new(1, 0, awaitingOre ? 1 : 0);
        }
        var population = world.Set<SavedCapsuleerPopulation>().Find(systemId);
        if (population is null)
        {
            world.Add(
                new SavedCapsuleerPopulation
                {
                    SystemId = systemId,
                    HomeStationId = summary.HomeStationId!.Value,
                    Seed = (long)(CapsuleerProvisioningRules.Seed(seed, systemId, CapsuleerCareer.Mining) & long.MaxValue),
                    Version = CapsuleerPopulationStore.PopulationVersion,
                }
            );
        }
        EnsureAccount(world);
        world.SaveChanges();
        bool created = false;
        long? createdPilot = null;
        bool pending = awaitingOre;
        int attempted = 0;
        if (addMiner)
        {
            attempted++;
            long? added = CreateFounder(
                world,
                catalog,
                mining,
                origins,
                CapsuleerCareer.Mining,
                seed,
                0,
                null,
                HaulerEncounterOpening.Docked,
                startDocked: maximumFounders != int.MaxValue || !policy.MiningRoutine.MineOre
            );
            created |= added is not null;
            pending |= added is null;
            createdPilot = added;
        }
        int offset = (int)(
            CapsuleerProvisioningRules.Seed(seed, systemId, CapsuleerCareer.Hauling) % (ulong)Math.Max(1, traffic.Routes.Length)
        );
        int remaining = Math.Max(0, newSlots.Length - (maximumFounders - attempted));
        foreach (int slot in newSlots.Take(maximumFounders - attempted))
        {
            var plannedOpening = CapsuleerEncounterRules.TrafficOpening(seed, systemId, slot, count);
            var route = SelectRoute(catalog, traffic, systemId, slot, plannedOpening, offset);
            // Incremental live preparation introduces new residents through normal departures.
            var opening = maximumFounders == int.MaxValue ? plannedOpening : HaulerEncounterOpening.Docked;
            var site = mining with { HomeStationId = route.SourceStationId, DestinationStationId = route.DestinationStationId };
            TrafficJourney? journey = globalStartup
                ? new(
                    TrafficJourneyRules.HomeKind(slot, traffic.GateCount, traffic.StationCount, policy.CivilianTravel),
                    route.SourceStationId,
                    route.SourceStationId,
                    route.DestinationStationId,
                    route.Systems,
                    0
                )
                : null;
            long? added = CreateFounder(
                world,
                catalog,
                site,
                origins,
                CapsuleerCareer.Hauling,
                seed,
                slot,
                route,
                opening,
                initialJourney: journey
            );
            created |= added is not null;
            pending |= added is null;
            createdPilot = added ?? createdPilot;
        }
        if (pending || remaining > 0)
        {
            summary.CatalogFingerprint = "";
        }
        world.SaveChanges();
        transaction.Commit();
        return new(1, created ? 1 : 0, pending ? 1 : 0)
        {
            HasMoreWork = remaining > 0,
            CreatedPilotId = maximumFounders == 1 ? createdPilot : null,
        };
    }

    internal static string Fingerprint(
        WorldDatabase database,
        CatalogDbContext catalog,
        long seed,
        CapsuleerPopulationPolicy policy,
        bool resident = false
    )
    {
        FileInfo file = new(database.CatalogPath);
        string settingsIdentity = FormattableString.Invariant(
            $"{policy.Enabled}|{policy.Miners}|{policy.TrafficMultiplier}|{policy.GateVisitors}"
        );
        string trafficIdentity = database.Traffic.Manifest?.Identity ?? "fallback";
        string miningIdentity = resident && policy.Miners && CapsuleerProvisioningCatalog.HasMiningFleets(catalog) ? "|mining-crews-1" : "";
        var mining = policy.MiningRoutine;
        var defaultMining = CapsuleerMiningPolicy.Default;
        if (
            miningIdentity.Length > 0
            && (
                mining.CrewSize != defaultMining.CrewSize
                || mining.LargerCrewMinimumBelts != defaultMining.LargerCrewMinimumBelts
                || mining.UseExhumers != defaultMining.UseExhumers
            )
        )
        {
            miningIdentity += FormattableString.Invariant(
                $"|mining-roster={mining.CrewSize},{mining.LargerCrewMinimumBelts},{mining.UseExhumers}"
            );
        }
        string regionIdentity =
            policy.DefaultRegionAccess == CapsuleerRegionAccess.WorkAndTransit && policy.RegionAccess.Count == 0
                ? ""
                : $"|work-regions={policy.DefaultRegionAccess}:"
                    + string.Join(',', policy.RegionAccess.Select(rule => $"{rule.Key}={rule.Value}"));
        string systemIdentity =
            policy.SystemAccess.Count == 0
                ? ""
                : "|work-systems=" + string.Join(',', policy.SystemAccess.Select(rule => $"{rule.Key}={rule.Value}"));
        return $"{catalog.Definitions.Identity.SourceFingerprint}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{seed}|"
            + $"{settingsIdentity}|{trafficIdentity}|{policy.Freight.VariedHulls}|{policy.Freight.CargoTypeIds}"
            + miningIdentity
            + regionIdentity
            + systemIdentity;
    }

    internal static string RosterFingerprint(string fingerprint, CapsuleerPopulationPolicy policy, CapsuleerRosterLimits roster) =>
        roster.TrafficMultiplier == policy.TrafficMultiplier && roster.MiningCrewSize == policy.MiningRoutine.CrewSize
            ? fingerprint
            : fingerprint + FormattableString.Invariant($"|home-roster={roster.TrafficMultiplier:G29},{roster.MiningCrewSize}");

    private static CapsuleerTrafficRoute SelectRoute(
        CatalogDbContext catalog,
        CapsuleerTrafficPlan traffic,
        int systemId,
        int slot,
        HaulerEncounterOpening opening,
        int offset
    )
    {
        var routes = opening switch
        {
            HaulerEncounterOpening.ApproachingStation => traffic
                .Routes.Where(r =>
                    catalog.RequireStation(r.SourceStationId).SolarSystemId == systemId
                    || catalog.RequireStation(r.DestinationStationId).SolarSystemId == systemId
                )
                .ToArray(),
            HaulerEncounterOpening.Docked => traffic
                .Routes.Where(r => catalog.RequireStation(r.SourceStationId).SolarSystemId == systemId)
                .ToArray(),
            _ => traffic.Routes.Where(r => r.Systems.Length > 1).ToArray(),
        };
        if (routes.Length == 0)
        {
            routes = traffic.Routes;
        }
        if (slot == 1 && opening == HaulerEncounterOpening.ApproachingStation)
        {
            // Anchor the first station arrival at the familiar trading undock when one exists.
            foreach (var route in routes)
            {
                int station = route.Systems[0] == systemId ? route.SourceStationId : route.DestinationStationId;
                if (CapsuleerEncounterRules.IsTradeHubStation(station) && catalog.RequireStation(station).SolarSystemId == systemId)
                {
                    return route;
                }
            }
        }
        return routes[(offset + slot) % routes.Length];
    }

    private void EnsureAccount(WorldDbContext world)
    {
        if (world.Set<Account>().Any(a => a.Id == CapsuleerCommunityStore.MinerAccountId))
        {
            return;
        }
        world.Add(
            new Account
            {
                Id = CapsuleerCommunityStore.MinerAccountId,
                UserName = "Capsuleer Community",
                CreatedAt = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
                CloneGrade = AccountCloneGrade.Omega,
            }
        );
        world.SaveChanges();
    }

    private long? CreateFounder(
        WorldDbContext world,
        CatalogDbContext catalog,
        CapsuleerSite site,
        CapsuleerOrigin[] origins,
        CapsuleerCareer career,
        long seed,
        int slot,
        CapsuleerTrafficRoute? route,
        HaulerEncounterOpening opening,
        WatchedTrafficGate? watchedGate = null,
        bool sourceObserved = false,
        int visitor = 0,
        TrafficJourney? initialJourney = null,
        bool startDocked = false
    )
    {
        long pilot = (world.Pilots.Max(p => (long?)p.Id) ?? 90000000) + 1;
        long ship = InventoryPersistence.NextId(world);
        var fittedProfile =
            career == CapsuleerCareer.Hauling
                ? CapsuleerPatrolFit.Select(
                    catalog,
                    database.Settings.Capsuleers,
                    seed,
                    site.SystemId,
                    slot,
                    () =>
                        TrafficProvisioning.Select(
                            database,
                            world,
                            catalog,
                            seed,
                            site.SystemId,
                            slot,
                            route!,
                            reservations: _startupReservations
                        )
                )
                : null;
        var trafficProfile = fittedProfile is { CharacterId: > 0 } ? fittedProfile : null;
        if (
            career == CapsuleerCareer.Hauling
            && fittedProfile is null
            && !CapsuleerFreight.Available(catalog, database.Settings.Capsuleers.Freight)
        )
        {
            return null;
        }
        int hull =
            career == CapsuleerCareer.Mining
                ? CapsuleerCommunityStore.VentureType
                : fittedProfile?.HullTypeId
                    ?? CapsuleerFreight.Hull(catalog, seed, site.SystemId, slot, database.Settings.Capsuleers.Freight.VariedHulls);
        int station = site.HomeStationId!.Value;
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        ulong roleSeed = CapsuleerProvisioningRules.Seed(seed, site.SystemId, career, slot);
        var origin = origins[(int)(roleSeed % (ulong)origins.Length)];
        int attempt = 0;
        string name;
        if (trafficProfile is not null)
        {
            name = trafficProfile.Name;
        }
        else
        {
            do
            {
                name = CapsuleerProvisioningRules.Name(seed, site.SystemId, career, slot, attempt++);
            } while (_startupReservations?.Names.Contains(name) ?? world.Pilots.Any(p => EF.Functions.Collate(p.Name, "NOCASE") == name));
        }
        int gender = (int)(roleSeed % 2);
        CharacterRules.ValidateOrigin(
            new(name, origin.RaceId, origin.BloodlineId, gender, CharacterRules.UnspecifiedAncestry, [], [], origin.SchoolId),
            new(origin.RaceId, origin.RaceId, hull, origin.CorporationId, [station], null)
        );
        world.Database.ExecuteSqlRaw("PRAGMA defer_foreign_keys=ON");
        world.Database.ExecuteSql(
            $"""
            INSERT INTO WorldPilot(Id,AccountId,Name,CorporationId,ActiveShipId,CreatedAt,RaceId,BloodlineId,
                GenderId,AncestryId,SchoolId)
            VALUES ({pilot},{CapsuleerCommunityStore.MinerAccountId},{name},{origin.CorporationId},{ship},{now},
                {origin.RaceId},{origin.BloodlineId},{gender},{CharacterRules.UnspecifiedAncestry},{origin.SchoolId})
            """
        );
        world.Database.ExecuteSql(
            $"INSERT INTO WorldShip(Id,OwnerId,TypeId,StationId,Name) VALUES ({ship},{pilot},{hull},{station},{name})"
        );
        bool blueprint =
            trafficProfile is null && fittedProfile is not null
            || _startupReservations is not null && (career == CapsuleerCareer.Hauling || _requirePreparedBlueprints);
        if (!blueprint)
        {
            StartingSkills.Grant(world, catalog, pilot, origin.RaceId);
            CapsuleerCommunityStore.GrantRequirements(world, catalog, pilot, hull, []);
        }
        long module = 0;
        long cents = career == CapsuleerCareer.Mining ? CapsuleerCommunityStore.StartingCents : HaulingRules.StartingCents;
        if (career == CapsuleerCareer.Mining)
        {
            module = ship + 1;
            if (!blueprint)
            {
                CapsuleerCommunityStore.GrantRequirements(world, catalog, pilot, (int)MiningLaserType.MinerI, []);
                world.Add(
                    new OwnedItem
                    {
                        Id = module,
                        OwnerId = pilot,
                        TypeId = (int)MiningLaserType.MinerI,
                        LocationId = station,
                        FlagId = (int)InventoryFlag.Hangar,
                        Quantity = 1,
                    }
                );
            }
            world.Add(
                new SavedCapsuleerCommunity
                {
                    Id = site.SystemId,
                    PilotId = pilot,
                    Seed = (int)(CapsuleerProvisioningRules.Seed(seed, site.SystemId, career) % int.MaxValue),
                    SchoolId = origin.SchoolId,
                    Career = career,
                    HomeStationId = station,
                    FounderShipId = ship,
                    FounderModuleId = module,
                    StartingCents = cents,
                }
            );
        }
        else
        {
            world.Add(
                new SavedCapsuleerHauler
                {
                    Id = slot == 0 ? site.SystemId : Math.Min(0, world.Set<SavedCapsuleerHauler>().Min(h => (int?)h.Id) ?? 0) - 1,
                    RouteSystems = route!.Systems,
                    PilotId = pilot,
                    SourceStationId = station,
                    DestinationStationId = site.DestinationStationId!.Value,
                    FounderShipId = ship,
                    StartingCents = cents,
                }
            );
        }
        world.Add(new SavedHomeStation { PilotId = pilot, StationId = station });
        world.Add(new PilotWallet { PilotId = pilot, Cents = cents });
        world.SaveChanges();
        if (blueprint)
        {
            (_startupBlueprints ??= new(catalog)).Create(
                world,
                catalog,
                origin.RaceId,
                hull,
                fittedProfile,
                pilot,
                ship,
                station,
                now,
                requirePrepared: _requirePreparedBlueprints,
                mining: career == CapsuleerCareer.Mining
            );
        }
        if (fittedProfile is not null && !blueprint)
        {
            TrafficFitting.Apply(world, catalog, pilot, ship, fittedProfile, now);
        }
        if (trafficProfile is not null)
        {
            TrafficProvisioning.Record(database, world, pilot, trafficProfile);
        }
        if (career == CapsuleerCareer.Mining && !blueprint)
        {
            PilotFittingStore.Fit(world, catalog, pilot, [module], station, (int)InventoryFlag.AutoFit, now);
            PilotFittingStore.SetOnline(world, catalog, pilot, ship, module, true, now);
        }
        CapsuleerPopulationStore.AddAgent(world, new(pilot, site.SystemId, career, ship, module, cents, slot));
        if (!blueprint)
        {
            CapsuleerSupplyStore.Ensure(world, catalog, pilot, ship);
        }
        long elapsed =
            LiveWorld.Find(database.Path)?.CapsuleerActivity.Read().ElapsedTicks ?? world.Set<SavedCapsuleerClock>().Single().ElapsedTicks;
        var action = CapsuleerAction.Prepare;
        long? inboundDue = null;
        if (career == CapsuleerCareer.Mining)
        {
            var work = new MinerProgress(
                MinerActivity.Docked,
                0,
                0,
                0,
                0,
                module,
                0,
                new NavigationState().Capture(),
                ship,
                ActiveTicks: elapsed,
                ClockOffsetTicks: elapsed
            );
            // New encounters can begin midway through their first shift. This is
            // paid once, in the same transaction that creates their owned ship.
            var rocks = world
                .Set<WorldAsteroid>()
                .Where(a => a.SystemId == site.SystemId && a.BeltId > 0 && a.Quantity > 0)
                .OrderBy(a => a.Id)
                .ToArray();
            var openingPhase = startDocked ? MinerEncounterOpening.Docked : CapsuleerEncounterRules.Opening(seed, site.SystemId);
            if (rocks.Length > 0 && openingPhase != MinerEncounterOpening.Docked)
            {
                var rock = rocks[(int)(CapsuleerProvisioningRules.Seed(seed, site.SystemId, career) % (ulong)rocks.Length)];
                const double miningClearance = 750;
                SqliteWorld.SetPosition(
                    world,
                    catalog,
                    ship,
                    new(rock.X + rock.Radius + miningClearance, rock.Y, rock.Z),
                    site.SystemId,
                    now
                );
                if (openingPhase == MinerEncounterOpening.Returning)
                {
                    work = work with { Activity = MinerActivity.ReadyToReturn };
                }
                else
                {
                    var cycle = PilotMiningStore.Begin(world, catalog, pilot, module, rock.Id, now);
                    int seconds = checked((int)Math.Ceiling(cycle.Laser.DurationMilliseconds / 1000));
                    work = work with
                    {
                        Activity = MinerActivity.Mining,
                        TargetId = rock.Id,
                        CycleSeconds = seconds,
                        DueStamp = seconds,
                        DueTicks = elapsed + TimeSpan.FromSeconds(seconds).Ticks,
                        PaidUntil = now + TimeSpan.FromSeconds(seconds).Ticks,
                    };
                }
            }
            new MinerCheckpoint(pilot, work).Apply(world);
        }
        else
        {
            var docked = new SqliteWorld(database, clock).FindPilot(world, CapsuleerCommunityStore.MinerAccountId, pilot)!;
            var work = watchedGate is null
                ? CapsuleerTrafficFlight.Opening(world, catalog, docked, route!, site.SystemId, opening, elapsed, now)
                : CapsuleerTrafficFlight.OpeningInbound(world, catalog, docked, route!, watchedGate, elapsed, now, sourceObserved, visitor);
            var freight = CapsuleerFreight.Load(
                new SqlWorldAction(world),
                catalog,
                pilot,
                ship,
                hull,
                route!.DestinationStationId,
                0,
                emptyHull: trafficProfile is null
            );
            work = work with { Freight = freight };
            if (initialJourney is not null)
            {
                work = work with { Journey = initialJourney };
            }
            action = work.Activity == HaulerActivity.Docked ? CapsuleerAction.Trade : CapsuleerAction.Arrival;
            if (watchedGate is not null)
            {
                inboundDue = work.DueTicks;
                if (work.Activity == HaulerActivity.Inbound)
                {
                    action = CapsuleerAction.GateTransfer;
                    inboundDue = work.DueTicks;
                }
                else if (work.Activity == HaulerActivity.Docked)
                {
                    inboundDue = work.DueTicks;
                }
            }
            new HaulerCheckpoint(pilot, work).Apply(world);
        }
        CapsuleerJobCheckpoint.Apply(
            world,
            new(
                pilot,
                0,
                0,
                inboundDue
                    ?? (
                        action == CapsuleerAction.Arrival
                            ? elapsed + TimeSpan.TicksPerSecond
                            : CapsuleerProvisioningRules.FirstDueTicks(elapsed, seed, site.SystemId, career, slot)
                    ),
                action
            )
        );
        _startupReservations?.Names.Add(name);
        if (trafficProfile is not null)
        {
            _startupReservations?.Characters.Add(trafficProfile.CharacterId);
        }
        return pilot;
    }

    public void Dispose() => _startupBlueprints?.Dispose();
}
