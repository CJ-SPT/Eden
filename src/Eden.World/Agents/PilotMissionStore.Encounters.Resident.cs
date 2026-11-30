using Eden.Data.Catalog.Agents;
using Eden.Data.World.Agents;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    internal static long MissionNpcDeadline(WorldAction world, WorldNpc npc) =>
        world.Set<SavedMission>().Find(npc.EncounterId - MissionRules.FirstSiteId)
            is { State: MissionState.Accepted, ClosedAt: null } mission
            ? mission.ExpiresAt
            : 0;

    internal static bool RequiresMissionDamageSettlement(WorldAction world, CatalogDbContext catalog, WorldNpc npc)
    {
        if (
            npc.AnchorKind != NpcAnchorKind.Mission
            || world.Set<SavedMission>().Find(npc.EncounterId - MissionRules.FirstSiteId) is not { State: MissionState.Accepted } mission
        )
        {
            return false;
        }
        var profile = MissionCatalog.Find(catalog, mission.MissionId);
        if (npc.Role == NpcRole.MissionStructure)
        {
            return !mission.ObjectiveComplete
                && world.Set<SavedMissionStructure>().Find(npc.Id) is { DestroyedAt: null } structure
                && profile
                    .Definition.Waves.Select((wave, index) => (wave, index))
                    .Any(entry =>
                        entry.wave.Trigger == MissionWaveTrigger.StructureDamaged
                        && entry.wave.TriggerObjectId == structure.ObjectId
                        && !WaveStarted(world, mission, profile, entry.index)
                    );
        }
        return profile.HealthWaves.Contains(npc.TypeId)
            && world.Set<SavedMissionMember>().Find(npc.Id) is { } member
            && profile
                .HealthWaves[npc.TypeId]
                .Any(entry =>
                    MatchesHealthSource(profile, entry.Trigger, member.Wave, npc.SpawnSlot)
                    && !WaveStarted(world, mission, profile, entry.Wave)
                );
    }

    internal static void NpcHealthChanged(
        WorldAction world,
        CatalogDbContext catalog,
        WorldNpc npc,
        HullDamage before,
        HullDamage after,
        HullDefense defense,
        long now
    )
    {
        if (
            world is not EconomyTransaction
            || world.Set<SavedMission>().Find(npc.EncounterId - MissionRules.FirstSiteId) is not { State: MissionState.Accepted } mission
            || mission.ExpiresAt <= now
        )
        {
            return;
        }
        var profile = MissionCatalog.Find(catalog, mission.MissionId);
        if (!profile.HealthWaves.Contains(npc.TypeId) || world.Set<SavedMissionMember>().Find(npc.Id) is not { } member)
        {
            return;
        }
        foreach (var (wave, trigger) in profile.HealthWaves[npc.TypeId])
        {
            if (
                MatchesHealthSource(profile, trigger, member.Wave, npc.SpawnSlot)
                && MissionEncounterRules.CrossesHealthThreshold(before, after, defense, trigger.Layer, trigger.RemainingFraction)
                && !WaveStarted(world, mission, profile, wave)
            )
            {
                Spawn(world, catalog, mission, profile, wave, now);
            }
        }
    }

    private static bool MatchesHealthSource(MissionProfile profile, MissionNpcHealthTrigger trigger, int wave, int slot)
    {
        if (trigger.SourceWave != wave)
        {
            return false;
        }
        if (trigger.SourceGroup is not int groupIndex)
        {
            return true;
        }
        var groups = profile.Definition.Waves[wave].Groups;
        for (int index = 0; index < groupIndex; index++)
        {
            slot -= groups[index].Count;
        }
        return slot >= 0 && slot < groups[groupIndex].Count;
    }

    internal static void Killed(WorldAction world, CatalogDbContext catalog, WorldNpc npc, long now)
    {
        if (npc.AnchorKind != NpcAnchorKind.Mission)
        {
            return;
        }
        var mission =
            world.Set<SavedMission>().Find(npc.EncounterId - MissionRules.FirstSiteId)
            ?? throw new InvalidDataException("Mission NPC has no saved mission.");
        if (mission.State != MissionState.Accepted || Expire(world, catalog, mission, now))
        {
            return;
        }
        if (TryFailCareerRescue(world, catalog, mission, npc, now))
        {
            return;
        }
        if (npc.Role == NpcRole.MissionStructure)
        {
            StructureKilled(world, catalog, mission, npc, now);
            return;
        }
        var profile = MissionCatalog.Find(catalog, mission.MissionId);
        SettleMissionReinforcements(world, catalog, mission, profile, now);
        var member = world.Set<SavedMissionMember>().Find(npc.Id)!;
        SpawnNpcDeathWaves(world, catalog, mission, profile, member.Wave, npc, now);
        _ = world.Set<SavedMissionMember>().Where(m => m.MissionId == mission.Id).ToArray();
        var members = world
            .Set<SavedMissionMember>()
            .Local.Where(m => m.MissionId == mission.Id)
            .Select(m => new MissionEnemyProgress(m.NpcId, m.Wave, m.Trigger, m.Required, m.CompletesMission))
            .ToArray();
        var alive = world
            .Set<WorldNpc>()
            .Where(n =>
                n.AnchorKind == NpcAnchorKind.Mission
                && n.EncounterId == MissionRules.FirstSiteId + mission.Id
                && n.Id != npc.Id
                && n.DestroyedAt == null
                && n.RetiredAt == null
            )
            .ToArray()
            .Where(n => n.DestroyedAt is null && n.RetiredAt is null)
            .Select(n => n.Id)
            .ToHashSet();
        alive.UnionWith(
            world
                .Set<WorldNpc>()
                .Local.Where(n =>
                    n.AnchorKind == NpcAnchorKind.Mission
                    && n.EncounterId == MissionRules.FirstSiteId + mission.Id
                    && n.Id != npc.Id
                    && n.DestroyedAt == null
                    && n.RetiredAt == null
                )
                .Select(n => n.Id)
        );
        SettleNpcLoot(world, catalog, mission, profile, npc, member, alive, now);
        if (mission.ObjectiveComplete)
        {
            return;
        }
        int roomId = profile.WaveRoom(member.Wave);
        var progress = world.Set<SavedMissionRoom>().Find(mission.Id, roomId);
        int currentWave = progress?.Wave ?? mission.Wave;
        int nextWave = NextNormalWave(profile, roomId, currentWave);
        bool allRequiredSpawned = Enumerable
            .Range(0, profile.Definition.Waves.Length)
            .Where(w => profile.Definition.Waves[w].Groups.Any(g => g.Required))
            .All(w => WaveStarted(world, mission, profile, w));
        var decision = MissionEncounterRules.Killed(
            members.Single(m => m.Id == member.NpcId),
            currentWave,
            nextWave < 0 ? null : nextWave,
            members,
            alive,
            allRequiredSpawned
        );
        if (decision.SpawnNextWave)
        {
            Spawn(world, catalog, mission, profile, nextWave, now);
        }
        if (
            decision.Complete
            && profile.Definition.SalvageObjectId is null
            && CombatObjectivesReady(world, mission, profile)
            && (!profile.Definition.Mining || profile.Definition.Scripted || MiningDepositsDepleted(world, mission))
        )
        {
            mission.ObjectiveComplete =
                member.CompletesMission || MissionStructureRules.Complete(true, StructureProgress(world, mission.Id));
        }
    }

    private static void SpawnNpcDeathWaves(
        WorldAction world,
        CatalogDbContext catalog,
        SavedMission mission,
        MissionProfile profile,
        int sourceWave,
        WorldNpc destroyedNpc,
        long now
    )
    {
        var anyType = (sourceWave, 0);
        var matchingType = (sourceWave, destroyedNpc.TypeId);
        if (!profile.DeathWaves.Contains(anyType) && !profile.DeathWaves.Contains(matchingType))
        {
            return;
        }

        var waves = profile.DeathWaves[anyType].Concat(profile.DeathWaves[matchingType]).OrderBy(entry => entry.Wave).ToArray();
        int destroyed = 0;
        int matching = 0;
        if (waves.Any(entry => entry.Trigger.SourceSlot is null && entry.Trigger.NpcTypeIds.IsDefaultOrEmpty))
        {
            _ = world.Filter<SavedMissionMember>(m => m.MissionId == mission.Id && m.Wave == sourceWave).ToArray();
            foreach (var source in world.Set<SavedMissionMember>().Local.Where(m => m.MissionId == mission.Id && m.Wave == sourceWave))
            {
                if (world.Set<WorldNpc>().Find(source.NpcId) is { DestroyedAt: not null } npc)
                {
                    destroyed++;
                    if (npc.TypeId == destroyedNpc.TypeId)
                    {
                        matching++;
                    }
                }
            }
        }

        foreach (var (wave, trigger) in waves)
        {
            bool reached =
                trigger.SourceSlot is int slot ? destroyedNpc.SpawnSlot == slot && destroyedNpc.DestroyedAt.HasValue
                : !trigger.NpcTypeIds.IsDefaultOrEmpty ? destroyedNpc.DestroyedAt.HasValue
                : (trigger.NpcTypeId == 0 ? destroyed : matching) >= trigger.KillCount;
            if (reached && !WaveStarted(world, mission, profile, wave))
            {
                Spawn(world, catalog, mission, profile, wave, now);
            }
        }
    }

    private static int NextNormalWave(MissionProfile profile, int roomId, int currentWave) =>
        Enumerable
            .Range(currentWave + 1, profile.Definition.Waves.Length - currentWave - 1)
            .FirstOrDefault(
                i => profile.WaveRoom(i) == roomId && profile.Definition.Waves[i].Trigger == MissionWaveTrigger.PreviousWaveCleared,
                -1
            );

    private static bool SpawnTriggeredWaves(
        WorldAction world,
        CatalogDbContext catalog,
        SavedMission mission,
        MissionProfile profile,
        MissionWaveTrigger trigger,
        long objectId,
        long now,
        double? approachDistance = null
    )
    {
        bool spawned = false;
        for (int index = 0; index < profile.Definition.Waves.Length; index++)
        {
            var wave = profile.Definition.Waves[index];
            if (
                wave.Trigger != trigger
                || wave.TriggerObjectId != objectId
                || trigger == MissionWaveTrigger.ContainerApproach && !(approachDistance <= wave.TriggerRange)
            )
            {
                continue;
            }
            bool started = IsIndependentWave(wave)
                ? WaveStarted(world, mission, profile, index)
                : (world.Set<SavedMissionRoom>().Find(mission.Id, profile.WaveRoom(index))?.Wave ?? -1) >= index;
            if (!started)
            {
                Spawn(world, catalog, mission, profile, index, now);
                spawned = true;
            }
        }
        if (spawned && trigger == MissionWaveTrigger.ContainerApproach && LiveWorld.Find(world.WorldPath)?.Reads is { } reads)
        {
            world.AfterCommit(() => reads.InvalidateMissionSites(mission.SystemId));
        }
        return spawned;
    }

    private static void SettleNpcLoot(
        WorldAction world,
        CatalogDbContext catalog,
        SavedMission mission,
        MissionProfile profile,
        WorldNpc npc,
        SavedMissionMember member,
        IReadOnlySet<long> alive,
        long now
    )
    {
        if (member.LootQuantity <= 0)
        {
            return;
        }
        var group = ReadSpawnGroup(profile.Definition.Waves[member.Wave], npc.SpawnSlot);
        if (
            group?.LootEachMember != true
            && world
                .Set<SavedMissionMember>()
                .Local.Any(other =>
                    other.MissionId == mission.Id
                    && other.Wave == member.Wave
                    && other.NpcId != npc.Id
                    && other.LootTypeId == member.LootTypeId
                    && other.LootQuantity > 0
                    && alive.Contains(other.NpcId)
                )
        )
        {
            member.LootQuantity = 0;
            return;
        }
        if (group?.LootInContainer == true)
        {
            var owner = ResidentPilot(world, mission.PilotId);
            var can = JetcanStore.Create(
                world,
                owner,
                npc.SystemId,
                new(npc.X, npc.Y, npc.Z),
                Math.Min(mission.ExpiresAt, checked(now + JetcanRules.Lifetime)),
                SpaceLootRights.AbandonedAtCreation(world, owner.Id, now)
            );
            InventoryPersistence.MergeOutput(
                world,
                catalog,
                owner.Id,
                can.Id,
                (int)InventoryFlag.None,
                member.LootTypeId,
                member.LootQuantity
            );
            member.LootQuantity = 0;
        }
        else if (TryDeliverObjectiveCargo(world, catalog, mission, group, npc, member))
        {
            member.LootQuantity = 0;
        }
    }

    private static bool TryDeliverObjectiveCargo(
        WorldAction world,
        CatalogDbContext catalog,
        SavedMission mission,
        MissionSpawnGroup? group,
        WorldNpc npc,
        SavedMissionMember member
    )
    {
        if (
            world is not EconomyTransaction
            || group is not { LootToPilotCargo: true }
            || group.LootTypeId != member.LootTypeId
            || world.Pilots.Find(mission.PilotId)?.ActiveShip is not { Position: { } saved } ship
            || (saved.SystemId ?? catalog.RequireStation(ship.StationId).SolarSystemId) != mission.SystemId
        )
        {
            return false;
        }
        var live = LiveWorld.Find(world.WorldPath);
        var owner = live?.CombatForSystem(mission.SystemId)?.InformationPosition(ship.Id) ?? new SpacePosition(saved.X, saved.Y, saved.Z);
        if (owner.DistanceTo(new(npc.X, npc.Y, npc.Z)) > NpcEncounterDefinitions.VisibilityRange)
        {
            return false;
        }
        int flag = (int)InventoryFlag.Cargo;
        double free =
            PilotInventoryStore.HoldCapacity(world, catalog, mission.PilotId, ship.Id, flag)
            - InventoryPersistence.UsedVolume(world, catalog, mission.PilotId, ship.Id, flag);
        if (PilotInventoryStore.Volume(catalog, member.LootTypeId) * member.LootQuantity > free + InventoryDefinitions.ResourceTolerance)
        {
            return false;
        }
        var change = InventoryPersistence.MergeOutput(
            world,
            catalog,
            mission.PilotId,
            ship.Id,
            flag,
            member.LootTypeId,
            member.LootQuantity
        );
        if (live?.InventoryEvents is { } events)
        {
            world.AfterCommit(() => events.Publish(mission.PilotId, [change]));
        }
        return true;
    }

    private static MissionSpawnGroup? ReadSpawnGroup(MissionWave wave, int remainingSlot)
    {
        foreach (var group in wave.Groups)
        {
            if (remainingSlot < group.Count)
            {
                return group;
            }
            remainingSlot -= group.Count;
        }
        return null;
    }

    private static void Spawn(WorldAction world, CatalogDbContext catalog, SavedMission mission, MissionProfile profile, int wave, long now)
    {
        int roomId = profile.WaveRoom(wave);
        var room = profile.Rooms.Single(r => r.Id == roomId);
        var groups = profile.Definition.Waves[wave].Groups;
        List<MissionPreparedSpawn> spawns = [];
        for (int groupIndex = 0; groupIndex < groups.Length; groupIndex++)
        {
            var group = groups[groupIndex];
            string? name = group.NameId is int nameId
                ? catalog.Require(CatalogData.Client.LocalizationFsdEnUs, nameId).Text
                : group.CareerName;
            for (int i = 0; i < group.Count; i++)
            {
                int slot = spawns.Count;
                if (slot >= MissionRules.MembersPerWave)
                {
                    throw new InvalidDataException("Mission wave exceeds its reserved NPC identity range.");
                }
                uint seed = NpcSpawnRules.Seed(mission.SystemId, wave, checked((int)mission.Id + slot));
                int type = group.Types[(int)(seed % group.Types.Length)];
                var npcProfile = new NpcProfileCatalog().Read(catalog, type);
                spawns.Add(
                    new(
                        group,
                        new(type, groupIndex, group.Range, npcProfile.Type.GroupId == NpcEncounterDefinitions.SentryGroup)
                        {
                            Radius = (float)(npcProfile.Type.Radius ?? 0),
                            AnchorObjectId = group.AnchorObjectId,
                        },
                        npcProfile,
                        name
                    )
                );
            }
        }
        bool initial =
            profile.Definition.Waves[wave].Trigger != MissionWaveTrigger.Mining
            && !Enumerable.Range(0, wave).Any(w => profile.WaveRoom(w) == roomId);
        var obstacles = profile.Rooms.SelectMany(r => r.Objects).Select(o => o with { Position = o.Position - room.Position }).ToArray();
        var placements = MissionSpawnRules.Place(initial, spawns.Select(s => s.Member).ToArray(), room.SpawnAnchors, obstacles);
        for (int slot = 0; slot < spawns.Count; slot++)
        {
            var spawn = spawns[slot];
            var group = spawn.Group;
            var npcProfile = spawn.Profile;
            int type = spawn.Member.TypeId;
            bool repairTarget = group.CareerPassive && profile.Definition.CareerEffect?.TypeId == type;
            int faction = group.EnemyFaction == 0 ? profile.EnemyFaction : group.EnemyFaction;
            int corporation = checked((int)(catalog.Read(CatalogData.Client.Factions, (long)faction)?.CorporationID ?? 0));
            long id = world.AvailableNpcId(
                checked(MissionRules.FirstNpcId + mission.Id * MissionRules.NpcsPerMission + wave * MissionRules.MembersPerWave + slot)
            );
            var p = new SpacePosition(mission.X, mission.Y, mission.Z) + (room.Position + placements[slot].Position);
            world.Add(
                new WorldNpc
                {
                    Id = id,
                    TypeId = type,
                    Name = spawn.Name,
                    SystemId = mission.SystemId,
                    CorporationId = corporation,
                    FactionId = faction,
                    AnchorKind = NpcAnchorKind.Mission,
                    Role = group.CareerPassive ? NpcRole.Convoy : NpcRole.Pirate,
                    EncounterId = MissionRules.FirstSiteId + mission.Id,
                    SpawnSlot = slot,
                    HomeX = p.X,
                    HomeY = p.Y,
                    HomeZ = p.Z,
                    X = p.X,
                    Y = p.Y,
                    Z = p.Z,
                    ShieldCharge = npcProfile.Defense.Shield * (repairTarget ? 0.5 : 1),
                    ArmorDamage = repairTarget ? npcProfile.Defense.Armor * 0.5 : 0,
                    UpdatedAt = now,
                    MotionAt = now,
                    ExpiresAt = mission.ExpiresAt,
                    AcquisitionRange = group.CareerPassive ? 0 : placements[slot].AcquisitionRange,
                }
            );
            world.Add(
                new SavedMissionMember
                {
                    NpcId = id,
                    MissionId = mission.Id,
                    Wave = wave,
                    Trigger = group.Trigger,
                    CompletesMission = group.CompletesMission,
                    Required = group.Required,
                    LootTypeId = group.LootTypeId,
                    LootQuantity = group.LootQuantity,
                }
            );
        }
        if (!IsIndependentWave(profile.Definition.Waves[wave]))
        {
            var progress =
                world.Set<SavedMissionRoom>().Find(mission.Id, roomId)
                ?? world.Add(new SavedMissionRoom { MissionId = mission.Id, RoomId = roomId }).Entity;
            progress.Wave = wave;
            mission.Wave = Math.Max(mission.Wave, wave);
        }
        if (
            (
                profile.Definition.Waves[wave].ApproachTrigger is not null
                || profile.Definition.Waves.Any(candidate => candidate.ApproachTrigger?.SourceWave == wave)
            ) && LiveWorld.Find(world.WorldPath)?.Reads is { } reads
        )
        {
            world.AfterCommit(() => reads.InvalidateMissionSites(mission.SystemId));
        }
    }

    internal static IReadOnlyList<NpcLootDrop> KeyLoot(WorldAction world, WorldNpc npc, long now)
    {
        if (npc.AnchorKind != NpcAnchorKind.Mission)
        {
            return [];
        }
        var mission = world.Set<SavedMission>().Find(npc.EncounterId - MissionRules.FirstSiteId);
        if (mission is null || mission.State != MissionState.Accepted || mission.ExpiresAt <= now)
        {
            return [];
        }
        if (npc.Role == NpcRole.MissionStructure)
        {
            return [];
        }
        var member = world.Set<SavedMissionMember>().Find(npc.Id);
        return member is { LootTypeId: > 0, LootQuantity: > 0 } ? [new(member.LootTypeId, member.LootQuantity)] : [];
    }
}
