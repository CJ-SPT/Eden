using Eden.Gameplay.Dogma;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Sovereignty;

namespace Eden.Protocol.Maps;

[Injectable]
internal sealed class SovereigntyHandler(IPilotEntosis entosis, ISovereignty sovereignty) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) is ("map", "GetRecentSovActivity"))
        {
            return args.Length == 0 && keywords is not { Count: > 0 }
                ? new SovereigntyOwnershipChangesReply(sovereignty.RecentOwnershipChanges())
                : new PilotCallResult.Failure("Sovereignty changes do not accept arguments.");
        }
        if ((service, method) is ("map", "GetCurrentSovData" or "GetConstellationLPData"))
        {
            if (args is not [long and > 0 and <= int.MaxValue and var locationId] || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Choose a valid location for sovereignty map information.");
            }
            return method == "GetCurrentSovData"
                ? new SovereigntyMapReply(sovereignty.CurrentMapData((int)locationId))
                : new CompatibilityRowset(["solarSystemID", "loyaltyPoints"], []);
        }
        if (
            (service, method)
            is not (

                (
                    "sovMgr",
                    "GetSovStructuresInfoForSolarSystem"
                        or "GetSovStructuresInfoForLocalSolarSystem"
                        or "GetInfrastructureHubInfo"
                        or "GetSystemSovereigntyInfo"
                )
                or
                ("devIndexManager", "GetDevelopmentIndicesForSystem")
            )
        )
        {
            return PilotCallResult.Unsupported;
        }

        bool local = method == "GetSovStructuresInfoForLocalSolarSystem";
        bool validArguments = local ? args.Length == 0 : args is [long systemId] && systemId is > 0 and <= int.MaxValue;
        if (!validArguments || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose a valid solar system for sovereignty information.");
        }

        int requested = local ? context.Pilot.SystemId : checked((int)(long)args[0]!);
        var hub = entosis.Hub(requested);
        var development = method == "GetDevelopmentIndicesForSystem" ? entosis.Development(requested) : null;
        return method switch
        {
            "GetSovStructuresInfoForSolarSystem" or "GetSovStructuresInfoForLocalSolarSystem" => new SovereigntyStructuresReply(hub),
            "GetInfrastructureHubInfo" or "GetSystemSovereigntyInfo" when hub?.Claim is { } claim => new SovereigntyClaimReply(
                claim,
                method == "GetInfrastructureHubInfo"
            ),
            "GetDevelopmentIndicesForSystem" => new BlueMap<DogmaAttributeId, SovereigntyDevelopmentIndexReply>(
                new Dictionary<DogmaAttributeId, SovereigntyDevelopmentIndexReply>
                {
                    [DogmaAttributeId.DevelopmentIndexMilitary] = new((long)development!.MilitaryPoints, development.MilitaryIncreasing),
                    [DogmaAttributeId.DevelopmentIndexIndustrial] = new(
                        (long)development!.IndustrialPoints,
                        development.IndustrialIncreasing
                    ),
                }
            ),
            _ => PilotCallResult.None,
        };
    }
}

internal sealed record SovereigntyOwnershipChangesReply(IReadOnlyList<SovereigntyOwnershipChange> Changes) : BlueModel
{
    public override object ToBlue() =>
        new CompatibilityRowset(
            ["solarSystemID", "ownerID", "oldOwnerID", "stationID", "changeTime"],
            Changes.Select(change => new SovereigntyOwnershipChangeRow(change)).ToArray()
        ).ToBlue();
}

internal sealed record SovereigntyOwnershipChangeRow(SovereigntyOwnershipChange Change) : BlueModel
{
    // The pinned gain/loss filters require Python None in stationID for a system event.
    public override object ToBlue() => new object?[] { Change.SystemId, Change.OwnerId, Change.OldOwnerId, null, Change.ChangedAt };
}

internal sealed record SovereigntyMapReply(IReadOnlyList<SovereigntyMapSystem> Systems) : BlueModel
{
    // Build 3662168 SovService.GetCurrentData indexes the rowset by locationID.
    public override object ToBlue() =>
        new CompatibilityRowset(
            [
                "locationID",
                "solarSystemID",
                "constellationID",
                "regionID",
                "ownerID",
                "allianceID",
                "corporationID",
                "claimStructureID",
                "infrastructureHubID",
                "stationID",
                "claimTime",
            ],
            Systems.Select(system => new SovereigntyMapRow(system)).ToArray()
        ).ToBlue();
}

internal sealed record SovereigntyMapRow(SovereigntyMapSystem System) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            System.SystemId,
            System.SystemId,
            System.ConstellationId,
            System.RegionId,
            System.Claim?.AllianceId,
            System.Claim?.AllianceId,
            System.Claim?.CorporationId,
            System.Claim?.HubId,
            System.Claim?.HubId,
            null,
            System.Claim?.ClaimedAt ?? 0L,
        };
}

internal sealed record SovereigntyDevelopmentIndexReply(long Points, bool Increasing) : BlueModel
{
    // sovSvc.GetLevelInfoForIndex reads these KeyVal attributes, not a positional row.
    public override object ToBlue() =>
        new BlueInstance("utillib.KeyVal", new Dictionary<string, object?> { ["points"] = Points, ["increasing"] = Increasing });
}
