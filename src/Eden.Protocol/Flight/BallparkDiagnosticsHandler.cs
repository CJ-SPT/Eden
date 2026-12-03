using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Flight;

[Injectable]
internal sealed class BallparkDiagnosticsHandler(TimeProvider clock) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "beyonce" || method != "GetRelativity")
        {
            return PilotCallResult.Unsupported;
        }
        if (context.Flight is not { InBallpark: true, Translocating: false, Pilot.Position: { } position } flight)
        {
            return new PilotCallResult.Failure("Enter a solar system before comparing flight state.");
        }
        // Michelle.GetRelativity sends client coordinates, a Destiny stamp, and two Blue wallclock readings.
        if (args is not [var x, var y, var z, long, long, long] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Supply a position and client clock readings.");
        }
        try
        {
            SpacePosition clientPosition = new(BlueRead.Number(x), BlueRead.Number(y), BlueRead.Number(z));
            double distance = position.DistanceTo(clientPosition);
            if (!double.IsFinite(distance))
            {
                return new PilotCallResult.Failure("Supply a valid position.");
            }
            long wallTime = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
            return new BallparkRelativityReply(distance, position, flight.SimulatedStamp, wallTime);
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record BallparkRelativityReply(double Distance, SpacePosition Position, int Stamp, long WallTime) : BlueModel
{
    // Eden uses the same wall clock for Blue's adjusted and unadjusted readings.
    public override object ToBlue() => new object?[] { Distance, Position.X, Position.Y, Position.Z, Stamp, WallTime, WallTime };
}
