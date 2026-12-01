using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.Catalog.Agents;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Market;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Inventory;

namespace Eden.World.Agents;

internal sealed record MissionProfile(
    MissionDefinition Definition,
    string Name,
    int NameId,
    int BriefingId,
    string Briefing,
    int? DungeonId,
    int EnemyFaction,
    int EnemyCorporation,
    int CargoType,
    int CargoQuantity,
    double CargoVolume,
    ImmutableArray<MissionRoomProfile> Rooms
)
{
    internal int WaveRoom(int wave) => Definition.Waves[wave].RoomId == 0 ? Rooms[0].Id : Definition.Waves[wave].RoomId;

    internal ILookup<int, (int Wave, MissionNpcHealthTrigger Trigger)> HealthWaves { get; } =
        Definition
            .Waves.Select((wave, index) => (Wave: index, Trigger: wave.HealthTrigger))
            .Where(entry => entry.Trigger is not null)
            .Select(entry => (entry.Wave, Trigger: entry.Trigger!))
            .SelectMany(
                entry =>
                    entry.Trigger.SourceGroup is int group
                        ? Definition.Waves[entry.Trigger.SourceWave].Groups[group].Types.Distinct()
                        : [entry.Trigger.NpcTypeId],
                (entry, typeId) => (entry.Wave, entry.Trigger, TypeId: typeId)
            )
            .ToLookup(entry => entry.TypeId, entry => (entry.Wave, entry.Trigger));

    internal ILookup<(int SourceWave, int NpcTypeId), (int Wave, MissionNpcDeathTrigger Trigger)> DeathWaves { get; } =
        Definition
            .Waves.Select((wave, index) => (Wave: index, Trigger: wave.DeathTrigger))
            .Where(entry => entry.Trigger is not null)
            .SelectMany(
                entry => entry.Trigger!.NpcTypeIds.IsDefaultOrEmpty ? [entry.Trigger.NpcTypeId] : entry.Trigger.NpcTypeIds,
                (entry, typeId) => (entry.Wave, Trigger: entry.Trigger!, TypeId: typeId)
            )
            .ToLookup(entry => (entry.Trigger.SourceWave, entry.TypeId), entry => (entry.Wave, entry.Trigger));

    internal bool RequiresContainerLoot { get; } = Definition.Containers.Any(c => c.CompletesOnTake);

    internal MissionKind Kind =>
        ArcInteraction
        ?? (
            Definition.Trade ? MissionKind.Trade
            : Definition.Mining ? MissionKind.Mining
            : DungeonId.HasValue ? MissionKind.Combat
            : MissionKind.Courier
        );

    internal bool RemoteAccept => Definition.EpicArcId.HasValue && Definition.RemoteAccept;
    internal bool RemoteComplete => Definition.EpicArcId.HasValue && Definition.RemoteComplete && Kind == MissionKind.Combat;

    internal MissionDialogue Dialogue { get; init; }
    internal bool CargoSingleton { get; init; }
    internal TimeSpan Lifetime { get; init; }
    internal int SupplierFaction { get; init; }
    internal int SupplierCorporation { get; init; }
    internal ImmutableArray<MissionDeposit> Deposits { get; init; } = [];
    internal bool MiningCombatRequired { get; init; }
    internal bool Paragon { get; init; }
    internal MissionItemReward? CareerGift { get; init; }
    internal MissionItemReward? CareerBonusItem { get; init; }
    internal long CareerBonusTicks { get; init; }
    internal double CareerFactionFraction { get; init; }
    internal MissionKind? ArcInteraction { get; init; }
    internal long ArcIsk { get; init; }
    internal long ArcBonus { get; init; }
    internal ImmutableDictionary<string, double>? ArcStandings { get; init; }
    internal bool ArcSuppliesCourierCargo { get; init; }

    internal bool AvailableTo(CatalogAgent agent) =>
        (
            MilitiaMissionCatalog.Issuer(Definition.MissionId) is { } militia
                ? agent.Type == AgentType.FactionalWarfare && (int)militia == agent.FactionId
                : agent.Type != AgentType.FactionalWarfare
        )
        && Paragon == (agent.Type == AgentType.Heraldry)
        && ResearchMissionCatalog.IsResearch(Definition.MissionId) == (agent.Type == AgentType.Research)
        && Definition.Career == (agent.Type == AgentType.Career)
        && Definition.EpicArcId.HasValue == (agent.Type == AgentType.EpicArc)
        && (SupplierFaction == 0 || SupplierFaction == agent.FactionId)
        && (SupplierCorporation == 0 || SupplierCorporation == agent.CorporationId)
        && (!Definition.PickupFromRemoteStation || agent is { StationId: not null, Space: null })
        && (
            Definition.PirateVariantOf is null
            || (AgentStandingFaction?)agent.FactionId
                is AgentStandingFaction.Guristas
                    or AgentStandingFaction.AngelCartel
                    or AgentStandingFaction.BloodRaiders
                    or AgentStandingFaction.Sansha
                    or AgentStandingFaction.Serpentis
        )
        && (Definition.FixedAgentIds.IsEmpty || Definition.FixedAgentIds.Contains(agent.Id));

    internal bool AttacksFaction(int? faction) =>
        faction.HasValue
        && Definition
            .Waves.SelectMany(w => w.Groups)
            .Any(g => !g.CareerPassive && (g.EnemyFaction == 0 ? EnemyFaction : g.EnemyFaction) == faction);
}

internal sealed record MissionRoomProfile(
    int Id,
    SpacePosition Position,
    ImmutableArray<StaticSpaceObject> Objects,
    ImmutableArray<MissionRoomGate> Gates
)
{
    internal ImmutableArray<MissionSpawnAnchor> SpawnAnchors { get; init; } = [];
    internal MissionVisitPoint? CareerVisit { get; init; }
    internal MissionVisitPoint? CareerHazard { get; init; }
}

internal sealed record MissionRoomGate(long ObjectId, int DestinationRoomId, bool RequiresClear, MissionGateAccess Access);

internal sealed record MissionDeposit(StaticSpaceObject Contact, int Quantity, int RoomId = 0);

internal static class MissionCatalog
{
    private const string BasicMiningMission = "agent.missionTemplatizedContent_BasicMiningMission";
    private const int MissionIskType = 29;
    private const int InvisibleBeaconGroup = 4055;
    private static readonly Lazy<MissionContent> s_content = new(() =>
    {
        using var stream = typeof(MissionCatalog).Assembly.GetManifestResourceStream("Eden.World.Missions.json")!;
        var content =
            JsonSerializer.Deserialize<MissionContent>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Invalid mission content.");
        if (content.Build != CatalogSources.PinnedBuild)
        {
            throw new InvalidDataException("Mission content targets a different client build.");
        }
        MissionChainRules.Validate(
            content
                .Missions.Where(m => m.Chain is not null)
                .Select(m => new MissionChainNode(m.MissionId, m.Level, m.Storyline, m.Chain!))
                .ToArray()
        );
        return content;
    });
    private static readonly CatalogDefinition<MissionProfile?> s_profile = new("agent-mission", Load, EstimatedBytes: 16384);
    private static readonly CatalogDefinition<ImmutableArray<MissionProfile>> s_profiles = new(
        "agent-missions",
        (catalog, _) =>
            s_content
                .Value.Missions.Select(definition => catalog.Definition(s_profile, definition.MissionId))
                .OfType<MissionProfile>()
                .ToImmutableArray(),
        // The full view retains profiles even if their individual cache entries are evicted.
        Estimate: profiles => 1024 + profiles.Length * 16384L
    );

    internal static ImmutableArray<MissionProfile> Read(CatalogDbContext catalog) => catalog.Definition(s_profiles, 0);

    internal static IEnumerable<long> FixedAgentIds => s_content.Value.Missions.SelectMany(m => m.FixedAgentIds).Distinct();
    internal static IEnumerable<long> FixedMissionIds =>
        s_content.Value.Missions.Where(m => !m.FixedAgentIds.IsEmpty).Select(m => (long)m.MissionId);

    internal static IEnumerable<MissionProfile> ForFixedAgent(CatalogDbContext catalog, long agentId)
    {
        var native = catalog.Read(CatalogData.Client.Npccharacters, agentId)?.Agent?.StoryLineMissions ?? [];
        return s_content
            .Value.Missions.Where(m => m.FixedAgentIds.Contains(agentId) && native.Length == 1 && native[0] == m.MissionId)
            .Select(m => catalog.Definition(s_profile, m.MissionId))
            .OfType<MissionProfile>();
    }

    internal static IEnumerable<MissionProfile> ForLevel(CatalogDbContext catalog, int level, bool storyline) =>
        s_content
            .Value.Missions.Where(definition =>
                definition.Level == level && definition.Storyline == storyline && definition.FixedAgentIds.IsEmpty
            )
            .Select(definition => catalog.Definition(s_profile, definition.MissionId))
            .OfType<MissionProfile>();

    internal static IEnumerable<MissionProfile> ForMilitia(CatalogDbContext catalog, CatalogAgent agent) =>
        MilitiaMissionCatalog.ForAgent(agent).Select(id => catalog.Definition(s_profile, id)).OfType<MissionProfile>();

    internal static bool IsMining(int missionId) =>
        s_content.Value.Missions.Any(m => m.MissionId == missionId && m.Mining) || IsScriptedMining(missionId);

    internal static bool IsScriptedMining(int missionId) =>
        (CareerMissionCatalog.Find(missionId) ?? EpicArcCatalog.Find(missionId)) is { CareerDeposits.IsEmpty: false };

    internal static bool IsCareerSalvage(int missionId) => CareerMissionCatalog.Find(missionId)?.SalvageObjectId is not null;

    internal static bool IsFixed(int missionId) => s_content.Value.Missions.Any(m => m.MissionId == missionId && !m.FixedAgentIds.IsEmpty);

    internal static IEnumerable<int> MiningObjectiveTypes(CatalogDbContext catalog) =>
        catalog
            .ReadMany(CatalogData.Client.Missions, s_content.Value.Missions.Where(m => m.Mining).Select(m => (long)m.MissionId))
            .Values.Select(mission => checked((int)(mission.KillMission?.ObjectiveTypeID ?? 0)));

    internal static MissionProfile Find(CatalogDbContext catalog, int missionId) =>
        TryFind(catalog, missionId) ?? throw new InvalidDataException("This mission's content is unavailable.");

    internal static MissionProfile? TryFind(CatalogDbContext catalog, int missionId) => catalog.Definition(s_profile, missionId);

    internal static bool ChainAvailable(CatalogDbContext catalog, MissionProfile profile, CatalogAgent agent)
    {
        if (profile.Definition.Chain is not { } chain)
        {
            return true;
        }
        var parts = profile.Definition.Career
            ? CareerMissionCatalog.ForAgent(catalog, agent).Where(m => m.Chain!.RootMissionId == chain.RootMissionId)
            : s_content.Value.Missions.Where(m => m.Chain?.RootMissionId == chain.RootMissionId);
        return parts.Any()
            && parts.All(m =>
                catalog.Definition(s_profile, m.MissionId) is { } part && part.AvailableTo(agent) && !part.AttacksFaction(agent.FactionId)
            );
    }

    private static MissionProfile? Load(CatalogDbContext catalog, int missionId)
    {
        var mission = catalog.Read(CatalogData.Client.Missions, (long)missionId);
        if (mission is null)
        {
            return null;
        }
        var paragon = ParagonMissionCatalog.Load(catalog, mission, missionId);
        var definition =
            s_content.Value.Missions.SingleOrDefault(m => m.MissionId == missionId)
            ?? CareerMissionCatalog.Find(missionId)
            ?? EpicArcCatalog.Find(missionId)
            ?? MilitiaMissionCatalog.Load(catalog, missionId)
            ?? paragon
            ?? ResearchMissionCatalog.LoadDefinition(mission, missionId);
        if (definition is null)
        {
            return null;
        }
        bool epic = definition.EpicArcId.HasValue;
        var arcInteraction = epic
            ? mission.ContentTemplate switch
            {
                "agent.missionTemplatizedContent_EpicArcTalkToAgentMission" => MissionKind.AgentHandoff,
                "agent.missionTemplatizedContent_EpicArcAgentInteractionMission" => MissionKind.Choice,
                _ => (MissionKind?)null,
            }
            : null;
        int? dungeonId = definition.DungeonId ?? checked((int?)mission.KillMission?.DungeonID);
        if (
            definition.PickupFromRemoteStation
            && (
                mission.CourierMission is null
                || dungeonId is not null
                || definition.Scripted
                || definition.Trade
                || definition.PickupStationId.HasValue
                || definition.DeliveryStationId.HasValue
            )
        )
        {
            throw new InvalidDataException("Remote pickup requires an ordinary courier mission with generated station endpoints.");
        }
        if (definition.Trade && (dungeonId is not null || definition.Mining || !definition.Waves.IsEmpty))
        {
            throw new InvalidDataException("Trade missions require a cargo objective without a dungeon.");
        }
        if (definition.ItemReward is { } itemReward)
        {
            _ = MissionItemRewardRules.Quote(itemReward.Types, itemReward.Quantity, 0);
            foreach (int type in itemReward.Types)
            {
                _ = catalog.RequireItem(type);
            }
        }
        int nameId = checked((int)(mission.NameID ?? 0));
        int Message(string key) => checked((int)(mission.Messages?.GetValueOrDefault(key) ?? 0));
        int briefingId = Message("messages.mission.briefing");
        string name =
            catalog.Read(CatalogData.Client.LocalizationFsdEnUs, (long)nameId)?.Text
            ?? catalog.Read(CatalogData.Sde.Missions, (long)definition.MissionId)?.Name?.En
            ?? "Mission";
        string briefing = catalog.Read(CatalogData.Client.LocalizationFsdEnUs, (long)briefingId)?.Text ?? name;
        int cargoType =
            definition.ObjectiveTypeId
            ?? checked((int)(mission.CourierMission?.ObjectiveTypeID ?? mission.KillMission?.ObjectiveTypeID ?? 0));
        int quantity =
            definition.ObjectiveQuantity
            ?? checked((int)(mission.CourierMission?.ObjectiveQuantity ?? mission.KillMission?.ObjectiveQuantity ?? 0));
        var requiredPickups = definition.Containers.Where(c => c.CompletesOnTake).ToArray();
        if (
            requiredPickups.Length != 0
            && !epic
            && (
                definition.Career
                || definition.Mining
                || dungeonId is null
                || mission.KillMission is null
                || requiredPickups is not [{ TypeId: var pickupType, Quantity: var pickupQuantity }]
                || pickupType != cargoType
                || pickupQuantity != quantity
                || definition.Waves.Any(w => w.Groups.Any(g => g.Required || g.CompletesMission))
                || definition.Structures.Any(s => s.Required || s.CompletesMission)
            )
        )
        {
            throw new InvalidDataException("An ordinary warehouse pickup must supply the full mission cargo and have optional combat.");
        }
        bool singleton = (mission.CourierMission?.ObjectiveSingleton ?? 0) switch
        {
            0 => false,
            1 when quantity == 1 => true,
            _ => throw new InvalidDataException("Unsupported singleton mission cargo definition."),
        };
        double volume = cargoType == 0 ? 0 : catalog.Read(CatalogData.Client.Types, (long)cargoType)?.Volume ?? 0;
        if (paragon is not null || definition.Scripted && cargoType > 0)
        {
            volume = PilotInventoryStore.Volume(catalog, cargoType, singleton);
        }
        if (
            definition.Mining
            && (dungeonId is null || !(volume > 0) || !definition.Scripted && mission.ContentTemplate != BasicMiningMission)
        )
        {
            throw new InvalidDataException("Mining mission does not have a catalog dungeon and objective cargo.");
        }
        int faction = 0;
        int corporation = 0;
        ImmutableArray<MissionRoomProfile> rooms = [];
        ImmutableArray<MissionDeposit> deposits = [];
        if (dungeonId is int id)
        {
            var dungeon = catalog.Require(CatalogData.Client.Dungeons, (long)id);
            faction = checked((int)(dungeon.FactionID ?? 0));
            if (definition.Mining && !definition.Scripted && !definition.Waves.IsEmpty)
            {
                var enemyFactions = definition.Waves.SelectMany(w => w.Groups).Select(g => g.EnemyFaction).Distinct().ToArray();
                if (enemyFactions is [> 0])
                {
                    faction = enemyFactions[0];
                }
            }
            corporation = checked((int)(catalog.Read(CatalogData.Client.Factions, (long)faction)?.CorporationID ?? 0));
            rooms = BindRooms(catalog, definition, dungeon, corporation);
            if (!definition.CareerDeposits.IsEmpty)
            {
                deposits = ScriptedDeposits(catalog, dungeon, definition, rooms);
            }
            else if (definition.Mining)
            {
                deposits = Deposits(catalog, dungeon, cargoType, quantity, volume);
            }
        }

        if (dungeonId.HasValue && cargoType > 0 && (quantity <= 0 || volume <= 0))
        {
            throw new InvalidDataException("Combat retrieval objective has invalid catalog cargo.");
        }
        if (
            !definition.Scripted
            && definition
                .Waves.SelectMany(w => w.Groups)
                .Any(g =>
                    g.LootToPilotCargo && (dungeonId is null || !g.Required || g.LootTypeId != cargoType || g.LootQuantity != quantity)
                )
        )
        {
            throw new InvalidDataException(
                "Direct combat cargo must match the mission retrieval objective and come from a required target."
            );
        }
        if (!dungeonId.HasValue && arcInteraction is null && (cargoType == 0 || quantity <= 0 || volume <= 0))
        {
            return null;
        }
        var nativeReward = mission.MissionRewards?.Reward;
        var nativeBonus = mission.MissionRewards?.BonusReward;
        bool giftIsCourierCargo =
            epic
            && mission.CourierMission is not null
            && mission.InitialAgentGiftTypeID == cargoType
            && mission.InitialAgentGiftQuantity == quantity;
        return new(definition, name, nameId, briefingId, briefing, dungeonId, faction, corporation, cargoType, quantity, volume, rooms)
        {
            Dialogue = new(
                Message("messages.mission.offered.agentsays"),
                Message("messages.mission.accepted.agentsays"),
                Message("messages.root.missioninprogress.agentsays"),
                Message("messages.mission.completed.agentsays"),
                Message("messages.mission.completed.nextmission.agentsays"),
                Message("messages.mission.declined.agentsays"),
                Message("messages.mission.quitted.agentsays")
            ),
            Paragon = paragon is not null,
            CargoSingleton = singleton,
            Lifetime =
                epic || definition.Career && mission.ExpirationTime == 0
                    ? TimeSpan.MaxValue
                    : MissionRules.Lifetime(mission.ExpirationTime),
            SupplierFaction = checked((int)(mission.FactionID ?? 0)),
            SupplierCorporation = checked((int)(mission.CorporationID ?? 0)),
            Deposits = deposits,
            MiningCombatRequired = definition.Mining && !definition.Scripted && definition.Waves.Any(w => w.Groups.Any(g => g.Required)),
            CareerGift =
                definition.Scripted && !giftIsCourierCargo
                    ? CareerItem(
                        definition.GiftTypeId ?? mission.InitialAgentGiftTypeID,
                        definition.GiftQuantity ?? mission.InitialAgentGiftQuantity
                    )
                    : null,
            CareerBonusItem =
                definition.Scripted && nativeBonus?.RewardTypeID != MissionIskType
                    ? CareerItem(nativeBonus?.RewardTypeID, nativeBonus?.RewardQuantity)
                    : null,
            CareerBonusTicks =
                definition.Scripted && mission.MissionRewards?.BonusTimeInterval is long bonusMinutes
                    ? TimeSpan.FromMinutes(bonusMinutes).Ticks
                    : 0,
            CareerFactionFraction =
                definition.Career && mission.FactionID is long issuer
                    ? (mission.ExtraStandings?.GetValueOrDefault(issuer.ToString(System.Globalization.CultureInfo.InvariantCulture)) ?? 0)
                        / 100
                    : 0,
            ArcInteraction = arcInteraction,
            ArcIsk =
                epic && nativeReward is not null && (nativeReward.RewardTypeID ?? MissionIskType) == MissionIskType
                    ? checked((nativeReward.RewardQuantity ?? 0) * MarketDefinitions.CentsPerIsk)
                    : 0,
            ArcBonus =
                epic && nativeBonus?.RewardTypeID == MissionIskType
                    ? checked((nativeBonus.RewardQuantity ?? 0) * MarketDefinitions.CentsPerIsk)
                    : 0,
            ArcStandings = epic ? mission.ExtraStandings : null,
            ArcSuppliesCourierCargo = epic && mission.CourierMission is not null && mission.InitialAgentGiftQuantity != 0,
        };
    }

    private static MissionItemReward? CareerItem(long? typeId, long? quantity) =>
        typeId is > 0 && quantity is > 0 ? new(checked((int)typeId.Value), checked((int)quantity.Value)) : null;

    private static ImmutableArray<MissionDeposit> ScriptedDeposits(
        CatalogDbContext catalog,
        ClientDungeons dungeon,
        MissionDefinition definition,
        ImmutableArray<MissionRoomProfile> rooms
    )
    {
        if (
            !definition.Scripted
            || definition.CareerDeposits.Length > MissionMiningRules.DepositsPerMission
            || dungeon.Rooms is null
            || definition.CareerDeposits.Select(deposit => deposit.ObjectId).Distinct().Count() != definition.CareerDeposits.Length
        )
        {
            throw new InvalidDataException("Invalid career mission ore pocket.");
        }
        var entries = definition.Rooms.ToDictionary(binding => binding.RoomId, binding => binding.EntryObjectId);
        var objects = rooms
            .SelectMany(room =>
            {
                var raw = dungeon.Rooms[room.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)].Objects!.Values;
                long entryId = entries.GetValueOrDefault(room.Id, dungeon.EntryObjectID!.Value);
                var origin = Position(raw.Single(obj => obj.ObjectID == entryId).Position!);
                return raw.Select(obj => (Object: obj, Room: room, Origin: origin));
            })
            .ToDictionary(point => point.Object.ObjectID!.Value);
        return definition
            .CareerDeposits.Select(deposit =>
            {
                if (
                    !objects.TryGetValue(deposit.ObjectId, out var point)
                    || point.Object.TypeID is not long typeId
                    || point.Object.Position is null
                    || deposit.Quantity <= 0
                )
                {
                    throw new InvalidDataException("Invalid career mission deposit.");
                }
                var type = catalog.RequireItem(checked((int)typeId));
                if (!MiningDefinitions.IsResource(type.CategoryId, type.GroupId))
                {
                    throw new InvalidDataException("Career mission deposit has an invalid resource type.");
                }
                return new MissionDeposit(
                    new(
                        deposit.ObjectId,
                        type.Id,
                        type.GroupId,
                        type.CategoryId,
                        1,
                        point.Room.Position + Position(point.Object.Position) - point.Origin,
                        DungeonObjectGeometry.Radius(
                            type.CategoryId,
                            type.Radius,
                            deposit.Quantity,
                            PilotInventoryStore.Volume(catalog, type.Id)
                        )
                    )
                    {
                        IsGlobal = false,
                    },
                    deposit.Quantity,
                    point.Room.Id
                );
            })
            .ToImmutableArray();
    }

    private static ImmutableArray<MissionDeposit> Deposits(
        CatalogDbContext catalog,
        ClientDungeons dungeon,
        int typeId,
        int quantity,
        double volume
    )
    {
        var type = catalog.RequireItem(typeId);
        var objects = dungeon.Rooms!.Values.Single().Objects!.Values;
        var entry = Position(objects.Single(o => o.ObjectID == dungeon.EntryObjectID).Position!);
        var deposits = objects.Where(o => o.TypeID == typeId).OrderBy(o => o.ObjectID).ToArray();
        if (
            !MiningDefinitions.IsResource(type.CategoryId, type.GroupId)
            || deposits.Length is 0 or > MissionMiningRules.DepositsPerMission
            || deposits.Any(o =>
                o.Position is null || o.Radius is not (> 0 and <= int.MaxValue) || o.Radius != Math.Truncate(o.Radius.Value)
            )
            || deposits.Sum(o => (long)o.Radius!.Value) != quantity
        )
        {
            throw new InvalidDataException("Mining mission deposits do not match the catalog objective.");
        }
        bool cloud = type.GroupId == MiningDefinitions.GasCloudGroup;
        return deposits
            .Select(o => new MissionDeposit(
                new(
                    o.ObjectID!.Value,
                    typeId,
                    type.GroupId,
                    type.CategoryId,
                    1,
                    Position(o.Position!) - entry,
                    DungeonObjectGeometry.Radius(type.CategoryId, type.Radius, cloud ? null : o.Radius, volume)
                )
                {
                    IsGlobal = false,
                    Solid = !cloud,
                },
                (int)o.Radius!.Value
            ))
            .ToImmutableArray();
    }

    internal static ImmutableArray<MissionRoomProfile> BindRooms(
        CatalogDbContext catalog,
        MissionDefinition definition,
        ClientDungeons dungeon,
        int corporation
    )
    {
        var source = dungeon.Rooms ?? throw new InvalidDataException("Mission dungeon has no rooms.");
        var bindings = definition.Rooms.IsEmpty
            ? new[]
            {
                new MissionRoomDefinition(
                    int.Parse(source.Single().Key, System.Globalization.CultureInfo.InvariantCulture),
                    dungeon.EntryObjectID!.Value
                ),
            }
            : definition.Rooms.ToArray();
        if (
            !definition.Scripted && bindings.Length != source.Count
            || bindings.Select(r => r.RoomId).Distinct().Count() != bindings.Length
            || bindings[0].EntryObjectId != dungeon.EntryObjectID
            || !definition.Mining && !definition.Scripted && definition.Waves.IsDefaultOrEmpty
            || definition.Waves.Length * MissionRules.MembersPerWave > MissionRules.NpcsPerMission
        )
        {
            throw new InvalidDataException("Mission room bindings or NPC identity budget are invalid.");
        }
        if (
            definition.SalvageObjectId is long wreckId
            && (!definition.Career || !source.Values.Any(room => room.Objects!.Values.Any(obj => obj.ObjectID == wreckId)))
        )
        {
            throw new InvalidDataException("Career mission wreck is outside the pinned dungeon rooms.");
        }
        var catalogGates = dungeon.Connections?.Select(g => g.FromObjectID).ToHashSet() ?? [];
        if (!catalogGates.SetEquals(definition.Gates.Select(g => (long?)g.FromObjectId)))
        {
            throw new InvalidDataException("Every catalog gate needs an explicit destination binding.");
        }
        var roomPositions = bindings
            .Select((room, index) => (room.RoomId, Position: new SpacePosition(index * MissionGateRules.RoomSpacing, 0, 0)))
            .ToDictionary(r => r.RoomId, r => r.Position);
        if (definition.Gates.Any(g => !roomPositions.ContainsKey(g.DestinationRoomId)))
        {
            throw new InvalidDataException($"Mission {definition.MissionId}: invalid gate destination.");
        }
        List<MissionRoomProfile> rooms = [];
        foreach (var binding in bindings)
        {
            var room = source[binding.RoomId.ToString(System.Globalization.CultureInfo.InvariantCulture)];
            var entry = room.Objects!.Values.Single(o => o.ObjectID == binding.EntryObjectId);
            var origin = Position(entry.Position!);
            var offset = roomPositions[binding.RoomId];
            MissionVisitPoint? BindPoint(long objectId, double range) =>
                room.Objects.Values.SingleOrDefault(o => o.ObjectID == objectId)?.Position is { } position
                    ? new(offset + Position(position) - origin, range, objectId)
                    : null;
            var visit = definition.CareerVisit is { } visitTarget ? BindPoint(visitTarget.ObjectId, visitTarget.Range) : null;
            var hazard = definition.CareerHazard is { } hazardTarget ? BindPoint(hazardTarget.ObjectId, hazardTarget.Range) : null;
            var anchors = room
                .Objects.Values.Where(o => o.TypeID.HasValue && o.Position is not null)
                .OrderBy(o => o.ObjectID)
                .Select(o => (Source: o, Type: catalog.FittingType(o.TypeID!.Value)))
                .Where(o => o.Source.Entities is { Count: > 0 } || o.Type?.GroupId == NpcEncounterDefinitions.SentryGroup)
                .Select(o => new MissionSpawnAnchor(
                    o.Source.ObjectID!.Value,
                    Position(o.Source.Position!) - origin,
                    o.Source.GuardCommand?.AggressionRange is > 0
                        ? o.Source.GuardCommand.AggressionRange.Value
                        : NpcEncounterDefinitions.VisibilityRange,
                    o.Source.GuardCommand?.ObjectTriggerSpawn != 1
                        && (o.Source.Entities is not { Count: > 0 } || o.Source.Entities.Values.Any(e => e.TriggerSpawn != 1)),
                    o.Source.GuardCommand?.ObjectTriggerSpawn == 1 || o.Source.Entities?.Values.Any(e => e.TriggerSpawn == 1) == true,
                    o.Type?.GroupId == NpcEncounterDefinitions.SentryGroup ? o.Type.Id : null
                ))
                .ToImmutableArray();
            List<StaticSpaceObject> objects = [];
            foreach (var item in room.Objects.Values.Where(o => o.TypeID.HasValue && o.Position is not null))
            {
                var type = catalog.FittingType(item.TypeID!.Value);
                var gate = definition.Gates.FirstOrDefault(g => g.FromObjectId == item.ObjectID);
                bool container = definition.Containers.Any(c => c.ObjectId == item.ObjectID);
                bool structure = definition.Structures.Any(s => s.ObjectId == item.ObjectID);
                bool isVisitTarget = item.ObjectID.HasValue && (item.ObjectID == visit?.ObjectId || item.ObjectID == hazard?.ObjectId);
                if (
                    type is null
                    || definition.Mining && MiningDefinitions.IsResource(type.CategoryId, type.GroupId)
                    || definition.CareerDeposits.Any(deposit => deposit.ObjectId == item.ObjectID)
                    || !container && !structure && !isVisitTarget && type.CategoryId is not (2 or 25)
                    || type.GroupId == InvisibleBeaconGroup
                    || item.ObjectID == binding.EntryObjectId && gate is null
                )
                {
                    continue;
                }
                if (type.GroupId == MissionGateRules.AccelerationGateGroup && gate is null)
                {
                    throw new InvalidDataException("Unbound acceleration gate in mission room.");
                }
                var position = offset + Position(item.Position!) - origin;
                objects.Add(
                    new StaticSpaceObject(
                        item.ObjectID!.Value,
                        type.Id,
                        type.GroupId,
                        type.CategoryId,
                        corporation,
                        position,
                        DungeonObjectGeometry.Radius(
                            type.CategoryId,
                            type.Radius,
                            item.Radius,
                            catalog.Read(CatalogData.Client.Types, (long)type.Id)?.Volume ?? 0
                        )
                    )
                    {
                        IsGlobal = false,
                        Solid = gate is null && DungeonObjectGeometry.IsSolid(type.GroupId),
                        AccelerationGateDirection = gate is null ? null : (roomPositions[gate.DestinationRoomId] - position).Unit,
                        DungeonObjectId = gate?.FromObjectId,
                        Name =
                            (container || structure || isVisitTarget) && item.ObjectNameID is long name
                                ? catalog.Read(CatalogData.Client.LocalizationFsdEnUs, name)?.Text
                                : null,
                        StandingThresholds = container || structure ? NpcProfileCatalog.ReadStandingThresholds(catalog, type.Id) : null,
                    }.BindDungeon(catalog, item)
                );
            }
            var gates = definition
                .Gates.Where(g => room.Objects.Values.Any(o => o.ObjectID == g.FromObjectId))
                .Select(g =>
                {
                    var connection = dungeon.Connections!.Value.Single(c => c.FromObjectID == g.FromObjectId);
                    if (g.Key is { } key)
                    {
                        _ = MissionGateAccessRules.RequiresKey(key, false);
                        _ = catalog.RequireItem(key.TypeId);
                    }
                    if (
                        g.RequiresDeliveryObjectId is long delivery
                        && (
                            definition.EpicArcId is null
                            || !definition.Containers.Any(c => c.ObjectId == delivery && c.DepositTypeId > 0)
                            || !objects.Any(o => o.Id == delivery)
                        )
                    )
                    {
                        throw new InvalidDataException("A delivery-locked gate requires a mission cargo receiver in the same room.");
                    }
                    var access = new MissionGateAccess(
                        connection.AllowedShipsList is > 0 ? CatalogTypeLists.Read(catalog, connection.AllowedShipsList.Value) : null,
                        (connection.AllowedShipRaces ?? []).ToHashSet(),
                        connection.DisallowedFittedTypesList is > 0
                            ? CatalogTypeLists.Read(catalog, connection.DisallowedFittedTypesList.Value)
                            : null,
                        g.Key
                    );
                    return new MissionRoomGate(g.FromObjectId, g.DestinationRoomId, g.RequiresClear, access);
                })
                .ToImmutableArray();
            if (gates.Any(g => !objects.Any(o => o.Id == g.ObjectId && o.GroupId == MissionGateRules.AccelerationGateGroup)))
            {
                throw new InvalidDataException($"Mission {definition.MissionId}, room {binding.RoomId}: invalid gate source.");
            }
            rooms.Add(
                new(binding.RoomId, offset, objects.ToImmutableArray(), gates)
                {
                    SpawnAnchors = anchors,
                    CareerVisit = visit,
                    CareerHazard = hazard,
                }
            );
        }
        if (rooms.Sum(r => r.Gates.Length) != definition.Gates.Length)
        {
            throw new InvalidDataException("Every mission gate must belong to a bound room.");
        }
        if (
            definition.CareerVisit is { } careerVisit
            && (
                !definition.Scripted
                || careerVisit.Range <= 0
                || !double.IsFinite(careerVisit.Range)
                || careerVisit.ThermalDamage < 0
                || !double.IsFinite(careerVisit.ThermalDamage)
                || rooms.Count(r => r.CareerVisit is not null) != 1
            )
        )
        {
            throw new InvalidDataException("A career proximity objective requires one bound target and a positive range.");
        }
        if (definition.CareerVisit?.RequiredCargoTypeId is int requiredCargo)
        {
            if (!definition.CareerSacrifice || requiredCargo <= 0)
            {
                throw new InvalidDataException("A proximity-based ship loss requires a valid cargo type.");
            }
            _ = catalog.RequireItem(requiredCargo);
        }
        if (
            definition.CareerHazard is { } careerHazard
            && (
                !definition.Scripted
                || careerHazard.Range <= 0
                || !double.IsFinite(careerHazard.Range)
                || careerHazard.ElectromagneticDamage <= 0
                || !double.IsFinite(careerHazard.ElectromagneticDamage)
                || careerHazard.IntervalSeconds <= 0
                || rooms.Count(r => r.CareerHazard is not null) != 1
            )
        )
        {
            throw new InvalidDataException("A career hazard requires one bound emitter, a positive range, damage and an interval.");
        }
        if (definition.Waves.Any(w => w.RoomId != 0 && !bindings.Any(r => r.RoomId == w.RoomId)))
        {
            throw new InvalidDataException("Mission wave refers to an unavailable room.");
        }
        if (rooms.Sum(r => r.Objects.Length) > MissionRules.NpcsPerMission)
        {
            throw new InvalidDataException("Mission objects exceed their reserved identity range.");
        }
        if (
            definition.Containers.Length > MissionRules.NpcsPerMission
            || definition.Containers.Select(c => c.ObjectId).Distinct().Count() != definition.Containers.Length
        )
        {
            throw new InvalidDataException("Invalid mission container identities.");
        }
        foreach (var container in definition.Containers)
        {
            bool deposit = container.DepositTypeId > 0;
            if (
                rooms.SelectMany(r => r.Objects).Count(o => o.Id == container.ObjectId) != 1
                || (container.TypeId == 0) != (container.Quantity == 0)
                || container.Quantity < 0
                || container.TypeId < 0
                || container.DepositTypeId < 0
                || container.CompletesOnHack && (definition.EpicArcId is null || container.Analyzer is null || deposit)
                || container.RequiresMiningDepletion && (!container.CompletesOnHack || definition.CareerDeposits.IsEmpty)
                || container.CompletesOnTake && (definition.Career || container.TypeId <= 0 || container.RequiresClear || deposit)
                || !deposit
                    && (
                        container.TypeId == 0 && !container.CompletesOnHack
                        || container.DepositQuantity != 0
                        || container.DepositRequiresDestroyedObjectId is not null
                    )
                || deposit
                    && (
                        definition.EpicArcId is null
                        || container.DepositQuantity <= 0
                        || container.DepositTypeId == container.TypeId
                        || container.RequiresClear
                        || container.Analyzer is not null
                        || container.AdditionalItems.Any(item => item.TypeId == container.DepositTypeId)
                        || container.DepositRequiresDestroyedObjectId is { } structureId
                            && !definition.Structures.Any(structure => structure.ObjectId == structureId)
                    )
            )
            {
                throw new InvalidDataException("Mission container has invalid contents or geometry.");
            }
            if (container.TypeId > 0)
            {
                _ = catalog.RequireItem(container.TypeId);
            }
            if (deposit)
            {
                _ = catalog.RequireItem(container.DepositTypeId);
            }
        }
        if (
            definition.Structures.Length > MissionRules.NpcsPerMission
            || definition.Structures.Length + definition.Containers.Length > MissionRules.NpcsPerMission
            || definition.Structures.Select(s => s.ObjectId).Distinct().Count() != definition.Structures.Length
        )
        {
            throw new InvalidDataException("Invalid mission structure identities.");
        }
        foreach (var structure in definition.Structures)
        {
            var item = rooms.SelectMany(r => r.Objects).SingleOrDefault(o => o.Id == structure.ObjectId);
            if (
                item is null
                || !MissionStructureRules.IsDestructibleGroup(item.GroupId)
                || definition.Containers.Any(c => c.ObjectId == structure.ObjectId)
                || new NpcProfileCatalog().Read(catalog, item.TypeId).Defense.Structure <= 0
            )
            {
                throw new InvalidDataException("A mission structure needs destructible catalog geometry and positive hull health.");
            }
            if (structure.Drop is { } drop)
            {
                if (drop.TypeId <= 0 || drop.Quantity <= 0)
                {
                    throw new InvalidDataException("Invalid mission structure objective drop.");
                }
                _ = catalog.RequireItem(drop.TypeId);
                _ = catalog.RequireItem(MissionStructureRules.RecoveryContainerType);
            }
        }
        foreach (var group in definition.Waves.SelectMany(w => w.Groups))
        {
            if (group.LootEachMember && group.LootQuantity <= 0)
            {
                throw new InvalidDataException("Per-member mission loot needs a positive drop quantity.");
            }
            if (group.LootTypeId != 0 || group.LootQuantity != 0)
            {
                if (group.LootTypeId <= 0 || group.LootQuantity <= 0)
                {
                    throw new InvalidDataException("Invalid mission key loot definition.");
                }
                _ = catalog.RequireItem(group.LootTypeId);
            }
            if (group.LootToPilotCargo && group.LootTypeId <= 0)
            {
                throw new InvalidDataException("Direct mission cargo requires an objective item and positive quantity.");
            }
            if (
                group.LootInContainer
                && (
                    group.LootToPilotCargo
                    || group.LootTypeId <= 0
                    || group.LootQuantity <= 0
                    || catalog.RequireItem(JetcanRules.TypeId) is not { GroupId: JetcanRules.GroupId, Capacity: > 0 }
                )
            )
            {
                throw new InvalidDataException("Mission cargo containers require valid loot and an available cargo container type.");
            }
            if (
                group.NameId is int nameId
                && (
                    nameId <= 0
                    || group.CareerName is not null
                    || string.IsNullOrWhiteSpace(catalog.Require(CatalogData.Client.LocalizationFsdEnUs, nameId).Text)
                )
            )
            {
                throw new InvalidDataException("Mission NPC name must resolve to a pinned localization label.");
            }
        }
        if (
            definition.SalvageObjectId is not null
            && (
                rooms.Sum(room => room.Objects.Length) >= MissionRules.NpcsPerMission
                || definition.Waves.Length * MissionRules.MembersPerWave >= MissionRules.NpcsPerMission
            )
        )
        {
            throw new InvalidDataException("The career wreck's reserved slot is occupied.");
        }
        for (int i = 0; i < definition.Waves.Length; i++)
        {
            var wave = definition.Waves[i];
            var waveRoom = rooms.Single(room => room.Id == (wave.RoomId == 0 ? rooms[0].Id : wave.RoomId));
            if (wave.Trigger != MissionWaveTrigger.ContainerApproach && wave.TriggerRange != 0)
            {
                throw new InvalidDataException("Mission wave range requires a container approach trigger.");
            }
            if (wave.ApproachTrigger is not null && wave.Trigger != MissionWaveTrigger.NpcApproach)
            {
                throw new InvalidDataException("An NPC approach target requires an NPC approach wave.");
            }
            foreach (var group in wave.Groups.Where(group => group.AnchorObjectId.HasValue))
            {
                if (
                    !waveRoom.SpawnAnchors.Any(a => a.ObjectId == group.AnchorObjectId && a.SentryTypeId is null)
                    || group.Types.IsDefaultOrEmpty
                    || group.Types.Any(typeId => catalog.RequireItem(typeId).GroupId == NpcEncounterDefinitions.SentryGroup)
                )
                {
                    throw new InvalidDataException(
                        "A mission spawn anchor binding needs mobile NPCs and a mobile anchor in the same room."
                    );
                }
            }
            if (wave.Trigger == MissionWaveTrigger.NpcDestroyed)
            {
                ValidateDeathWave(definition, i, rooms[0].Id);
                continue;
            }
            if (wave.DeathTrigger is not null)
            {
                throw new InvalidDataException("Mission wave death triggers require an NPC destruction wave.");
            }
            if (wave.Trigger == MissionWaveTrigger.NpcHealthThreshold)
            {
                ValidateHealthWave(catalog, definition, i, rooms[0].Id);
                continue;
            }
            if (wave.HealthTrigger is not null)
            {
                throw new InvalidDataException("Mission wave health thresholds require an NPC health trigger.");
            }
            if (wave.Trigger == MissionWaveTrigger.NpcApproach)
            {
                ValidateNpcApproach(definition, i, rooms[0].Id);
                continue;
            }
            if (wave.Trigger is MissionWaveTrigger.ContainerApproach or MissionWaveTrigger.ContainerLooted)
            {
                if (
                    wave.DelayTicks != 0
                    || wave.Groups.IsDefaultOrEmpty
                    || wave.Groups.Any(g => g.Count <= 0 || g.Types.IsDefaultOrEmpty || g.Required || g.CompletesMission)
                    || !definition.Containers.Any(c => c.ObjectId == wave.TriggerObjectId && c.CompletesOnTake)
                    || !waveRoom.Objects.Any(o => o.Id == wave.TriggerObjectId)
                    || wave.Trigger == MissionWaveTrigger.ContainerApproach
                        && (!double.IsFinite(wave.TriggerRange) || wave.TriggerRange <= 0)
                )
                {
                    throw new InvalidDataException(
                        "A container-triggered wave needs an optional roster and a pickup container in its room."
                    );
                }
                continue;
            }
            if (wave.Trigger == MissionWaveTrigger.RoomArrivalDelay)
            {
                if (wave.DelayTicks <= 0 || wave.TriggerObjectId != 0 || wave.Groups.IsDefaultOrEmpty || wave.Groups.Any(g => g.Count <= 0))
                {
                    throw new InvalidDataException("Timed mission waves require a positive arrival delay and a nonempty roster.");
                }
                continue;
            }
            if (wave.DelayTicks != 0)
            {
                throw new InvalidDataException("Mission wave delays require an arrival timer.");
            }
            if (wave.Trigger == MissionWaveTrigger.PreviousWaveCleared)
            {
                continue;
            }
            bool valid = wave.Trigger switch
            {
                MissionWaveTrigger.Visit => waveRoom.CareerVisit is not null,
                MissionWaveTrigger.Mining => rooms.Count == 1 && !definition.CareerDeposits.IsEmpty,
                MissionWaveTrigger.Delivery => definition.Containers.Any(container =>
                    container.ObjectId == wave.TriggerObjectId && container.DepositTypeId > 0
                ) && waveRoom.Objects.Any(obj => obj.Id == wave.TriggerObjectId),
                MissionWaveTrigger.StructureDamaged or MissionWaveTrigger.StructureDestroyed => definition.Structures.Any(s =>
                    s.ObjectId == wave.TriggerObjectId
                ) && waveRoom.Objects.Any(o => o.Id == wave.TriggerObjectId),
                MissionWaveTrigger.HackResolved => definition.Containers.Any(c => c.ObjectId == wave.TriggerObjectId && c.CompletesOnHack)
                    && waveRoom.Objects.Any(o => o.Id == wave.TriggerObjectId),
                _ => false,
            };
            if (!definition.Scripted || !valid)
            {
                throw new InvalidDataException("Mission wave trigger needs a career objective in its own room.");
            }
        }
        return rooms.ToImmutableArray();
    }

    private static void ValidateHealthWave(CatalogDbContext catalog, MissionDefinition definition, int index, int firstRoom)
    {
        var wave = definition.Waves[index];
        if (
            wave.HealthTrigger is not { } trigger
            || trigger.SourceWave < 0
            || trigger.SourceWave >= index
            || (trigger.SourceGroup.HasValue ? trigger.NpcTypeId != 0 : trigger.NpcTypeId <= 0)
            || !double.IsFinite(trigger.RemainingFraction)
            || trigger.RemainingFraction is < 0 or > 1
            || !Enum.IsDefined(trigger.Layer)
            || wave.TriggerObjectId != 0
            || wave.DelayTicks != 0
            || wave.Groups.IsDefaultOrEmpty
            || wave.Groups.Any(g => g.Count <= 0)
        )
        {
            throw new InvalidDataException("Invalid NPC health wave threshold or roster.");
        }
        var source = definition.Waves[trigger.SourceWave];
        if (!IsSameRoom(source, wave, firstRoom))
        {
            throw new InvalidDataException("An NPC health wave must select targets in the same room.");
        }
        ImmutableArray<int> targetTypes;
        if (trigger.SourceGroup is int groupIndex)
        {
            if (
                groupIndex < 0
                || groupIndex >= source.Groups.Length
                || source.Groups[groupIndex] is not { Count: > 0, Types.IsDefaultOrEmpty: false } group
            )
            {
                throw new InvalidDataException("An NPC health wave needs a nonempty source group.");
            }
            targetTypes = group.Types;
        }
        else
        {
            var candidates = source.Groups.Where(g => g.Types.Contains(trigger.NpcTypeId)).ToArray();
            if (candidates is not [{ Count: 1, Types.Length: 1 }])
            {
                throw new InvalidDataException("An NPC health wave must select one guaranteed NPC by type.");
            }
            targetTypes = [trigger.NpcTypeId];
        }
        var npcs = new NpcProfileCatalog();
        if (
            targetTypes.Any(type =>
                type <= 0 || MissionEncounterRules.LayerHealth(npcs.Read(catalog, type).Defense.Undamaged, trigger.Layer) <= 0
            )
        )
        {
            throw new InvalidDataException("Every target of an NPC health wave must have the selected health layer.");
        }
    }

    private static void ValidateDeathWave(MissionDefinition definition, int index, int firstRoom)
    {
        var wave = definition.Waves[index];
        if (
            wave.DeathTrigger is not { } trigger
            || trigger.SourceWave < 0
            || trigger.SourceWave >= index
            || trigger.NpcTypeId < 0
            || trigger.KillCount <= 0
            || wave.HealthTrigger is not null
            || wave.TriggerObjectId != 0
            || wave.DelayTicks != 0
            || wave.Groups.IsDefaultOrEmpty
            || wave.Groups.Any(g => g.Count <= 0 || g.Types.IsDefaultOrEmpty)
        )
        {
            throw new InvalidDataException("Invalid NPC destruction wave trigger or roster.");
        }
        var source = definition.Waves[trigger.SourceWave];
        var types = trigger.NpcTypeIds;
        if (
            !types.IsDefaultOrEmpty
            && (
                trigger.NpcTypeId != 0
                || trigger.SourceSlot.HasValue
                || trigger.KillCount != 1
                || types.Any(type => type <= 0)
                || types.Distinct().Count() != types.Length
            )
        )
        {
            throw new InvalidDataException("A mission NPC destruction type list must select the first casualty of any listed type.");
        }
        long guaranteed = source
            .Groups.Where(g => g.Count > 0 && !g.Types.IsDefaultOrEmpty)
            .Where(g =>
                types.IsDefaultOrEmpty
                    ? trigger.NpcTypeId == 0 || g.Types.All(type => type == trigger.NpcTypeId)
                    : g.Types.All(types.Contains)
            )
            .Sum(g => (long)g.Count);
        if (trigger.SourceSlot is int slot && (slot < 0 || slot >= guaranteed || trigger.NpcTypeId != 0 || trigger.KillCount != 1))
        {
            throw new InvalidDataException("A mission NPC destruction slot must identify one source NPC without a type or count filter.");
        }
        if (!IsSameRoom(source, wave, firstRoom) || trigger.KillCount > guaranteed)
        {
            throw new InvalidDataException("An NPC destruction wave needs enough guaranteed source NPCs in the same room.");
        }
    }

    private static bool IsSameRoom(MissionWave first, MissionWave second, int firstRoom) =>
        (first.RoomId == 0 ? firstRoom : first.RoomId) == (second.RoomId == 0 ? firstRoom : second.RoomId);

    private static void ValidateNpcApproach(MissionDefinition definition, int index, int firstRoom)
    {
        var wave = definition.Waves[index];
        if (
            wave.ApproachTrigger is not { } trigger
            || trigger.SourceWave < 0
            || trigger.SourceWave >= index
            || trigger.SourceGroup < 0
            || !double.IsFinite(trigger.Range)
            || trigger.Range <= 0
            || wave.TriggerObjectId != 0
            || wave.DelayTicks != 0
            || wave.Groups.IsDefaultOrEmpty
            || wave.Groups.Any(group => group.Count <= 0 || group.Types.IsDefaultOrEmpty || group.Required || group.CompletesMission)
        )
        {
            throw new InvalidDataException("An NPC approach wave needs an earlier target group, a positive range and optional enemies.");
        }
        var source = definition.Waves[trigger.SourceWave];
        if (
            !IsSameRoom(source, wave, firstRoom)
            || source.Groups.IsDefaultOrEmpty
            || trigger.SourceGroup >= source.Groups.Length
            || source.Groups[trigger.SourceGroup] is { Count: <= 0 } or { Types.IsDefaultOrEmpty: true }
        )
        {
            throw new InvalidDataException("An NPC approach wave needs a populated source group in its own room.");
        }
    }

    private static SpacePosition Position(ClientAtomsParametersInputsItemDefaultValueObject position) =>
        new(position.X ?? 0, position.Y ?? 0, position.Z ?? 0);
}
