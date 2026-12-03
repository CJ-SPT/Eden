using System.Collections.Frozen;
using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;

namespace Eden.World.Exploration;

internal enum AgencyActivitySlot
{
    Homefront = 200,
    PirateRaid,
    PirateIceHeist,
    Triglavian,
    DrifterHive,
}

internal sealed record AgencyActivityProfile(
    AgencyActivitySlot Slot,
    int Archetype,
    int FactionId,
    CombatAnomalyDefinition Encounter,
    int IceType = 0
);

internal sealed record AgencyActivityPlacement(int SystemId, SpacePosition Position, AgencyActivityProfile Profile);

internal sealed record AgencyActivityCatalog(
    IReadOnlyList<AgencyActivityPlacement> Placements,
    FrozenDictionary<int, AgencyActivityProfile> Profiles
)
{
    internal const int TrafficStop = 10705;
    internal const int AngelOutpost = 10471;
    internal const int GuristasOutpost = 10480;
    internal const int AngelIceHeist = 10496;
    internal const int GuristasIceHeist = 10497;
    internal const int DroneSwarm = 9007;
    internal const int DrifterHive = 13008;
    internal const int AzdajaRedoubt = 31000006;

    private const int GuristasHauler = 13717;
    private const int GistiiAmbusher = 16874;
    private const int GistiiRaider = 16885;
    private const int SplinterAlvi = 18087;
    private const int SilverfishAlvi = 3744;
    private const int ClearIcicle = 16262;
    private const int BlueIce = 16264;
    private const int EntityCategory = 11;

    // Dungeon archetypes in build 3662168.
    private const int TriglavianArchetype = 65;
    private const int DrifterHiveArchetype = 24;
    private const int VigilantTyrannos = 1000274;
    private const int HomefrontArchetype = 70;
    private const int IceHeistArchetype = 74;
    private const int OpenOutpostArchetype = 78;

    private sealed record Design(
        int DungeonId,
        AgencyActivitySlot Slot,
        int Archetype,
        NpcPirateFaction Hostiles,
        int CorporationId,
        (int Count, int TypeId)[] Groups,
        int IceType = 0
    );

    // Pinned client dungeon IDs provide discovery metadata. Eden authors the groups and grid placement.
    private static readonly Design[] s_designs =
    [
        new(
            TrafficStop,
            AgencyActivitySlot.Homefront,
            HomefrontArchetype,
            NpcPirateFaction.Guristas,
            1000127,
            [(1, GuristasHauler), (2, CombatAnomalyRules.PithiArrogator)]
        ),
        new(
            AngelOutpost,
            AgencyActivitySlot.PirateRaid,
            OpenOutpostArchetype,
            NpcPirateFaction.Angels,
            1000135,
            [(3, GistiiAmbusher), (2, GistiiRaider)]
        ),
        new(
            GuristasOutpost,
            AgencyActivitySlot.PirateRaid,
            OpenOutpostArchetype,
            NpcPirateFaction.Guristas,
            1000127,
            [(3, CombatAnomalyRules.PithiArrogator), (2, CombatAnomalyRules.PithiInfiltrator)]
        ),
        new(
            AngelIceHeist,
            AgencyActivitySlot.PirateIceHeist,
            IceHeistArchetype,
            NpcPirateFaction.Angels,
            1000135,
            [(2, GistiiAmbusher)],
            ClearIcicle
        ),
        new(
            GuristasIceHeist,
            AgencyActivitySlot.PirateIceHeist,
            IceHeistArchetype,
            NpcPirateFaction.Guristas,
            1000127,
            [(2, CombatAnomalyRules.PithiArrogator)],
            BlueIce
        ),
        new(
            DroneSwarm,
            AgencyActivitySlot.Triglavian,
            TriglavianArchetype,
            NpcPirateFaction.RogueDrones,
            1000001,
            [(3, SplinterAlvi), (2, SilverfishAlvi)]
        ),
        new(
            DrifterHive,
            AgencyActivitySlot.DrifterHive,
            DrifterHiveArchetype,
            NpcPirateFaction.Drifters,
            VigilantTyrannos,
            [(1, NpcIntegratedWeaponCatalog.KobalosFrigate), (1, NpcIntegratedWeaponCatalog.StrategosDreadnought)]
        ),
    ];

    private static readonly (int SystemId, int DungeonId)[] s_seeds =
    [
        (30000142, TrafficStop), // Jita
        (30002187, TrafficStop), // Amarr
        (30002510, TrafficStop), // Rens
        (30002659, TrafficStop), // Dodixie
        (30002542, AngelOutpost), // Auga
        (30003068, AngelIceHeist), // Kourmonen
        (30002813, GuristasOutpost), // Tama
        (30004979, GuristasIceHeist), // Heydieles
        (30001445, DroneSwarm), // Nalvula
        (30002702, DroneSwarm), // Archee
        (AzdajaRedoubt, DrifterHive),
    ];

    private static readonly CatalogDefinition<AgencyActivityCatalog> s_catalog = new("agency-activities", Load);

    internal static AgencyActivityCatalog Read(CatalogDbContext catalog) => catalog.GlobalDefinition(s_catalog);

    internal static bool Manages(int slot) => slot is >= (int)AgencyActivitySlot.Homefront and <= (int)AgencyActivitySlot.DrifterHive;

    private static AgencyActivityCatalog Load(CatalogDbContext catalog, int unused)
    {
        Dictionary<int, AgencyActivityProfile> profiles = [];
        foreach (var design in s_designs)
        {
            var dungeon = catalog.Read(CatalogData.Client.Dungeons, design.DungeonId);
            if (
                dungeon is not { DungeonNameID: > 0, FactionID: > 0, EntryTypeID: CombatAnomalyRules.AnomalyTypeId }
                || dungeon.ArchetypeID != design.Archetype
                || design.Groups.Any(group => !HasDefender(catalog, group.TypeId))
                || (
                    design.Slot == AgencyActivitySlot.DrifterHive
                    && (
                        dungeon.FactionID != (int)NpcPirateFaction.Drifters
                        || design.Groups.Any(group => !NpcIntegratedWeaponCatalog.HasHiveWeapon(catalog, group.TypeId))
                    )
                )
                || (design.IceType != 0 && catalog.FittingType(design.IceType)?.GroupId != MiningDefinitions.IceGroup)
            )
            {
                continue;
            }
            var wave = new AnomalyEncounterWave(
                "Defenders",
                [.. design.Groups.Select(group => new AnomalyNpcGroup(group.Count, group.Count, [group.TypeId], false, false, false))]
            );
            CombatAnomalyDefinition encounter = new(
                design.DungeonId,
                (int)dungeon.DungeonNameID.Value,
                (int)(dungeon.Difficulty ?? 1),
                design.Hostiles,
                design.CorporationId,
                "",
                new(-18_000, 3_000, 11_000),
                [wave],
                [],
                Reconstructed: true
            );
            profiles.Add(design.DungeonId, new(design.Slot, design.Archetype, (int)dungeon.FactionID.Value, encounter, design.IceType));
        }

        List<AgencyActivityPlacement> placements = [];
        foreach (var (system, dungeon) in s_seeds)
        {
            if (profiles.GetValueOrDefault(dungeon) is not { } profile || catalog.FindSystem(system) is null)
            {
                continue;
            }
            var anchor = catalog.CelestialsInSystem(system).MinBy(c => c.Id);
            if (anchor is not null)
            {
                const double placementOffset = 950_000_000_000;
                placements.Add(new(system, new(anchor.X + placementOffset, anchor.Y, anchor.Z - placementOffset), profile));
            }
        }
        return new(placements, profiles.ToFrozenDictionary());
    }

    private static bool HasDefender(CatalogDbContext catalog, int typeId) =>
        catalog.FittingType(typeId) is { CategoryId: EntityCategory }
        && catalog.Read(CatalogData.Client.Types, (long)typeId)?.WreckTypeID is long wreck
        && catalog.FittingType(wreck) is { GroupId: WreckDefinitions.Group };
}
