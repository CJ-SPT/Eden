using System.Collections.Frozen;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Data.World.Mining;
using Eden.Gameplay.Exploration;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Exploration;

internal sealed partial class CombatAnomalyStore
{
    private const int AgencyActivityVersion = -2;
    private const long FirstAgencyDeposit = 8_770_000_000_000;
    private const long AgencyDepositLimit = 8_780_000_000_000;
    private const int HeistIceUnits = 12;

    private sealed record AgencySnapshot(
        LiveWorld World,
        long Version,
        long Catalog,
        FrozenDictionary<int, IReadOnlyList<CombatAnomaly>> Systems,
        FrozenDictionary<AgencyActivityKind, IReadOnlyList<AnomalySystemSites>> Providers
    );

    private volatile AgencySnapshot? _agencySnapshot;
    private LiveWorld? _agencyScheduleWorld;
    private long _agencyScheduleVersion = -1;
    private long _agencyScheduleCatalog = -1;
    private long _agencyScheduleDue;

    IReadOnlyList<AnomalySystemSites> IAgencyActivities.Directory(AgencyActivityKind kind) =>
        LiveWorld.Execute(
            database.Path,
            () =>
            {
                using var ownership = LiveWorld.Find(database.Path)?.EnterShared("Agency activity directory", TransactionParticipants.None);
                return AgencySites()?.Providers.GetValueOrDefault(kind) ?? [];
            },
            "Agency activity directory"
        );

    void IAgencyActivitySimulation.Advance(long now) =>
        LiveWorld.Execute(database.Path, () => AdvanceAgencyActivities(now), "Agency activity maintenance");

    private void AdvanceAgencyActivities(long now)
    {
        if (!database.Settings.NpcPopulation.Pirates || LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }
        using var ownership = live.EnterShared("Agency activity maintenance", TransactionParticipants.None);
        long version = Version(AgencyActivityVersion);
        long generation = database.Catalog.Identity.Generation;
        if (
            _agencyScheduleWorld == live
            && _agencyScheduleVersion == version
            && _agencyScheduleCatalog == generation
            && now < _agencyScheduleDue
        )
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var placements = AgencyActivityCatalog.Read(catalog).Placements;
        var latest = live.Economy.Inspect(world => AgencyHeads(world, placements));
        var due = placements.Where(place => latest.GetValueOrDefault(place.SystemId) is not { } site || site.ReplaceAt <= now).ToArray();
        if (due.Length != 0)
        {
            using var action = live.Economy.Begin(new(systems: due.Select(place => place.SystemId)));
            long nextId = NextSiteId(action);
            foreach (var place in due)
            {
                var site = new WorldCombatAnomaly
                {
                    Id = nextId++,
                    SystemId = place.SystemId,
                    Slot = (int)place.Profile.Slot,
                    DungeonId = place.Profile.Encounter.DungeonId,
                    DefinitionVersion = AnomalyEncounterRules.CurrentDefinitionVersion,
                    X = place.Position.X,
                    Y = place.Position.Y,
                    Z = place.Position.Z,
                };
                action.Add(site);
                latest[place.SystemId] = site;
            }
            Invalidate(action, AgencyActivityVersion);
            action.Commit();
        }
        _agencyScheduleWorld = live;
        _agencyScheduleVersion = Version(AgencyActivityVersion);
        _agencyScheduleCatalog = generation;
        _agencyScheduleDue = latest.Values.Select(site => site.ReplaceAt ?? long.MaxValue).DefaultIfEmpty(long.MaxValue).Min();
    }

    private AgencySnapshot? AgencySites()
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        long version = Version(AgencyActivityVersion);
        long generation = database.Catalog.Identity.Generation;
        bool canCache = !live.HasOpenSqlTransaction && !(live.Economy.HasActiveAction && live.HasPersistenceOwnership);
        if (
            canCache
            && _agencySnapshot is { } snapshot
            && snapshot.World == live
            && snapshot.Version == version
            && snapshot.Catalog == generation
        )
        {
            return snapshot;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var definitions = AgencyActivityCatalog.Read(catalog);
        var systems = live.Economy.Inspect(world =>
            AgencyHeads(world, definitions.Placements)
                .Values.Where(site => site.CompletedAt is null && definitions.Profiles.ContainsKey(site.DungeonId))
                .OrderBy(site => site.SystemId)
                .Select(site =>
                {
                    var profile = definitions.Profiles[site.DungeonId];
                    return (profile.Slot, Entry: new AnomalySystemSites(site.SystemId, [AgencyContact(site, profile)]));
                })
                .ToArray()
        );
        AgencySnapshot view = new(
            live,
            version,
            generation,
            systems.ToFrozenDictionary(entry => entry.Entry.SystemId, entry => entry.Entry.Sites),
            new Dictionary<AgencyActivityKind, IReadOnlyList<AnomalySystemSites>>
            {
                [AgencyActivityKind.Homefront] = Select(AgencyActivitySlot.Homefront),
                [AgencyActivityKind.PirateInsurgency] = Select(AgencyActivitySlot.PirateRaid, AgencyActivitySlot.PirateIceHeist),
                [AgencyActivityKind.PirateIceHeist] = Select(AgencyActivitySlot.PirateIceHeist),
                [AgencyActivityKind.Triglavian] = Select(AgencyActivitySlot.Triglavian),
            }.ToFrozenDictionary()
        );
        if (canCache)
        {
            _agencySnapshot = view;
        }
        return view;

        AnomalySystemSites[] Select(params AgencyActivitySlot[] slots) =>
            systems.Where(entry => slots.Contains(entry.Slot)).Select(entry => entry.Entry).ToArray();
    }

    private static Dictionary<int, WorldCombatAnomaly> AgencyHeads(WorldAction world, IReadOnlyList<AgencyActivityPlacement> placements)
    {
        Dictionary<int, WorldCombatAnomaly> latest = [];
        foreach (var place in placements)
        {
            int system = place.SystemId;
            int slot = (int)place.Profile.Slot;
            long? id = world.Filter<WorldCombatAnomaly>(s => s.SystemId == system && s.Slot == slot).Max(s => (long?)s.Id);
            if (id is long head)
            {
                latest.Add(system, world.Set<WorldCombatAnomaly>().Find(head)!);
            }
        }
        return latest;
    }

    private static CombatAnomaly AgencyContact(WorldCombatAnomaly site, AgencyActivityProfile profile) =>
        Contact(site, profile.Encounter) with
        {
            ArchetypeId = profile.Archetype,
            FactionId = profile.FactionId,
        };

    private static long AgencyDeposit(long siteId) => checked(FirstAgencyDeposit + siteId - CombatAnomalyRules.FirstSiteId);

    private static bool IsAgencyDeposit(long depositId) => depositId is >= FirstAgencyDeposit and < AgencyDepositLimit;

    private static void StartAgencyActivity(WorldAction world, CatalogDbContext catalog, WorldCombatAnomaly site)
    {
        if (!AgencyActivityCatalog.Manages(site.Slot))
        {
            return;
        }
        int iceType = AgencyActivityCatalog.Read(catalog).Profiles[site.DungeonId].IceType;
        if (iceType != 0)
        {
            var ice = catalog.RequireItem(iceType);
            world.Add(
                new WorldAsteroid
                {
                    Id = AgencyDeposit(site.Id),
                    SystemId = site.SystemId,
                    TypeId = iceType,
                    Quantity = HeistIceUnits,
                    X = site.X + 12_000,
                    Y = site.Y,
                    Z = site.Z,
                    Radius = checked((float)(ice.Radius ?? 1)),
                }
            );
        }
        Invalidate(world, AgencyActivityVersion);
    }

    private static bool AgencyObjectiveComplete(WorldAction world, WorldCombatAnomaly site) =>
        site.Slot != (int)AgencyActivitySlot.PirateIceHeist || world.Set<WorldAsteroid>().Find(AgencyDeposit(site.Id)) is { Quantity: 0 };

    private static void WithdrawDrifterDreadnought(WorldAction world, WorldCombatAnomaly site, WorldNpc npc, long now)
    {
        if (site.Slot != (int)AgencyActivitySlot.DrifterHive || npc.TypeId != NpcIntegratedWeaponCatalog.KobalosFrigate)
        {
            return;
        }
        // The dreadnought withdraws when its escort falls. Its native armor is invulnerable outside the original encounter's phases.
        foreach (
            var dreadnought in world.Filter<WorldNpc>(member =>
                member.EncounterId == site.Id
                && member.DestroyedAt == null
                && member.RetiredAt == null
                && member.TypeId == NpcIntegratedWeaponCatalog.StrategosDreadnought
            )
        )
        {
            dreadnought.RetiredAt = now;
            if (world.Set<NpcAggression>().Find(dreadnought.Id) is { } aggression)
            {
                world.Remove(aggression);
            }
        }
    }

    internal static void AgencyIceDepleted(WorldAction world, long depositId, long now)
    {
        if (!IsAgencyDeposit(depositId))
        {
            return;
        }
        long id = CombatAnomalyRules.FirstSiteId + depositId - FirstAgencyDeposit;
        var site = world.Set<WorldCombatAnomaly>().Find(id);
        if (
            site is { CompletedAt: null, Slot: (int)AgencyActivitySlot.PirateIceHeist, Wave: >= 0 }
            && AgencyObjectiveComplete(world, site)
            && !world.Filter<WorldNpc>(npc => npc.EncounterId == id && npc.DestroyedAt == null && npc.RetiredAt == null).Any()
        )
        {
            Complete(site, now);
            Invalidate(world, AgencyActivityVersion);
        }
    }
}
