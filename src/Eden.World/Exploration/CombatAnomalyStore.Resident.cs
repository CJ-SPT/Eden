using System.Collections.Concurrent;
using System.Collections.Immutable;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class CombatAnomalyStore
{
    internal static void Invalidate(WorldAction world, int system) =>
        world.AfterCommit(() => s_versions.AddOrUpdate((world.WorldPath, system), 1, (_, old) => old + 1));

    internal static void Killed(WorldAction world, CatalogDbContext catalog, WorldNpc npc, long now, long pilot = 0)
    {
        if (npc.AnchorKind is not (NpcAnchorKind.Anomaly or NpcAnchorKind.Incursion))
        {
            return;
        }
        var site = world.Set<WorldCombatAnomaly>().Find(npc.EncounterId) ?? throw new InvalidDataException("Anomaly NPC has no site.");
        if (SleeperEscalationRules.IsDrifter(npc.TypeId) && world.Set<SavedSleeperSite>().Find(site.Id) is { } sleeper)
        {
            sleeper.DrifterWarpAt = null;
            sleeper.DrifterTransitJson = null;
        }
        if (site.CompletedAt is not null)
        {
            return;
        }
        if (site.IncursionTaleId.HasValue)
        {
            IncursionStore.RecordKill(world, site, npc.Id, now);
        }
        if (DedComplexRules.IsSite(site.Slot))
        {
            if (DedKilled(world, catalog, site, npc, now))
            {
                Invalidate(world, site.SystemId);
                Invalidate(world, -1);
                if (site.EscalationPilotId is long owner)
                {
                    world.AfterCommit(() => InvalidateEscalations(world.WorldPath, owner));
                }
                if (!(site.EscalationExpiresAt <= now))
                {
                    GrantEscalation(world, catalog, site, pilot, DedComplexCatalog.Find(catalog, site.DungeonId).Binding.FollowUp, now);
                }
            }
            return;
        }
        WithdrawDrifterDreadnought(world, site, npc, now);
        var alive = world
            .Set<WorldNpc>()
            .Where(n => n.EncounterId == site.Id && n.Id != npc.Id && n.DestroyedAt == null && n.RetiredAt == null)
            .ToArray()
            .Where(n => n.DestroyedAt is null && n.RetiredAt is null)
            .ToArray();
        var definition = SiteDefinition(catalog, site);
        var member = world.Set<WorldAnomalyMember>().Find(npc.Id);
        long? previousDeadline = site.NextWaveAt;
        if (site.DefinitionVersion == 0)
        {
            if (alive.Length == 0)
            {
                NextWave(world, catalog, site, now);
            }
        }
        else if (member?.Wave == site.Wave)
        {
            var members = world.Set<WorldAnomalyMember>().Where(m => m.SiteId == site.Id && m.Wave == site.Wave).ToArray();
            bool triggers = members.Any(m => m.Trigger);
            var blocking = members.Where(m => triggers ? m.Trigger : !m.Sentry).Select(m => m.NpcId).ToHashSet();
            if (!site.NextWaveAt.HasValue && !alive.Any(n => Enumerable.Contains(blocking, n.Id)))
            {
                NextWave(world, catalog, site, now);
            }
        }
        if (
            site.Wave >= definition.WavesFor(site.DefinitionVersion).Length - 1
            && PendingCargo(catalog, site) is null
            && AgencyObjectiveComplete(world, site)
            && !alive.Any(n => IsOrdinaryMember(definition, n))
            && !world
                .Set<WorldNpc>()
                .Local.Any(n => n.EncounterId == site.Id && n.DestroyedAt is null && n.RetiredAt is null && IsOrdinaryMember(definition, n))
        )
        {
            if (!FinishSleeperBase(world, catalog, site, definition, now))
            {
                Complete(site, now);
            }
        }
        if (site.IncursionTaleId.HasValue)
        {
            if (site.CompletedAt.HasValue || previousDeadline != site.NextWaveAt)
            {
                Invalidate(world, site.SystemId);
            }
            if (site.CompletedAt.HasValue)
            {
                FinishIncursionSite(world, catalog, site, now);
            }
            return;
        }
        if (AgencyActivityCatalog.Manages(site.Slot))
        {
            if (site.CompletedAt.HasValue)
            {
                Invalidate(world, AgencyActivityVersion);
            }
            return;
        }
        Invalidate(world, site.SystemId);
        if (site.CompletedAt.HasValue)
        {
            Invalidate(world, -1);
            uint roll = NpcSpawnRules.Seed(site.SystemId, site.Id) % 100;
            if (definition.WormholeClass == 0 && site.Slot != SleeperRules.GuardedSiteSlot && roll < DedEscalationRules.ChancePercent)
            {
                GrantEscalation(world, catalog, site, pilot, DedEscalationRules.Destination(definition.Name, roll), now);
            }
        }
    }

    private static void NextWave(WorldAction world, CatalogDbContext catalog, WorldCombatAnomaly site, long now)
    {
        if (site.DefinitionVersion == 0)
        {
            if (site.Wave == 3)
            {
                Complete(site, now);
                return;
            }
            site.Wave++;
            var legacy = CombatAnomalyRules.Wave(site.Id, site.Wave).Select(id => new AnomalySpawnMember(id, 0, false, false)).ToArray();
            Spawn(world, catalog, site, legacy, now);
            return;
        }
        var definition = SiteDefinition(catalog, site);
        if (site.Wave < 0)
        {
            // Unvisited sites adopt corrections; started version-one sites retain
            // their original recipe so saved wave indices and deadlines stay valid.
            site.DefinitionVersion = AnomalyEncounterRules.CurrentDefinitionVersion;
        }
        var waves = definition.WavesFor(site.DefinitionVersion);
        if (PendingCargo(catalog, site) is { } objective && (objective.UnlockWave ?? waves.Length) == site.Wave + 1)
        {
            return;
        }
        while (site.Wave + 1 < waves.Length)
        {
            if (!AllowsSleeperWave(world, site, waves[site.Wave + 1]))
            {
                return;
            }
            if (site.Wave + 1 == SleeperEscalationRules.SecondWave)
            {
                UpdateSleeperCapital(world, catalog, site, definition, now, secondWaveStarting: true);
            }
            site.Wave++;
            var state = definition.WormholeClass > 0 ? SleeperState(world, site) : null;
            var members = AnomalyEncounterRules.Members(
                site.Id,
                site.Wave,
                waves[site.Wave],
                state is null ? null : new(SleeperRules.HasTalocan(state.ParentSiteId ?? site.Id), state.AggressedWave == site.Wave)
            );
            if (members.Count > 0)
            {
                Spawn(world, catalog, site, members, now);
                if (site.Wave + 1 < waves.Length && waves[site.Wave + 1].DelaySeconds > 0)
                {
                    site.NextWaveAt = checked(now + waves[site.Wave + 1].DelaySeconds * TimeSpan.TicksPerSecond);
                }
                return;
            }
        }
        // Reinforcements may have arrived before earlier hostiles were cleared.
        bool remaining = world
            .Set<WorldNpc>()
            .Where(n => n.EncounterId == site.Id && n.DestroyedAt == null && n.RetiredAt == null)
            .ToArray()
            .Any(n => n.DestroyedAt is null && n.RetiredAt is null && IsOrdinaryMember(definition, n));
        if (!remaining && AgencyObjectiveComplete(world, site))
        {
            if (!FinishSleeperBase(world, catalog, site, definition, now))
            {
                Complete(site, now);
            }
        }
    }

    private static void Spawn(
        WorldAction world,
        CatalogDbContext catalog,
        WorldCombatAnomaly site,
        IReadOnlyList<AnomalySpawnMember> members,
        long now,
        int firstSlot = 0
    )
    {
        if (firstSlot < 0 || firstSlot + members.Count > AnomalyEncounterRules.MembersPerWave)
        {
            throw new InvalidDataException("Anomaly members exceed their reserved wave identities.");
        }
        var definition = SiteDefinition(catalog, site);
        var origin = new SpacePosition(site.X, site.Y, site.Z) + definition.Spawner;
        var placements =
            site.DefinitionVersion == 0
                ? []
                : AnomalySpawnRules.Place(
                    site.Wave,
                    members,
                    site.IncursionTaleId.HasValue ? IncursionDefinition(catalog, site)!.WaveAnchors[site.Wave] : definition.SpawnAnchors,
                    new(definition.Spawner, definition.AcquisitionRange)
                );
        for (int slot = 0; slot < members.Count; slot++)
        {
            var member = members[slot];
            var profile = new NpcProfileCatalog().Read(catalog, member.TypeId);
            var p =
                site.DefinitionVersion == 0
                    ? origin + new SpacePosition((slot % 8) * NpcSpawnRules.MemberSpacing, 0, (slot / 8) * NpcSpawnRules.MemberSpacing)
                    : new SpacePosition(site.X, site.Y, site.Z) + placements[slot].Position;
            long id = world.AvailableNpcId(
                checked(
                    CombatAnomalyRules.FirstNpcId
                    + (site.Id - CombatAnomalyRules.FirstSiteId) * AnomalyEncounterRules.NpcsPerSite
                    + site.Wave * AnomalyEncounterRules.MembersPerWave
                    + firstSlot
                    + slot
                )
            );
            world.Add(
                new WorldNpc
                {
                    Id = id,
                    SystemId = site.SystemId,
                    TypeId = member.TypeId,
                    Role =
                        site.IncursionTaleId.HasValue && member.TypeId == IncursionSiteCatalog.ReinforcedNationOutpost
                            ? NpcRole.MissionStructure
                            : NpcRole.Pirate,
                    AnchorKind = site.IncursionTaleId.HasValue ? NpcAnchorKind.Incursion : NpcAnchorKind.Anomaly,
                    EncounterId = site.Id,
                    SpawnSlot = firstSlot + slot,
                    AcquisitionRange = site.DefinitionVersion == 0 ? definition.AcquisitionRange : placements[slot].AcquisitionRange,
                    CorporationId = definition.CorporationId,
                    FactionId = (int)definition.Faction,
                    HomeX = p.X,
                    HomeY = p.Y,
                    HomeZ = p.Z,
                    X = p.X,
                    Y = p.Y,
                    Z = p.Z,
                    ShieldCharge = profile.Attributes.GetValueOrDefault(DogmaAttributeId.ShieldCapacity),
                    UpdatedAt = now,
                    MotionAt = now,
                }
            );
            world.Add(
                new WorldAnomalyMember
                {
                    NpcId = id,
                    SiteId = site.Id,
                    Wave = site.Wave,
                    Trigger = member.Trigger,
                    Sentry = member.Sentry,
                }
            );
        }
    }
}
