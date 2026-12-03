using System.Collections.Immutable;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

namespace Eden.World.Corporations;

internal static class CorporationMiningGoalProgress
{
    private const int MaximumConfigurationLength = 16 * 1024;

    // Build 3662168 selector fields from Eden.Protocol/Gateway/corporation_goal.proto.
    private const int MineOreSelectorField = 5;
    private const int HarvestGasSelectorField = 22;
    private const int MinedOreSelectorField = 25;
    private const int LastKnownSelectorField = 38;

    internal static IReadOnlyList<CorporationGoalProgressUpdate> Record(
        WorldAction world,
        long pilotId,
        int corporationId,
        int oreTypeId,
        int solarSystemId,
        bool gas,
        ulong quantity,
        long now
    )
    {
        if (corporationId <= 0 || quantity == 0 || world.Set<SavedCorporation>().Find(corporationId)?.ClosedAt is not null)
        {
            return [];
        }

        return Record(
            world.Filter<SavedCorporationGoal>(goal => goal.CorporationId == corporationId).AsEnumerable(),
            () => MemberAccountIds(world.Pilots, world.Set<SavedCharacterDeletion>(), corporationId),
            pilotId,
            corporationId,
            oreTypeId,
            solarSystemId,
            gas,
            quantity,
            now
        );
    }

    internal static IReadOnlyList<CorporationGoalProgressUpdate> Record(
        WorldDbContext world,
        long pilotId,
        int corporationId,
        int oreTypeId,
        int solarSystemId,
        bool gas,
        ulong quantity,
        long now
    )
    {
        if (corporationId <= 0 || quantity == 0 || world.Set<SavedCorporation>().Find(corporationId)?.ClosedAt is not null)
        {
            return [];
        }

        return Record(
            world.Set<SavedCorporationGoal>().Where(goal => goal.CorporationId == corporationId).AsEnumerable(),
            () => MemberAccountIds(world.Pilots, world.Set<SavedCharacterDeletion>(), corporationId),
            pilotId,
            corporationId,
            oreTypeId,
            solarSystemId,
            gas,
            quantity,
            now
        );
    }

    internal static IReadOnlyList<CorporationGoalProgressUpdate> Record(
        IEnumerable<SavedCorporationGoal> rows,
        Func<IReadOnlyList<long>> readMemberAccountIds,
        long pilotId,
        int corporationId,
        int oreTypeId,
        int solarSystemId,
        bool gas,
        ulong quantity,
        long now
    )
    {
        if (oreTypeId <= 0 || solarSystemId <= 0)
        {
            return [];
        }

        List<CorporationGoalProgressUpdate> progressed = [];
        IReadOnlyList<long>? memberAccountIds = null;

        foreach (SavedCorporationGoal row in rows)
        {
            CorporationGoal goal = row.Snapshot();
            if (
                goal.CorporationId != corporationId
                || goal.State != CorporationGoalState.Active
                || goal.ExpiresAt is long expiresAt && expiresAt <= now
                || goal.ParticipationLimit is not null
                || goal.ContributionLimit is not null
                || !MatchesConfiguration(goal.ContributionConfiguration, gas, oreTypeId, solarSystemId)
            )
            {
                continue;
            }

            ulong progress =
                quantity >= goal.DesiredProgress - Math.Min(goal.CurrentProgress, goal.DesiredProgress)
                    ? goal.DesiredProgress
                    : goal.CurrentProgress + quantity;
            bool completed = progress >= goal.DesiredProgress;

            var contributors = new Dictionary<long, ulong>(goal.Contributors ?? new Dictionary<long, ulong>());
            ulong previousContributorProgress = contributors.GetValueOrDefault(pilotId);
            ulong contributorProgress =
                quantity > ulong.MaxValue - previousContributorProgress ? ulong.MaxValue : previousContributorProgress + quantity;
            contributors[pilotId] = contributorProgress;

            row.Write(
                goal with
                {
                    CurrentProgress = progress,
                    State = completed ? CorporationGoalState.Completed : CorporationGoalState.Active,
                    FinishedAt = completed ? now : null,
                    Contributors = contributors,
                }
            );

            progressed.Add(
                new(
                    goal.Id,
                    corporationId,
                    goal.CurrentProgress,
                    progress,
                    previousContributorProgress,
                    contributorProgress,
                    completed,
                    memberAccountIds ??= readMemberAccountIds()
                )
            );
        }

        return progressed;
    }

    private static IReadOnlyList<long> MemberAccountIds(
        IQueryable<Pilot> pilots,
        IQueryable<SavedCharacterDeletion> deletions,
        int corporationId
    ) =>
        pilots
            .Where(pilot =>
                pilot.CorporationId == corporationId
                && pilot.AccountId > 0
                && !deletions.Any(deletion => deletion.PilotId == pilot.Id && deletion.DeletedAt != null)
            )
            .Select(pilot => pilot.AccountId)
            .Distinct()
            .Order()
            .ToArray();

    private static bool MatchesConfiguration(ImmutableArray<byte> configuration, bool gas, int oreTypeId, int solarSystemId)
    {
        if (configuration.IsDefaultOrEmpty || configuration.Length > MaximumConfigurationLength)
        {
            return false;
        }

        try
        {
            int selectedField = 0;
            bool selectedMatches = false;
            using var input = new CodedInputStream(configuration.ToArray());
            while (!input.IsAtEnd)
            {
                uint tag = input.ReadTag();
                if (tag == 0)
                {
                    break;
                }

                uint number = tag >> 3;
                int wire = (int)(tag & 7);
                if (number is < 1 or > LastKnownSelectorField || wire != 2)
                {
                    return false;
                }

                ByteString selector = input.ReadBytes();
                selectedField = (int)number;
                selectedMatches = selectedField switch
                {
                    MineOreSelectorField => !gas && MatchesSelectorRestrictions(selector, oreTypeId, solarSystemId),
                    HarvestGasSelectorField => gas && MatchesSelectorRestrictions(selector, oreTypeId, solarSystemId),
                    MinedOreSelectorField => !gas && MatchesSelectorRestrictions(selector, oreTypeId, solarSystemId),
                    _ => false,
                };
            }

            return selectedMatches;
        }
        catch (InvalidProtocolBufferException)
        {
            return false;
        }
    }

    private static bool HasMiningMethod(ByteString selector)
    {
        bool hasMethod = false;
        using var input = new CodedInputStream(selector.ToByteArray());
        while (!input.IsAtEnd)
        {
            uint tag = input.ReadTag();
            if (tag == 0)
            {
                break;
            }

            uint number = tag >> 3;
            int wire = (int)(tag & 7);
            if (number == 1)
            {
                if (wire != 2)
                {
                    return false;
                }

                _ = Empty.Parser.ParseFrom(input.ReadBytes());
                hasMethod = true;
            }
            else
            {
                input.SkipLastField();
            }
        }

        return hasMethod;
    }

    // Build 3662168 contribution selectors encode material and location restrictions inside
    // the selector message:
    //  - Field 5 (MineOre): MineOreContributionConfiguration with repeated methods. Each method
    //    has free_ore_type (field 3, bool) / ore (field 4, Identifier) and
    //    free_solar_system (field 1, bool) / solar_system (field 2, Identifier).
    //  - Field 22 (HarvestGas): GoalSelectorHarvestGas with solar_systems (field 2) and ores (field 3).
    //  - Field 25 (MinedOre): GoalSelectorMineOre with solar_systems (field 1) and ores (field 2).
    // Each GoalSolarSystems / GoalOres matcher has an "all" flag plus a list of Identifier entries.
    // When no restriction is present for a dimension, that dimension matches any value.
    private static bool MatchesSelectorRestrictions(ByteString selector, int oreTypeId, int solarSystemId)
    {
        using var input = new CodedInputStream(selector.ToByteArray());
        bool hasMineOreMethods = false;
        while (!input.IsAtEnd)
        {
            uint tag = input.ReadTag();
            if (tag == 0)
            {
                break;
            }

            uint number = tag >> 3;
            int wire = (int)(tag & 7);
            if (number == 1 && wire == 2)
            {
                hasMineOreMethods = true;
            }
            input.SkipLastField();
        }

        // Field 5 MineOre uses methods with per-method ore/system restrictions.
        if (hasMineOreMethods)
        {
            return MatchesMineOreMethods(selector, oreTypeId, solarSystemId);
        }

        // Fields 22/25 use top-level matcher messages.
        bool anyOre = false;
        var allowedOres = new HashSet<int>();
        bool anySystem = false;
        var allowedSystems = new HashSet<int>();

        using var secondPass = new CodedInputStream(selector.ToByteArray());
        while (!secondPass.IsAtEnd)
        {
            uint tag = secondPass.ReadTag();
            if (tag == 0)
            {
                break;
            }

            uint number = tag >> 3;
            int wire = (int)(tag & 7);
            if (wire != 2)
            {
                secondPass.SkipLastField();
                continue;
            }

            // GoalSelectorMineOre: field 1 = solar_systems, field 2 = ores
            if (number == 1 || number == 2)
            {
                ParseMatcherList(secondPass.ReadBytes().ToByteArray(), number == 1 ? 2 : 1, ref anySystem, ref allowedSystems, ref anyOre, ref allowedOres);
                continue;
            }

            // GoalSelectorHarvestGas: field 2 = solar_systems, field 3 = ores
            if (number == 2 || number == 3)
            {
                ParseMatcherList(secondPass.ReadBytes().ToByteArray(), number == 2 ? 2 : 1, ref anySystem, ref allowedSystems, ref anyOre, ref allowedOres);
                continue;
            }

            secondPass.SkipLastField();
        }

        // No restriction data found: the selector matches any material and system.
        if (!allowedOres.Any() && !allowedSystems.Any())
        {
            return true;
        }

        if (allowedOres.Count > 0 && !anyOre && !allowedOres.Contains(oreTypeId))
        {
            return false;
        }

        if (allowedSystems.Count > 0 && !anySystem && !allowedSystems.Contains(solarSystemId))
        {
            return false;
        }

        return true;
    }

    // Parses the repeated MineOreContributionMethod entries inside field 1 of a MineOre
    // selector. Each method specifies free_ore_type (field 3) / ore (field 4) and
    // free_solar_system (field 1) / solar_system (field 2). A goal matches if any method
    // matches both the ore type and the solar system.
    private static bool MatchesMineOreMethods(ByteString selector, int oreTypeId, int solarSystemId)
    {
        using var input = new CodedInputStream(selector.ToByteArray());
        while (!input.IsAtEnd)
        {
            uint tag = input.ReadTag();
            if (tag == 0)
            {
                break;
            }

            uint number = tag >> 3;
            int wire = (int)(tag & 7);
            if (number != 1 || wire != 2)
            {
                input.SkipLastField();
                continue;
            }

            using var methodInput = new CodedInputStream(input.ReadBytes().ToByteArray());
            bool freeOre = false;
            int? methodOre = null;
            bool freeSystem = false;
            int? methodSystem = null;

            while (!methodInput.IsAtEnd)
            {
                uint methodTag = methodInput.ReadTag();
                if (methodTag == 0)
                {
                    break;
                }

                uint methodNumber = methodTag >> 3;
                int methodWire = (int)(methodTag & 7);
                if (methodWire != 0 && methodWire != 2)
                {
                    methodInput.SkipLastField();
                    continue;
                }

                if (methodNumber == 1 && methodWire == 0)
                {
                    freeSystem = methodInput.ReadBool();
                }
                else if (methodNumber == 2 && methodWire == 2)
                {
                    methodSystem = ReadIdentifier(methodInput.ReadBytes().ToByteArray());
                }
                else if (methodNumber == 3 && methodWire == 0)
                {
                    freeOre = methodInput.ReadBool();
                }
                else if (methodNumber == 4 && methodWire == 2)
                {
                    methodOre = ReadIdentifier(methodInput.ReadBytes().ToByteArray());
                }
                else
                {
                    methodInput.SkipLastField();
                }
            }

            bool oreMatches = freeOre || methodOre is null || methodOre == oreTypeId;
            bool systemMatches = freeSystem || methodSystem is null || methodSystem == solarSystemId;
            if (oreMatches && systemMatches)
            {
                return true;
            }
        }

        return false;
    }

    // Reads a GoalSelectorIdentifier { uint32 sequential = 1 } from raw bytes.
    private static int? ReadIdentifier(byte[] bytes)
    {
        using var input = new CodedInputStream(bytes);
        while (!input.IsAtEnd)
        {
            uint tag = input.ReadTag();
            if (tag == 0)
            {
                break;
            }

            uint number = tag >> 3;
            int wire = (int)(tag & 7);
            if (number == 1 && wire == 0)
            {
                return (int)input.ReadUInt32();
            }

            input.SkipLastField();
        }

        return null;
    }

    // Parses a GoalSolarSystems or GoalOres matcher message: field 1 = all (bool), followed
    // by repeated Cardinality entries each containing an Identifier.
    private static void ParseMatcherList(
        byte[] bytes,
        int dimension,
        ref bool anySystem,
        ref HashSet<int> allowedSystems,
        ref bool anyOre,
        ref HashSet<int> allowedOres)
    {
        using var input = new CodedInputStream(bytes);
        while (!input.IsAtEnd)
        {
            uint tag = input.ReadTag();
            if (tag == 0)
            {
                break;
            }

            uint number = tag >> 3;
            int wire = (int)(tag & 7);
            if (number == 1 && wire == 0)
            {
                bool all = input.ReadBool();
                if (dimension == 1)
                {
                    anySystem = all;
                }
                else
                {
                    anyOre = all;
                }
            }
            else if (number == 2 && wire == 2)
            {
                using var setsInput = new CodedInputStream(input.ReadBytes().ToByteArray());
                while (!setsInput.IsAtEnd)
                {
                    uint setTag = setsInput.ReadTag();
                    if (setTag == 0)
                    {
                        break;
                    }

                    uint setNumber = setTag >> 3;
                    int setWire = (int)(setTag & 7);
                    if (setNumber == 1 && setWire == 2)
                    {
                        var id = ReadIdentifier(setsInput.ReadBytes().ToByteArray());
                        if (id is int value)
                        {
                            if (dimension == 1)
                            {
                                allowedSystems.Add(value);
                            }
                            else
                            {
                                allowedOres.Add(value);
                            }
                        }
                    }
                    else
                    {
                        setsInput.SkipLastField();
                    }
                }
            }
            else
            {
                input.SkipLastField();
            }
        }
    }
}
