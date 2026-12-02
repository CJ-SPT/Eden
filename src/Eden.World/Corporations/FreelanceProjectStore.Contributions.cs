using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Corporations;

internal sealed partial class FreelanceProjectStore
{
    public Guid Deliver(CorporationGoalOwner owner, FreelanceDelivery delivery)
    {
        using var world = Economy.Begin(new(pilots: [owner.PilotId]));
        var actor = Actor(world, owner);
        var row = Find(world, delivery.ProjectId);
        long now = Now;
        var project = RequireActive(row, now);
        if (project.Draft.Kind != ProjectContributionKind.DeliverItem)
        {
            throw new FreelanceProjectException(FreelanceFailure.ProjectState);
        }
        var participant = Participant(world, row, actor.Id);
        if (participant?.State != FreelanceParticipationState.Committed)
        {
            throw new FreelanceProjectException(FreelanceFailure.ParticipationState);
        }

        var office = world
            .Filter<SavedCorporationOffice>(candidate =>
                candidate.CorporationId == project.CorporationId && candidate.StationId == delivery.LocationId
            )
            .SingleOrDefault();
        if (office is null || !UpwellOfficeBillingStore.IsActive(world, office, now))
        {
            throw new FreelanceProjectException(FreelanceFailure.DeliveryLocation);
        }
        if (!FullPower(world, delivery.LocationId, now))
        {
            throw new FreelanceProjectException(FreelanceFailure.DeliveryLocationPower);
        }
        var ship = world.Ships.Find(actor.ActiveShipId);
        if (ship is null || ship.Position is not null || ship.DockedLocationId != delivery.LocationId)
        {
            throw new FreelanceProjectException(FreelanceFailure.NotDocked);
        }
        if (!CanDeliverFrom(world, actor, delivery))
        {
            throw new FreelanceProjectException(FreelanceFailure.InvalidItemLocation);
        }
        var item = world.Set<OwnedItem>().Find(delivery.ItemId);
        if (item is null || item.LocationId != delivery.SourceId || item.FlagId != delivery.FlagId)
        {
            throw new FreelanceProjectException(FreelanceFailure.ItemMissing);
        }
        if (item.OwnerId != actor.Id)
        {
            throw new FreelanceProjectException(FreelanceFailure.ItemOwner);
        }
        if (
            item.Singleton
            || item.Online
            || PilotIndustryStore.IsInstalled(world, item.Id)
            || world.ContainedInventoryIds(item.Id).Count != 0
        )
        {
            throw new FreelanceProjectException(FreelanceFailure.InvalidItemLocation);
        }
        var catalog = database.Catalog;
        var type = catalog.Items.GetValueOrDefault(item.TypeId);
        if (type is null)
        {
            throw new FreelanceProjectException(FreelanceFailure.ItemType);
        }
        var contribution = new ProjectContribution(
            ProjectContributionKind.DeliverItem,
            actor.Id,
            delivery.Quantity,
            item.TypeId,
            type.GroupId,
            type.CategoryId,
            office.SystemId,
            delivery.LocationId,
            ProjectId: project.Id,
            OfficeId: office.Id
        );
        if (!Matches(project, contribution))
        {
            throw new FreelanceProjectException(FreelanceFailure.ItemType);
        }
        ulong maximum = Math.Min((ulong)item.Quantity, FreelanceProjectRules.Remaining(project, participant.Snapshot()));
        if (delivery.Quantity == 0 || delivery.Quantity > maximum)
        {
            throw new FreelanceProjectException(FreelanceFailure.Quantity, maximumQuantity: (uint)Math.Min(uint.MaxValue, maximum));
        }
        int quantity = checked((int)delivery.Quantity);
        using CatalogDbContext connection = new(database.CatalogPath);
        InventoryItem previous = PilotInventoryStore.Read(connection, item);
        var recipient = item;
        if (quantity < item.Quantity)
        {
            item.Quantity -= quantity;
            recipient = world
                .Add(
                    new OwnedItem
                    {
                        Id = world.NextItemId(),
                        TypeId = item.TypeId,
                        Quantity = quantity,
                        Singleton = item.Singleton,
                        MaterialEfficiency = item.MaterialEfficiency,
                        TimeEfficiency = item.TimeEfficiency,
                        BlueprintRuns = item.BlueprintRuns,
                        CrystalDamage = item.CrystalDamage,
                        VolumeOverride = item.VolumeOverride,
                    }
                )
                .Entity;
        }
        recipient.OwnerId = project.CorporationId;
        recipient.LocationId = office.StationId;
        recipient.FlagId = CorporationStorageRules.CapsuleerDeliveriesFlag;
        CorporationStorageStore.NotifyCapsuleerDeliveries(
            world,
            actor.Id,
            project.CorporationId,
            [new(PilotInventoryStore.Read(connection, recipient), null)]
        );
        if (world.InventoryEvents is { } inventory)
        {
            var transferred = PilotInventoryStore.Read(connection, item);
            world.AfterCommit(() => inventory.Publish(actor.Id, [new(transferred, previous)]));
        }
        Apply(world, row, project, participant, quantity, now);
        Guid id = Guid.NewGuid();
        world.Add(
            new SavedFreelanceDelivery
            {
                Id = world.Next(FreelanceProjectSchema.Deliveries),
                PilotId = actor.Id,
                Token = id.ToString("N"),
                Quantity = delivery.Quantity,
            }
        );
        world.Commit();
        return id;
    }

    public uint DeliveryStatus(CorporationGoalOwner owner, Guid deliveryId) =>
        Economy.Inspect(world =>
        {
            _ = Actor(world, owner);
            string token = deliveryId.ToString("N");
            var row = world.Filter<SavedFreelanceDelivery>(row => row.Token == token && row.PilotId == owner.PilotId).SingleOrDefault();
            return row?.Quantity ?? throw new KeyNotFoundException("Freelance delivery not found.");
        });

    private static bool FullPower(WorldAction world, long location, long now)
    {
        var structure = world.Set<SavedStructure>().Find(location);
        if (structure is null)
        {
            return true;
        }
        bool online = world.Filter<SavedStructureService>(service => service.StructureId == location && service.Online).Any();
        return StructureRules.Upkeep(structure.LowPowerAt, online, now, structure.TypeId, structure.AbandonAt)
            == StructureUpkeepState.FullPower;
    }

    private static bool CanDeliverFrom(WorldAction world, Eden.Data.World.Characters.Pilot actor, FreelanceDelivery delivery)
    {
        // Build 3662168 jobboard/client/ui/dropbox and inventorycommon.const delivery flags.
        var flag = (InventoryFlag)delivery.FlagId;
        if (delivery.SourceId == delivery.LocationId)
        {
            return flag is InventoryFlag.Hangar or InventoryFlag.ShipMaintenanceBay or InventoryFlag.StructureDeliveries;
        }
        if (flag is InventoryFlag.None or InventoryFlag.Unlocked)
        {
            var container = world.Set<OwnedItem>().Find(delivery.SourceId);
            return container is { Singleton: true }
                && container.OwnerId == actor.Id
                && PilotInventoryStore.AccessibleItems(world, actor, container.LocationId, container.FlagId);
        }
        return flag
                is InventoryFlag.Cargo
                    or InventoryFlag.ShipMaintenanceBay
                    or InventoryFlag.FuelBay
                    or InventoryFlag.GeneralMiningHold
                    or InventoryFlag.MineralHold
                    or InventoryFlag.AmmoHold
                    or InventoryFlag.CommandCenterHold
                    or InventoryFlag.PlanetaryCommoditiesHold
                    or InventoryFlag.AsteroidHold
                    or InventoryFlag.GasHold
                    or InventoryFlag.IceHold
                    or InventoryFlag.QuafeBay
                    or InventoryFlag.FleetHangar
                    or InventoryFlag.CorpseBay
                    or InventoryFlag.BoosterHold
                    or InventoryFlag.SubsystemHold
                    or InventoryFlag.MobileDepotHold
                    or InventoryFlag.InfrastructureHold
                    or InventoryFlag.ExpeditionHold
            && PilotInventoryStore.InventoryShip(world, actor, delivery.SourceId) is not null;
    }

    internal static void Contribute(WorldAction world, ProjectContribution contribution, long now)
    {
        // An explicit delivery credits only the job whose office took custody.
        if (contribution.Kind == ProjectContributionKind.DeliverItem)
        {
            return;
        }

        foreach (
            var participant in world
                .Filter<SavedFreelanceParticipation>(row => row.ContributionPilotId == contribution.CharacterId)
                .AsEnumerable()
        )
        {
            var row = world.Set<SavedFreelanceProject>().Find(participant.ProjectId);
            if (row is null || row.Kind != contribution.Kind || row.Deadline <= now || row.Deadline is null)
            {
                continue;
            }
            var project = row.Snapshot();
            if ((contribution.ProjectId != Guid.Empty && contribution.ProjectId != project.Id) || !Matches(project, contribution))
            {
                continue;
            }
            Apply(world, row, project, participant, contribution.Quantity, now);
        }
    }

    private static void Apply(
        WorldAction world,
        SavedFreelanceProject row,
        FreelanceProject project,
        SavedFreelanceParticipation participant,
        decimal amount,
        long now
    )
    {
        ulong remaining = FreelanceProjectRules.Remaining(project, participant.Snapshot());
        decimal scaled = amount * project.Draft.Multiplier + participant.FractionalProgress;
        if (scaled <= 0 || remaining == 0)
        {
            return;
        }
        ulong progress = (ulong)Math.Min(decimal.Floor(scaled), remaining);
        participant.FractionalProgress = scaled < remaining ? scaled - progress : 0;
        if (progress == 0)
        {
            return;
        }
        if (participant.Progress == 0)
        {
            project = project with { Contributors = project.Contributors + 1 };
        }
        participant.Progress += progress;
        if (project.Draft.PayoutCents == 0)
        {
            participant.Redeemed = participant.Progress;
        }
        project = project with { Progress = project.Progress + progress };
        Publish(world, row, project, FreelanceProjectChangeKind.Progressed, now, participant.Snapshot());
        Publish(world, row, project, FreelanceProjectChangeKind.ParticipantContributed, now, participant.Snapshot());
        if (project.Progress == project.Draft.Target)
        {
            _ = Finish(world, row, project, FreelanceProjectState.Completed, now, participant.PilotId);
        }
        else
        {
            row.Write(project);
        }
    }

    private static bool Matches(FreelanceProject project, ProjectContribution contribution) =>
        (
            contribution.Kind != ProjectContributionKind.ShipInsurance
            || (!contribution.IsCapsule || project.Draft.CoverImplants) && (!project.Draft.RequireCapsuleer || contribution.IsPvp)
        ) && project.Draft.Filters.All(filter => filter.Options.Any(option => Matches(option, contribution)));

    private static bool Matches(FreelanceSelector selector, ProjectContribution contribution) =>
        selector.Id
        == (
            selector.Kind switch
            {
                FreelanceMatchKind.SolarSystem => contribution.SolarSystemId,
                FreelanceMatchKind.Constellation => contribution.ConstellationId,
                FreelanceMatchKind.Region => contribution.RegionId,
                FreelanceMatchKind.Type => contribution.TypeId,
                FreelanceMatchKind.Group => contribution.GroupId,
                FreelanceMatchKind.ShipClass => contribution.ShipClassId,
                FreelanceMatchKind.Character => contribution.TargetCharacterId,
                FreelanceMatchKind.Corporation => contribution.TargetCorporationId,
                FreelanceMatchKind.Alliance => contribution.TargetAllianceId,
                FreelanceMatchKind.Faction => contribution.TargetFactionId,
                FreelanceMatchKind.Archetype => contribution.VariantId,
                FreelanceMatchKind.DeliveryLocation => contribution.LocationId,
                _ => 0,
            }
        );
}

internal static partial class ProjectContributions
{
    static partial void RecordFreelanceJobs(WorldAction world, ProjectContribution contribution, long now) =>
        FreelanceProjectStore.Contribute(world, contribution, now);
}
