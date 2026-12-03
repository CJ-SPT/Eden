using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.FactionWarfare;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class AgencyHandler(
    IAgencyDirectory directory,
    TimeProvider clock,
    IMilitiaComplexes? complexes = null,
    IAgencyActivities? activities = null,
    IEncounterSurveillance? ess = null,
    IDynamicBounties? bounties = null
) : ISelectedPilotCallHandler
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
            (service, method)
            is not (

                (
                    "dungeonInstanceCacheMgr",
                    "GetSignatureInstances"
                        or "GetIceBeltInstances"
                        or "GetIceBeltsCount"
                        or "GetOreAnomalyInstances"
                        or "GetOreAnomaliesCount"
                        or "GetOreAnomaliesCountInRange"
                        or "GetBulwarkMiningSiteCounts"
                        or "GetFactionWarfareInstances"
                        or "GetFactionWarfareBattlefieldInstances"
                        or "GetHomefrontSiteInstances"
                        or "GetPirateInsurgencyInstances"
                        or "GetPirateInsurgencyIceHeistInstances"
                        or "GetTriglavianSiteInstances"
                )
                or
                ("custom_agency_provider", "get_content_data")
                or
                ("dynamicResourceCacheMgr", "GetESSAgencyData" or "GetDynamicResourceSettings")
            )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (args.Length != 0 || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Agency directory requests do not accept arguments.");
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        return method switch
        {
            "GetFactionWarfareInstances" when complexes?.Directory(now) is { Count: > 0 } militia => new AnomalyDirectory(militia),
            "GetFactionWarfareBattlefieldInstances" when complexes?.Directory(now, battlefields: true) is { Count: > 0 } fields =>
                new AnomalyDirectory(fields),
            "GetHomefrontSiteInstances" => ActivityDirectory(AgencyActivityKind.Homefront),
            "GetPirateInsurgencyInstances" => ActivityDirectory(AgencyActivityKind.PirateInsurgency),
            "GetPirateInsurgencyIceHeistInstances" => ActivityDirectory(AgencyActivityKind.PirateIceHeist),
            "GetTriglavianSiteInstances" => ActivityDirectory(AgencyActivityKind.Triglavian),
            "GetSignatureInstances" => new AgencyCounts(directory.Signatures(now)),
            "GetIceBeltInstances" => new AnomalyDirectory(directory.Ice(now).Known),
            "GetIceBeltsCount" => new AgencyCounts(directory.Ice(now).Available),
            "GetOreAnomalyInstances" => new AnomalyDirectory(directory.Ore(now).Known),
            "GetOreAnomaliesCount" => new AgencyCounts(directory.Ore(now).Available),
            "GetOreAnomaliesCountInRange" => new AgencyCounts(directory.OreInRange(context.Pilot.SystemId, now)),
            "GetBulwarkMiningSiteCounts" => new AgencyCounts(directory.Bulwark(now)),
            "GetDynamicResourceSettings" => new AgencyEssSettings(ess is { Enabled: true, ReserveEnabled: false }),
            "GetESSAgencyData" when ess is { Enabled: true } && bounties is not null => new EssAgencyBanks(ess.Banks(), bounties.ReadMap()),
            "get_content_data" => BlueEmpty.List,
            // Preserve the native collection shape of dormant providers.
            _ => BlueEmpty.IndexedDictionary,
        };
    }

    private AgencyActivityDirectory ActivityDirectory(AgencyActivityKind kind) => new(activities?.Directory(kind) ?? []);
}

internal sealed record AgencyCounts(IReadOnlyList<AgencySystemCount> Systems) : BlueModel
{
    public override object ToBlue() => Systems.ToDictionary(s => (long)s.SystemId, s => (object?)s.Count);
}
