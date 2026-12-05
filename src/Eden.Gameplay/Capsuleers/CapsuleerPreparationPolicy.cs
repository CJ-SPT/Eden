using System.Text.Json.Serialization;

namespace Eden.Gameplay.Capsuleers;

[JsonConverter(typeof(JsonStringEnumConverter<CapsuleerPreparationPriority>))]
public enum CapsuleerPreparationPriority
{
    NullsecFirst,
    LowsecFirst,
    HighsecFirst,
}

public sealed record CapsuleerPreparationPolicy
{
    public bool PrepareHighsec { get; init; } = true;
    public bool PrepareLowsec { get; init; } = true;
    public bool PrepareNullsec { get; init; } = true;
    public bool FavorFrontierBorders { get; init; } = true;
    public CapsuleerPreparationPriority Priority { get; init; }

    public void Validate()
    {
        if (!Enum.IsDefined(Priority))
        {
            throw new InvalidDataException("The background preparation priority must be nullsec, lowsec or highsec first.");
        }
    }

    public bool Includes(TrafficSecurityBand band) =>
        band switch
        {
            TrafficSecurityBand.High => PrepareHighsec,
            TrafficSecurityBand.Low => PrepareLowsec,
            TrafficSecurityBand.Null => PrepareNullsec,
            _ => false,
        };

    public int Order(TrafficSecurityBand band) =>
        (Priority, band) switch
        {
            (CapsuleerPreparationPriority.HighsecFirst, TrafficSecurityBand.High)
            or (CapsuleerPreparationPriority.LowsecFirst, TrafficSecurityBand.Low) => -1,
            _ => (int)band,
        };
}
