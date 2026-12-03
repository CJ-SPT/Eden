using Eden.Gameplay.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

internal sealed partial class ProbeScanningHandler
{
    private PilotCallResult CallQualityAssurance(
        PilotCallContext context,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        if ((context.Roles & (long)PilotRole.QualityAssurance) == 0)
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected QA scanner arguments.");
            }
            object? request = BlueRead.Tuple(args, 1)[0];
            long pilot = context.Pilot.PilotId;
            long now = Now;
            context.Flight.Checkpoint();
            if (!context.Flight.CanUseSelfModules)
            {
                throw new InvalidDataException("Operate the QA scanner from a ship in space.");
            }

            if (method == "QAScanSites")
            {
                return new QaSignatureScanResults(scanning.ResolveForQualityAssurance(pilot, SignatureSelection(request), now));
            }
            if (request is not long duration)
            {
                throw new InvalidDataException("Specify a probe duration in milliseconds.");
            }
            Advance(context);
            _probes = scanning.OverrideExpiry(pilot, duration, now);
            Advance(context);
            return PilotCallResult.None;
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static ProbeSignatureSelection SignatureSelection(object? value)
    {
        if (value is not object?[] selections)
        {
            throw new InvalidDataException("Expected a tuple of scan site identifiers.");
        }
        HashSet<long> siteIds = [];
        HashSet<string> targetIds = new(StringComparer.OrdinalIgnoreCase);
        foreach (object? item in selections)
        {
            if (item is long)
            {
                siteIds.Add(BlueRead.PositiveInteger(item));
            }
            else
            {
                string target = BlueRead.Text(item).Trim();
                if (target.Length == 0)
                {
                    throw new InvalidDataException("Expected a scan target identifier.");
                }
                targetIds.Add(target);
            }
        }
        return new(siteIds, targetIds);
    }
}
