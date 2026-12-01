using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Eden.Data.Catalog;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Maps;
using Eden.World.Catalog;

namespace Eden.World.Flight;

internal enum FilamentDestination
{
    Noise,
    Signal,
    Perun,
    Veles,
    Svarog,
    Border,
    Internal,
    Home,
    Devana,
    Extraction,
    HighSecurityStorm,
    LowSecurityStorm,
    NullSecurityStorm,
    Exordium,
}

internal sealed record FilamentDefinition(
    FilamentDestination Destination,
    int TraceType,
    int Capacity,
    double FleetRange,
    long SpoolUp,
    double LightYearRange,
    int SkillPointLimit,
    int AgeLimitHours
);

internal static class TravelFilamentCatalog
{
    internal const int Exordium = 10001004;
    private const int Manifest = 30100032;
    private const int Zarzakh = 30100000;
    private const int Pochven = HomeStationRules.PochvenRegion;
    private const int FleetRange = 2067;
    private const int FleetCapacity = 2832;
    private const int ActiveSystem = 3025;
    private const int DescriptionMessage = 3026;
    private const int LocationList = 3096;
    private const int LightYearRange = 3097;
    private const int SpoolUp = 5783;
    private const int SkillPointLimit = 6214;
    private const int AgeLimit = 6215;

    private static readonly ConditionalWeakTable<CatalogProvider, DestinationIndex> s_indexes = new();

    // CCP's Triglavian Space conduit classifications and the EDI 28-system Minor Victory roster.
    private static readonly HashSet<int> s_home = [30001372, 30002702, 30003504];
    private static readonly HashSet<int> s_border = [30000192, 30001381, 30010141, 30020141, 30040141, 30045328];
    private static readonly HashSet<string> s_minorVictory = new(StringComparer.Ordinal)
    {
        "Actee",
        "Akora",
        "Aldik",
        "Arraron",
        "Atgur",
        "Athounon",
        "Carrou",
        "Gammel",
        "Hikkoken",
        "Hirri",
        "Inaya",
        "Kulelen",
        "Litiura",
        "Manjonakko",
        "Netsalakka",
        "Nonni",
        "Obe",
        "Onanam",
        "Ordat",
        "Oshaima",
        "Ossa",
        "Pakkonen",
        "Piekura",
        "Reitsato",
        "Sotrenzur",
        "Taisy",
        "Vaajaita",
        "Vaaralen",
    };

    internal static FilamentDefinition Read(CatalogDbContext catalog, int typeId, long pilotId)
    {
        var type = catalog.FittingType(typeId);
        if (type?.GroupId is not (TravelFilamentRules.RandomKeyGroup or TravelFilamentRules.TriglavianKeyGroup))
        {
            throw new TravelFilamentException(TravelFilamentError.InvalidKeyType, pilotId);
        }
        var attributes = catalog.FittingAttributes(typeId);
        int Attribute(int id) => (int)attributes.GetValueOrDefault((Eden.Gameplay.Dogma.DogmaAttributeId)id);
        int capacity = Attribute(FleetCapacity);
        int seconds = Attribute(SpoolUp);
        var (destination, trace) = Attribute(LocationList) switch
        {
            4510 => (FilamentDestination.Perun, TravelFilamentRules.TriglavianTrace),
            4512 => (FilamentDestination.Veles, TravelFilamentRules.TriglavianTrace),
            4511 => (FilamentDestination.Svarog, TravelFilamentRules.TriglavianTrace),
            4513 => (FilamentDestination.Border, TravelFilamentRules.TriglavianTrace),
            4514 => (FilamentDestination.Internal, TravelFilamentRules.TriglavianTrace),
            4515 => (FilamentDestination.Home, TravelFilamentRules.TriglavianTrace),
            4516 => (FilamentDestination.Devana, TravelFilamentRules.TriglavianTrace),
            4569 => (FilamentDestination.Extraction, TravelFilamentRules.TriglavianTrace),
            5079 => (FilamentDestination.Exordium, TravelFilamentRules.NeedlejackTrace),
            _ => Attribute(DescriptionMessage) switch
            {
                561098 => (
                    Attribute(ActiveSystem) == 1 ? FilamentDestination.Signal : FilamentDestination.Noise,
                    TravelFilamentRules.NeedlejackTrace
                ),
                >= 554512 and <= 554514 => (FilamentDestination.HighSecurityStorm, TravelFilamentRules.IceStormTrace),
                >= 554515 and <= 554517 => (FilamentDestination.NullSecurityStorm, TravelFilamentRules.IceStormTrace),
                >= 554518 and <= 554520 => (FilamentDestination.LowSecurityStorm, TravelFilamentRules.IceStormTrace),
                _ => throw new TravelFilamentException(TravelFilamentError.InvalidKeyType, pilotId),
            },
        };
        if (capacity is < 1 or > 25 || seconds <= 0 || Attribute(FleetRange) <= 0)
        {
            throw new TravelFilamentException(TravelFilamentError.InvalidKeyType, pilotId);
        }
        return new(
            destination,
            trace,
            capacity,
            Attribute(FleetRange),
            seconds * TimeSpan.TicksPerSecond,
            attributes.GetValueOrDefault((Eden.Gameplay.Dogma.DogmaAttributeId)LightYearRange),
            Attribute(SkillPointLimit),
            Attribute(AgeLimit)
        );
    }

    internal static int Choose(
        CatalogDbContext catalog,
        FilamentDefinition filament,
        int source,
        long pilot,
        long now,
        MapPilotPopulation population
    )
    {
        var index = s_indexes.GetValue(catalog.Definitions, definitions => new(definitions));
        if (AbyssalRules.IsSystem(source))
        {
            throw new TravelFilamentException(TravelFilamentError.Abyss, pilot);
        }
        if (WormholeRules.IsWormholeSystem(source))
        {
            throw new TravelFilamentException(TravelFilamentError.WormholeSpaceDisallowed, pilot);
        }
        int region = catalog.RequireSystem(source).RegionId;
        bool inPochven = region == Pochven;
        bool outbound = filament.Destination is FilamentDestination.Devana or FilamentDestination.Extraction;
        if (region == Exordium || source == Zarzakh)
        {
            throw new TravelFilamentException(TravelFilamentError.BannedSystem);
        }
        if (outbound && !inPochven)
        {
            throw new TravelFilamentException(TravelFilamentError.TriglavianSpaceOnly);
        }
        if (inPochven && !outbound)
        {
            throw new TravelFilamentException(TravelFilamentError.TriglavianSpaceDisallowed);
        }
        if (filament.Destination == FilamentDestination.Exordium && index.Security(source) != 7)
        {
            throw new TravelFilamentException(TravelFilamentError.HighSecOnly);
        }

        var candidates = index.Candidates(filament, source, now);
        if (candidates.Length == 0)
        {
            var reason =
                filament.TraceType == TravelFilamentRules.IceStormTrace ? TravelFilamentError.NoStorms : TravelFilamentError.Unknown;
            throw new TravelFilamentException(reason);
        }
        if (filament.Destination is FilamentDestination.Noise or FilamentDestination.Signal)
        {
            int Activity(int system) => population.Systems.GetValueOrDefault(system).InSpace;
            int threshold = filament.Destination == FilamentDestination.Signal ? candidates.Max(Activity) : candidates.Min(Activity);
            candidates = candidates.Where(system => Activity(system) == threshold).ToArray();
        }
        return candidates[RandomNumberGenerator.GetInt32(candidates.Length)];
    }

    private sealed class DestinationIndex(CatalogProvider catalog)
    {
        private readonly CatalogSystemDefinition[] _known = catalog
            .Systems.Values.Where(s => s.RegionId is >= 10000001 and <= 10000069 and not (10000004 or 10000017 or 10000019))
            .OrderBy(s => s.Id)
            .ToArray();
        private readonly CatalogSystemDefinition[] _pochven = catalog.Systems.Values.Where(s => s.RegionId == Pochven).ToArray();

        internal int Security(int system) =>
            catalog.SystemContentSecurity(system) switch
            {
                >= 0.45 => 7,
                >= 0.05 => 8,
                not null => 9,
                null => 0,
            };

        private SpacePosition? Center(int id)
        {
            var center = catalog.Find(CatalogData.Client.Systems, (long)id)?.Center;
            return center is { X: double x, Y: double y, Z: double z } ? new(x, y, z) : null;
        }

        internal int[] Candidates(FilamentDefinition filament, int source, long now)
        {
            var origin = filament.Destination == FilamentDestination.Extraction ? Center(source) : null;
            IEnumerable<int> systems = filament.Destination switch
            {
                FilamentDestination.Noise or FilamentDestination.Signal => KnownSystems(9),
                FilamentDestination.Perun => _pochven.Where(s => s.ConstellationId == 20000787).Select(s => s.Id),
                FilamentDestination.Veles => _pochven.Where(s => s.ConstellationId == 20000789).Select(s => s.Id),
                FilamentDestination.Svarog => _pochven.Where(s => s.ConstellationId == 20000788).Select(s => s.Id),
                FilamentDestination.Border => _pochven.Where(s => s_border.Contains(s.Id)).Select(s => s.Id),
                FilamentDestination.Internal => _pochven.Where(s => !s_border.Contains(s.Id) && !s_home.Contains(s.Id)).Select(s => s.Id),
                FilamentDestination.Home => _pochven.Where(s => s_home.Contains(s.Id)).Select(s => s.Id),
                FilamentDestination.Devana => _known.Where(s => s_minorVictory.Contains(s.Name)).Select(s => s.Id),
                FilamentDestination.Extraction => _known
                    .Where(s =>
                        origin is not null
                        && Center(s.Id) is { } target
                        && origin.DistanceTo(target) <= filament.LightYearRange * CapitalTravelRules.LightYearMeters
                    )
                    .Select(s => s.Id),
                FilamentDestination.HighSecurityStorm => StormSystems(7, source, now),
                FilamentDestination.LowSecurityStorm => StormSystems(8, source, now),
                FilamentDestination.NullSecurityStorm => StormSystems(9, source, now),
                FilamentDestination.Exordium => catalog.Systems.ContainsKey(Manifest) ? [Manifest] : [],
                _ => [],
            };
            return systems.Where(id => id != source).ToArray();
        }

        private IEnumerable<int> KnownSystems(int security) => _known.Select(s => s.Id).Where(id => Security(id) == security);

        private int[] StormSystems(int security, int source, long now)
        {
            // Eden's recurring Winter Nexus window follows the published December 9 to January 12 season.
            var date = DateTime.FromFileTimeUtc(now);
            if (!(date.Month == 12 && date.Day >= 9 || date.Month == 1 && date.Day < 12))
            {
                return [];
            }
            int[] pool = KnownSystems(security).Where(id => catalog.GatesInSystem(id).Length != 0).ToArray();
            if (pool.Length == 0)
            {
                return [];
            }
            int offset = (int)(date.Ticks / TimeSpan.TicksPerDay % pool.Length);
            return Enumerable
                .Range(0, Math.Min(3, pool.Length))
                .Select(slot => pool[(offset + slot * (pool.Length / 3 + 1)) % pool.Length])
                .Where(id => id != source)
                .Distinct()
                .ToArray();
        }
    }
}
