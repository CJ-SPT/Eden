using Eden.Gameplay.Exploration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

internal sealed record AgencyActivityDirectory(IReadOnlyList<AnomalySystemSites> Systems) : BlueModel
{
    public override object ToBlue() =>
        Systems.ToDictionary(
            system => (long)system.SystemId,
            system => (object?)new BlueList<AgencyActivitySiteInfo>(system.Sites.Select(site => new AgencyActivitySiteInfo(site)).ToArray())
        );
}

internal sealed record AgencyActivitySiteInfo(CombatAnomaly Site) : BlueModel
{
    // The client's local sensor-suite result supplies the scanner target and its menu methods.
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["dungeonID"] = Site.DungeonId,
                ["instanceID"] = Site.Id,
                ["siteID"] = Site.Id,
                ["archetypeID"] = Site.ArchetypeId,
                ["factionID"] = Site.FactionId,
                ["difficulty"] = Site.Difficulty,
                ["entryObjectTypeID"] = CombatAnomalyRules.AnomalyTypeId,
                ["dungeonNameID"] = Site.NameId,
                ["position"] = new object[] { Site.Position.X, Site.Position.Y, Site.Position.Z },
            }
        );
}
