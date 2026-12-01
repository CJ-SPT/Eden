using System.Collections.Immutable;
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

    internal static void Record(WorldAction world, int corporationId, int oreTypeId, int solarSystemId, bool gas, ulong quantity, long now)
    {
        if (corporationId <= 0 || quantity == 0 || world.Set<SavedCorporation>().Find(corporationId)?.ClosedAt is not null)
        {
            return;
        }

        Record(
            world.Filter<SavedCorporationGoal>(goal => goal.CorporationId == corporationId).AsEnumerable(),
            corporationId,
            oreTypeId,
            solarSystemId,
            gas,
            quantity,
            now
        );
    }

    internal static void Record(
        WorldDbContext world,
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
            return;
        }

        Record(
            world.Set<SavedCorporationGoal>().Where(goal => goal.CorporationId == corporationId).AsEnumerable(),
            corporationId,
            oreTypeId,
            solarSystemId,
            gas,
            quantity,
            now
        );
    }

    private static void Record(
        IEnumerable<SavedCorporationGoal> rows,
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
            return;
        }

        foreach (SavedCorporationGoal row in rows)
        {
            CorporationGoal goal = row.Snapshot();
            if (
                goal.CorporationId != corporationId
                || goal.State != CorporationGoalState.Active
                || goal.ExpiresAt is long expiresAt && expiresAt <= now
                || goal.ParticipationLimit is not null
                || goal.ContributionLimit is not null
                || !MatchesConfiguration(goal.ContributionConfiguration, gas)
            )
            {
                continue;
            }

            ulong progress =
                quantity >= goal.DesiredProgress - Math.Min(goal.CurrentProgress, goal.DesiredProgress)
                    ? goal.DesiredProgress
                    : goal.CurrentProgress + quantity;
            bool completed = progress >= goal.DesiredProgress;
            row.Write(
                goal with
                {
                    CurrentProgress = progress,
                    State = completed ? CorporationGoalState.Completed : CorporationGoalState.Active,
                    FinishedAt = completed ? now : null,
                }
            );
        }
    }

    private static bool MatchesConfiguration(ImmutableArray<byte> configuration, bool gas)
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
                    MineOreSelectorField => HasMiningMethod(selector),
                    HarvestGasSelectorField => true,
                    MinedOreSelectorField => true,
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
}
