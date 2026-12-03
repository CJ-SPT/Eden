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
            method
                is not (
                    "GMAddCommodity"
                    or "GMConvertCommandCenter"
                    or "GMGetLocalDistributionReport"
                    or "GMForceInstallProgram"
                    or "GMRunDepletionSim"
                )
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
                case "GMConvertCommandCenter":
                    var convert = BlueRead.Tuple(args, 1);
                    if (industry.ConvertCommandCenter(pilot, boundPlanet, BlueRead.PositiveInteger(convert[0])))
                    {
                        context.Notifications.Add(new PlanetaryStateChanged(boundPlanet, CommandCentersChanged: false));
                    }
                    return PilotCallResult.None;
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
                case "GMRunDepletionSim":
                    var forecast = PlanetaryDepletionRequest.FromBlue(args);
                    var samples = industry.SimulateDepletion(boundPlanet, forecast.ResourceTypeId, forecast.Duration, forecast.Points);
                    context.Notifications.Add(new PlanetaryDepletionForecast(forecast.Duration, samples));
                    return PilotCallResult.None;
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

internal sealed record PlanetaryDepletionRequest(int ResourceTypeId, long Duration, IReadOnlyList<PlanetaryDepletionPoint> Points)
{
    internal static PlanetaryDepletionRequest FromBlue(object?[] args)
    {
        var payload = BlueRead.Tuple(args, 2);
        int resource = checked((int)BlueRead.PositiveInteger(payload[0]));
        var info = PlanetaryRequestWire.Fields(payload[1]);
        long duration = PlanetaryRequestWire.Integer(info.GetValueOrDefault("totalDuration"));
        var points = PlanetaryRequestWire.Sequence(info.GetValueOrDefault("points"));
        if (points.Count is < 1 or > PlanetaryRules.MaximumHeads)
        {
            throw new InvalidDataException("Choose one to ten depletion points.");
        }
        return new(resource, duration, points.Select(ReadPoint).ToArray());
    }

    private static PlanetaryDepletionPoint ReadPoint(object? value)
    {
        var point = PlanetaryRequestWire.Fields(value);
        return new(
            PlanetaryRequestWire.Number(point.GetValueOrDefault("latitude")),
            PlanetaryRequestWire.Number(point.GetValueOrDefault("longitude")),
            PlanetaryRequestWire.Int32(point.GetValueOrDefault("amount")),
            PlanetaryRequestWire.Int32(point.GetValueOrDefault("duration")),
            PlanetaryRequestWire.Number(point.GetValueOrDefault("headRadius"))
        );
    }
}

internal sealed record PlanetaryDepletionForecast(long Duration, IReadOnlyList<PlanetaryDepletionSample> Samples)
    : PilotNotification("OnRemoteMessage")
{
    public override object?[] Arguments => ["CustomInfo", new Dictionary<string, object?> { ["info"] = new BlueUnicode(Describe()) }];

    private string Describe()
    {
        double days = Duration / (double)TimeSpan.TicksPerDay;
        string header = string.Create(CultureInfo.InvariantCulture, $"Resource depletion forecast after {days:0.##} days (raw density)");
        var points = Samples.Select(
            (sample, index) =>
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Point {index + 1} | Baseline {sample.Baseline:P2} | Forecast {sample.Simulated:P2}"
                )
        );
        return string.Join("<br>", points.Prepend(header));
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
