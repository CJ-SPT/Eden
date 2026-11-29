using Eden.Data.Catalog.Agents;
using Eden.Data.World.Agents;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Agents;

internal sealed record MissionSitesView(IReadOnlyList<MissionSite> Sites, long ExpiresAt);

internal sealed record MissionPreparedSpawn(MissionSpawnGroup Group, MissionSpawnMember Member, NpcHullProfile Profile, string? Name);

internal sealed partial class PilotMissionStore
{
    public IReadOnlyList<MissionSite> Sites(int systemId)
    {
        return LiveReadModels.Find(database.Path) is { } resident
            ? resident.MissionSites(systemId, Now, () => ReadSites(systemId)).Sites
            : ReadSites(systemId).Sites;
    }

    private MissionSitesView ReadSites(int systemId)
    {
        return LiveWorld.Execute(database.Path, () => ReadSitesOwned(systemId), nameof(ReadSites));
    }

    private MissionSitesView ReadSitesOwned(int systemId)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using WorldActionScope transaction = new(database, new(systems: [systemId]));
            var world = transaction.World;
            using CatalogDbContext catalog = new(database.CatalogPath);
            long now = Now;
            var rows = world.Filter<SavedMission>(m => m.SystemId == systemId && m.State == MissionState.Accepted).ToArray();
            foreach (var row in rows)
            {
                Expire(world, catalog, row, now);
            }
            var sites = rows.Where(m => m.State == MissionState.Accepted)
                .Where(m => MissionCatalog.Find(catalog, m.MissionId).DungeonId.HasValue)
                .SelectMany(m =>
                {
                    var profile = MissionCatalog.Find(catalog, m.MissionId);
                    var position = new SpacePosition(m.X, m.Y, m.Z);
                    var progress = world.Filter<SavedMissionRoom>(r => r.MissionId == m.Id).ToDictionary(r => r.RoomId);
                    var indices = profile
                        .Rooms.SelectMany(r => r.Objects)
                        .Select((o, index) => KeyValuePair.Create(o.Id, index))
                        .ToDictionary();
                    var structures = world.Filter<SavedMissionStructure>(s => s.MissionId == m.Id).ToDictionary(s => s.ObjectId);
                    long? removedVisit =
                        m.ObjectiveComplete && profile.Definition.CareerVisit is { RemoveObject: true } completedVisit
                            ? completedVisit.ObjectId
                            : null;
                    MissionVisitPoint? ScenePoint(MissionVisitPoint? point, double radius = 0) =>
                        m.ObjectiveComplete || point is null
                            ? null
                            : point with
                            {
                                Position = position + point.Position,
                                Radius = radius,
                                ObjectId = indices.TryGetValue(point.ObjectId, out int index)
                                    ? SceneObjectId(profile, m.Id, point.ObjectId, index)
                                    : 0,
                            };
                    return profile
                        .Rooms.Select(room =>
                        {
                            var objects = room
                                .Objects.Where(o =>
                                    o.Id != profile.Definition.SalvageObjectId
                                    && o.Id != removedVisit
                                    && !profile.Definition.Structures.Any(s => s.ObjectId == o.Id)
                                )
                                .Select(o =>
                                    o with
                                    {
                                        Id = SceneObjectId(profile, m.Id, o.Id, indices[o.Id]),
                                        Position = position + o.Position,
                                    }
                                )
                                .Select(o => CareerContainerVisual(world, o))
                                .Concat(
                                    profile
                                        .Definition.Structures.Select((definition, index) => KeyValuePair.Create(index, definition))
                                        .Where(s =>
                                            s.Value.Drop is not null
                                            && room.Objects.Any(o => o.Id == s.Value.ObjectId)
                                            && structures.GetValueOrDefault(s.Value.ObjectId)?.DestroyedAt is not null
                                        )
                                        .Select(s => RecoveryContainer(catalog, m, profile, s.Key, structures[s.Value.ObjectId].LootEmpty))
                                )
                                .Concat(profile.Deposits.IsEmpty ? [] : MiningContacts(world, m, profile, room.Id))
                                .ToArray();
                            var gates = room
                                .Gates.Select(g =>
                                {
                                    long id = SceneObjectId(profile, m.Id, g.ObjectId, indices[g.ObjectId]);
                                    var item = objects.Single(o => o.Id == id);
                                    var destination = position + profile.Rooms.Single(r => r.Id == g.DestinationRoomId).Position;
                                    return new MissionGate(item.Id, item.Position, item.Radius, destination, g.RequiresClear)
                                    {
                                        Access = g.Access,
                                        DungeonObjectId = g.ObjectId,
                                        SourceRoomId = room.Id,
                                    };
                                })
                                .ToArray();
                            bool started =
                                m.ObjectiveComplete
                                || !RoomStartsOnArrival(profile, room.Id)
                                || progress.ContainsKey(room.Id)
                                || profile.Rooms.Length == 1 && m.Wave >= 0;
                            var nearbyReinforcements =
                                started && !m.ObjectiveComplete
                                    ? profile
                                        .Definition.Waves.Select((wave, index) => (wave, index))
                                        .Where(entry =>
                                            entry.wave.Trigger == MissionWaveTrigger.ContainerApproach
                                            && profile.WaveRoom(entry.index) == room.Id
                                            && !WaveStarted(world, m, profile, entry.index)
                                        )
                                        .Select(entry =>
                                        {
                                            var warehouse = room.Objects.Single(o => o.Id == entry.wave.TriggerObjectId);
                                            return new MissionVisitPoint(
                                                position + warehouse.Position,
                                                entry.wave.TriggerRange,
                                                SceneObjectId(profile, m.Id, warehouse.Id, indices[warehouse.Id]),
                                                warehouse.Radius
                                            );
                                        })
                                        .Distinct()
                                        .ToArray()
                                    : [];
                            return new MissionSite(m.Id, m.PilotId, m.SystemId, position + room.Position, started, objects)
                            {
                                RoomId = room.Id,
                                DungeonId = profile.DungeonId,
                                Entrance = position,
                                Gates = gates,
                                Deadspace = profile.Definition.Deadspace,
                                Private = profile.Kind == MissionKind.Mining || profile.Definition.Scripted,
                                PublicBeacon = room == profile.Rooms[0] ? MilitiaBeacon(catalog, m, profile, position) : null,
                                CareerVisit = ScenePoint(
                                    room.CareerVisit,
                                    room.Objects.FirstOrDefault(o => o.Id == room.CareerVisit?.ObjectId)?.Radius ?? 0
                                ),
                                CareerHazard = ScenePoint(room.CareerHazard),
                                CareerScanner = CareerScanner(catalog, m, profile, room, objects),
                                NearbyReinforcements = nearbyReinforcements,
                                NearbyNpcReinforcements =
                                    started && !m.ObjectiveComplete ? NpcApproachPoints(world, m, profile, room.Id).ToArray() : [],
                            };
                        })
                        .ToArray();
                })
                .ToArray();
            world.SaveChanges();
            transaction.Commit();
            return new(
                sites,
                rows.Where(m => m.State == MissionState.Accepted).Select(m => m.ExpiresAt).DefaultIfEmpty(long.MaxValue).Min()
            );
        }
    }

    private static StaticSpaceObject? MilitiaBeacon(
        CatalogDbContext catalog,
        SavedMission mission,
        MissionProfile profile,
        SpacePosition position
    )
    {
        if (MilitiaMissionCatalog.Issuer(mission.MissionId) is not { } faction)
        {
            return null;
        }
        var type = catalog.RequireItem(MilitiaMissionCatalog.BeaconType(mission.Level));
        return new(
            MissionRules.FirstSiteId + mission.Id,
            type.Id,
            type.GroupId,
            type.CategoryId,
            MilitiaRules.Corporation(faction),
            position,
            0
        )
        {
            Name = profile.Name,
            Solid = false,
        };
    }

    public void Arrive(int systemId, SpacePosition position)
    {
        LiveWorld.Execute(database.Path, systemId, () => ArriveOwned(systemId, position), nameof(Arrive));
    }

    private void ArriveOwned(int systemId, SpacePosition position)
    {
        var pending = Sites(systemId).Where(s => !s.Started && s.Position.DistanceTo(position) <= MissionRules.ArrivalRange).ToArray();
        if (pending.Length == 0)
        {
            return;
        }
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using WorldActionScope transaction = new(database, new(systems: [systemId]));
            var world = transaction.World;
            using CatalogDbContext catalog = new(database.CatalogPath);
            long now = Now;
            foreach (var site in pending)
            {
                var row = world.Set<SavedMission>().Find(site.Id);
                if (row is { State: MissionState.Accepted, ObjectiveComplete: false } && !Expire(world, catalog, row, now))
                {
                    var profile = MissionCatalog.Find(catalog, row.MissionId);
                    StartMissionRoom(world, catalog, row, profile, site.RoomId, now);
                }
            }
            world.SaveChanges();
            transaction.Commit();
        }
    }

    internal static void Killed(WorldDbContext world, CatalogDbContext catalog, WorldNpc npc, long now)
    {
        if (npc.AnchorKind != NpcAnchorKind.Mission)
        {
            return;
        }
        var mission =
            world.Set<SavedMission>().Find(npc.EncounterId - MissionRules.FirstSiteId)
            ?? throw new InvalidDataException("Mission NPC has no saved mission.");
        if (mission.State != MissionState.Accepted || Expire(world, mission, now))
        {
            return;
        }
        if (npc.Role == NpcRole.MissionStructure)
        {
            StructureKilled(world, catalog, mission, npc, now);
            return;
        }
        var profile = MissionCatalog.Find(catalog, mission.MissionId);
        if (profile.Definition.Waves.Any(IsIndependentWave) || profile.MiningCombatRequired || profile.RequiresContainerLoot)
        {
            Killed(new SqlWorldAction(world), catalog, npc, now);
            return;
        }
        var member = world.Set<SavedMissionMember>().Find(npc.Id)!;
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
        if (
            member.LootQuantity > 0
            && ReadSpawnGroup(profile.Definition.Waves[member.Wave], npc.SpawnSlot)?.LootEachMember != true
            && world
                .Set<SavedMissionMember>()
                .Local.Any(m =>
                    m.MissionId == mission.Id
                    && m.Wave == member.Wave
                    && m.NpcId != npc.Id
                    && m.LootTypeId == member.LootTypeId
                    && m.LootQuantity > 0
                    && alive.Contains(m.NpcId)
                )
        )
        {
            member.LootQuantity = 0;
        }
        if (mission.ObjectiveComplete)
        {
            return;
        }
        int roomId = profile.WaveRoom(member.Wave);
        var progress = world.Set<SavedMissionRoom>().Find(mission.Id, roomId);
        int currentWave = progress?.Wave ?? mission.Wave;
        int nextWave = Enumerable
            .Range(currentWave + 1, profile.Definition.Waves.Length - currentWave - 1)
            .FirstOrDefault(w => profile.WaveRoom(w) == roomId, -1);
        bool allRequiredSpawned = Enumerable
            .Range(0, profile.Definition.Waves.Length)
            .Where(w => profile.Definition.Waves[w].Groups.Any(g => g.Required))
            .All(w =>
                (
                    world.Set<SavedMissionRoom>().Find(mission.Id, profile.WaveRoom(w))?.Wave
                    ?? (profile.Rooms.Length == 1 ? mission.Wave : -1)
                ) >= w
            );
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
            Spawn(new SqlWorldAction(world), catalog, mission, profile, nextWave, now);
        }
        if (decision.Complete)
        {
            mission.ObjectiveComplete =
                member.CompletesMission || MissionStructureRules.Complete(true, StructureProgress(world, mission.Id));
        }
    }

    internal static IReadOnlyList<NpcLootDrop> KeyLoot(WorldDbContext world, WorldNpc npc, long now)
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
