using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;

namespace Eden.World.Runtime.Combat;

internal sealed partial class LiveCombatRuntime
{
    private readonly ResidentMap<int, NpcSceneIndex> _npcSceneIndices = [];

    internal NpcSceneContacts? ReadScene(int system, SpacePosition position, long now, Func<bool, long> refreshPopulation)
    {
        return Execute(() => ReadSceneOwned(system, position, now, refreshPopulation), nameof(ReadScene));
    }

    private NpcSceneContacts? ReadSceneOwned(int system, SpacePosition position, long now, Func<bool, long> refreshPopulation)
    {
        using var ownership = owner.Enter();
        if (!simulationObjects || !CanRun)
        {
            return null;
        }
        Trim();
        var contacts = SimulationContacts(system, now, refreshPopulation, position);
        return new(contacts, _npcSceneIndices[system].Warping);
    }

    private NpcSceneIndex SceneIndex(int system, IReadOnlyList<LiveCombatNpc> npcs)
    {
        if (_npcSceneIndices.TryGetValue(system, out var current))
        {
            return current;
        }
        var index = new NpcSceneIndex(
            npcs.Select(n => new NpcSimulationContact(
                    n.Id,
                    n.Position,
                    n.Transit is not null,
                    n.Role is NpcRole.MilitiaHub or NpcRole.MilitiaObjective
                ))
                .ToArray()
        );
        _npcSceneIndices[system] = index;
        return index;
    }

    private void SetNpc(LiveCombatNpc npc)
    {
        if (
            !_npcs.TryGetValue(npc.Id, out var previous)
            || previous.SystemId != npc.SystemId
            || previous.Position != npc.Position
            || previous.Available != npc.Available
            || (previous.Transit is null) != (npc.Transit is null)
        )
        {
            if (previous is not null)
            {
                _npcSceneIndices.Remove(previous.SystemId);
            }
            _npcSceneIndices.Remove(npc.SystemId);
        }
        if (ChangesMiningClearance(previous, npc))
        {
            _miningGeometry++;
        }
        _npcs[npc.Id] = npc;
    }

    // Only pirates contribute distance to the clearance. Other contacts still
    // affect eligibility when they change role, navigation, or transit state.
    internal static bool ChangesMiningClearance(LiveCombatNpc? previous, LiveCombatNpc npc) =>
        previous is null
        || previous.SystemId != npc.SystemId
        || previous.Role != npc.Role
        || previous.Navigation != npc.Navigation
        || (previous.Transit is null) != (npc.Transit is null)
        || npc.Role == NpcRole.Pirate && (previous.Position != npc.Position || previous.Radius != npc.Radius);

    private void RemoveNpc(long id)
    {
        _savedNpcs.Remove(id);
        _staleNpcs.Remove(id);
        _effectiveNpcs.Remove(id);
        if (_npcs.Remove(id, out var npc))
        {
            _npcSceneIndices.Remove(npc.SystemId);
            _miningGeometry++;
        }
    }
}
