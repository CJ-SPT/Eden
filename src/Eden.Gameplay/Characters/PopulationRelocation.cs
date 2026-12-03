using System.Collections.Immutable;
using System.Text.Json;

namespace Eden.Gameplay.Characters;

public sealed record PopulationRelocationOptions(int OriginSystemId, int MaximumPilots, ImmutableArray<int> DestinationStationIds)
{
    public static PopulationRelocationOptions Disabled { get; } = new(0, 0, []);

    public bool Enabled => OriginSystemId > 0;

    public static PopulationRelocationOptions Read(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? Disabled
            : (
                JsonSerializer.Deserialize<PopulationRelocationOptions>(json)
                ?? throw new InvalidDataException("Missing relocation settings.")
            ).Validate();

    public PopulationRelocationOptions Validate()
    {
        if (
            Enabled
            && (
                MaximumPilots <= 0
                || DestinationStationIds.IsDefaultOrEmpty
                || DestinationStationIds.Length is < 2 or > 32
                || DestinationStationIds.Any(id => id <= 0)
                || DestinationStationIds.Distinct().Count() != DestinationStationIds.Length
            )
        )
        {
            throw new InvalidDataException(
                "Configure a positive login population limit and two to thirty-two distinct destination stations."
            );
        }
        return this;
    }
}

public sealed record PopulationRelocationDestination(int SystemId, int StationId);

public sealed record PopulationRelocationOffer(
    long PilotId,
    long ShipId,
    int OriginStationId,
    IReadOnlyList<PopulationRelocationDestination> Destinations
)
{
    public const long LifetimeTicks = 2 * TimeSpan.TicksPerMinute;
}

public interface IPopulationRelocation
{
    PopulationRelocationOffer? Offer(long accountId, long pilotId);
    void Relocate(long accountId, PopulationRelocationOffer offer, int destinationSystem, long expiresAt);
}
