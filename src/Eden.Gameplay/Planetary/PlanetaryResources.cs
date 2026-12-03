namespace Eden.Gameplay.Planetary;

public static class PlanetaryResources
{
    private const long MaximumSimulationDuration = 28 * TimeSpan.TicksPerDay;
    private const int MaximumSimulatedBaseQuantity = 1_000_000;

    // inventorycommon.const planet type IDs and raw commodities. The eight ordinary
    // planet distributions are also documented by UniWiki's Planetary Commodities.
    public const int Temperate = 11;
    public const int Ice = 12;
    public const int Gas = 13;
    public const int Oceanic = 2014;
    public const int Lava = 2015;
    public const int Barren = 2016;
    public const int Storm = 2017;
    public const int Plasma = 2063;
    public const int Microorganisms = 2073;
    public const int BaseMetals = 2267;
    public const int AqueousLiquids = 2268;
    public const int NobleMetals = 2270;
    public const int HeavyMetals = 2272;
    public const int PlankticColonies = 2286;
    public const int ComplexOrganisms = 2287;
    public const int CarbonCompounds = 2288;
    public const int Autotrophs = 2305;
    public const int NonCsCrystals = 2306;
    public const int FelsicMagma = 2307;
    public const int SuspendedPlasma = 2308;
    public const int IonicSolutions = 2309;
    public const int NobleGas = 2310;
    public const int ReactiveGas = 2311;
    public const int MaximumBands = 30;
    private const double ConstantHarmonic = 0.28209479177387814;
    private const long NuggetPeriod = TimeSpan.TicksPerDay;
    private const long RecoveryHalfLife = 2 * TimeSpan.TicksPerDay;
    public const long RecoveryWindow = 7 * RecoveryHalfLife;
    private static readonly double[] s_harmonicNormalization = HarmonicNormalization();

    public static int Proximity(int remoteSensing, PlanetarySurveyAccess access)
    {
        if (remoteSensing is < 1 or > 5)
        {
            throw new InvalidDataException("Train Remote Sensing before surveying planetary resources.");
        }
        if (access.LocalOrOwned)
        {
            return 4;
        }
        if (!access.RemoteAllowed || access.Observer is null || access.Target is null)
        {
            throw new InvalidDataException("This planet cannot be surveyed remotely from your current system.");
        }
        const double LightYearMeters = 9_460_730_472_580_800;
        double distance = access.Observer.DistanceTo(access.Target) / LightYearMeters;
        if (distance > 2 * remoteSensing - 1)
        {
            throw new InvalidDataException("This planet is outside your Remote Sensing range.");
        }
        double[] ranges = [9, 7, 5, 3, 1];
        return Array.FindLastIndex(ranges, range => distance <= range);
    }

    public static PlanetaryResourceField Survey(
        PlanetaryPlanet planet,
        int typeId,
        int bands,
        PlanetarySurveySkills skills,
        PlanetarySurveyAccess access,
        long now = 0,
        IReadOnlyList<PlanetaryExtraction>? extractions = null
    )
    {
        if (
            bands is < 1 or > MaximumBands
            || !Types(planet.TypeId).Contains(typeId)
            || skills.Planetology is < 0 or > 5
            || skills.AdvancedPlanetology is < 0 or > 5
        )
        {
            throw new InvalidDataException("Choose a resource native to this planet and a valid scan resolution.");
        }
        int proximity = Proximity(skills.RemoteSensing, access);
        // Pinned appConst.planetResourceProximityLimits; skills add one/two bands.
        int[] minimum = [2, 4, 6, 10, 15];
        int[] maximum = [6, 10, 15, 20, 30];
        int resolution = minimum[proximity] + skills.Planetology + 2 * skills.AdvancedPlanetology;
        int actualBands = Math.Min(bands, Math.Min(maximum[proximity], resolution));
        return new(actualBands, proximity, Coefficients(planet, typeId, actualBands, now, extractions));
    }

    public static IReadOnlyList<int> Types(int planetType) =>
        planetType switch
        {
            Temperate => [AqueousLiquids, Autotrophs, CarbonCompounds, ComplexOrganisms, Microorganisms],
            Ice => [AqueousLiquids, HeavyMetals, Microorganisms, NobleGas, PlankticColonies],
            Gas => [AqueousLiquids, BaseMetals, IonicSolutions, NobleGas, ReactiveGas],
            Oceanic => [AqueousLiquids, CarbonCompounds, ComplexOrganisms, Microorganisms, PlankticColonies],
            Lava => [BaseMetals, FelsicMagma, HeavyMetals, NonCsCrystals, SuspendedPlasma],
            Barren => [AqueousLiquids, BaseMetals, CarbonCompounds, Microorganisms, NobleMetals],
            Storm => [AqueousLiquids, BaseMetals, IonicSolutions, NobleGas, SuspendedPlasma],
            Plasma => [BaseMetals, HeavyMetals, NobleMetals, NonCsCrystals, SuspendedPlasma],
            _ => [],
        };

    // The real spherical-harmonic coefficients drive both native scan bytes and server yield.
    public static float[] Coefficients(
        PlanetaryPlanet planet,
        int typeId,
        int bands,
        long now = 0,
        IReadOnlyList<PlanetaryExtraction>? extractions = null
    ) => Coefficients(planet, typeId, bands, now, extractions, null);

    private readonly record struct DepletionPatch(double Latitude, double Longitude, double Radius, double Pressure);

    private static float[] Coefficients(
        PlanetaryPlanet planet,
        int typeId,
        int bands,
        long now,
        IReadOnlyList<PlanetaryExtraction>? extractions,
        IReadOnlyList<DepletionPatch>? patches
    )
    {
        if (bands is < 1 or > MaximumBands)
        {
            throw new InvalidDataException("Choose between one and thirty resource bands.");
        }
        Span<double> values = stackalloc double[bands * bands];
        values.Clear();
        uint seed = unchecked((uint)planet.Id * 2654435761u ^ (uint)typeId * 2246822519u);
        double richness = Quality(planet);
        values[0] = richness * (0.37 + 0.10 * Next(ref seed)) / ConstantHarmonic;
        for (int peak = 0; peak < 5; peak++)
        {
            double latitude = Math.Acos(2 * Next(ref seed) - 1);
            double longitude = Math.Tau * Next(ref seed);
            double abundance = richness * (0.22 + 0.18 * Next(ref seed));
            AddPatch(values, bands, latitude, longitude, 8 + 4 * peak, abundance);
        }
        if (now > 0)
        {
            uint nuggetSeed = seed ^ unchecked((uint)(now / NuggetPeriod) * 3266489917u);
            double latitude = Math.Acos(2 * Next(ref nuggetSeed) - 1);
            double longitude = Math.Tau * Next(ref nuggetSeed);
            double intensity = Math.Sin(Math.PI * (now % NuggetPeriod) / NuggetPeriod);
            AddPatch(values, bands, latitude, longitude, 48, richness * 0.18 * intensity);
        }
        foreach (var extraction in extractions ?? [])
        {
            if (extraction.TypeId != typeId || !Recovering(extraction, now))
            {
                continue;
            }
            double pressure = Pressure(richness, extraction, now);
            if (pressure == 0)
            {
                continue;
            }
            int power = DepletionPower(extraction.HeadRadius);
            foreach (var head in extraction.Heads)
            {
                AddPatch(values, bands, head.Latitude, head.Longitude, power, -pressure);
            }
        }
        foreach (var patch in patches ?? [])
        {
            AddPatch(values, bands, patch.Latitude, patch.Longitude, DepletionPower(patch.Radius), -patch.Pressure);
        }
        var coefficients = new float[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            coefficients[i] = (float)values[i];
        }
        return coefficients;
    }

    public static IReadOnlyList<PlanetaryDepletionSample> SimulateDepletion(
        PlanetaryPlanet planet,
        int typeId,
        long start,
        long duration,
        IReadOnlyList<PlanetaryExtraction> existing,
        IReadOnlyList<PlanetaryDepletionPoint> points
    )
    {
        if (
            !Types(planet.TypeId).Contains(typeId)
            || duration is < TimeSpan.TicksPerDay or > MaximumSimulationDuration
            || points.Count is < 1 or > PlanetaryRules.MaximumHeads
        )
        {
            throw new InvalidDataException("Choose a local resource, one to ten points and a forecast of one to twenty-eight days.");
        }
        long end = checked(start + duration);
        var current = Coefficients(planet, typeId, MaximumBands, start, existing);
        var baseline = Coefficients(planet, typeId, MaximumBands, end, existing);
        double richness = Quality(planet);
        var patches = points.Select(point => SimulatedPatch(point, typeId, start, end, richness, current)).ToArray();
        var projected = Coefficients(planet, typeId, MaximumBands, end, existing, patches);
        return points
            .Select(point => new PlanetaryDepletionSample(
                RawDensity(baseline, point.Latitude, point.Longitude),
                RawDensity(projected, point.Latitude, point.Longitude)
            ))
            .ToArray();
    }

    private static DepletionPatch SimulatedPatch(
        PlanetaryDepletionPoint point,
        int typeId,
        long start,
        long end,
        double richness,
        float[] current
    )
    {
        PlanetaryRules.Coordinates(point.Latitude, point.Longitude);
        long programDuration = (long)point.DurationMinutes * TimeSpan.TicksPerMinute;
        if (
            point.BaseQuantity is < 0 or > MaximumSimulatedBaseQuantity
            || programDuration is < 15 * TimeSpan.TicksPerMinute or > MaximumSimulationDuration
            || !double.IsFinite(point.HeadRadius)
            || point.HeadRadius is < PlanetaryRules.MinimumHeadRadius or > PlanetaryRules.MaximumHeadRadius
        )
        {
            throw new InvalidDataException("Choose a valid base amount, extraction duration and head radius for each point.");
        }
        double cycleHours = PlanetaryRules.ExtractionCycleHours(programDuration / (double)TimeSpan.TicksPerHour);
        long cycleTicks = checked((long)(cycleHours * TimeSpan.TicksPerHour));
        // Relative to the ordinary yield of this head at the beginning of the forecast.
        double estimated = PlanetaryRules.BaseExtractionQuantity(Density(current, point.Latitude, point.Longitude), point.HeadRadius);
        double amountScale = point.BaseQuantity / Math.Max(estimated, 1);
        var sample = new PlanetaryExtraction(0, typeId, start, start, programDuration, cycleTicks, point.HeadRadius, []);
        double pressure = 0;
        for (long installed = start; installed < end; installed += programDuration)
        {
            var repeat = sample with { InstalledAt = installed, EndsAt = checked(installed + programDuration) };
            if (Recovering(repeat, end))
            {
                pressure += Pressure(richness, repeat, end);
            }
        }
        return new(point.Latitude, point.Longitude, point.HeadRadius, pressure * amountScale);
    }

    private static double Pressure(double richness, PlanetaryExtraction extraction, long now)
    {
        long elapsed = Math.Max(0, Math.Min(now, extraction.EndsAt) - extraction.InstalledAt);
        long extractedTicks = elapsed / extraction.CycleTicks * extraction.CycleTicks;
        double fraction = (double)extractedTicks / extraction.DurationTicks;
        double hours = (double)extraction.DurationTicks / TimeSpan.TicksPerHour;
        double regrowth = Math.Pow(0.5, (double)Math.Max(0, now - extraction.EndsAt) / RecoveryHalfLife);
        return richness * fraction * regrowth * (0.11 + 0.08 * (1 - Math.Exp(-hours / 8)));
    }

    private static int DepletionPower(double headRadius)
    {
        double radius = Math.Clamp(headRadius, PlanetaryRules.MinimumHeadRadius, PlanetaryRules.MaximumHeadRadius);
        return checked(
            (int)
                Math.Round(
                    130
                        - 90
                            * (radius - PlanetaryRules.MinimumHeadRadius)
                            / (PlanetaryRules.MaximumHeadRadius - PlanetaryRules.MinimumHeadRadius)
                )
        );
    }

    public static bool Recovering(PlanetaryExtraction extraction, long now) =>
        now - extraction.EndsAt < RecoveryWindow && extraction.EndsAt - extraction.InstalledAt >= extraction.CycleTicks;

    // Only the constant harmonic contributes to the spherical mean.
    public static double MeanDensity(PlanetaryPlanet planet, int typeId, long now, IReadOnlyList<PlanetaryExtraction> extractions) =>
        Math.Clamp(Coefficients(planet, typeId, 1, now, extractions)[0] * ConstantHarmonic, 0, 1);

    public static PlanetaryDistributionSample LocalDistribution(
        PlanetaryPlanet planet,
        int typeId,
        double latitude,
        double longitude,
        long now,
        IReadOnlyList<PlanetaryExtraction> extractions
    )
    {
        double quality = Quality(planet);
        double original = RawDensity(Coefficients(planet, typeId, MaximumBands), latitude, longitude);
        double beforeExtraction = RawDensity(Coefficients(planet, typeId, MaximumBands, now), latitude, longitude);
        double raw = RawDensity(Coefficients(planet, typeId, MaximumBands, now, extractions), latitude, longitude);
        return new(original / quality, quality, beforeExtraction - raw, Math.Clamp(raw, 0, 1), raw);
    }

    private static double Quality(PlanetaryPlanet planet) =>
        planet.Security is double security ? 1.15 - 0.4 * Math.Clamp(security, 0, 1) : 1;

    public static double Density(ReadOnlySpan<float> coefficients, double latitude, double longitude) =>
        Math.Clamp(RawDensity(coefficients, latitude, longitude), 0, 1);

    private static double RawDensity(ReadOnlySpan<float> coefficients, double latitude, double longitude)
    {
        int bands = (int)Math.Sqrt(coefficients.Length);
        if (bands is < 1 or > MaximumBands || bands * bands != coefficients.Length)
        {
            throw new InvalidDataException("A planetary resource field must contain a complete set of harmonic bands.");
        }
        Span<double> harmonics = stackalloc double[coefficients.Length];
        FillHarmonics(harmonics, bands, latitude, longitude);
        double density = 0;
        for (int i = 0; i < coefficients.Length; i++)
        {
            density += coefficients[i] * harmonics[i];
        }
        return density;
    }

    private static double Next(ref uint seed)
    {
        seed = unchecked(seed * 1664525u + 1013904223u);
        return seed / 4294967296.0;
    }

    // Expand ((1 + dot) / 2)^power in Legendre polynomials. The addition theorem rotates
    // this positive lobe to the requested coordinates in the same real basis as the client.
    private static void AddPatch(Span<double> coefficients, int bands, double latitude, double longitude, int power, double amplitude)
    {
        int patchBands = Math.Min(bands, power + 1);
        Span<double> harmonics = stackalloc double[patchBands * patchBands];
        FillHarmonics(harmonics, patchBands, latitude, longitude);
        double weight = amplitude * (4 * Math.PI) / (power + 1);
        for (int degree = 0; degree < patchBands; degree++)
        {
            for (int i = degree * degree; i < (degree + 1) * (degree + 1); i++)
            {
                coefficients[i] += weight * harmonics[i];
            }
            weight *= (double)(power - degree) / (power + degree + 2);
        }
    }

    private static void FillHarmonics(Span<double> values, int bands, double latitude, double longitude)
    {
        double polarCos = Math.Cos(latitude);
        double polarSin = Math.Sin(latitude);
        double diagonal = 1;
        for (int order = 0; order < bands; order++)
        {
            // Native SH samples extractor heads at (2*pi - theta, phi).
            double cosine = Math.Cos(order * longitude);
            double sine = Math.Sin(-order * longitude);
            double previous = 0;
            double legendre = diagonal;
            for (int degree = order; degree < bands; degree++)
            {
                int center = degree * (degree + 1);
                double value = legendre * s_harmonicNormalization[center + order];
                values[center + order] = value * cosine;
                values[center - order] = order == 0 ? value : value * sine;
                (previous, legendre) = (
                    legendre,
                    ((2 * degree + 1) * polarCos * legendre - (degree + order) * previous) / (degree - order + 1)
                );
            }
            diagonal *= -(2 * order + 1) * polarSin;
        }
    }

    private static double[] HarmonicNormalization()
    {
        var values = new double[MaximumBands * MaximumBands];
        for (int degree = 0; degree < MaximumBands; degree++)
        {
            int center = degree * (degree + 1);
            double factor = (2 * degree + 1) / (4 * Math.PI);
            values[center] = Math.Sqrt(factor);
            for (int order = 1; order <= degree; order++)
            {
                factor /= (degree - order + 1) * (degree + order);
                values[center + order] = Math.Sqrt(2 * factor);
            }
        }
        return values;
    }

    public static double AngularDistance(double latitude, double longitude, double otherLatitude, double otherLongitude) =>
        Math.Acos(
            Math.Clamp(
                Math.Cos(latitude) * Math.Cos(otherLatitude)
                    + Math.Sin(latitude) * Math.Sin(otherLatitude) * Math.Cos(longitude - otherLongitude),
                -1,
                1
            )
        );
}
