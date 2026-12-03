using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Characters;

[Injectable]
internal sealed class PilotBoosterStore(WorldDatabase database, PilotTrainingStore training, TimeProvider clock, ICombatBoosterRoll roll)
    : IPilotBoosters
{
    internal static ActiveBooster[] Active(WorldAction world, long pilot, long now) =>
        world
            .Filter<SavedBooster>(b => b.PilotId == pilot && b.ExpiresAt > now)
            .OrderBy(b => b.Slot)
            .AsEnumerable()
            .Select(b => b.Snapshot())
            .ToArray();

    internal static IEnumerable<(long ItemId, AppliedBoosterEffects Effects)> ActiveDogma(WorldAction world, long pilot, long now) =>
        world
            .Filter<SavedBooster>(b => b.PilotId == pilot && b.ExpiresAt > now && b.DogmaJson != null)
            .AsEnumerable()
            .Select(b => (b.ItemId, b.Effects()!));

    internal static BoosterSnapshot Read(WorldAction world, long pilot, long now)
    {
        var boosters = Active(world, pilot, now);
        return new(
            boosters,
            world.Set<SavedBoosterState>().Find(pilot)?.Revision ?? 0,
            BoosterRules.Effective(PilotImplantStore.Read(world, pilot).Attributes, boosters)
        );
    }

    public BoosterSnapshot Read(long pilotId)
    {
        using var phase = Eden.Infrastructure.Diagnostics.SessionPerformance.Phase("read.boosters");
        if (LiveReadModels.Find(database.Path) is { } resident)
        {
            return resident.Learning(pilotId).At(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        }
        return WorldActionScope.Inspect(
            database,
            world => Read(world, pilotId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()),
            consistentFileRead: true
        );
    }

    public IReadOnlyList<BoosterDogmaBonus> DogmaBonuses(long pilotId, long shipId)
    {
        var boosters = Read(pilotId).Boosters;
        if (!boosters.Any(booster => booster.Effects?.Modifiers.Length > 0))
        {
            return [];
        }
        int hull = WorldActionScope.Inspect(
            database,
            world => world.Ships.Find(shipId) is { } ship && ship.OwnerId == pilotId ? ship.TypeId : 0
        );
        using CatalogDbContext catalog = new(database.CatalogPath);
        var multipliers = CombatBoosterCatalog.HullPenaltyMultipliers(catalog, hull);
        return boosters
            .SelectMany(booster =>
                (booster.Effects?.Modifiers ?? [])
                    .Where(modifier => !ImplantCatalog.TargetsCharacterLocation(modifier.Target))
                    .Select(modifier => new BoosterDogmaBonus(
                        booster.TypeId,
                        modifier.Target,
                        modifier.Value * multipliers.GetValueOrDefault(modifier.Target.SourceAttribute, 1)
                    ))
            )
            .ToArray();
    }

    private static CharacterBoosterProfile Profile(
        InventoryItem item,
        IEnumerable<ClientTypedogmaDogmaEffectsItem> effects,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        bool combat
    )
    {
        double Value(DogmaAttributeId id) => attributes.GetValueOrDefault(id);
        int Integer(DogmaAttributeId id)
        {
            double value = Value(id);
            return double.IsFinite(value) && value is > 0 and <= int.MaxValue && value == Math.Truncate(value)
                ? checked((int)value)
                : throw new InvalidDataException("Invalid booster attribute.");
        }
        bool learning = ImplantCatalog.IsLearningEffects(
            effects.Where(e => ImplantCatalog.IsLearningEffect(checked((int)e.EffectID!.Value)))
        );
        double allowance = Value(DogmaAttributeId.NonDiminishingSkillInjectorUses);
        bool augmentor = allowance > 0 && !effects.Any();
        bool reclone =
            item.TypeId == BoosterRules.NanoheuristicCloneMapper && !effects.Any() && Value(DogmaAttributeId.NonDestructible) == 1;
        if ((!augmentor && allowance != 0) || (!learning && !combat && !augmentor && !reclone))
        {
            throw new InvalidDataException("That booster has no supported consumable effect.");
        }
        int uses = augmentor ? Integer(DogmaAttributeId.NonDiminishingSkillInjectorUses) : 0;
        int bonus = learning ? Integer(DogmaAttributeId.CharismaBonus) : 0;
        if (
            Value(DogmaAttributeId.CharismaBonus) != bonus
            || Value(DogmaAttributeId.IntelligenceBonus) != bonus
            || Value(DogmaAttributeId.MemoryBonus) != bonus
            || Value(DogmaAttributeId.PerceptionBonus) != bonus
            || Value(DogmaAttributeId.WillpowerBonus) != bonus
            || !combat && !reclone && (Value(DogmaAttributeId.NonDestructible) != 1 || Value(DogmaAttributeId.FollowsJumpClones) != 1)
        )
        {
            throw new InvalidDataException("Unsupported cerebral accelerator bonus or clone behavior.");
        }
        long Ticks(DogmaAttributeId id, long units)
        {
            double value = Value(id);
            if (!double.IsFinite(value) || value < 0 || value > long.MaxValue / (double)units)
            {
                throw new InvalidDataException("Invalid booster lifetime.");
            }
            return checked((long)Math.Round(value * units, MidpointRounding.AwayFromZero));
        }
        long age = Ticks(DogmaAttributeId.BoosterMaximumAgeHours, TimeSpan.TicksPerHour);
        // Pinned dogma/attributes/datetime: Unix-epoch days, rounded to whole seconds.
        // This is the last consumption date, independent of the active effect's expiry.
        long? last = Value(DogmaAttributeId.BoosterLastInjectionDate) is > 0
            ? checked(
                DateTime.UnixEpoch.ToFileTimeUtc()
                + (long)
                    Math.Round(
                        Value(DogmaAttributeId.BoosterLastInjectionDate) * TimeSpan.FromDays(1).TotalSeconds,
                        MidpointRounding.AwayFromZero
                    ) * TimeSpan.TicksPerSecond
            )
            : null;
        return new(
            item.TypeId,
            Integer(DogmaAttributeId.BoosterSlot),
            bonus,
            Ticks(DogmaAttributeId.BoosterDuration, TimeSpan.TicksPerMillisecond),
            age > 0 ? age : null,
            last
        )
        {
            NonDiminishingUses = uses,
            HasDogmaEffects = combat,
            EnablesTacticalReclone = reclone,
        };
    }

    private static int Level(WorldAction world, CatalogDbContext catalog, Pilot pilot, int skill, long now)
    {
        int level = PilotSkillReader.Level(world, catalog, pilot.Id, skill);
        if (pilot.Account.GradeAt(now) == AccountCloneGrade.Alpha)
        {
            var alpha = catalog.Require(CatalogData.Client.Clonegrades, pilot.RaceId.ToString(CultureInfo.InvariantCulture)).Skills!;
            level = Math.Min(level, checked((int)(alpha.Value.SingleOrDefault(s => s.TypeID == skill)?.Level ?? 0)));
        }
        return level;
    }

    internal static void RemoveForCloneChange(WorldAction world, long pilotId, bool capsuleDestroyed)
    {
        var removed = world
            .Filter<SavedBooster>(b => b.PilotId == pilotId && b.DogmaJson != null)
            .AsEnumerable()
            .Where(b => b.Effects() is { } effects && (capsuleDestroyed ? !effects.SurvivesDeath : !effects.FollowsJumpClones))
            .ToArray();
        if (removed.Length == 0)
        {
            return;
        }
        world.RemoveRange(removed);
        Revise(world, pilotId);
    }

    private static void Revise(WorldAction world, long pilotId)
    {
        var revision = world.Set<SavedBoosterState>().Find(pilotId) ?? world.Add(new SavedBoosterState { PilotId = pilotId }).Entity;
        revision.Revision = checked(revision.Revision + 1);
    }

    public BoosterChange Consume(long pilotId, long itemId, long expectedLocation)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        var item =
            InventoryPersistence.OwnedStack(world, pilotId, itemId)
            ?? throw new InvalidDataException("That booster does not belong to you.");
        var ship = pilot.ActiveShip;
        bool cargo = item.FlagId is (int)InventoryFlag.Cargo or (int)InventoryFlag.BoosterHold;
        bool accessible =
            cargo && item.LocationId == ship.Id
            || ship.Position is null
                && (
                    item.FlagId == (int)InventoryFlag.Hangar && item.LocationId == ship.DockedLocationId
                    || cargo
                        && world.Ships.Find(item.LocationId) is Ship parked
                        && parked.OwnerId == pilotId
                        && parked.StoredInId is null
                        && parked.Position is null
                        && parked.DockedLocationId == ship.DockedLocationId
                );
        if (item.LocationId != expectedLocation || item.Quantity < 1 || item.Singleton || !accessible)
        {
            throw new InvalidDataException("Select a booster in accessible cargo or your current station hangar.");
        }
        var previous = PilotInventoryStore.Read(catalog, item);
        var effects = catalog.Read(CatalogData.Client.Typedogma, (long)item.TypeId)?.DogmaEffects;
        if (
            previous.GroupId != BoosterRules.Group
            || previous.CategoryId != (int)InventoryCategory.Implant
            || catalog.Read(CatalogData.Client.Types, (long)item.TypeId)?.Published != 1
            || effects is null
        )
        {
            throw new InvalidDataException("Select a published booster.");
        }
        var combat = CombatBoosterCatalog.Effects(catalog, item.TypeId);
        var attributes = catalog.FittingAttributes(item.TypeId);
        var profile = Profile(previous, effects.Value, attributes, !combat.IsEmpty);
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var result = training.ChangeAttributes(
            world,
            pilotId,
            () =>
            {
                PilotImplantStore.Requirements(world, catalog, pilot, item.TypeId, now);
                var implants = PilotImplantStore.ActiveImplants(world, pilotId);
                var modified = CombatBoosterCatalog.ModifiedAttributes(catalog, item.Id, attributes, implants);
                double duration = attributes.GetValueOrDefault(DogmaAttributeId.BoosterDuration);
                decimal multiplier = duration > 0 ? (decimal)(modified.Read(item.Id, DogmaAttributeId.BoosterDuration) / duration) : 1;
                long expiry = BoosterRules.Expiry(
                    profile,
                    pilot.CreatedAt,
                    Level(world, catalog, pilot, BoosterRules.BiologySkill, now),
                    now,
                    Active(world, pilotId, now),
                    multiplier
                );
                AppliedBoosterEffects? applied =
                    combat.IsEmpty && !profile.EnablesTacticalReclone
                        ? null
                        : BoosterRules.ActivateDogma(
                            combat,
                            id =>
                                attributes.ContainsKey(id)
                                    ? modified.Read(item.Id, id)
                                    : catalog.Read(CatalogData.Client.Dogmaattributes, (long)id)?.DefaultValue ?? 0,
                            Level(world, catalog, pilot, BoosterRules.NeurotoxinRecoverySkill, now),
                            Level(world, catalog, pilot, BoosterRules.NeurotoxinControlSkill, now),
                            roll
                        );
                world.RemoveRange(world.Filter<SavedBooster>(b => b.PilotId == pilotId && b.Slot == profile.Slot).ToArray());
                world.SaveChanges();
                long installed = item.Quantity == 1 ? item.Id : world.NextItemId();
                item.Quantity--;
                if (item.Quantity == 0)
                {
                    world.Remove(item);
                }
                world.Add(
                    new SavedBooster
                    {
                        ItemId = installed,
                        PilotId = pilotId,
                        TypeId = item.TypeId,
                        Slot = profile.Slot,
                        Bonus = profile.Bonus,
                        RemainingInjectionUses = profile.NonDiminishingUses,
                        StartedAt = now,
                        ExpiresAt = expiry,
                        DogmaJson = applied is null ? null : JsonSerializer.Serialize(applied),
                    }
                );
                Revise(world, pilotId);
                if (profile.NonDiminishingUses > 0)
                {
                    var injections = PilotSkillInjectorStore.State(world, pilotId);
                    injections.Revision = checked(injections.Revision + 1);
                }
            },
            implantChange: false,
            effectiveTime: now
        );
        var snapshot = Read(world, pilotId, now);
        transaction.Commit();
        return new(snapshot, result, new(previous with { Quantity = item.Quantity }, previous));
    }
}
