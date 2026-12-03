using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Exploration;

internal sealed partial class ProvingGroundsStore
{
    private const int Draw = -1;

    public void Advance()
    {
        long now = Now;
        MatchQueues(now);
        var ids = Live.Economy.Inspect(world => world.Filter<SavedProvingMatch>(match => match.Active).Select(match => match.Id).ToArray());
        foreach (long id in ids)
        {
            AdvanceMatch(id, now);
        }
        FinalizeEvents(now);
    }

    private void MatchQueues(long now)
    {
        QueueEntry[][] ready;
        lock (_queueLock)
        {
            foreach (var expired in _queued.Values.Where(entry => !entry.Event.IsOpen(now)).ToArray())
            {
                _queued.Remove(expired.PilotId);
                _rejections[expired.PilotId] = new(ProvingError.Closed);
            }
            ready = _queued
                .Values.GroupBy(entry => entry.Event.ScheduleId)
                .SelectMany(group =>
                    group.Chunk(group.First().Event.Format.TeamCount).Where(batch => batch.Length == batch[0].Event.Format.TeamCount)
                )
                .ToArray();
        }

        foreach (var entries in ready)
        {
            TryMatch(entries, now);
        }
    }

    private void TryMatch(QueueEntry[] entries, long now)
    {
        using var selection = Live.EnterPersistence("Proving Grounds admission", TransactionParticipants.None);
        using CatalogDbContext catalog = new(database.CatalogPath);
        int system = Live.Economy.Inspect(world =>
        {
            var busy = world
                .Filter<SavedProvingMatch>(match => match.Active)
                .Select(match => match.SystemId)
                .Concat(world.Filter<SavedAbyssalRun>(run => run.Status < (int)AbyssalStatus.Completed).Select(run => run.SystemId))
                .ToHashSet();
            return catalog
                .Definitions.Systems.Keys.Where(id => ProvingRules.IsArenaSystem(id) && !busy.Contains(id))
                .Order()
                .FirstOrDefault();
        });
        if (system == 0)
        {
            return;
        }

        using var world = Live.Economy.Begin(
            new(pilots: entries.SelectMany(entry => entry.Members).ToArray(), systems: [system, .. entries.Select(entry => entry.Origin)])
        );
        now = Now;
        lock (_queueLock)
        {
            if (!entries.All(entry => _queued.GetValueOrDefault(entry.PilotId) == entry))
            {
                return;
            }

            List<Member> participants = [];
            List<(QueueEntry Entry, ProvingRejection Error)> rejected = [];
            for (int team = 0; team < entries.Length; team++)
            {
                var entry = entries[team];
                try
                {
                    participants.AddRange(Validate(world, catalog, entry, now).Select(member => member with { Team = team }));
                }
                catch (ProvingRejection error)
                {
                    rejected.Add((entry, error));
                }
                catch (InvalidDataException)
                {
                    rejected.Add((entry, new(ProvingError.SessionChange, entry.PilotId)));
                }
            }
            if (rejected.Count != 0)
            {
                foreach (var (entry, error) in rejected)
                {
                    _queued.Remove(entry.PilotId);
                    _rejections[entry.PilotId] = error;
                }
                return;
            }
            long id = world.Next("WorldProvingMatch", ProvingRules.FirstMatchId - 1);
            var match = world
                .Add(
                    new SavedProvingMatch
                    {
                        Id = id,
                        SystemId = system,
                        ScheduleId = entries[0].Event.ScheduleId,
                        MatchType = entries[0].Event.Format.Id,
                        EventClosesAt = entries[0].Event.ClosesAt,
                        NeedsPrizes = entries[0].Event.Format.Prizes.Count > 0,
                        Deadline = checked(now + ProvingRules.MatchDuration),
                        Active = true,
                        Participants = JsonSerializer.Serialize(participants),
                    }
                )
                .Entity;
            Dictionary<long, InventoryChange> consumed = [];
            foreach (var entry in entries)
            {
                var item = world.Set<OwnedItem>().Find(entry.ItemId)!;
                var previous = PilotInventoryStore.Read(catalog, item);
                item.Quantity--;
                consumed.Add(entry.PilotId, new(previous with { Quantity = item.Quantity }, previous));
                if (item.Quantity == 0)
                {
                    world.Remove(item);
                }
            }
            for (int index = 0; index < participants.Count; index++)
            {
                var member = participants[index];
                var pilot = world.Pilots.Find(member.PilotId)!;
                var point = ProvingRules.Spawn(member.Team, entries.Length, index % entries[0].Event.Format.TeamSize);
                PilotProbeScanningStore.RecoverForTravel(world, catalog, pilot.Id, member.ShipId, member.Origin, now);
                SqliteWorld.SetPosition(world, catalog, member.ShipId, point, system, now);
                var arrival = new ProvingArrival(
                    lookup.FindPilot(world, pilot.AccountId, pilot.Id)!,
                    Arena(match),
                    consumed.GetValueOrDefault(pilot.Id)
                );
                world.AfterCommit(() => arrivals.Publish(member.Origin, arrival));
            }
            world.Commit();
            foreach (var entry in entries)
            {
                _queued.Remove(entry.PilotId);
            }
        }
    }

    public DockedPilot Exit(long pilotId, long shipId, int systemId, long gateId)
    {
        var admission = Live.Economy.Inspect(world =>
        {
            var match = FindMatch(world, systemId);
            var member = match is null ? null : Members(match).SingleOrDefault(member => member.PilotId == pilotId);
            return (Match: match?.Id, Member: member);
        });
        if (admission.Match is not long id || admission.Member is not { } member || gateId != ProvingRules.Gate(id))
        {
            throw new InvalidDataException("The Proving Grounds exit is unavailable.");
        }

        using var world = Live.Economy.Begin(new(pilots: [pilotId], systems: [systemId, member.Origin]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var match = world.Set<SavedProvingMatch>().Find(id);
        double gateRange = AbyssalRules.ActivationRange + (catalog.RequireItem(ProvingRules.ExitGateType).Radius ?? 0);
        if (
            match is not { Active: true, Winner: >= 0 }
            || match.ReturnedBy <= Now
            || world.Pilots.Find(pilotId) is not { } pilot
            || pilot.ActiveShipId != shipId
            || pilot.ActiveShip.Position is not { SystemId: var positionSystem } position
            || positionSystem != systemId
            || ProvingRules.ExitPosition.DistanceTo(new(position.X, position.Y, position.Z)) > gateRange
        )
        {
            throw new InvalidDataException("The Proving Grounds exit is closed or out of reach.");
        }
        Return(world, catalog, pilot, member, systemId, Now);
        var destination = lookup.FindPilot(world, pilot.AccountId, pilotId)!;
        world.Commit();
        return destination;
    }

    private void AdvanceMatch(long matchId, long now)
    {
        var state = Live.Economy.Inspect(world => world.Set<SavedProvingMatch>().Find(matchId));
        if (state is not { Active: true })
        {
            return;
        }
        var members = Members(state);
        using var world = Live.Economy.Begin(
            new(
                pilots: members.Select(member => member.PilotId).ToArray(),
                systems: [state.SystemId, .. members.Select(member => member.Origin)]
            )
        );
        using CatalogDbContext catalog = new(database.CatalogPath);
        var match = world.Set<SavedProvingMatch>().Find(matchId)!;
        if (!match.Active)
        {
            return;
        }
        var present = members
            .Select((member, index) => (Member: member, Index: index, Pilot: world.Pilots.Find(member.PilotId)))
            .Where(slot => InArena(slot.Pilot, match.SystemId))
            .ToArray();
        if (match.Winner.HasValue)
        {
            if (present.Length == 0 || now >= match.ReturnedBy)
            {
                foreach (var slot in present)
                {
                    Return(world, catalog, slot.Pilot!, slot.Member, match.SystemId, now, notify: true);
                }
                RetireArena(world, match, now);
                world.Commit();
            }
            return;
        }

        if (now >= match.Deadline)
        {
            var atCutoff = members
                .Where(member =>
                    world.Set<ShipLoss>().Find(member.ShipId) is not { } loss
                    || loss.SystemId != match.SystemId
                    || loss.Time >= match.Deadline
                )
                .Select(member => member.Team)
                .Distinct()
                .Take(2)
                .ToArray();
            int outcome = atCutoff is [var team] ? team : Draw;
            Conclude(outcome);
            world.Commit();
            return;
        }

        bool changed = false;
        foreach (var slot in present)
        {
            var member = members[slot.Index];
            var position = slot.Pilot!.ActiveShip.Position!;
            double distance = ProvingRules.ExitPosition.DistanceTo(new(position.X, position.Y, position.Z));
            if (distance <= ProvingRules.BoundaryRadius)
            {
                if (member.OutsideSince != 0)
                {
                    members[slot.Index] = member with { OutsideSince = 0, LastBoundaryDamage = 0 };
                    changed = true;
                }
            }
            else if (member.OutsideSince != 0 && now - member.OutsideSince >= ProvingRules.BoundaryGrace)
            {
                Collapse(world, catalog, match, slot.Pilot, now);
            }
            else if (member.LastBoundaryDamage + TimeSpan.TicksPerSecond <= now)
            {
                ApplyBoundaryDamage(world, catalog, match, slot.Pilot, distance, now);
                members[slot.Index] = member with
                {
                    OutsideSince = member.OutsideSince == 0 ? now : member.OutsideSince,
                    LastBoundaryDamage = now,
                };
                changed = true;
            }
        }

        var contenders = present
            .Where(slot => InArena(slot.Pilot, match.SystemId) && slot.Pilot!.ActiveShipId == slot.Member.ShipId)
            .ToArray();
        var teams = contenders.Select(slot => slot.Member.Team).Distinct().Take(2).ToArray();
        if (teams.Length <= 1)
        {
            Conclude(teams is [var team] ? team : Draw);
        }

        if (changed)
        {
            match.Participants = JsonSerializer.Serialize(members);
        }
        world.Commit();

        void Conclude(int outcome)
        {
            match.Winner = outcome;
            if (outcome >= 0)
            {
                match.ReturnedBy = checked(now + ProvingRules.ReturnWindow);
                AwardCache(
                    world,
                    catalog,
                    match,
                    present
                        .Where(slot =>
                            slot.Member.Team == outcome
                            && InArena(slot.Pilot, match.SystemId)
                            && slot.Pilot!.ActiveShipId == slot.Member.ShipId
                        )
                        .Select(slot => slot.Pilot!)
                        .ToArray()
                );
                return;
            }
            foreach (var slot in present.Where(slot => InArena(slot.Pilot, match.SystemId)))
            {
                Collapse(world, catalog, match, slot.Pilot!, now);
            }
            RetireArena(world, match, now);
        }
    }

    private static bool InArena(Pilot? pilot, int system) => pilot?.ActiveShip.Position?.SystemId == system;

    private void Return(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        Member member,
        int arenaSystem,
        long now,
        bool notify = false
    )
    {
        PilotProbeScanningStore.RecoverForTravel(world, catalog, pilot.Id, pilot.ActiveShipId, arenaSystem, now);
        SqliteWorld.SetPosition(
            world,
            catalog,
            pilot.ActiveShipId,
            new(member.ReturnX, member.ReturnY, member.ReturnZ),
            member.Origin,
            now
        );
        if (notify)
        {
            var destination = lookup.FindPilot(world, pilot.AccountId, pilot.Id)!;
            var match = FindMatch(world, arenaSystem)!;
            world.AfterCommit(() => arrivals.Publish(arenaSystem, new(destination, Arena(match), null)));
        }
    }

    private static void RetireArena(WorldAction world, SavedProvingMatch match, long now)
    {
        match.Active = false;
        foreach (var wreck in world.Filter<WorldWreck>(wreck => wreck.SystemId == match.SystemId && wreck.ExpiresAt > now).ToArray())
        {
            wreck.ExpiresAt = now;
            world.RemoveRange(world.Filter<OwnedItem>(item => item.LocationId == wreck.Id).ToArray());
        }
        foreach (var can in world.Filter<SavedJetcan>(can => can.SystemId == match.SystemId && can.ExpiresAt > now).ToArray())
        {
            can.ExpiresAt = now;
            world.RemoveRange(world.Filter<OwnedItem>(item => item.LocationId == can.Id).ToArray());
        }
        foreach (var drone in world.Filter<Eden.Data.World.Drones.WorldDrone>(drone => drone.SystemId == match.SystemId).ToArray())
        {
            if (world.Set<OwnedItem>().Find(drone.ItemId) is { } item)
            {
                world.Remove(item);
            }
            world.Remove(drone);
        }
    }

    private void ApplyBoundaryDamage(
        WorldAction world,
        CatalogDbContext catalog,
        SavedProvingMatch match,
        Pilot pilot,
        double distance,
        long now
    )
    {
        long ship = pilot.ActiveShipId;
        var defense = ShipHealth.DefenseFrom(PilotFittingStore.ShipAttributes(world, catalog, pilot));
        var damage = new DamageVector(AbyssalEnvironmentRules.BoundaryDamage(distance), 0, 0, 0);
        var hit = PilotHealthStore.Apply(world, ship, defense, damage, now, bypassResistances: true);
        if (hit.Remaining.Destroyed)
        {
            Collapse(world, catalog, match, pilot, now);
            return;
        }
        var notice = new PilotDamage(
            pilot.Id,
            0,
            match.Id,
            new(ship, defense, hit.Remaining),
            damage,
            hit.Applied,
            1,
            ProvingRules.BoundaryType,
            false,
            null,
            null
        );
        world.AfterCommit(() => damageEvents.Publish(notice));
    }

    private void Collapse(WorldAction world, CatalogDbContext catalog, SavedProvingMatch match, Pilot pilot, long now)
    {
        long ship = pilot.ActiveShipId;
        var defense = ShipHealth.DefenseFrom(PilotFittingStore.ShipAttributes(world, catalog, pilot));
        List<InventoryChange> changes = [];
        var hazard = new CombatParty(match.Id, null, 0, 0, ProvingRules.BoundaryType, ProvingRules.BoundaryType, null, 0);
        for (int i = 0; i < 2 && pilot.ActiveShip.Position is { } position; i++)
        {
            var loss = losses.Apply(world, catalog, pilot, pilot.ActiveShipId, match.SystemId, position, now, hazard);
            changes.AddRange(loss.Changes);
        }
        var replacement = lookup.FindPilot(world, pilot.AccountId, pilot.Id)!;
        var damage = new PilotDamage(
            pilot.Id,
            0,
            match.Id,
            new(ship, defense, new(0, 0, 0)),
            new DamageVector(0, 0, 0, 0),
            defense.Shield + defense.Armor + defense.Structure,
            1,
            ProvingRules.BoundaryType,
            false,
            replacement,
            null
        )
        {
            InventoryChanges = changes,
        };
        world.AfterCommit(() => damageEvents.Publish(damage));
    }

    private static void AwardCache(WorldAction world, CatalogDbContext catalog, SavedProvingMatch match, IReadOnlyList<Pilot> victors)
    {
        var format = catalog.Read(CatalogData.Client.Pvpfilamentmatchtypes, (long)match.MatchType);
        for (int index = 0; index < victors.Count; index++)
        {
            var pilot = victors[index];
            var point = ProvingRules.ExitPosition + new SpacePosition(4_000, index * 2_000, 0);
            var cache = JetcanStore.Create(world, pilot, match.SystemId, point, match.ReturnedBy!.Value, false);
            Add(ProvingRules.SurveyDatabase, 10);
            if (format?.FilamentTypeID is > 0)
            {
                Add((int)format.FilamentTypeID.Value, 2);
            }

            void Add(int typeId, int units) =>
                world.Add(
                    new OwnedItem
                    {
                        Id = InventoryPersistence.NextId(world),
                        TypeId = typeId,
                        OwnerId = pilot.Id,
                        LocationId = cache.Id,
                        FlagId = (int)InventoryFlag.None,
                        Quantity = units,
                    }
                );
        }
    }
}
