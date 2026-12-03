using System.Text.Json;
using Eden.Data.World.Planetary;
using Eden.Gameplay.Planetary;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;

namespace Eden.World.Planetary;

internal sealed partial class PilotPlanetaryIndustryStore
{
    public PlanetaryResourceAbundance ResourceAbundance(int planetId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                long now = Now;
                var planet = PlanetaryCatalogReader.Planet(catalog, planetId);
                var extraction = ResourceExtractions(world, planetId);
                var densities = PlanetaryResources
                    .Types(planet.TypeId)
                    .ToDictionary(typeId => typeId, typeId => PlanetaryResources.MeanDensity(planet, typeId, now, extraction));
                return new PlanetaryResourceAbundance(now, densities);
            }
        );
    }

    internal static IReadOnlyList<PlanetaryExtraction> ResourceExtractions(WorldAction world, int planetId) =>
        ReadExtractions(world.Set<SavedPlanetaryResources>().Find(planetId));

    private static PlanetaryExtraction[] ReadExtractions(SavedPlanetaryResources? saved) =>
        saved is null ? [] : JsonSerializer.Deserialize<PlanetaryExtraction[]>(saved.StateJson) ?? [];

    private static void UpdateResourceExtractions(WorldAction world, PlanetaryColony before, IReadOnlyList<PlanetaryPin> after, long now)
    {
        var active = after.Where(pin => pin.Program is not null).ToDictionary(pin => pin.Id);
        var saved = world.Set<SavedPlanetaryResources>().Find(before.PlanetId);
        var prior = ReadExtractions(saved);
        var stopped = before
            .Pins.Where(pin =>
                pin.Program is { } program && program.ExpiresAt > now && active.GetValueOrDefault(pin.Id)?.Program != program
            )
            .Select(pin => pin.Id)
            .ToHashSet();
        var beforeIds = before.Pins.Where(pin => pin.Program is not null).ToDictionary(pin => pin.Id, pin => pin.Program);
        var next = prior
            .Select(extraction =>
                stopped.Contains(extraction.PinId) && extraction.EndsAt > now ? extraction with { EndsAt = now } : extraction
            )
            .Where(extraction => PlanetaryResources.Recovering(extraction, now))
            .Concat(
                active
                    .Values.Where(pin => beforeIds.GetValueOrDefault(pin.Id) != pin.Program)
                    .Select(pin =>
                    {
                        var program = pin.Program!;
                        return new PlanetaryExtraction(
                            pin.Id,
                            program.TypeId,
                            program.InstalledAt,
                            program.ExpiresAt,
                            program.ExpiresAt - program.InstalledAt,
                            program.CycleTicks,
                            program.HeadRadius,
                            pin.Heads ?? []
                        );
                    })
            )
            .OrderBy(extraction => extraction.InstalledAt)
            .ThenBy(extraction => extraction.PinId)
            .ToArray();
        if (prior.AsSpan().SequenceEqual(next))
        {
            return;
        }
        if (next.Length == 0 && saved is not null)
        {
            world.Remove(saved);
            return;
        }
        saved ??= world.Add(new SavedPlanetaryResources { PlanetId = before.PlanetId }).Entity;
        saved.StateJson = JsonSerializer.Serialize(next);
    }
}
