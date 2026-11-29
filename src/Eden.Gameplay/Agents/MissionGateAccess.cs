using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Agents;

public sealed record MissionGateKey(int TypeId, int Quantity = 1, bool Consume = false, int FleetUnlockSeconds = 0);

public sealed record MissionGateAccess(
    InventoryTypeList? AllowedShips,
    IReadOnlySet<long> AllowedRaces,
    InventoryTypeList? ForbiddenEquipment,
    MissionGateKey? Key
)
{
    public static MissionGateAccess Default { get; } = new(null, new HashSet<long>(), null, null);

    internal bool UsesDefaultShipRestrictions => AllowedShips is null && AllowedRaces.Count == 0;
}

public sealed record MissionGateActivation(IReadOnlyList<InventoryChange> Items);

public sealed class MissionGateLockException : Exception
{
    private MissionGateLockException(string message, MissionGateKey? key)
        : base(message) => Key = key;

    public MissionGateKey? Key { get; }

    public static InvalidDataException MissingKey(MissionGateKey key, string name) =>
        Denial($"This gate requires {key.Quantity} x {name} in your ship's cargo hold.", key);

    public static InvalidDataException BlockedByEnemies() =>
        Denial("Destroy the required enemies in this room before activating the gate.", null);

    // Preserve the invalid-action contract while carrying structured details to the gate handler.
    private static InvalidDataException Denial(string message, MissionGateKey? key) =>
        new(message, new MissionGateLockException(message, key));
}

public enum MissionGateShipDenial
{
    ExplicitRestriction,
    DefaultBlacklist,
    InterferingModule,
}

public sealed class MissionGateShipException : Exception
{
    private MissionGateShipException(string message, MissionGateShipDenial reason, int? moduleTypeId = null)
        : base(message)
    {
        Reason = reason;
        ModuleTypeId = moduleTypeId;
    }

    public MissionGateShipDenial Reason { get; }
    public int? ModuleTypeId { get; }

    internal static InvalidDataException Hull(string message, bool blacklisted) =>
        new(
            message,
            new MissionGateShipException(
                message,
                blacklisted ? MissionGateShipDenial.DefaultBlacklist : MissionGateShipDenial.ExplicitRestriction
            )
        );

    internal static InvalidDataException InterferingModule(int typeId)
    {
        const string message = "Remove the prohibited fitted equipment before activating this acceleration gate.";
        return new(message, new MissionGateShipException(message, MissionGateShipDenial.InterferingModule, typeId));
    }
}

public static class MissionGateAccessRules
{
    private const int DowntimeHourUtc = 11;

    public static DateTimeOffset NextDowntime(DateTimeOffset now)
    {
        var next = new DateTimeOffset(now.UtcDateTime.Date.AddHours(DowntimeHourUtc), TimeSpan.Zero);
        return now >= next ? next.AddDays(1) : next;
    }

    public static void ValidateShip(MissionGateAccess access, InventoryItem ship, int raceId, IReadOnlyList<InventoryItem> fitted)
    {
        if (!AllowsShip(access, ship.TypeId, ship.GroupId, ship.CategoryId, raceId))
        {
            throw MissionGateShipException.Hull(
                "This ship is not permitted through this acceleration gate.",
                access.UsesDefaultShipRestrictions
            );
        }
        if (access.ForbiddenEquipment is { } forbidden && fitted.Where(forbidden.Contains).MinBy(item => item.Id) is { } item)
        {
            throw MissionGateShipException.InterferingModule(item.TypeId);
        }
    }

    public static bool AllowsShip(MissionGateAccess access, int typeId, int groupId, int categoryId, int raceId) =>
        (access.AllowedShips is null || access.AllowedShips.Contains(typeId, groupId, categoryId))
        && (access.AllowedRaces.Count == 0 || raceId == 0 || access.AllowedRaces.Contains(raceId))
        && (!access.UsesDefaultShipRestrictions || !MissionGateRules.DefaultRestricted(groupId));

    public static bool RequiresKey(MissionGateKey? key, bool unlocked)
    {
        if (key is null)
        {
            return false;
        }
        if (key.TypeId <= 0 || key.Quantity <= 0 || key.FleetUnlockSeconds < 0 || key.Consume && key.FleetUnlockSeconds > 0)
        {
            throw new InvalidDataException("Invalid mission acceleration gate key requirement.");
        }
        return !key.Consume || !unlocked;
    }
}
