using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerMiner
{
    private IEnumerable<MinerProgress> Crewmates()
    {
        if (crew.Count < 2 || Live is not { } live)
        {
            yield break;
        }
        foreach (long member in crew)
        {
            if (
                member != pilotId
                && !suspended(member)
                && (live.MinerCheckpoints.GetValueOrDefault(member) ?? live.ProjectedMiners.GetValueOrDefault(member)) is { Work: var work }
            )
            {
                yield return work;
            }
        }
    }

    private bool CrewDanger(long elapsed) =>
        crew.Count > 1
        && Work.WorkingBelt > 0
        && Crewmates().Any(work => work.AvoidedBelts.Any(belt => belt.BeltId == Work.WorkingBelt && belt.Until > elapsed));

    private (BeltMemory[] Stripped, BeltMemory[] Avoided) BeltMemories(IReadOnlyList<MinerProgress> peers) =>
        (
            [.. Work.StrippedBelts, .. peers.SelectMany(work => work.StrippedBelts)],
            database.Settings.Capsuleers.SituationalAwareness ? [.. Work.AvoidedBelts, .. peers.SelectMany(work => work.AvoidedBelts)] : []
        );

    private StaticSpaceObject? SelectRock(IReadOnlyList<StaticSpaceObject> available)
    {
        var claimed = Crewmates().Where(CapsuleerMiningRules.ClaimsRock).Select(work => work.TargetId).ToHashSet();
        bool useBelt = Work.WorkingBelt > 0 && Live is not null;
        return available
            .Where(rock =>
                (!useBelt || rock.AsteroidBeltId == Work.WorkingBelt)
                && (
                    Work.MoonExtractionId is not long extraction
                    || Eden.Gameplay.Structures.MoonMiningRules.IsMoonRock(rock.Id)
                        && Eden.Gameplay.Structures.MoonMiningRules.ExtractionId(rock.Id) == extraction
                )
                && Distance(rock) <= AsteroidDefinitions.VisibilityRange
                && (
                    Work.RefineryIceType is int ice ? rock.TypeId == ice
                    : Work.Mercoxit is null ? Enum.IsDefined((MiningResourceGroup)rock.GroupId)
                    : rock.GroupId == MiningDefinitions.MercoxitGroup
                )
            )
            .MinBy(rock => (claimed.Contains(rock.Id), Distance(rock), rock.Id));
    }
}
