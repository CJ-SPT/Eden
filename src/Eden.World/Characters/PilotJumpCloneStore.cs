using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Skills;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Structures;

namespace Eden.World.Characters;

[Injectable]
internal sealed partial class PilotJumpCloneStore(
    WorldDatabase database,
    SqliteWorld lookup,
    TimeProvider clock,
    PilotTrainingStore training,
    IPilotCombatPresence presence,
    ShipCloneOffers offers
) : IPilotJumpClones, IPilotShipClones
{
    private static Pilot Pilot(WorldAction world, long id) => world.Pilots.Find(id) ?? throw new InvalidDataException("Unknown pilot.");

    private static CatalogStationDefinition Station(CatalogDbContext catalog, int id) =>
        catalog.FindStation(id) ?? throw new InvalidDataException("Unknown jump clone station.");

    private static CatalogStationDefinition CurrentStation(WorldAction world, CatalogDbContext catalog, Pilot pilot, bool facility)
    {
        if (
            pilot.ActiveShip.Position is not null
            || pilot.ActiveShip.StructureId.HasValue
            || pilot.ActiveShip.OwnerId != pilot.Id
            || pilot.ActiveShip.StoredInId is not null
        )
        {
            throw new InvalidDataException("Use jump clones while docked in an NPC station.");
        }
        var station = Station(catalog, pilot.ActiveShip.StationId);
        bool pochven = station.RegionId == HomeStationRules.PochvenRegion;
        if ((facility || pochven) && !StationCapabilities.Has(catalog, station.OperationId, StationService.JumpCloneFacility))
        {
            throw new InvalidDataException("This station has no jump clone facility.");
        }
        if (pochven)
        {
            var standing = world.Set<SavedNpcStanding>().Find(pilot.Id, (long)AgentStandingFaction.Triglavian);
            JumpCloneRules.CheckPochvenStanding(standing?.Value ?? 0);
        }
        else
        {
            JumpCloneRules.CheckLocation(station.SolarSystemId, station.RegionId);
        }
        return station;
    }

    private static JumpCloneSkills Skills(WorldAction world, CatalogDbContext catalog, Pilot pilot, long now)
    {
        if (
            !world
                .Filter<PilotSkill>(s =>
                    s.PilotId == pilot.Id
                    && s.Points > 0
                    && (
                        s.TypeId == (int)InfomorphSkill.Psychology
                        || s.TypeId == (int)InfomorphSkill.AdvancedPsychology
                        || s.TypeId == (int)InfomorphSkill.ElitePsychology
                        || s.TypeId == (int)InfomorphSkill.Synchronizing
                    )
                )
                .Any()
        )
        {
            return new(0, 0, 0, 0);
        }
        var alpha =
            pilot.Account.GradeAt(now) == AccountCloneGrade.Alpha
                ? catalog
                    .Require(CatalogData.Client.Clonegrades, pilot.RaceId.ToString(CultureInfo.InvariantCulture))
                    .Skills!.Value.ToDictionary(s => s.TypeID!.Value, s => s.Level!.Value)
                : null;
        int Level(InfomorphSkill skill)
        {
            int trained = PilotSkillReader.Level(world, catalog, pilot.Id, (int)skill);
            return alpha is null ? trained : Math.Min(trained, checked((int)alpha.GetValueOrDefault((int)skill)));
        }
        return new(
            Level(InfomorphSkill.Psychology),
            Level(InfomorphSkill.AdvancedPsychology),
            Level(InfomorphSkill.ElitePsychology),
            Level(InfomorphSkill.Synchronizing)
        );
    }

    public JumpCloneSkills ReadCloneSkills(long pilotId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world => Skills(world, catalog, Pilot(world, pilotId), clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
        );
    }

    public JumpCloneSnapshot Read(long pilotId) =>
        WorldActionScope.Inspect<JumpCloneSnapshot>(
            database,
            world =>
            {
                _ = Pilot(world, pilotId);
                var bodies = world
                    .Filter<SavedJumpClone>(c => c.PilotId == pilotId && !c.Active)
                    .OrderBy(c => c.Id)
                    .AsEnumerable()
                    .Select(c => c.InShip ? new JumpClone(c.Id, 0, c.Name, c.LocationId) : new JumpClone(c.Id, c.LocationId!.Value, c.Name))
                    .ToArray();
                var ids = bodies.Select(c => c.Id).ToArray();
                return new(bodies, world.Set<SavedJumpCloneTimer>().Find(pilotId)?.Time)
                {
                    Implants = world
                        .Filter<SavedPilotImplant>(implant => Enumerable.Contains(ids, implant.CloneId))
                        .OrderBy(implant => implant.CloneId)
                        .ThenBy(implant => implant.Slot)
                        .AsEnumerable()
                        .Select(implant => implant.Snapshot())
                        .ToArray(),
                };
            },
            consistentFileRead: true
        );

    public IReadOnlyList<JumpClone> ReadStationClones(long pilotId)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Station clone state requires the resident world.");
        return live.Economy.Inspect<IReadOnlyList<JumpClone>>(world =>
        {
            var ship = Pilot(world, pilotId).ActiveShip;
            if (ship.Position is not null)
            {
                return [];
            }
            long stationId = ship.StructureId ?? ship.StationId;
            return world
                .Filter<SavedJumpClone>(clone =>
                    clone.PilotId == pilotId && !clone.Active && !clone.InShip && clone.LocationId == stationId
                )
                .OrderBy(clone => clone.Id)
                .Select(clone => new JumpClone(clone.Id, stationId, clone.Name, null))
                .ToArray();
        });
    }

    public long Price(long pilotId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(database, world => CurrentFacility(world, catalog, Pilot(world, pilotId), install: false).FeeCents);
    }

    private static int? InstallLimit(WorldAction world, CatalogDbContext catalog, Pilot pilot, long now)
    {
        int capacity = Skills(world, catalog, pilot, now).Capacity;
        return world.Filter<SavedJumpClone>(c => c.PilotId == pilot.Id && !c.Active).Count() >= capacity ? capacity : null;
    }

    public int? InstallLimit(long pilotId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var pilot = Pilot(world, pilotId);
                _ = CurrentFacility(world, catalog, pilot, install: true);
                return InstallLimit(world, catalog, pilot, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            }
        );
    }

    public JumpCloneInstallCheck CheckInstallation(long pilotId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var pilot = Pilot(world, pilotId);
                var ship = pilot.ActiveShip;
                int capacity = Skills(world, catalog, pilot, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()).Capacity;
                int count = world.Filter<SavedJumpClone>(c => c.PilotId == pilotId && !c.Active).Count();
                if (
                    ship.StructureId is null
                    && ship.Position is null
                    && catalog.FindStation(ship.StationId) is { } station
                    && !StationCapabilities.Has(catalog, station.OperationId, StationService.JumpCloneFacility)
                )
                {
                    return new JumpCloneInstallCheck(JumpCloneFacilityStatus.NoCloneBay, count, capacity);
                }
                try
                {
                    _ = CurrentFacility(world, catalog, pilot, install: true);
                    return new JumpCloneInstallCheck(JumpCloneFacilityStatus.Available, count, capacity);
                }
                catch (InvalidDataException)
                {
                    return new JumpCloneInstallCheck(JumpCloneFacilityStatus.Unavailable, count, capacity);
                }
            }
        );
    }

    private SavedJumpClonePayment Pay(
        WorldAction world,
        Pilot pilot,
        CloneFacility station,
        JumpClonePaymentKind kind,
        long quote,
        long now
    )
    {
        var wallet = world.Set<PilotWallet>().Find(pilot.Id);
        long balance = JumpCloneRules.Pay(wallet?.Cents ?? 0, quote, station.FeeCents);
        if (wallet is not null)
        {
            wallet.Cents = balance;
        }
        if (station.StructureId.HasValue && station.FeeCents > 0)
        {
            var type =
                kind == JumpClonePaymentKind.Installation ? WalletEntryType.JumpCloneInstallation : WalletEntryType.JumpCloneActivation;
            CorporationWalletStore.Pay(world, checked((int)station.OwnerId), pilot.Id, station.Id, type, station.FeeCents, now);
        }
        return world
            .Add(
                new SavedJumpClonePayment
                {
                    PilotId = pilot.Id,
                    StationId = station.Id,
                    OperatorId = station.OwnerId,
                    Kind = kind,
                    AmountCents = station.FeeCents,
                    BalanceCents = balance,
                    Time = now,
                }
            )
            .Entity;
    }

    public JumpCloneChange Install(long pilotId) => Install(pilotId, structure: false);

    public JumpCloneChange InstallInStructure(long pilotId) => Install(pilotId, structure: true);

    private JumpCloneChange Install(long pilotId, bool structure)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = Pilot(world, pilotId);
        if (pilot.ActiveShip.StructureId.HasValue != structure)
        {
            throw new InvalidDataException(structure ? "Dock at a structure with a clone bay." : "Dock at an NPC clone facility.");
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var station = CurrentFacility(world, catalog, pilot, install: true, settleAt: now);
        if (InstallLimit(world, catalog, pilot, now) is not null)
        {
            throw new InvalidDataException("Your trained Infomorph skills and account status do not allow another jump clone.");
        }
        var payment = Pay(world, pilot, station, JumpClonePaymentKind.Installation, station.FeeCents, now);
        var clone = world.Add(new SavedJumpClone { PilotId = pilotId, LocationId = station.Id }).Entity;
        world.SaveChanges();
        payment.CloneId = clone.Id;
        world.SaveChanges();
        transaction.Commit();
        return new(payment.BalanceCents, station.Id);
    }

    private static SavedJumpClone Owned(WorldAction world, long pilotId, long cloneId) =>
        world.Set<SavedJumpClone>().Find(cloneId) is { Active: false } clone && clone.PilotId == pilotId
            ? clone
            : throw new InvalidDataException("That installed jump clone does not belong to you or is no longer available.");

    public long? Rename(long pilotId, long cloneId, string name)
    {
        string value = JumpCloneRules.Name(name);
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        var clone = Owned(world, pilotId, cloneId);
        clone.Name = value;
        long? stationId = clone.InShip ? null : clone.LocationId;
        world.SaveChanges();
        transaction.Commit();
        return stationId;
    }

    public JumpCloneRemoval Destroy(long pilotId, long cloneId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        var pilot = Pilot(world, pilotId);
        var clone = world.Set<SavedJumpClone>().Find(cloneId);
        if (
            clone is not { Active: false, LocationId: long location }
            || clone.PilotId != pilotId && (!clone.InShip || location != pilot.ActiveShipId)
        )
        {
            throw new InvalidDataException("That installed jump clone is unavailable to your pilot.");
        }
        long? host = clone.InShip ? world.Ships.Find(location)?.OwnerId : null;
        world.Remove(clone);
        world.SaveChanges();
        transaction.Commit();
        return new(clone.PilotId, location, host);
    }

    public void ResetCooldown(long pilotId)
    {
        var live =
            LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Jump clone cooldown reset requires the resident world.");
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        _ = Pilot(world, pilotId);
        if (world.Set<SavedJumpCloneTimer>().Find(pilotId) is { } timer)
        {
            world.Remove(timer);
        }
        world.Commit();
    }

    internal static void ResetActive(WorldDbContext world, long pilotId)
    {
        world.RemoveRange(world.Set<SavedJumpClone>().Where(c => c.PilotId == pilotId && c.Active));
    }

    internal static void ResetActive(WorldAction world, long pilotId)
    {
        if (world.Filter<SavedJumpClone>(c => c.PilotId == pilotId && c.Active).SingleOrDefault() is { } body)
        {
            var auroral = AuroralImplant(world, body.Id);
            if (auroral is not null)
            {
                var replacement = world.Add(new SavedJumpClone { PilotId = pilotId }).Entity;
                world.SaveChanges();
                auroral.CloneId = replacement.Id;
                world.SaveChanges();
                world.Remove(body);
                world.SaveChanges();
                replacement.Active = true;
            }
            else
            {
                world.Remove(body);
            }
        }
        PilotBoosterStore.RemoveForCloneChange(world, pilotId, capsuleDestroyed: true);
    }

    private static SavedPilotImplant? AuroralImplant(WorldAction world, long cloneId) =>
        world
            .Filter<SavedPilotImplant>(implant => implant.CloneId == cloneId && implant.TypeId == ImplantRules.AuroralType)
            .SingleOrDefault();

    public JumpCloneTransfer Jump(long pilotId, long expectedShipId, long stationId, long cloneId, long quotedCents)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        using WorldActionScope transaction = new(
            database,
            new(pilots: [pilotId]),
            world => new(pilots: [pilotId], systems: FacilitySystem(world, catalog, stationId) is int system ? [system] : [])
        );
        var world = transaction.World;
        var pilot = Pilot(world, pilotId);
        var old = pilot.ActiveShip;
        if (old.Id != expectedShipId || catalog.FittingType(old.TypeId)?.GroupId != FleetDefinitions.CapsuleGroup)
        {
            throw new InvalidDataException("Leave your ship and jump from your current capsule.");
        }
        var incoming = Owned(world, pilotId, cloneId);
        if (incoming.InShip || incoming.LocationId != stationId)
        {
            throw new InvalidDataException("The jump clone is not at that destination.");
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var source = CurrentFacility(world, catalog, pilot, install: false, settleAt: now);
        bool sameStation = source.Id == stationId;
        var destination =
            sameStation ? source
            : stationId >= Eden.Gameplay.Structures.StructureRules.FirstStructureId
                ? UpwellFacility(
                    world,
                    catalog,
                    pilot,
                    stationId,
                    source.StructureId.HasValue && source.SystemId == FacilitySystem(world, catalog, stationId) ? null : now
                )
            : NpcFacility(Station(catalog, checked((int)stationId)));
        if (!sameStation)
        {
            JumpCloneRules.CheckLocation(source.SystemId, source.RegionId);
            JumpCloneRules.CheckLocation(destination.SystemId, destination.RegionId);
        }
        var timer = world.Set<SavedJumpCloneTimer>().Find(pilotId);
        JumpCloneRules.CheckTimer(sameStation, timer?.Time, Skills(world, catalog, pilot, now), now);
        var payment = Pay(world, pilot, source, JumpClonePaymentKind.Activation, quotedCents, now);
        var type = CapsuleCatalog.Preferred(world, catalog, pilotId);
        var previous = PilotFleetStore.Read(catalog, old);
        var capsule = world
            .Add(
                new Ship
                {
                    Id = world.NextItemId(),
                    OwnerId = pilotId,
                    TypeId = type.Id,
                    StationId = destination.NpcStationId,
                    StructureId = destination.StructureId,
                    Name = type.Name,
                }
            )
            .Entity;
        SwapBodies(world, pilotId, incoming, source.Id);
        if (!sameStation)
        {
            timer ??= world.Add(new SavedJumpCloneTimer { PilotId = pilotId }).Entity;
            timer.Time = now;
        }
        payment.CloneId = cloneId;
        payment.DestinationStationId = stationId;
        payment.OldShipId = old.Id;
        payment.NewShipId = capsule.Id;
        pilot.ActiveShip = capsule;
        pilot.ActiveShipId = capsule.Id;
        world.SaveChanges();
        ShipStoragePersistence.Destroy(world, old);
        world.SaveChanges();
        var item = PilotFleetStore.Read(catalog, capsule);
        var activePilot = lookup.FindPilot(world, pilot.AccountId, pilotId)!;
        transaction.Commit();
        return new(activePilot, [new(previous with { Quantity = 0 }, previous), new(item, null)], payment.BalanceCents, source.Id);
    }

    private void SwapBodies(WorldAction world, long pilotId, SavedJumpClone incoming, long sourceStationId) =>
        training.ChangeAttributes(
            world,
            pilotId,
            () =>
            {
                var outgoing =
                    world.Filter<SavedJumpClone>(c => c.PilotId == pilotId && c.Active).SingleOrDefault()
                    ?? world.Add(new SavedJumpClone { PilotId = pilotId }).Entity;
                if (AuroralImplant(world, outgoing.Id) is { } auroral)
                {
                    auroral.CloneId = incoming.Id;
                }
                outgoing.Active = false;
                outgoing.LocationId = sourceStationId;
                PilotBoosterStore.RemoveForCloneChange(world, pilotId, capsuleDestroyed: false);
                // Release the filtered unique active-body key before activating the target.
                world.SaveChanges();
                incoming.Active = true;
                incoming.LocationId = null;
                incoming.InShip = false;
            }
        );
}
