using System.Text.Json;
using System.Text.Json.Serialization;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Exploration;
using Eden.Data.World.Fittings;
using Eden.Data.World.Inventory;
using Eden.Data.World.Mining;
using Eden.Data.World.Structures;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Agents;
using Eden.World.Ammunition;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.FactionWarfare;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Structures;
using Eden.World.Thermal;

namespace Eden.World.Exploration;

[Injectable]
internal sealed partial class PilotProbeScanningStore(
    WorldDatabase database,
    ICombatAnomalies sites,
    IPilotMissions? missions = null,
    TimeProvider? clock = null
) : IPilotProbeScanning, IProbeExpiryTicks
{
    private const int CapsuleGroup = 29;

    // Build 3662168 inventorycommon/const.py groupMoon.
    private const int MoonGroup = 8;
    private static readonly JsonSerializerOptions s_transitJson = new() { IgnoreReadOnlyProperties = true };
    private static readonly JsonSerializerOptions s_scanJson = new()
    {
        IgnoreReadOnlyProperties = true,
        Converters = { new ScanSceneObjectsConverter() },
    };

    // Signature results need site metadata. Flight resolves the current scene by site ID.
    private sealed class ScanSceneObjectsConverter : JsonConverter<IReadOnlyList<StaticSpaceObject>>
    {
        public override IReadOnlyList<StaticSpaceObject> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // Older pending scans embedded every scene object and collider.
            reader.Skip();
            return [];
        }

        public override void Write(Utf8JsonWriter writer, IReadOnlyList<StaticSpaceObject> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            writer.WriteEndArray();
        }
    }

    private T Write<T>(
        long pilotId,
        Func<WorldAction, CatalogDbContext, T> action,
        Func<WorldAction, CatalogDbContext, TransactionParticipants>? select = null
    )
    {
        return LiveWorld.Execute(database.Path, () => WriteOwned(pilotId, action, select), nameof(Write));
    }

    private T WriteOwned<T>(
        long pilotId,
        Func<WorldAction, CatalogDbContext, T> action,
        Func<WorldAction, CatalogDbContext, TransactionParticipants>? select
    )
    {
        using var owner = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            using WorldActionScope transaction = new(
                database,
                new(pilots: [pilotId]),
                select is null ? null : world => select(world, catalog)
            );
            var result = action(transaction.World, catalog);
            transaction.Commit();
            return result;
        }
    }

    private static Pilot Pilot(WorldAction world, CatalogDbContext catalog, long pilotId, long now)
    {
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown scanning pilot.");
        if (pilot.ActiveShip.Position is null || catalog.RequireItem(pilot.ActiveShip.TypeId).GroupId == CapsuleGroup)
        {
            throw new InvalidDataException("Operate probes from a ship in space.");
        }
        var attributes = PilotFittingStore.ShipAttributes(world, catalog, pilot);
        if (PilotHealthStore.Read(world, pilot.ActiveShipId, ShipHealth.DefenseFrom(attributes), now).Remaining.Destroyed)
        {
            throw new InvalidDataException("A destroyed ship cannot operate probes.");
        }
        return pilot;
    }

    internal static ProbeTransit? Transit(SavedScanProbe probe) =>
        probe.TransitJson is { } json ? JsonSerializer.Deserialize<ProbeTransit>(json) : null;

    private static ScanProbe Read(SavedScanProbe p, long now)
    {
        var transit = Transit(p);
        return Read(p, transit?.PositionAt(now) ?? new(p.X, p.Y, p.Z), transit is { } moving && moving.ArrivesAt > now ? moving : null);
    }

    private static ScanProbe Read(SavedScanProbe p, SpacePosition position, ProbeTransit? transit) =>
        new(
            p.Id,
            p.TypeId,
            p.SystemId,
            position,
            p.ExpiresAt,
            JsonSerializer.Deserialize<ProbeProfile>(p.ProfileJson)!,
            p.Inactive,
            transit
        );

    private static int SystemId(Pilot pilot, CatalogDbContext catalog)
    {
        var position = pilot.ActiveShip.Position ?? throw new InvalidDataException("Operate probes from a ship in space.");
        // Ordinary undocking leaves the system implicit until the ship travels to another system.
        return position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
    }

    public IReadOnlyList<ScanProbe> List(long pilotId, int systemId, long now) =>
        WorldActionScope.Inspect(database, world => List(world, pilotId, systemId, now));

    internal static ScanProbe[] List(WorldAction world, long pilotId, int systemId, long now) =>
        world
            .Filter<SavedScanProbe>(p => p.PilotId == pilotId && p.SystemId == systemId && p.ExpiresAt > now)
            .OrderBy(p => p.Id)
            .AsEnumerable()
            .Select(p => Read(p, now))
            .ToArray();

    public bool IsLauncher(long pilotId, long moduleId) => IsLauncher(pilotId, moduleId, ProbeScanRules.LauncherGroup);

    public ProbeScan? Pending(long pilotId) => WorldActionScope.Inspect(database, world => Pending(world, pilotId));

    internal static ProbeScan? Pending(WorldAction world, long pilotId) =>
        world.Set<SavedProbeScan>().Find(pilotId) is { } saved ? JsonSerializer.Deserialize<ProbeScan>(saved.ScanJson, s_scanJson) : null;

    public bool IsSurveyLauncher(long pilotId, long moduleId) => IsLauncher(pilotId, moduleId, ProbeScanRules.SurveyLauncherGroup);

    private bool IsLauncher(long pilotId, long moduleId, int group)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
                world.Set<OwnedItem>().Find(moduleId) is { } module
                && module.OwnerId == pilotId
                && catalog.FittingType(module.TypeId)?.GroupId == group
        );
    }

    public MoonSurveyLaunch LaunchSurvey(long pilotId, long moduleId, SpacePosition heading, long now) =>
        Write(
            pilotId,
            (world, catalog) =>
            {
                var pilot = Pilot(world, catalog, pilotId, now);
                int system = SystemId(pilot, catalog);
                var module = world.Set<OwnedItem>().Find(moduleId);
                var probe = PilotAmmunitionStore.Contents(world, moduleId);
                if (
                    module is not { Online: true, Singleton: true }
                    || module.OwnerId != pilotId
                    || module.LocationId != pilot.ActiveShipId
                    || !InventoryDefinitions.IsHighSlot(module.FlagId)
                    || catalog.RequireItem(module.TypeId).GroupId != ProbeScanRules.SurveyLauncherGroup
                    || !ProbeCatalog.Launcher(catalog, module.TypeId, ProbeScanRules.SurveyLauncherGroup)
                    || probe is null
                    || probe.OwnerId != pilotId
                    || probe.Quantity <= 0
                    || ProbeCatalog.SurveyProbe(catalog, probe.TypeId) is not { } profile
                    || !PilotAmmunitionStore.CompatibleCharge(catalog, module.TypeId, probe.TypeId)
                    || world.Set<ModuleCooldown>().Find(moduleId)?.ReadyAt > now
                )
                {
                    throw new InvalidDataException("Use an online survey launcher with a ready, compatible probe.");
                }
                PilotSkillReader.CheckRequirements(world, catalog, pilotId, module.TypeId);
                PilotSkillReader.CheckRequirements(world, catalog, pilotId, probe.TypeId);
                PilotFittingStore.CheckHull(catalog, module.TypeId, pilot.ActiveShip.TypeId);
                NaniteRepairPersistence.RequireAvailable(world, catalog, moduleId, now);
                var fit = FittingCalculation.Read(world, catalog, pilot);
                var launcher = fit.Graph.Attributes(moduleId);
                double duration =
                    fit.Graph.Read(probe.Id, DogmaAttributeId.MissileFlightTime)
                    * (1 + launcher.GetValueOrDefault(ProbeCatalog.SurveyFlightTimeBonus) / 100);
                if (!double.IsFinite(duration) || duration <= 0)
                {
                    throw new InvalidDataException("The survey probe has an invalid flight duration.");
                }
                var direction = heading.Unit;
                if (!ProbeScanRules.Finite(heading) || !ProbeScanRules.Finite(direction) || direction == SpacePosition.Zero)
                {
                    throw new InvalidDataException("Aim your ship before launching a survey probe.");
                }
                var position = pilot.ActiveShip.Position!;
                SpacePosition origin = new(position.X, position.Y, position.Z);
                var destination = origin + direction * Math.Max(profile.Range, profile.MaximumSpeed * (duration / 1000));
                if (!ProbeScanRules.Finite(destination))
                {
                    throw new InvalidDataException("The survey probe has an invalid destination.");
                }
                MoonSurveyProbeMotion motion = new(
                    now,
                    destination,
                    direction * profile.MaximumSpeed,
                    profile.Mass,
                    profile.Radius,
                    profile.MaximumSpeed,
                    profile.Agility
                );
                var target = MoonSurveyRules.NearestTarget(origin, direction, profile.Range, SurveyBodies(world, catalog, system));
                var composition = target is { GroupId: MoonGroup }
                    ? MoonMiningCatalog.Composition(catalog, system, checked((int)target.Id))
                    : [];
                long ready = checked(now + (long)Math.Ceiling(duration * TimeSpan.TicksPerMillisecond));
                var cooldown = world.Set<ModuleCooldown>().Find(moduleId) ?? world.Add(new ModuleCooldown { ModuleId = moduleId }).Entity;
                cooldown.Kind = ModuleCooldownKind.Cycle;
                cooldown.ReadyAt = checked(
                    now + (long)Math.Ceiling(launcher.GetValueOrDefault(DogmaAttributeId.WeaponCycleTime) * TimeSpan.TicksPerMillisecond)
                );
                probe.Quantity--;
                var magazine = PilotAmmunitionStore.Read(world, module, probe) with { ReadyAt = cooldown.ReadyAt };
                if (probe.Quantity == 0)
                {
                    world.Remove(probe);
                }
                return new MoonSurveyLaunch(0, probe.TypeId, origin, ready, profile.Range, target?.Id, composition, magazine, motion);
            },
            select: (world, catalog) =>
                new(
                    systems: world.Pilots.Find(pilotId) is { ActiveShip.Position: not null } pilot ? [SystemId(pilot, catalog)] : [],
                    pilots: [pilotId]
                )
        );

    private static IEnumerable<StaticSpaceObject> SurveyBodies(WorldAction world, CatalogDbContext catalog, int system)
    {
        foreach (var body in SystemObjects.Geometry(catalog, system))
        {
            yield return body;
        }
        foreach (
            var structure in world
                .Filter<SavedStructure>(s => s.SystemId == system && s.State != StructureState.Destroyed)
                .OrderBy(s => s.Id)
        )
        {
            var type = StructureCatalog.Require(catalog, structure.TypeId);
            yield return new(
                structure.Id,
                structure.TypeId,
                type.GroupId,
                type.CategoryId,
                structure.CorporationId,
                StructureCombatTargets.Position(structure),
                (float)type.Radius
            );
        }
    }

    public ProbeLaunch Launch(long pilotId, long moduleId, int count, long now) =>
        Write(pilotId, (world, catalog) => Launch(world, catalog, pilotId, moduleId, count, now));

    internal static ProbeLaunch Launch(WorldAction world, CatalogDbContext catalog, long pilotId, long moduleId, int count, long now)
    {
        if (count is < 1 or > ProbeScanRules.MaximumProbes)
        {
            throw new InvalidDataException("Launch between one and eight probes.");
        }
        var pilot = Pilot(world, catalog, pilotId, now);
        int system = SystemId(pilot, catalog);
        var module = world.Set<OwnedItem>().Find(moduleId);
        if (
            module is not { Online: true, Singleton: true }
            || module.OwnerId != pilotId
            || module.LocationId != pilot.ActiveShipId
            || !InventoryDefinitions.IsHighSlot(module.FlagId)
            || catalog.RequireItem(module.TypeId).GroupId != ProbeScanRules.LauncherGroup
            || !ProbeCatalog.Launcher(catalog, module.TypeId, ProbeScanRules.LauncherGroup)
        )
        {
            throw new InvalidDataException("Use an online probe launcher fitted to your active ship.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, module.TypeId);
        PilotFittingStore.CheckHull(catalog, module.TypeId, pilot.ActiveShip.TypeId);
        NaniteRepairPersistence.RequireAvailable(world, catalog, moduleId, now);
        var cooldown = world.Set<ModuleCooldown>().Find(moduleId);
        if (cooldown?.ReadyAt > now)
        {
            throw new InvalidDataException("Wait for the probe launcher cycle or reload to finish.");
        }
        var charge = PilotAmmunitionStore.Contents(world, moduleId);
        if (
            charge is null
            || charge.OwnerId != pilotId
            || catalog.RequireItem(charge.TypeId).GroupId != ProbeScanRules.ProbeGroup
            || !PilotAmmunitionStore.CompatibleCharge(catalog, module.TypeId, charge.TypeId)
        )
        {
            throw new InvalidDataException("Load compatible scanner probes into the launcher.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, charge.TypeId);
        if (world is EconomyTransaction resident)
        {
            SettleReturns(resident, catalog, pilotId, system, now);
            SettleExpired(resident, catalog, pilotId, system, now);
        }
        else
        {
            world.RemoveRange(world.Filter<SavedScanProbe>(p => p.PilotId == pilotId && p.ExpiresAt <= now).ToArray());
        }
        int deployed = world.Filter<SavedScanProbe>(p => p.PilotId == pilotId && p.SystemId == system && p.ExpiresAt > now).Count();
        int quantity = Math.Min(count, Math.Min(charge.Quantity, ProbeScanRules.MaximumProbes - deployed));
        if (quantity <= 0)
        {
            throw new InvalidDataException("No probe capacity remains in this system.");
        }
        var fit = FittingCalculation.Read(world, catalog, pilot);
        var profile = ProbeCatalog.FittedProfile(catalog, fit, charge.Id, charge.TypeId, pilot.ActiveShip.TypeId);
        ProbeScanRules.Validate(new(0, SpacePosition.Zero, 1), profile);
        if (!double.IsFinite(profile.LifetimeMs) || profile.LifetimeMs <= 0)
        {
            throw new InvalidDataException("The probe has no valid flight lifetime.");
        }
        var position = pilot.ActiveShip.Position!;
        long next = world.Next("WorldScanProbe", ProbeScanRules.FirstProbeId - 1);
        List<ScanProbe> launched = [];
        for (int i = 0; i < quantity; i++)
        {
            var probe = world
                .Add(
                    new SavedScanProbe
                    {
                        Id = next++,
                        PilotId = pilotId,
                        SystemId = system,
                        TypeId = charge.TypeId,
                        X = position.X,
                        Y = position.Y,
                        Z = position.Z,
                        ExpiresAt = checked(now + (long)Math.Ceiling(profile.LifetimeMs * TimeSpan.TicksPerMillisecond)),
                        ProfileJson = JsonSerializer.Serialize(profile),
                    }
                )
                .Entity;
            launched.Add(Read(probe, now));
        }
        charge.Quantity -= quantity;
        var magazine = PilotAmmunitionStore.Read(world, module, charge);
        if (charge.Quantity == 0)
        {
            world.Remove(charge);
        }
        cooldown ??= world.Add(new ModuleCooldown { ModuleId = moduleId }).Entity;
        cooldown.Kind = ModuleCooldownKind.Cycle;
        cooldown.ReadyAt = checked(
            now + (long)Math.Ceiling(fit.Graph.Read(moduleId, DogmaAttributeId.WeaponCycleTime) * TimeSpan.TicksPerMillisecond)
        );
        return new ProbeLaunch(launched, magazine with { ReadyAt = cooldown.ReadyAt });
    }

    private static SavedScanProbe[] Owned(WorldAction world, long pilotId, int systemId, IReadOnlyList<long> ids, long now)
    {
        if (ids.Count is < 1 or > ProbeScanRules.MaximumProbes || ids.Distinct().Count() != ids.Count)
        {
            throw new InvalidDataException("Select distinct deployed probes.");
        }
        var probes = world
            .Filter<SavedScanProbe>(p =>
                Enumerable.Contains(ids, p.Id) && p.PilotId == pilotId && p.SystemId == systemId && p.ExpiresAt > now && p.ReturnAt == null
            )
            .OrderBy(p => p.Id)
            .ToArray();
        if (probes.Length != ids.Count)
        {
            throw new InvalidDataException("These probes are not available to your pilot in this system.");
        }
        return probes;
    }

    private static void Idle(WorldAction world, Pilot pilot, int systemId, long now)
    {
        if (
            world.Set<SavedProbeScan>().Find(pilot.Id) is { } scan
            && scan.ReadyAt > now
            && JsonSerializer.Deserialize<ProbeScan>(scan.ScanJson, s_scanJson) is { } active
            && active.ShipId == pilot.ActiveShipId
            && active.SystemId == systemId
        )
        {
            throw new InvalidDataException("Wait for the current probe scan to finish.");
        }
    }

    internal static void CancelPendingScan(WorldAction world, long pilotId)
    {
        if (world.Set<SavedProbeScan>().Find(pilotId) is { } scan)
        {
            world.Remove(scan);
        }
    }

    public IReadOnlyList<ScanProbe> SetActivity(long pilotId, IReadOnlyList<long> ids, bool active, long now) =>
        Write(
            pilotId,
            (world, catalog) =>
            {
                var pilot = Pilot(world, catalog, pilotId, now);
                int system = SystemId(pilot, catalog);
                Idle(world, pilot, system, now);
                bool inactive = !active;
                var changed = Owned(world, pilotId, system, ids, now).Where(probe => probe.Inactive != inactive).ToArray();
                foreach (var probe in changed)
                {
                    probe.Inactive = inactive;
                }
                return changed.Select(probe => Read(probe, now)).ToArray();
            }
        );

    public ProbeRecovery Recover(long pilotId, IReadOnlyList<long> ids, long now) =>
        Write(pilotId, (world, catalog) => Recover(world, catalog, pilotId, ids, now, manual: true));

    internal static ProbeRecovery Recover(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        IReadOnlyList<long> ids,
        long now,
        bool manual = false
    )
    {
        var pilot = Pilot(world, catalog, pilotId, now);
        int system = SystemId(pilot, catalog);
        Idle(world, pilot, system, now);
        var probes = Owned(world, pilotId, system, ids, now);
        double required = probes.Sum(p => PilotInventoryStore.Volume(catalog, p.TypeId));
        double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, pilot.ActiveShipId, (int)InventoryFlag.Cargo);
        double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilotId, pilot.ActiveShipId, (int)InventoryFlag.Cargo);
        if (used + required > capacity + InventoryDefinitions.ResourceTolerance)
        {
            throw new CargoCapacityException(capacity - used, required);
        }
        List<SavedScanProbe> immediate = [];
        List<ScanProbe> returning = [];
        var shipPosition = pilot.ActiveShip.Position!;
        SpacePosition destination = new(shipPosition.X, shipPosition.Y, shipPosition.Z);
        foreach (var probe in probes)
        {
            var current = Read(probe, now);
            if (manual && world is EconomyTransaction && ProbeScanRules.Transit(current.Position, destination, now) is { } motion)
            {
                motion = motion with { ReturnShipId = pilot.ActiveShipId };
                SetTransit(probe, destination, motion);
                probe.ReturnAt = motion.ArrivesAt;
                returning.Add(current with { Transit = motion });
            }
            else
            {
                immediate.Add(probe);
            }
        }
        var items = MergeIntoCargo(world, catalog, pilotId, pilot.ActiveShipId, immediate);
        world.RemoveRange(immediate);
        return new(ids.Where(id => returning.All(probe => probe.Id != id)).ToArray(), items, returning);
    }

    internal static void RecoverForTravel(WorldAction world, CatalogDbContext catalog, long pilotId, long shipId, int systemId, long now)
    {
        if (world is not EconomyTransaction resident)
        {
            return;
        }
        SettleReturns(resident, catalog, pilotId, systemId, now);
        SettleExpired(resident, catalog, pilotId, systemId, now);
        CancelPendingScan(world, pilotId);
        var probes = world
            .Filter<SavedScanProbe>(p => p.PilotId == pilotId && p.SystemId == systemId && p.ExpiresAt > now && !p.Inactive)
            .OrderBy(p => p.Id)
            .ToArray();
        world.RemoveRange(RecoverFitting(resident, catalog, pilotId, shipId, probes));
    }

    private static IReadOnlyList<SavedScanProbe> RecoverFitting(
        EconomyTransaction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        IReadOnlyList<SavedScanProbe> probes
    )
    {
        if (probes.Count == 0)
        {
            return [];
        }
        int flag = (int)InventoryFlag.Cargo;
        double free =
            PilotInventoryStore.HoldCapacity(world, catalog, pilotId, shipId, flag)
            - InventoryPersistence.UsedVolume(world, catalog, pilotId, shipId, flag);
        List<SavedScanProbe> recovered = [];
        foreach (var probe in probes)
        {
            double volume = PilotInventoryStore.Volume(catalog, probe.TypeId);
            if (volume <= free + InventoryDefinitions.ResourceTolerance)
            {
                recovered.Add(probe);
                free -= volume;
            }
        }
        if (recovered.Count == 0)
        {
            return recovered;
        }
        var items = MergeIntoCargo(world, catalog, pilotId, shipId, recovered);
        if (world.InventoryEvents is { } events)
        {
            world.AfterCommit(() => events.Publish(pilotId, items));
        }
        return recovered;
    }

    private static InventoryChange[] MergeIntoCargo(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        IReadOnlyList<SavedScanProbe> probes
    ) =>
        probes
            .GroupBy(p => p.TypeId)
            .Select(g => InventoryPersistence.MergeOutput(world, catalog, pilotId, shipId, (int)InventoryFlag.Cargo, g.Key, g.Count()))
            .ToArray();

    public void Destroy(long pilotId, long id, long now) =>
        Write(
            pilotId,
            (world, catalog) =>
            {
                var pilot = Pilot(world, catalog, pilotId, now);
                int system = SystemId(pilot, catalog);
                Idle(world, pilot, system, now);
                world.RemoveRange(Owned(world, pilotId, system, [id], now));
                return true;
            }
        );

    public ProbeScan Begin(long pilotId, IReadOnlyList<ProbePlacement> placements, long now)
    {
        return LiveWorld.Execute(database.Path, () => BeginOwned(pilotId, placements, now), nameof(Begin));
    }

    private ProbeScan BeginOwned(long pilotId, IReadOnlyList<ProbePlacement> placements, long now)
    {
        using var owner = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            var signatures = CurrentSignatures(pilotId, now);
            return Write(pilotId, (world, catalog) => Begin(world, catalog, pilotId, placements, signatures, now));
        }
    }

    private CombatAnomaly[] CurrentSignatures(long pilotId, long now)
    {
        // Refresh sites before opening the private scan action.
        using CatalogDbContext geographic = new(database.CatalogPath);
        int system = WorldActionScope.Inspect(
            database,
            world => SystemId(world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown scanning pilot."), geographic)
        );
        return sites
            .Signatures(system, now)
            .Concat(missions?.TrainingSites(pilotId, system).Where(site => site.IsSignature) ?? [])
            .ToArray();
    }

    internal static ProbeScan Begin(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        IReadOnlyList<ProbePlacement> placements,
        IReadOnlyList<CombatAnomaly> signatures,
        long now
    )
    {
        var pilot = Pilot(world, catalog, pilotId, now);
        int system = SystemId(pilot, catalog);
        Idle(world, pilot, system, now);
        var probes = Owned(world, pilotId, system, placements.Select(p => p.Id).ToArray(), now);
        if (probes.Any(probe => probe.Inactive))
        {
            throw new InvalidDataException("Activate the selected probes before scanning.");
        }
        var launcher =
            world
                .Filter<OwnedItem>(i => i.OwnerId == pilotId && i.LocationId == pilot.ActiveShipId && i.Singleton && i.Online)
                .AsEnumerable()
                .FirstOrDefault(i =>
                    InventoryDefinitions.IsHighSlot(i.FlagId)
                    && ProbeCatalog.Launcher(catalog, i.TypeId, catalog.RequireItem(i.TypeId).GroupId)
                )
            ?? throw new InvalidDataException("Fit and online a probe launcher before scanning.");
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, launcher.TypeId);
        NaniteRepairPersistence.RequireAvailable(world, catalog, launcher.Id, now);
        var fitting = FittingCalculation.Read(world, catalog, pilot);
        double duration = fitting.Graph.Read(launcher.Id, DogmaAttributeId.Duration);
        if (!double.IsFinite(duration) || duration <= 0)
        {
            throw new InvalidDataException("The launcher has no scan duration.");
        }
        var profiles = probes
            .Select(p => p.TypeId)
            .Distinct()
            .ToDictionary(
                type => type,
                type =>
                    ProbeCatalog.FittedProfile(
                        catalog,
                        FittingCalculation.Read(world, catalog, pilot, ownerTypeId: type),
                        FittingCalculation.OwnerTargetId,
                        type,
                        pilot.ActiveShip.TypeId
                    )
            );
        foreach (var probe in probes)
        {
            PilotSkillReader.CheckRequirements(world, catalog, pilotId, probe.TypeId);
            probe.ProfileJson = JsonSerializer.Serialize(profiles[probe.TypeId]);
        }
        var pairs = probes.Select(p => (Probe: Read(p, now), Placement: placements.Single(x => x.Id == p.Id))).ToArray();
        List<ScanProbe> moving = [];
        long started = now;
        foreach (var pair in pairs)
        {
            ProbeScanRules.Validate(pair.Placement, pair.Probe.Profile);
            var transit = ProbeScanRules.Transit(pair.Probe.Position, pair.Placement.Destination, now);
            started = Math.Max(started, transit?.ArrivesAt ?? now);
            moving.Add(pair.Probe with { Position = pair.Placement.Destination, Transit = transit });
        }
        long ready = checked(started + (long)Math.Ceiling(duration * TimeSpan.TicksPerMillisecond));
        foreach (var pair in pairs)
        {
            if (pair.Probe.ExpiresAt <= ready)
            {
                throw new InvalidDataException("A selected probe expires before this scan can complete.");
            }
        }
        var formation = new ProbeScanFormation(pairs);
        var results = signatures.Where(site => site.SystemId == system).Select(formation.Scan).OfType<ProbeScanResult>().ToArray();
        for (int index = 0; index < probes.Length; index++)
        {
            SetTransit(probes[index], moving[index].Position, moving[index].Transit);
        }
        var combatPlacements = pairs
            .Where(pair => catalog.FittingAttributes(pair.Probe.TypeId).GetValueOrDefault(DogmaAttributeId.ProbeCanScanShips) > 0)
            .Select(pair => pair.Placement)
            .ToArray();
        ProbeScan scan = new(pilot.ActiveShipId, system, started, ready, moving.ToArray(), results, combatPlacements);
        var saved = world.Set<SavedProbeScan>().Find(pilotId) ?? world.Add(new SavedProbeScan { PilotId = pilotId }).Entity;
        saved.StartedAt = started;
        saved.ReadyAt = ready;
        saved.ScanJson = JsonSerializer.Serialize(scan, s_scanJson);
        return scan;
    }

    private static void SetTransit(SavedScanProbe probe, SpacePosition destination, ProbeTransit? transit)
    {
        probe.X = destination.X;
        probe.Y = destination.Y;
        probe.Z = destination.Z;
        probe.TransitJson = transit is null ? null : JsonSerializer.Serialize(transit, s_transitJson);
    }

    public ProbeScanCompletion Complete(long pilotId, ProbeScan scan, long now) =>
        Write(pilotId, (world, catalog) => Complete(world, catalog, pilotId, scan, now));

    internal static ProbeScanCompletion Complete(WorldAction world, CatalogDbContext catalog, long pilotId, ProbeScan scan, long now)
    {
        var saved = world.Set<SavedProbeScan>().Find(pilotId);
        return saved is not null && saved.StartedAt == scan.StartedAt ? Complete(world, catalog, saved, now) : ProbeScanCompletion.Empty;
    }

    internal static ProbeScanCompletion Complete(WorldAction world, CatalogDbContext catalog, SavedProbeScan saved, long now)
    {
        if (saved.ReadyAt > now)
        {
            return ProbeScanCompletion.Empty;
        }
        long pilotId = saved.PilotId;
        var authoritative = JsonSerializer.Deserialize<ProbeScan>(saved.ScanJson, s_scanJson)!;
        world.Remove(saved);
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown scanning pilot.");
        if (
            pilot.ActiveShipId != authoritative.ShipId
            || pilot.ActiveShip.Position is null
            || SystemId(pilot, catalog) != authoritative.SystemId
        )
        {
            return ProbeScanCompletion.Empty;
        }
        var ids = authoritative.Probes.Select(p => p.Id).ToArray();
        if (
            world.Filter<SavedScanProbe>(p => Enumerable.Contains(ids, p.Id) && p.PilotId == pilotId && p.ExpiresAt > now).Count()
            != ids.Length
        )
        {
            return ProbeScanCompletion.Empty;
        }
        var results = authoritative
            .Results.Where(r => Available(world, catalog, pilotId, r.Site.Id, authoritative.SystemId, now))
            .ToArray();
        foreach (var result in results.Where(r => r.Certainty >= 1))
        {
            if (ResolveSignature(world, pilotId, result.Site))
            {
                ProjectContributions.Record(
                    world,
                    catalog,
                    new(
                        ProjectContributionKind.ScanSignature,
                        pilotId,
                        1,
                        SolarSystemId: authoritative.SystemId,
                        TargetId: result.Site.Id,
                        TargetFactionId: result.Site.FactionId,
                        VariantId: ProbeScanRules.SignatureTypeOf(result.Site)
                    ),
                    now
                );
            }
        }
        return new(results, ScanContacts(world, catalog, authoritative, now));
    }

    private static bool ResolveSignature(WorldAction world, long pilotId, CombatAnomaly site)
    {
        if (world.Set<SavedResolvedSignature>().Find(pilotId, site.Id) is not null)
        {
            return false;
        }
        world.Add(
            new SavedResolvedSignature
            {
                PilotId = pilotId,
                SiteId = site.Id,
                SystemId = site.SystemId,
            }
        );
        return true;
    }

    private static IReadOnlyList<CombatProbeScanResult> ScanContacts(WorldAction world, CatalogDbContext catalog, ProbeScan scan, long now)
    {
        if (scan.CombatPlacements is not { Count: > 0 } placements)
        {
            return [];
        }
        var probes = scan.Probes.ToDictionary(probe => probe.Id);
        var formation = new ProbeScanFormation(placements.Select(placement => (probes[placement.Id], placement)).ToArray());
        return CombatProbeContacts
            .Read(world, catalog, scan.SystemId, scan.ShipId, now, formation.Covers)
            .OrderBy(contact => contact.ItemId)
            .Select(formation.Scan)
            .OfType<CombatProbeScanResult>()
            .ToArray();
    }

    private static bool Available(WorldAction world, CatalogDbContext catalog, long pilotId, long siteId, int systemId, long now) =>
        WormholeRules.IsEndpoint(siteId) && WormholeTravelStore.Exists(world, systemId, siteId, now)
        || MissionRules.IsSiteId(siteId) && PilotMissionStore.TrainingSignatureAvailable(world, catalog, pilotId, siteId, systemId, now)
        || MilitiaObjectiveRules.IsSite(siteId) && MilitiaObjectiveStore.SignatureAvailable(world, catalog, systemId, siteId, now)
        || world.Set<WorldCombatAnomaly>().Find(siteId) is { IsSignature: true, CompletedAt: null } combat && combat.SystemId == systemId
        || world.Set<SavedExplorationSite>().Find(siteId) is { ReplaceAt: null } exploration
            && exploration.SystemId == systemId
            && exploration.ExpiresAt > now
        || world.Set<SavedMiningSite>().Find(siteId) is { ReplaceAt: null, Family: MiningFamily.Gas or MiningFamily.Phased } mining
            && mining.SystemId == systemId
            && mining.ExpiresAt > now;

    public bool Resolved(long pilotId, long siteId, int systemId, long now)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
                (
                    database.Settings.Exploration.AlwaysResolvedSignatures && !MissionRules.IsSiteId(siteId)
                    || world.Set<SavedResolvedSignature>().Find(pilotId, siteId)?.SystemId == systemId
                ) && Available(world, catalog, pilotId, siteId, systemId, now)
        );
    }
}
