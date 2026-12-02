using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Repair;
using Eden.World.Catalog;
using Eden.World.FactionWarfare;
using Eden.World.Runtime.Economy;

namespace Eden.World.Corporations;

internal static partial class ProjectContributions
{
    internal static void Record(WorldAction world, ProjectContribution contribution, long now)
    {
        if (contribution.Quantity > 0 && HasCandidates(world, contribution.CharacterId, contribution.Kind, now))
        {
            Dispatch(world, contribution, now);
        }
    }

    internal static void Record(WorldAction world, CatalogDbContext catalog, ProjectContribution contribution, long now)
    {
        if (contribution.Quantity > 0 && HasCandidates(world, contribution.CharacterId, contribution.Kind, now))
        {
            RecordEnriched(world, catalog, contribution, now);
        }
    }

    private static void RecordEnriched(WorldAction world, CatalogDbContext catalog, ProjectContribution contribution, long now)
    {
        if (contribution.TypeId > 0 && catalog.FittingType(contribution.TypeId) is { } type)
        {
            int shipClass =
                type.CategoryId == (int)InventoryCategory.Ship
                    ? (int)(catalog.Read(CatalogData.Client.Types, (long)type.Id)?.IsisGroupID ?? 0)
                    : 0;
            contribution = contribution with
            {
                GroupId = type.GroupId,
                CategoryId = type.CategoryId,
                ShipClassId = shipClass,
                IsCapsule = type.GroupId == FleetDefinitions.CapsuleGroup,
            };
        }
        if (contribution.SolarSystemId > 0 && catalog.FindSystem(contribution.SolarSystemId) is { } system)
        {
            contribution = contribution with { ConstellationId = system.ConstellationId, RegionId = system.RegionId };
        }
        Dispatch(world, contribution, now);
    }

    internal static void RecordPilotTarget(
        WorldAction world,
        CatalogDbContext catalog,
        ProjectContributionKind kind,
        long source,
        Pilot target,
        double quantity,
        int system,
        long now,
        bool isPvp = false
    )
    {
        if (source == target.Id || !double.IsFinite(quantity) || quantity <= 0 || !HasCandidates(world, source, kind, now))
        {
            return;
        }
        var faction = MilitiaEnlistmentStore.Effective(world, target);
        RecordEnriched(
            world,
            catalog,
            new(
                kind,
                source,
                (decimal)Math.Min(quantity, (double)ulong.MaxValue),
                TypeId: target.ActiveShip.TypeId,
                SolarSystemId: system,
                TargetId: target.ActiveShipId,
                TargetCharacterId: target.Id,
                TargetCorporationId: target.CorporationId,
                TargetAllianceId: world.Set<SavedAllianceMember>().Find(target.CorporationId)?.AllianceId ?? 0,
                TargetFactionId: (int?)faction ?? 0,
                IsPvp: isPvp
            ),
            now
        );
    }

    internal static void RecordRemoteRepair(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot source,
        Pilot target,
        RemoteRepairKind kind,
        double restored,
        long now
    )
    {
        if (kind is RemoteRepairKind.Shield or RemoteRepairKind.Armor)
        {
            RecordPilotTarget(
                world,
                catalog,
                kind == RemoteRepairKind.Armor ? ProjectContributionKind.RepairArmor : ProjectContributionKind.RepairShield,
                source.Id,
                target,
                restored,
                target.ActiveShip.Position?.SystemId ?? 0,
                now
            );
        }
    }

    internal static void RecordStructureDamage(
        WorldAction world,
        CatalogDbContext catalog,
        long? source,
        long structure,
        int type,
        int system,
        int corporation,
        double damage,
        long now
    )
    {
        const ProjectContributionKind kind = ProjectContributionKind.DamageStructure;
        if (source is not long pilotId || !double.IsFinite(damage) || damage <= 0 || !HasCandidates(world, pilotId, kind, now))
        {
            return;
        }
        RecordEnriched(
            world,
            catalog,
            new(
                kind,
                pilotId,
                (decimal)Math.Min(damage, (double)ulong.MaxValue),
                TypeId: type,
                SolarSystemId: system,
                TargetId: structure,
                TargetCorporationId: corporation,
                TargetAllianceId: world.Set<SavedAllianceMember>().Find(corporation)?.AllianceId ?? 0
            ),
            now
        );
    }

    private static bool HasCandidates(WorldAction world, long pilotId, ProjectContributionKind kind, long now)
    {
        if (world is not EconomyTransaction || pilotId <= 0 || world.Pilots.Find(pilotId) is not { AccountId: > 0 } pilot)
        {
            return false;
        }
        long key = SavedCorporationGoal.Key(pilot.CorporationId, kind);
        return (
                pilot.CorporationId >= CorporationRules.FirstCorporationId
                && world.Filter<SavedCorporationGoal>(goal => goal.ContributionKey == key).Any()
            )
            || kind != ProjectContributionKind.DeliverItem
                && world
                    .Filter<SavedFreelanceParticipation>(participant => participant.ContributionPilotId == pilotId)
                    .AsEnumerable()
                    .Any(participant =>
                        world.Set<SavedFreelanceProject>().Find(participant.ProjectId) is { Deadline: long until } job
                        && until > now
                        && job.Kind == kind
                    );
    }

    private static void Dispatch(WorldAction world, ProjectContribution contribution, long now)
    {
        RecordCorporationGoals(world, contribution, now);
        RecordFreelanceJobs(world, contribution, now);
    }

    static partial void RecordCorporationGoals(WorldAction world, ProjectContribution contribution, long now);

    static partial void RecordFreelanceJobs(WorldAction world, ProjectContribution contribution, long now);
}
