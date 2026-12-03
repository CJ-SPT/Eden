using Eden.Gameplay.Exploration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

internal sealed record AbyssalSpawnReportReply(AbyssalSpawnReport Report) : BlueModel
{
    public override object ToBlue()
    {
        double averageHostiles = Report.Encounters.Average(encounter => encounter.Opponents.Count);
        return new Dictionary<string, object?>
        {
            ["difficulty_tier"] = Report.Request.Tier,
            ["spawn_table_id"] = (int)Report.Request.Table,
            ["repetitions"] = Report.Request.Repetitions,
            ["average_spawn_points"] = averageHostiles,
            ["average_spent_points"] = averageHostiles,
            ["average_remaining_points"] = 0.0,
            ["average_number_of_npcs"] = averageHostiles,
            ["unsupported_tag_names"] = BlueEmpty.List,
            ["unsupported_tags"] = BlueEmpty.List,
            ["spawns"] = new BlueList<AbyssalSpawnSampleReply>(
                Report.Encounters.Select(encounter => new AbyssalSpawnSampleReply(Report.FormationName, encounter)).ToArray()
            ),
        };
    }
}

internal sealed record AbyssalSpawnSampleReply(string FormationName, AbyssalEncounter Encounter) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["npc_fleet_type_name"] = FormationName,
            ["npc_fleet_type_id"] = (int)Encounter.Family,
            ["group_behavior_name"] = AbyssalEncounters.HostileRole.ToString(),
            ["group_behavior_id"] = (int)AbyssalEncounters.HostileRole,
            ["spawn_points"] = Encounter.Opponents.Count,
            ["spent_points"] = Encounter.Opponents.Count,
            ["remaining_points"] = 0,
            ["npc_fleet_spawn_tag_names"] = BlueEmpty.List,
            ["npc_fleet_spawn_tags"] = BlueEmpty.List,
            ["npcs"] = new BlueList<AbyssalSpawnHullReply>(
                Encounter
                    .Opponents.GroupBy(opponent => opponent.TypeId)
                    .Select(hulls => new AbyssalSpawnHullReply(hulls.Key, hulls.Count()))
                    .ToArray()
            ),
        };
}

internal sealed record AbyssalSpawnHullReply(int TypeId, int Quantity) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["type_id"] = TypeId,
            ["quantity"] = Quantity,
            ["behavior_name"] = AbyssalEncounters.HostileRole.ToString(),
            ["behavior_id"] = (int)AbyssalEncounters.HostileRole,
            // Eden's formation planner spends one slot per hull and weights every eligible candidate in a slot equally.
            ["cost"] = 1,
            ["total_cost"] = Quantity,
            ["npc_tag_names"] = BlueEmpty.List,
            ["npc_tags"] = BlueEmpty.List,
            ["weight"] = 1,
        };
}
