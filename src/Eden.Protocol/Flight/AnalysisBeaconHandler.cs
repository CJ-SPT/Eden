using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Flight;

[Injectable]
internal sealed class AnalysisBeaconHandler(IAnalysisBeacons beacons, ISovereigntyResources? sovereignty = null) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) == ("characterEnergyMgr", "GetMyEnergyState"))
        {
            if (!beacons.Enabled)
            {
                return PilotCallResult.Unsupported;
            }
            return args.Length == 0 && keywords is not { Count: > 0 }
                ? new CharacterEnergyReply(beacons.Energy(context.Pilot.PilotId))
                : new PilotCallResult.Failure("Reading available qubits takes no options.");
        }
        if (
            (service, method) != ("beyonce", "CallComponentFromClient")
            || args.Length < 2
            || args[1] is not (string or byte[])
            || BlueRead.Text(args[1]) != "linkWithShip"
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (args[0] is long silo && sovereignty?.IsSkyhookSilo(context.Pilot.PilotId, silo) == true)
        {
            return LinkSkyhook(context, silo, args, keywords);
        }
        if (!beacons.Enabled)
        {
            return PilotCallResult.Unsupported;
        }
        if (
            args is not [long beacon, _, string or byte[]]
            || beacon <= 0
            || BlueRead.Text(args[2]) != "InitiateLink"
            || keywords is { Count: > 0 }
            || context.Flight.InWarp
            || context.Flight.PreparingWarp
            || !context.Flight.CanTarget
            || context.Flight.MicroJumpSpooling
        )
        {
            return new PilotCallResult.Failure("Approach the beacon and finish ship travel before linking.");
        }
        try
        {
            context.Flight.Checkpoint();
            var result = beacons.Link(context.Pilot.PilotId, context.Pilot.ShipId, beacon);
            SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.Launching);
            context.Flight.StopForBastion();
            context.Flight.RefreshCynos();
            context.NotificationsBeforeFlight.Add(new CharacterEnergyUpdated(context.Pilot.PilotId, result.Energy));
            context.NotificationsBeforeFlight.Add(new AnalysisInterferenceUpdated(result.SystemId, result.Interference));
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult LinkSkyhook(PilotCallContext context, long silo, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args is not [_, _, string or byte[]] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose one Skyhook silo to link to.");
        }
        var command = BlueRead.Text(args[2]);
        if (command is not ("InitiateLink" or "InitiateLinkQuick"))
        {
            return new PilotCallResult.Failure("Choose a valid Skyhook silo link action.");
        }
        bool quick = command == "InitiateLinkQuick";
        // Build 3662168 menuSvc only exposes this QA action to GML and WorldMod.
        if (quick && (context.Roles & (long)(PilotRole.GameMasterLow | PilotRole.WorldMod)) == 0)
        {
            return new PilotCallResult.Failure("Quick linking requires Game Master or World Mod access.");
        }
        try
        {
            context.Flight.Checkpoint();
            if (!context.Flight.CanTarget || context.Flight.PreparingWarp || context.Flight.MicroJumpSpooling)
            {
                throw new InvalidDataException("Approach the Skyhook silo and finish ship travel before linking.");
            }
            sovereignty!.LinkSkyhookSilo(context.Pilot.PilotId, context.Pilot.ShipId, silo, quick);
            SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.Launching);
            context.Flight.RefreshSkyhookRaidLink();
            return PilotCallResult.None;
        }
        catch (Exception error) when (error is InvalidDataException or UnauthorizedAccessException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record CharacterEnergyReply(AnalysisGauge Energy) : BlueModel
{
    public override object ToBlue() =>
        new BlueConstructor(
            BlueConstructor.CharacterEnergyClass,
            [
                Energy.Level,
                Energy.UpdatedAt,
                AnalysisBeaconRules.EnergyIncrease,
                AnalysisBeaconRules.EnergyPeriodSeconds,
                0d,
                AnalysisBeaconRules.MaximumEnergy,
            ]
        );
}

internal sealed record AnalysisInterferenceReply(AnalysisGauge Interference) : BlueModel
{
    public override object ToBlue() =>
        new BlueConstructor(
            BlueConstructor.SystemInterferenceClass,
            [
                Interference.Level,
                Interference.UpdatedAt,
                AnalysisBeaconRules.InterferenceDecrease,
                AnalysisBeaconRules.InterferencePeriodSeconds,
                AnalysisBeaconRules.MaximumInterference,
                0d,
            ]
        );
}

internal sealed record CharacterEnergyUpdated(long PilotId, AnalysisGauge Energy) : PilotNotification("OnCharacterEnergyChanged", PilotId)
{
    public override object?[] Arguments => [PilotId, new CharacterEnergyReply(Energy)];
}

internal sealed record AnalysisInterferenceUpdated(int SystemId, AnalysisGauge Interference)
    : PilotNotification("OnSolarsystemInterferenceChanged")
{
    public override object?[] Arguments => [SystemId, new AnalysisInterferenceReply(Interference)];
}
