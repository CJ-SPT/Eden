using System.Globalization;
using Eden.Gameplay.Planetary;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Planetary;

[Injectable]
internal sealed class PlanetaryAdministrationHandler(IPlanetaryAdministration industry) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            method is not ("GMAddCommodity" or "GMGetLocalDistributionReport" or "GMForceInstallProgram")
            || (context.Roles & (long)PilotRole.GameMasterLow) == 0
        )
        {
            return PilotCallResult.Unsupported;
        }
        int boundPlanet = 0;
        string prefix = PlanetaryIndustryHandler.BindingPrefix;
        bool bound =
            service.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(service.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out boundPlanet)
            && boundPlanet > 0;
        if (!bound && (service != "planetMgr" || method != "GMGetLocalDistributionReport"))
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected planetary administration options.");
        }
        long pilot = context.Pilot.PilotId;
        try
        {
            switch (method)
            {
                case "GMGetLocalDistributionReport":
                    var query = BlueRead.Tuple(args, 2);
                    int planet = checked((int)BlueRead.PositiveInteger(query[0]));
                    if (bound && planet != boundPlanet)
                    {
                        throw new InvalidDataException("Report resource distribution for the bound planet.");
                    }
                    var point = BlueRead.Tuple(query[1], 2);
                    // Build 3662168 sends (theta, phi), while the colony model uses (colatitude, longitude).
                    return new PlanetaryDistributionReply(
                        industry.LocalDistribution(planet, BlueRead.Number(point[1]), BlueRead.Number(point[0]))
                    );
                case "GMAddCommodity":
                    var deposit = BlueRead.Tuple(args, 3);
                    industry.AddCommodity(
                        pilot,
                        boundPlanet,
                        BlueRead.PositiveInteger(deposit[0]),
                        new(checked((int)BlueRead.PositiveInteger(deposit[1])), checked((int)BlueRead.PositiveInteger(deposit[2])))
                    );
                    break;
                case "GMForceInstallProgram":
                    var design = BlueRead.Tuple(args, 6);
                    industry.ForceInstallProgram(
                        pilot,
                        boundPlanet,
                        BlueRead.PositiveInteger(design[0]),
                        new(
                            checked((int)BlueRead.PositiveInteger(design[1])),
                            BlueRead.PositiveInteger(design[2]),
                            checked((int)BlueRead.PositiveInteger(design[3])),
                            PlanetaryRequestWire.Int32(design[4]),
                            BlueRead.Number(design[5])
                        )
                    );
                    break;
            }
            context.Notifications.Add(new PlanetaryStateChanged(boundPlanet, CommandCentersChanged: false));
            return PilotCallResult.None;
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record PlanetaryDistributionReply(IReadOnlyDictionary<int, PlanetaryDistributionSample> Samples) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["base"] = Values(sample => sample.Base),
            ["quality"] = Values(sample => sample.Quality),
            ["deplete"] = Values(sample => sample.Depletion),
            ["final"] = Values(sample => sample.Final),
            ["raw"] = Values(sample => sample.Raw),
        };

    private Dictionary<long, object?> Values(Func<PlanetaryDistributionSample, double> select) =>
        Samples.ToDictionary(sample => (long)sample.Key, sample => (object?)select(sample.Value));
}
