namespace Eden.Gameplay.Fleets;

public sealed partial class FleetWorld
{
    public IReadOnlyList<FleetSetupOmission> ApplySetup(long actor, long fleetId, FleetSetup setup)
    {
        var fleet = MemberFleet(actor, fleetId);
        if (!Boss(fleet, actor) && fleet.Members[actor].Placement.Role != FleetRole.Commander)
        {
            throw new InvalidDataException("Only the fleet boss or commander may load a fleet setup.");
        }
        ValidateSetup(setup);

        var occupiedWings = fleet.Members.Values.Select(member => member.Placement.WingId).ToHashSet();
        var wings = fleet
            .Wings.Values.Where(wing => !string.IsNullOrWhiteSpace(wing.Name) || occupiedWings.Contains(wing.Id))
            .OrderBy(wing => wing.Id)
            .ToDictionary(wing => wing.Id);
        var defaultSquad = fleet.AutoJoinPlacement is { } selected && wings.ContainsKey(selected.WingId) ? selected : null;
        long nextId = _nextId;
        List<FleetSetupOmission> omitted = [];
        foreach (var desired in setup.Wings)
        {
            var wing = wings.Values.FirstOrDefault(wing => SameWingName(wing.Name, desired.Name));
            if (wing is null)
            {
                if (wings.Count >= FleetRules.MaximumWings)
                {
                    omitted.Add(new(desired.Name));
                    continue;
                }
                wing = new(++nextId, desired.Name, []);
            }

            var existingSquads = wing.Squads.OrderBy(squad => squad.Id).ToLookup(squad => squad.Name, StringComparer.Ordinal);
            var used = new Dictionary<string, int>(StringComparer.Ordinal);
            var squads = wing.Squads.ToList();
            for (int index = 0; index < desired.SquadNames.Count; index++)
            {
                string name = desired.SquadNames[index];
                int copy = used.GetValueOrDefault(name);
                used[name] = copy + 1;
                var squad = existingSquads[name].ElementAtOrDefault(copy);
                if (squad is null)
                {
                    if (squads.Count >= FleetRules.MaximumSquads)
                    {
                        omitted.Add(new(desired.Name, name));
                        continue;
                    }
                    squad = new(++nextId, name);
                    squads.Add(squad);
                }
                if (setup.DefaultSquad is { } choice && choice.Index == index && SameWingName(choice.WingName, desired.Name))
                {
                    defaultSquad = new(wing.Id, squad.Id, FleetRole.Member);
                }
            }
            wings[wing.Id] = squads.Count != wing.Squads.Count ? wing with { Squads = squads.AsReadOnly() } : wing;
        }

        bool hierarchyChanged =
            wings.Count != fleet.Wings.Count || wings.Any(entry => !ReferenceEquals(entry.Value, fleet.Wings.GetValueOrDefault(entry.Key)));
        var oldOptions = fleet.Options;
        string oldMotd = fleet.Motd;
        int oldSize = fleet.MaximumSize;
        if (hierarchyChanged)
        {
            fleet.Wings.Clear();
            foreach (var entry in wings)
            {
                fleet.Wings.Add(entry.Key, entry.Value);
            }
            _nextId = nextId;
        }
        fleet.AutoJoinPlacement = defaultSquad;
        fleet.FreeMove = setup.FreeMove ?? fleet.FreeMove;
        fleet.MaximumSize = setup.MaximumSize ?? fleet.MaximumSize;
        fleet.Motd = setup.Motd ?? fleet.Motd;
        var newOptions = fleet.Options;
        if (hierarchyChanged || oldOptions != newOptions || oldMotd != fleet.Motd || oldSize != fleet.MaximumSize)
        {
            MarkPersistentChange();
        }

        if (hierarchyChanged)
        {
            // The native self-join handler refreshes the full hierarchy once through GetInitState.
            foreach (var member in fleet.Members.Values)
            {
                Queue(member.Pilot.Id, fleet.Id, new FleetEvent.Resync(member));
            }
        }
        else if (oldOptions != newOptions)
        {
            Publish(fleet, new FleetEvent.Options(oldOptions, newOptions));
        }
        if (oldMotd != fleet.Motd)
        {
            Publish(fleet, new FleetEvent.Motd(fleet.Motd));
        }
        return omitted.AsReadOnly();
    }

    private static bool SameWingName(string first, string second) =>
        string.Equals(first.Trim(), second.Trim(), StringComparison.OrdinalIgnoreCase);

    private static void ValidateSetup(FleetSetup setup)
    {
        static bool BadGroupName(string name) => name.Length > FleetRules.MaximumNameLength || name.Any(char.IsControl);
        if (
            !FleetSetup.IsValidName(setup.Name)
            || setup.Wings.Count > FleetRules.MaximumWings
            || setup.Wings.Select(wing => wing.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != setup.Wings.Count
            || setup.Wings.Any(wing =>
                string.IsNullOrWhiteSpace(wing.Name)
                || BadGroupName(wing.Name)
                || wing.SquadNames.Count > FleetRules.MaximumSquads
                || wing.SquadNames.Any(BadGroupName)
            )
            || setup.Motd is { } motd && (motd.Length > FleetRules.MaximumMotdLength || motd.Contains('\0'))
            || setup.MaximumSize is < 1 or > FleetRules.MaximumMembers
            || setup.DefaultSquad is { } squad
                && !setup.Wings.Any(wing =>
                    SameWingName(wing.Name, squad.WingName)
                    && squad.Index >= 0
                    && squad.Index < wing.SquadNames.Count
                    && wing.SquadNames[squad.Index] == squad.Name
                )
        )
        {
            throw new InvalidDataException("The saved fleet setup contains invalid hierarchy or options.");
        }
    }
}
