using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Planetary;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Corporations;
using Eden.World.Planetary;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;

namespace Eden.World.Structures;

internal sealed record StructureCombatTarget(
    long Id,
    int SystemId,
    int TypeId,
    SpacePosition Position,
    SavedStructure? Structure,
    SavedPlanetaryOffice? Office,
    SavedSovereigntySkyhook? Silo = null
)
{
    internal bool Destroyed => Structure?.State == StructureState.Destroyed || Office?.Stage == PlanetaryOfficeStage.Destroyed;
}

internal static class StructureCombatTargets
{
    internal static int? System(WorldAction world, long id) =>
        PlanetaryOfficeCombat.Find(world, id)?.SystemId ?? world.Structure(id)?.SystemId ?? SkyhookRaids.Find(world, id)?.SystemId;

    internal static StructureCombatTarget? Find(WorldAction world, CatalogDbContext catalog, long id, long now)
    {
        if (world is not EconomyTransaction)
        {
            return null;
        }
        if (PlanetaryOfficeCombat.Find(world, id) is { } office)
        {
            int type = PlanetaryOrbitStore.OfficeType(office, now);
            return type == 0 ? null : new(id, office.SystemId, type, new(office.X, office.Y, office.Z), null, office);
        }
        if (
            SkyhookRaids.Find(world, id) is { } silo
            && world.Set<SavedStructure>().Find(silo.Id) is { State: not StructureState.Destroyed } parent
        )
        {
            return new(
                id,
                silo.SystemId,
                Eden.Gameplay.Sovereignty.SkyhookRaidRules.SiloTypeId,
                SkyhookRaids.SiloPosition(catalog, parent),
                parent,
                null,
                silo
            );
        }
        return world.Structure(id) is not null && world.Set<SavedStructure>().Find(id) is { } structure
            ? new(id, structure.SystemId, structure.TypeId, Position(structure), structure, null)
            : null;
    }

    internal static void Check(WorldAction world, CatalogDbContext catalog, StructureCombatTarget target, long now, long? attacker = null)
    {
        if (target.Silo is { } silo)
        {
            SkyhookRaids.Advance(world, catalog, silo, now);
            if (!SkyhookRaids.Available(silo, target.Structure!, now))
            {
                throw new InvalidDataException("The reagent silo is outside its theft vulnerability window.");
            }
            return;
        }
        if (target.Office is { } office)
        {
            StructureMissileSettlement.Advance(world, catalog, office.SystemId, now);
            PlanetaryOfficeCombat.Check(world, catalog, office, attacker, now);
            return;
        }
        Check(world, catalog, target.Structure!, now, attacker);
    }

    internal static void Check(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long now, long? attacker = null)
    {
        if (world is not EconomyTransaction)
        {
            throw new InvalidOperationException("Structure combat requires the resident world.");
        }
        StructureMissileSettlement.Advance(world, catalog, structure.SystemId, now);
        StructureBattlePersistence.Advance(world, catalog, structure, now);
        var context = StructureBattlePersistence.Context(world, catalog, structure, now);
        var battle = StructureCombatRules.Advance(context, StructureBattlePersistence.Read(world, catalog, structure), now);
        var pilot = attacker is long id ? world.Pilots.Find(id) : null;
        bool retaliation = pilot is not null && Hostile(world, structure.Id, pilot.ActiveShipId, now);
        bool warTarget =
            pilot is not null
            && context.Security >= StructureRules.HighSecurityBoundary
            && CorporationWarStore.HasActiveWar(world, pilot.CorporationId, structure.CorporationId, now);
        StructureCombatRules.CheckAttack(context.Structure, context.Security, battle, now, retaliation, warTarget);
    }

    internal static bool Available(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long now) =>
        StructureCombatRules.VulnerableAt(
            StructureCombatRules.Advance(
                StructureBattlePersistence.Context(world, catalog, structure, now),
                StructureBattlePersistence.Read(world, catalog, structure),
                now
            ),
            now
        );

    internal static bool Available(WorldAction world, CatalogDbContext catalog, StructureCombatTarget target, long now) =>
        target.Silo is { } silo ? SkyhookRaids.Available(silo, target.Structure!, now)
        : target.Office is { } office ? PlanetaryOfficeCombat.Available(office, now)
        : Available(world, catalog, target.Structure!, now);

    internal static SpacePosition Position(SavedStructure structure) => new(structure.X, structure.Y, structure.Z);

    internal static void Aggress(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        StructureCombatTarget target,
        long now,
        long end
    )
    {
        if (target.Office is { } office)
        {
            PlanetaryOfficeCombat.Aggress(world, catalog, office, pilotId, now, end);
            return;
        }
        Aggress(world, pilotId, target.Id, target.SystemId, now, end);
    }

    internal static void Aggress(WorldAction world, long pilotId, long structureId, int system, long now, long end)
    {
        Record(world, world.Pilots.Find(pilotId)!.ActiveShipId, structureId, now, end);
        MarkPvp(world, pilotId, system, now, end, attacking: true);
    }

    internal static void MarkPvp(WorldAction world, long pilotId, int system, long now, long end, bool attacking = false)
    {
        var timer = CrimewatchPersistence.State(world, pilotId);
        timer.SystemId = system;
        timer.Apply(CrimewatchRules.Player(timer.Timers(), end, CrimewatchFlag.None, attacking, now));
    }

    internal static bool Hostile(WorldAction world, long source, long target, long now) =>
        world.Set<SavedPilotHostility>().Find(source, target)?.ExpiresAt > now;

    internal static void Record(WorldAction world, long source, long target, long now, long end)
    {
        var row =
            world.Set<SavedPilotHostility>().Find(source, target)
            ?? world.Add(new SavedPilotHostility { SourceShipId = source, TargetShipId = target }).Entity;
        row.LastAttackAt = Math.Max(row.LastAttackAt, now);
        row.ExpiresAt = Math.Max(row.ExpiresAt, checked(end + CrimewatchRules.PvpDuration.Ticks));
    }

    internal static CombatDamageSettlement Apply(
        WorldAction world,
        CatalogDbContext catalog,
        StructureCombatTarget target,
        DamageVector damage,
        long now,
        CombatParty attacker
    )
    {
        if (target.Silo is { } silo)
        {
            var hit = SkyhookRaids.Damage(catalog, silo, target.Structure!, damage, now);
            RecordSkyhookDamage(world, attacker, target.Id, hit.Applied, now);
            return hit;
        }
        return target.Office is { } office
            ? PlanetaryOfficeCombat.Apply(world, catalog, office, damage, now, attacker)
            : Apply(world, catalog, target.Structure!, damage, now, attacker);
    }

    internal static CombatDamageSettlement Apply(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        DamageVector damage,
        long now,
        CombatParty attacker
    )
    {
        var defense = StructureBattlePersistence.Profile(world, catalog, structure).Defense;
        var originalState = structure.State;
        var hit = StructureBattlePersistence.Apply(world, catalog, structure, damage, now);
        if (world.Set<SavedSovereigntySkyhook>().Find(structure.Id) is { } skyhook)
        {
            RecordSkyhookDamage(world, attacker, structure.Id, hit.Applied, now);
            SkyhookRaids.OnParentHit(world, catalog, skyhook, structure, originalState, hit, attacker, now);
        }
        ProjectContributions.RecordStructureDamage(
            world,
            catalog,
            attacker.CharacterId,
            structure.Id,
            structure.TypeId,
            structure.SystemId,
            structure.CorporationId,
            hit.Applied,
            now
        );
        bool destroyed = hit.Battle.State == StructureState.Destroyed;
        if (hit.Applied > 0 && CorporationWarStore.ParticipatesInActiveWar(world, structure.CorporationId, now))
        {
            PilotInteractionHistoryStore.Damage(world, structure.Id, attacker, hit.Applied);
        }
        if (destroyed)
        {
            var attackers = PilotInteractionHistoryStore.DamageContributions(world, structure.Id).ToArray();
            int victim = CorporationWarStore.Organization(world, structure.CorporationId);
            CombatParty loss = new(
                structure.Id,
                null,
                structure.CorporationId,
                null,
                structure.TypeId,
                null,
                null,
                attackers.Sum(row => row.Damage),
                victim != structure.CorporationId ? victim : null
            );
            var final = attackers.FirstOrDefault(row => row.EntityId == attacker.EntityId) ?? attacker with { Damage = hit.Applied };
            ShipCombatReport report = new(
                0,
                0,
                now,
                structure.SystemId,
                loss,
                final,
                attackers.Where(row => row.EntityId != final.EntityId).ToArray(),
                []
            );
            var war = CorporationWarStore.WarForLoss(world, catalog, report);
            List<CombatLostItem>? items = war is null ? null : [];
            StructureDeparture.Settle(world, catalog, structure, now, destroyed: true, warReportItems: items);
            if (war is not null)
            {
                long id = world.Next("WorldCombatReport");
                CorporationWarReportStore.Save(world, catalog, report with { Id = id, Items = items! }, war);
            }
            ClearContributions(world, structure.Id);
        }
        return new(new(structure.Id, defense, hit.Battle.Health), hit.Applied, destroyed, null);
    }

    internal static void ClearContributions(WorldAction world, long structureId) =>
        world.RemoveRange(world.Filter<SavedCombatDamage>(row => row.VictimId == structureId));

    private static void RecordSkyhookDamage(WorldAction world, CombatParty attacker, long targetId, double applied, long now)
    {
        if (
            applied > 0
            && attacker.CharacterId is long pilot
            && world.Ships.Find(attacker.EntityId) is { } source
            && source.OwnerId == pilot
        )
        {
            Record(world, source.Id, targetId, now, now);
        }
    }
}
