using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.FactionWarfare;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Drones;

internal sealed partial class PilotDroneStore
{
    public void SetSecondaryAbility(
        long pilotId,
        long shipId,
        IReadOnlyList<long> squadrons,
        long? targetId,
        bool locked,
        long now,
        SpacePosition? point = null
    )
    {
        ValidateFighterSelection(squadrons);
        if (targetId is not null && !locked)
        {
            throw new InvalidDataException("Lock a target before using the fighter ability.");
        }
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Fighter abilities require the resident world.");
        using var world = live.Economy.Begin(new(pilots: [pilotId], ships: targetId is long id ? [shipId, id] : [shipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = InSpace(world, pilotId, requireDroneHull: false);
        var hull = catalog.RequireItem(pilot.ActiveShip.TypeId);
        if (pilot.ActiveShipId != shipId || !FighterDeckRules.Supports(hull.GroupId, hull.Id))
        {
            throw new InvalidDataException("Use the fighter controls on your active carrier.");
        }
        world.RequireUncloaked(shipId);
        if (targetId is not null || point is not null)
        {
            Eden.World.Flight.PilotCapitalTravelStore.RequireOffense(world, shipId, now);
            var defense = ShipHealth.DefenseFrom(PilotFittingStore.ShipAttributes(world, catalog, pilot));
            if (PilotHealthStore.Read(world, shipId, defense, now).Remaining.Destroyed)
            {
                throw new InvalidDataException("A destroyed ship cannot command fighter abilities.");
            }
        }
        int system = CrimewatchPersistence.System(catalog, pilot.ActiveShip);
        var origin = Position(pilot.ActiveShip.Position!);
        SetSecondaryAbility(world, catalog, pilot, shipId, pilotId, system, origin, squadrons, targetId, now, point);
        world.Commit();
    }

    private static void ValidateFighterSelection(IReadOnlyList<long> squadrons)
    {
        CheckIds(squadrons);
        if (squadrons.Count > FighterDeckRules.MaximumTubes)
        {
            throw new InvalidDataException("Choose at most five fighter squadrons.");
        }
    }

    private static WorldDrone RequireFighterSquadron(
        WorldAction world,
        long pilotId,
        long shipId,
        long owner,
        int system,
        SpacePosition origin,
        long squadron
    )
    {
        var row = world.Set<WorldDrone>().Find(squadron);
        if (
            row is null
            || row.PilotId != pilotId
            || row.ControllerShipId != shipId
            || row.SystemId != system
            || world.Set<OwnedItem>().Find(squadron) is not { } item
            || item.OwnerId != owner
            || item.LocationId != system
            || !FighterDeckRules.IsTube(item.FlagId)
            || origin.DistanceTo(new(row.X, row.Y, row.Z)) > DroneRules.ShutdownDistance
        )
        {
            throw new InvalidDataException("Select deployed squadrons controlled by this host.");
        }
        return row;
    }

    private void SetSecondaryAbility(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        long shipId,
        long owner,
        int system,
        SpacePosition origin,
        IReadOnlyList<long> squadrons,
        long? targetId,
        long now,
        SpacePosition? point,
        SavedStructure? source = null
    )
    {
        if (targetId is not null && point is not null)
        {
            throw new InvalidDataException("Choose a fighter ability target or aim point.");
        }
        var target = targetId is long id ? ResolveFighterAbilityTarget(world, catalog, pilot, id, system, now, source) : null;
        bool destroyed = false;
        foreach (long squadron in squadrons)
        {
            var row = RequireFighterSquadron(world, pilot.Id, shipId, owner, system, origin, squadron);
            var contact = Contact(world, catalog, row, now);
            var work = ReadWork(row);
            if (contact.Profile.Sacrifice is { } sacrifice)
            {
                SetFighterSacrifice(world, row, contact, work, sacrifice, target, point, now);
                continue;
            }
            if (contact.Profile.Bomb is { } bomb)
            {
                if (targetId is not null)
                {
                    throw new InvalidDataException("Aim the fighter bombs at a point in space.");
                }
                SetFighterBomb(world, catalog, pilot, row, contact, work, bomb, point, system, now, source);
                continue;
            }
            if (point is not null)
            {
                throw new InvalidDataException("That fighter ability requires a locked target.");
            }
            if (contact.Profile.Tackle is { } tackle)
            {
                SetFighterTackle(world, catalog, pilot, row, contact, work, tackle, target, system, now, source);
                continue;
            }
            var salvo = contact.Profile.Salvo ?? throw new InvalidDataException("That fighter has no supported secondary ability.");
            var cycle = (work.FighterSalvo ?? FighterSalvoCycle.Full(salvo.Charges, salvo.RearmMilliseconds)).Refresh(now);
            if (target is null)
            {
                StopFighterChargeCycle(row, work, cycle, now);
                continue;
            }
            RequireFighterCharge(row, cycle, now);
            if (
                !PlayerEwarRules.CanTarget(PlayerEwarStore.Active(world, row.ItemId), target.Id)
                || contact.Position.DistanceTo(target.Position) - target.Radius - contact.Profile.Radius > salvo.Range
            )
            {
                throw new InvalidDataException("The target is outside the fighter salvo's effective range or lock.");
            }
            cycle = cycle.Fire(now, salvo.DurationMilliseconds);
            WriteWork(row, work with { FighterSalvo = cycle });
            row.ShotAt = now;
            row.ShotTargetId = target.Id;
            if (!destroyed)
            {
                destroyed = ApplySalvo(world, catalog, pilot, row, contact, salvo, target, system, now, cycle.EndsAt, source);
            }
        }
        if (destroyed)
        {
            world.AfterCommit(security.Publish);
        }
    }

    private static void RequireFighterCharge(WorldDrone drone, FighterSalvoCycle cycle, long now)
    {
        if (cycle.EndsAt > now || cycle.Charges == 0 || drone.Activity == DroneActivity.ReturningToBay)
        {
            throw new InvalidDataException("The fighter weapon is active, rearming or returning to its tube.");
        }
    }

    private static void StopFighterChargeCycle(WorldDrone drone, DroneWork work, FighterSalvoCycle cycle, long now)
    {
        if (!cycle.Active(now))
        {
            throw new InvalidDataException("The fighter weapon is no longer active.");
        }
        WriteWork(drone, work with { FighterSalvo = cycle with { StartedAt = 0 } });
    }

    private sealed record FighterAbilityTarget(
        long Id,
        SpacePosition Position,
        SpacePosition Velocity,
        double Radius,
        IReadOnlyDictionary<DogmaAttributeId, double> Attributes,
        Pilot? Player = null,
        AggressionDecision? Decision = null,
        WorldNpc? Npc = null,
        StructureCombatTarget? Structure = null,
        FighterCompanionTarget? Companion = null
    );

    private FighterAbilityTarget ResolveFighterAbilityTarget(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        long target,
        int system,
        long now,
        SavedStructure? source = null
    )
    {
        var resolved =
            FindFighterAbilityTarget(world, catalog, pilot, target, system, now, source)
            ?? throw new InvalidDataException("The fighter ability target is unavailable.");
        if (source is not null)
        {
            CheckStandupTarget(world, catalog, source, resolved, now);
        }
        return resolved;
    }

    private FighterAbilityTarget? FindFighterAbilityTarget(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        long target,
        int system,
        long now,
        SavedStructure? source
    )
    {
        if (FighterTarget(world, catalog, pilot, target, system, now) is { } companion)
        {
            var decision = source is null ? CrimewatchPersistence.CheckPlayer(world, catalog, pilot, companion.Owner, system, now) : null;
            return new(
                target,
                companion.Contact.Position,
                companion.Contact.Velocity,
                companion.Contact.Profile.Radius,
                catalog.FittingAttributes(companion.Contact.Profile.TypeId),
                Decision: decision,
                Companion: companion
            );
        }
        if (
            world.Set<WorldNpc>().Find(target) is { DestroyedAt: null, RetiredAt: null } npc
            && npc.SystemId == system
            && npc.Navigation != NpcNavigationState.Warping
            && MilitiaHubStore.CanAttack(world, npc, pilot)
        )
        {
            var attributes = PlayerEwarStore.NpcAttributes(world, target, PilotFittingStore.ReadAttributes(catalog, npc.TypeId));
            return new(
                target,
                NpcMotion.Position(npc),
                NpcMotion.Velocity(npc),
                catalog.RequireItem(npc.TypeId).Radius ?? 0,
                attributes,
                Npc: npc
            );
        }
        if (StructureCombatTargets.Find(world, catalog, target, now) is { } structure && structure.SystemId == system)
        {
            if (source is null)
            {
                StructureCombatTargets.Check(world, catalog, structure, now, pilot.Id);
            }
            return new(
                target,
                structure.Position,
                SpacePosition.Zero,
                catalog.RequireItem(structure.TypeId).Radius ?? 0,
                catalog.FittingAttributes(structure.TypeId),
                Structure: structure
            );
        }
        if (FindVictim(world, catalog, pilot, target, system, now) is { } victim && FindContact(world, victim, system, now) is { } contact)
        {
            var decision = source is null ? CrimewatchPersistence.CheckPlayer(world, catalog, pilot, victim, system, now) : null;
            var attributes = PilotFittingStore.ShipAttributes(world, catalog, victim, incursionTime: now);
            return new(
                target,
                contact.Position,
                contact.Velocity,
                catalog.RequireItem(victim.ActiveShip.TypeId).Radius ?? 0,
                attributes,
                victim,
                decision
            );
        }
        return null;
    }

    private bool ApplySalvo(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        WorldDrone row,
        DroneContact contact,
        FighterSalvo salvo,
        FighterAbilityTarget target,
        int system,
        long now,
        long end,
        SavedStructure? source
    )
    {
        double application = MissileRules.Application(
            salvo.Warhead,
            Math.Max(
                1,
                target.Attributes.GetValueOrDefault(DogmaAttributeId.SignatureRadius)
                    * (target.Companion?.Contact.MobilitySignatureMultiplier ?? 1)
            ),
            target.Velocity.Length
        );
        double resistance = salvo.TargetResistance is { } id
            ? target.Attributes.GetValueOrDefault(id, catalog.Read(CatalogData.Client.Dogmaattributes, (long)id)?.DefaultValue ?? 1)
            : 1;
        var damage = salvo.Warhead.Damage.Scale(contact.SquadronSize * application * resistance);
        return ApplyFighterAbilityDamage(
            world,
            catalog,
            pilot,
            row,
            contact,
            salvo.Warhead.Damage,
            damage,
            target,
            system,
            now,
            end,
            source
        );
    }

    private bool ApplyFighterAbilityDamage(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        WorldDrone row,
        DroneContact contact,
        DamageVector damagePerMember,
        DamageVector damage,
        FighterAbilityTarget target,
        int system,
        long now,
        long end,
        SavedStructure? source
    )
    {
        RecordFighterAggression(world, catalog, pilot, target, system, now, end, source);
        if (target.Companion is { } companion)
        {
            var hit = SmartbombStore.DamageDrone(world, companion.Row, companion.Contact, damage, now);
            return Report(hit.Applied, hit.Health);
        }
        if (target.Player is { } victim)
        {
            var hit = ApplyPilotDamage(
                world,
                catalog,
                pilot,
                victim,
                row,
                contact.Profile with
                {
                    Damage = damagePerMember,
                },
                target.Attributes,
                damage,
                now,
                sourceStructure: source
            );
            world.AfterCommit(() => damageEvents.Publish(hit.Damage));
            return Report(hit.Hit.Applied, hit.Hit.Health);
        }
        if (target.Npc is { } npc)
        {
            var hit = ApplyFighterNpcDamage(world, catalog, pilot, npc, target.Attributes, damage, now, contact.Profile.TypeId, source);
            return Report(hit.Applied, hit.Health);
        }
        var attacker = FighterAttacker(world, pilot, contact.Profile.TypeId, source);
        var structureHit = StructureCombatTargets.Apply(world, catalog, target.Structure!, damage, now, attacker);
        return Report(structureHit.Applied, structureHit.Health);

        bool Report(double applied, ShipHealth health)
        {
            if (source is not null)
            {
                double quality = damage.Total / (damagePerMember.Total * contact.SquadronSize);
                ReportStandupHit(
                    world,
                    source,
                    pilot.Id,
                    new(row.ItemId, contact.Profile.TypeId, target.Id, applied, damage, health, quality)
                );
            }
            return health.Remaining.Destroyed;
        }
    }

    private static void RecordFighterAggression(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        FighterAbilityTarget target,
        int system,
        long now,
        long end,
        SavedStructure? source
    )
    {
        if (source is not null)
        {
            StandupAggression(world, catalog, pilot, source, target.Id, target.Companion?.Owner ?? target.Player, target.Npc, now, end);
        }
        else if ((target.Companion?.Owner ?? target.Player) is { } victim)
        {
            CrimewatchPersistence.Player(world, catalog, pilot.Id, victim.Id, system, target.Decision!, now, end);
        }
        else if (target.Npc is not null)
        {
            CrimewatchPersistence.Npc(world, pilot.Id, system, end);
        }
        else
        {
            StructureCombatTargets.Aggress(world, catalog, pilot.Id, target.Structure!, now, end);
        }
    }
}
