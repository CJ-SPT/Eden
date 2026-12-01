using Eden.Data.World.Characters;
using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Characters;

[Injectable]
internal sealed class CharacterAppearanceStore(WorldDatabase database, CatalogProvider catalog) : ICharacterAppearance
{
    public CharacterAppearanceState State(long accountId, long pilotId) =>
        WorldActionScope.Inspect(database, world => ReadState(OwnedPilot(world, accountId, pilotId)));

    public InventoryChange? ActivateResculpt(long accountId, long pilotId, long itemId)
    {
        using var world = Begin(pilotId);
        var pilot = OwnedPilot(world, accountId, pilotId);
        if (pilot.PendingResculptCertificateId == itemId)
        {
            return null;
        }
        if (pilot.PendingResculptCertificateId.HasValue)
        {
            throw new InvalidDataException("This character already has a body resculpt available.");
        }
        if (
            InventoryPersistence.OwnedStack(world, pilotId, itemId) is not { Quantity: > 0 } item
            || (CharacterResculptCertificate)item.TypeId
                is not (CharacterResculptCertificate.Tradeable or CharacterResculptCertificate.Bound)
            || !Accessible(pilot, item.LocationId, item.FlagId)
            || world.Set<SavedContractEscrow>().Find(itemId) is not null
            || world.ContainedInventoryIds(itemId).Count != 0
        )
        {
            throw new InvalidDataException("Use a body resculpt certificate from your current item hangar or ship cargo.");
        }
        using CatalogDbContext definitions = new(database.CatalogPath);
        var previous = PilotInventoryStore.Read(definitions, item);
        item.Quantity--;
        if (item.Quantity == 0)
        {
            world.Remove(item);
        }
        pilot.PendingResculptCertificateId = itemId;
        world.Commit();
        return new(previous with { Quantity = item.Quantity }, previous);
    }

    public int Save(long accountId, long pilotId, CharacterAppearanceEdit edit)
    {
        using var world = Begin(pilotId);
        var pilot = OwnedPilot(world, accountId, pilotId);
        if (pilot.ActiveShip.Position is not null)
        {
            throw new InvalidDataException("Dock before saving your character's appearance.");
        }
        if (edit.Full && pilot.PendingResculptCertificateId is null)
        {
            if (
                (edit.GenderId ?? pilot.GenderId) == pilot.GenderId
                && Same(pilot.Appearance, edit.Appearance)
                && Same(pilot.Portrait, edit.Portrait)
            )
            {
                // An identical retry needs no second entitlement after the first save.
                return pilot.GenderId;
            }
            throw new InvalidDataException("Activate a body resculpt certificate before changing your character's body.");
        }
        if (!edit.Full && !Same(pilot.Appearance, edit.PreviousAppearance))
        {
            throw new InvalidDataException("Your appearance changed while editing. Reopen character customization.");
        }
        CheckApparel(world, pilot, edit);
        if (edit.GenderId is { } gender)
        {
            if (!edit.Full || gender is not (0 or 1))
            {
                throw new InvalidDataException("Invalid character gender for this appearance edit.");
            }
            pilot.GenderId = gender;
        }
        pilot.Appearance = edit.Appearance.ToArray();
        pilot.Portrait = edit.Portrait.ToArray();
        if (edit.Full)
        {
            pilot.PendingResculptCertificateId = null;
        }
        world.Commit();
        return pilot.GenderId;
    }

    internal static void Upgrade(WorldDbContext world)
    {
        if (
            !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldPilot')")
                .AsEnumerable()
                .Contains(nameof(Pilot.PendingResculptCertificateId))
        )
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldPilot ADD COLUMN PendingResculptCertificateId INTEGER");
        }
    }

    private EconomyTransaction Begin(long pilotId) =>
        (LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("The character world is unavailable.")).Economy.Begin(
            new(pilots: [pilotId])
        );

    private static Pilot OwnedPilot(WorldAction world, long accountId, long pilotId) =>
        world.Pilots.Find(pilotId) is { } pilot
        && pilot.AccountId == accountId
        && world.Set<SavedCharacterDeletion>().Find(pilotId)?.DeletedAt is null
            ? pilot
            : throw new InvalidDataException("Choose a character from your own account.");

    private static CharacterAppearanceState ReadState(Pilot pilot) =>
        pilot.PendingResculptCertificateId.HasValue ? CharacterAppearanceState.Resculpt : CharacterAppearanceState.CosmeticEdits;

    private void CheckApparel(WorldAction world, Pilot pilot, CharacterAppearanceEdit edit)
    {
        var required = edit
            .ModifierResources.Select(id => catalog.Find(CatalogData.Client.CharacterResources, id)?.TypeID)
            .OfType<long>()
            .ToHashSet();
        if (
            edit.BackgroundResource is { } background
            && catalog.Find(CatalogData.Client.CharacterPortraitresources, background)?.TypeID is { } backdrop
        )
        {
            required.Add(backdrop);
        }
        if (required.Count == 0)
        {
            return;
        }

        long dock = pilot.ActiveShip.DockedLocationId;
        foreach (var item in world.Filter<OwnedItem>(item => item.OwnerId == pilot.Id))
        {
            if (
                item.Quantity > 0
                && (
                    item.LocationId == dock && item.FlagId == (int)InventoryFlag.Hangar
                    || item.LocationId == pilot.Id && item.FlagId == (int)InventoryFlag.Wardrobe
                )
                && world.Set<SavedContractEscrow>().Find(item.Id) is null
            )
            {
                required.Remove(item.TypeId);
            }
        }
        if (required.Count > 0)
        {
            throw new CharacterApparelUnavailable(required.Min());
        }
    }

    private static bool Accessible(Pilot pilot, long location, int flag)
    {
        var ship = pilot.ActiveShip;
        return (InventoryFlag)flag switch
        {
            InventoryFlag.Hangar => ship.Position is null && location == ship.DockedLocationId,
            InventoryFlag.Cargo => ship.OwnerId == pilot.Id && location == ship.Id,
            _ => false,
        };
    }

    private static bool Same(byte[]? left, byte[]? right) =>
        left is null ? right is null : right is not null && left.AsSpan().SequenceEqual(right);
}
