using Eden.Data.World.Industry;
using Eden.Data.World.Structures;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore
{
    private void SetAssemblyOnline(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        SavedStarbaseAssembly array,
        bool online,
        long now
    )
    {
        pilot = ActualAttachedPilot(pilot);
        var profile = AssemblyProfile(catalog);
        var tower = RequireAssemblyTower(world, pilot, array, profile, StarbaseTowerRules.InteractionRange);
        var policy = AccessPolicy(world, tower.Id);
        RequireTowerOperation(world, pilot, tower, online ? policy.Online : policy.Offline);
        RequireDeploymentShip(world, catalog, pilot, now);
        if (array.State == StarbasePositionState.Unanchored || array.State == StarbasePositionState.Anchored && array.EndsAt > now)
        {
            throw new InvalidDataException("Finish anchoring the array before changing its power state.");
        }
        if (!online)
        {
            AssemblyOffline(world, array, now);
            return;
        }
        if (!TowerEnergized(tower, now))
        {
            throw new InvalidDataException("The parent control tower must be fully online to power the assembly array.");
        }
        if (array.State is StarbasePositionState.Online or StarbasePositionState.Onlining)
        {
            return;
        }
        EnsureAttachmentPower(world, catalog, tower, profile.Cpu, profile.Power);
        PilotSkillReader.CheckRequirements(world, catalog, pilot.Pilot.Id, StarbaseAssemblyRules.AmmunitionArray);
        long deadline = checked(now + profile.Online);
        array.State = StarbasePositionState.Onlining;
        array.StartedAt = now;
        array.EndsAt = deadline;
        ScheduleAssemblyTransition(world, deadline);
    }

    private void ScheduleAssemblyTransition(WorldAction world, long deadline) =>
        world.AfterCommit(() => Volatile.Write(ref _nextFuelDeadline, Math.Min(Volatile.Read(ref _nextFuelDeadline), deadline)));

    private static void EnsureAttachmentPower(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStarbaseTower tower,
        double cpu,
        double power
    )
    {
        var batteries = world
            .Filter<SavedStarbaseBattery>(row => row.TowerId == tower.Id)
            .AsEnumerable()
            .Where(row => row.State is StarbasePositionState.Online or StarbasePositionState.Onlining)
            .Select(row => catalog.Definition(s_battery, row.TypeId))
            .ToArray();
        int arrays = world
            .Filter<SavedStarbaseAssembly>(row => row.TowerId == tower.Id)
            .AsEnumerable()
            .Count(row => row.State is StarbasePositionState.Online or StarbasePositionState.Onlining);
        if (arrays != 0)
        {
            var profile = AssemblyProfile(catalog);
            cpu += arrays * profile.Cpu;
            power += arrays * profile.Power;
        }
        var output = PilotFittingStore.ReadAttributes(catalog, tower.TypeId);
        if (
            batteries.Sum(row => row.Cpu) + cpu > output.GetValueOrDefault(DogmaAttributeId.CpuOutput)
            || batteries.Sum(row => row.Power) + power > output.GetValueOrDefault(DogmaAttributeId.PowerOutput)
        )
        {
            throw new InvalidDataException("The control tower has insufficient CPU or power grid for this attachment.");
        }
    }

    private static IEnumerable<SavedStarbaseAssembly> DueAssemblies(WorldAction world, long now) =>
        world.Filter<SavedStarbaseAssembly>(row => row.State != StarbasePositionState.Unanchored && row.EndsAt <= now);

    private static void CompleteAssemblyTransition(WorldAction world, SavedStarbaseAssembly array, long now)
    {
        if (array.State == StarbasePositionState.Anchored)
        {
            array.StartedAt = array.EndsAt = null;
        }
        else
        {
            CompleteAssemblyOnline(world, array, now);
        }
    }

    private static void CompleteAssemblyOnline(WorldAction world, SavedStarbaseAssembly array, long now)
    {
        if (array.State == StarbasePositionState.Onlining && array.EndsAt is long deadline && deadline <= now)
        {
            array.State = StarbasePositionState.Online;
            array.StartedAt = array.EndsAt = null;
            StructureIndustry.SetJobAvailability(world, AssemblyJobs(world, array.Id), available: true, deadline);
        }
    }

    private static void AssemblyOffline(WorldAction world, SavedStarbaseAssembly array, long now)
    {
        CompleteAssemblyOnline(world, array, now);
        array.State = StarbasePositionState.Anchored;
        array.StartedAt = array.EndsAt = null;
        StructureIndustry.SetJobAvailability(world, AssemblyJobs(world, array.Id), available: false, now);
    }

    private static IEnumerable<IndustryJob> AssemblyJobs(WorldAction world, long id) =>
        world.Filter<IndustryJob>(job => job.StationId == id && job.Status == IndustryJobStatus.Installed);

    internal static bool AssemblyOnline(WorldAction world, SavedStarbaseAssembly array, long now) =>
        array.RetiredAt is null
        && array.State == StarbasePositionState.Online
        && world.Set<SavedStarbaseTower>().Find(array.TowerId) is { } tower
        && TowerEnergized(tower, now);

    private static void AddAssemblyContacts(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long now,
        List<StaticSpaceObject> contacts,
        ref long next
    )
    {
        foreach (
            var array in world.Filter<SavedStarbaseAssembly>(row => row.SystemId == system && row.RetiredAt == null).OrderBy(row => row.Id)
        )
        {
            var profile = AssemblyProfile(catalog);
            bool transitioning = array.EndsAt > now;
            long delay = 0;
            if (transitioning && array.StartedAt is long start && array.EndsAt is long end)
            {
                delay = (end - start) / TimeSpan.TicksPerMillisecond;
                next = Math.Min(next, end);
            }
            contacts.Add(
                new(
                    array.Id,
                    StarbaseAssemblyRules.AmmunitionArray,
                    StarbaseAssemblyRules.Group,
                    (int)InventoryCategory.Starbase,
                    array.CorporationId,
                    Position(array),
                    profile.Radius
                )
                {
                    Name = catalog.RequireItem(StarbaseAssemblyRules.AmmunitionArray).Name,
                    Solid = array.State != StarbasePositionState.Unanchored || transitioning,
                    StarbaseTower = new(
                        array.State,
                        transitioning ? array.StartedAt : null,
                        delay,
                        profile.Mass,
                        ControlTowerId: array.State != StarbasePositionState.Unanchored ? array.TowerId : null
                    ),
                }
            );
        }
    }
}
