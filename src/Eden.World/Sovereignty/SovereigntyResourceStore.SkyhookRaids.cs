using System.Text.Json;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Sovereignty;

internal sealed partial class SovereigntyResourceStore
{
    public bool IsSkyhook(long id) =>
        LiveWorld.Find(database.Path)?.Economy.Inspect(world => world.Set<SavedSovereigntySkyhook>().Find(id) is not null) == true;

    public bool IsSkyhookSilo(long pilotId, long id) =>
        LiveWorld.Find(database.Path)?.Economy.Inspect(world => SkyhookRaids.Find(world, id) is not null, new(pilots: [pilotId])) == true;

    public IReadOnlyList<SovereigntySkyhook> TheftVulnerableSkyhooks(int? systemId = null)
    {
        using var action = Resident.Economy.Begin(TransactionParticipants.None);
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        SovereigntyResourcePersistence.Advance(action, catalog, now);
        var hooks = systemId is int system
            ? action.Filter<SavedSovereigntySkyhook>(row => row.SystemId == system)
            : action.Set<SavedSovereigntySkyhook>();
        var result = hooks
            .AsEnumerable()
            .Where(row => row.SiloId.HasValue && row.Active && row.TheftStartsAt <= now + SkyhookRaidRules.DiscoveryLead)
            .Where(row =>
                action.Set<SavedStructure>().Find(row.Id) is { State: not StructureState.Destroyed and not StructureState.Unanchored }
            )
            .OrderBy(row => row.Id)
            .Select(row => SkyhookView(action, catalog, row, now))
            .ToArray();
        action.Commit();
        return result;
    }

    public void LinkSkyhookSilo(long pilotId, long shipId, long siloId, bool quick)
    {
        using var action = Resident.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var hook = SkyhookRaids.Find(action, siloId) ?? throw new InvalidDataException("Choose an existing Orbital Skyhook reagent silo.");
        var pilot = action.Pilots.Find(pilotId);
        if (pilot?.ActiveShipId != shipId)
        {
            throw new InvalidDataException("Use your active ship to link to the silo.");
        }
        SovereigntyResourcePersistence.Advance(action, catalog, now);
        bool friendly = CanCollectSkyhookReagents(action, pilotId, hook);
        if (quick && !friendly)
        {
            throw new UnauthorizedAccessException("Quick linking requires access to the secured bay.");
        }
        SkyhookRaids.Start(action, catalog, hook, pilot, friendly, now);
        action.Commit();
    }

    private static bool CanCollectSkyhookReagents(WorldAction world, long pilotId, SavedSovereigntySkyhook hook)
    {
        try
        {
            RequireSkyhookCollection(world, pilotId, hook);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public SovereigntySkyhookSettings SkyhookSettings(long pilotId, long id) =>
        Resident.Economy.Inspect(
            world =>
            {
                var hook = RequireSkyhook(world, pilotId, id, manage: true);
                return new SovereigntySkyhookSettings(
                    ReadSkyhookOrbitalSettings(hook, world.Set<SavedStructure>().Find(id)!),
                    hook.CollectionAccessGroupId
                );
            },
            new(pilots: [pilotId])
        );

    public void ConfigureSkyhook(long pilotId, long id, SovereigntySkyhookSettings settings)
    {
        settings.Orbital.Validate();
        using var action = Resident.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var hook = RequireSkyhook(action, pilotId, id, manage: true);
        var structure = action.Set<SavedStructure>().Find(id)!;
        RequireManagedAccessGroup(action, pilotId, settings.AccessGroupId);
        SovereigntyResourcePersistence.Advance(action, catalog, now);
        structure.ReinforceHour = settings.Orbital.ReinforceHour;
        hook.OrbitalPolicy = JsonSerializer.Serialize(settings.Orbital);
        hook.CollectionAccessGroupId = settings.AccessGroupId;
        action.Commit();
    }

    internal static PlanetaryOfficeSettings ReadSkyhookOrbitalSettings(SavedSovereigntySkyhook hook, SavedStructure structure)
    {
        var policy =
            hook.OrbitalPolicy.Length == 0
                ? PlanetaryOfficeSettings.Default
                : JsonSerializer.Deserialize<PlanetaryOfficeSettings>(hook.OrbitalPolicy)
                    ?? throw new InvalidDataException("Invalid saved Skyhook orbital policy.");
        return policy with { ReinforceHour = structure.ReinforceHour };
    }

    internal static void TransferSkyhook(
        WorldAction world,
        SavedSovereigntySkyhook hook,
        SavedStructure structure,
        int corporation,
        long? accessGroupId
    )
    {
        var selected = world.Set<SavedStructureReinforcementDefault>().Find(corporation);
        hook.CorporationId = corporation;
        hook.CollectionAccessGroupId = accessGroupId;
        structure.CorporationId = corporation;
        structure.ReinforceWeekday = 0;
        structure.ReinforceHour = selected?.Hour ?? SkyhookRaidRules.DefaultReinforceHour;
        structure.NextReinforceWeekday = null;
        structure.NextReinforceHour = null;
        structure.NextReinforceApply = null;
        SkyhookRaids.Cancel(hook);
    }
}
