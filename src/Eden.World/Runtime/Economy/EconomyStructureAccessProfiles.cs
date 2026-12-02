using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.Gameplay.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EconomyAccessProfile(long Id, int CorporationId, string Name, string Description, bool IsDefault);

    private sealed record EconomyProfileAssignment(long StructureId, long ProfileId);

    private sealed record EconomyProfileRule(long ProfileId, long GroupId, StructureSetting Setting, long Value);

    private void RegisterStructureAccessProfiles()
    {
        Register(
            new EconomyTable<SavedStructureAccessProfile, EconomyAccessProfile>(
                "WorldStructureAccessProfile",
                row => new(row.Id),
                row => new(row.Id, row.CorporationId, row.Name, row.Description, row.IsDefault),
                state =>
                    new()
                    {
                        Id = state.Id,
                        CorporationId = state.CorporationId,
                        Name = state.Name,
                        Description = state.Description,
                        IsDefault = state.IsDefault,
                    },
                ProjectAccessProfiles,
                "Id,CorporationId,Name,Description,IsDefault",
                reader => new(reader.GetInt64(1), reader.GetInt32(2), reader.GetString(3), reader.GetString(4), reader.GetBoolean(5)),
                state => new(state.Id),
                indexes: [new(nameof(SavedStructureAccessProfile.CorporationId), row => row.CorporationId)],
                rowIdIsKey: true,
                changed: (_, _) => RefreshIndustryFacilities()
            )
        );
        Register(
            new EconomyTable<SavedStructureProfileAssignment, EconomyProfileAssignment>(
                "WorldStructureProfileAssignment",
                row => new(row.StructureId),
                row => new(row.StructureId, row.ProfileId),
                state => new() { StructureId = state.StructureId, ProfileId = state.ProfileId },
                ProjectProfileAssignments,
                "StructureId,ProfileId",
                reader => new(reader.GetInt64(1), reader.GetInt64(2)),
                state => new(state.StructureId),
                indexes: [new(nameof(SavedStructureProfileAssignment.ProfileId), row => row.ProfileId)],
                primaryColumn: nameof(SavedStructureProfileAssignment.StructureId),
                rowIdIsKey: true,
                changed: (_, _) => RefreshIndustryFacilities()
            )
        );
        Register(
            new EconomyTable<SavedStructureProfileRule, EconomyProfileRule>(
                "WorldStructureProfileRule",
                row => ProfileRuleKey(row.ProfileId, row.GroupId, row.Setting),
                row => new(row.ProfileId, row.GroupId, row.Setting, row.Value),
                state =>
                    new()
                    {
                        ProfileId = state.ProfileId,
                        GroupId = state.GroupId,
                        Setting = state.Setting,
                        Value = state.Value,
                    },
                ProjectProfileRules,
                "ProfileId,GroupId,Setting,Value",
                reader => new(reader.GetInt64(1), reader.GetInt64(2), (StructureSetting)reader.GetInt32(3), reader.GetInt64(4)),
                state => ProfileRuleKey(state.ProfileId, state.GroupId, state.Setting),
                indexes: [new(nameof(SavedStructureProfileRule.ProfileId), row => row.ProfileId)],
                primaryColumn: null,
                changed: (_, _) => RefreshIndustryFacilities()
            )
        );
    }

    private static EconomyKey ProfileRuleKey(long profile, long group, StructureSetting setting) =>
        new(profile, group, ((int)setting).ToString(CultureInfo.InvariantCulture));

    private static void ProjectAccessProfiles(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyAccessProfile>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldStructureAccessProfile WHERE Id IN (SELECT value FROM json_each({deleted}))");
            string values = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<EconomyAccessProfile>());
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldStructureAccessProfile(Id,CorporationId,Name,Description,IsDefault)
                SELECT json_extract(value,'$.Id'),json_extract(value,'$.CorporationId'),json_extract(value,'$.Name'),
                    json_extract(value,'$.Description'),json_extract(value,'$.IsDefault')
                FROM json_each({values}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET Name=excluded.Name,Description=excluded.Description,IsDefault=excluded.IsDefault
                """
            );
        }
    }

    private static void ProjectProfileAssignments(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyProfileAssignment>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql(
                $"DELETE FROM WorldStructureProfileAssignment WHERE StructureId IN (SELECT value FROM json_each({deleted}))"
            );
            string values = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<EconomyProfileAssignment>());
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldStructureProfileAssignment(StructureId,ProfileId)
                SELECT json_extract(value,'$.StructureId'),json_extract(value,'$.ProfileId') FROM json_each({values}) WHERE 1
                ON CONFLICT(StructureId) DO UPDATE SET ProfileId=excluded.ProfileId
                """
            );
        }
    }

    private static void ProjectProfileRules(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyProfileRule>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStructureProfileRule WHERE EXISTS (SELECT 1 FROM json_each({deleted})
                    WHERE ProfileId=json_extract(value,'$.Id') AND GroupId=json_extract(value,'$.Part')
                    AND Setting=CAST(json_extract(value,'$.Name') AS INTEGER))
                """
            );
            string values = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<EconomyProfileRule>());
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldStructureProfileRule(ProfileId,GroupId,Setting,Value)
                SELECT json_extract(value,'$.ProfileId'),json_extract(value,'$.GroupId'),json_extract(value,'$.Setting'),
                    json_extract(value,'$.Value')
                FROM json_each({values}) WHERE 1
                ON CONFLICT(ProfileId,GroupId,Setting) DO UPDATE SET Value=excluded.Value
                """
            );
        }
    }
}
