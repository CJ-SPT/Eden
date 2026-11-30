using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Characters;

public sealed record HomeStation(long Id, int TypeId, int SystemId, bool IsFallback = false);

public enum HomeStationError
{
    Wormhole = 1,
    AlreadyHome = 2,
    RemoteCooldown = 3,
    FactionWarfareEnemyStation = 4,
    InvalidCandidate = 5,
    Triglavian = 6,
}

public sealed record HomeStationCandidate(HomeStation Station, bool Current, bool School, IReadOnlyList<HomeStationError> Errors)
{
    public bool Remote => !Current && !School;
}

public sealed class HomeStationRemoteConfirmationException() : Exception("Confirm the remote home station change.");

public sealed class HomeStationValidationException(IReadOnlyList<HomeStationError> errors)
    : Exception("That station cannot be selected as your home.")
{
    public IReadOnlyList<HomeStationError> Errors { get; } = errors;
}

public enum HomeCloneTransferError
{
    Unhandled = 0,
    NotDocked = 1,
    NotCapsule = 2,
    AlreadyHome = 3,
}

public sealed class HomeCloneTransferValidationException(IReadOnlyList<HomeCloneTransferError> errors)
    : Exception("Self-destruct your clone only while docked in a capsule away from your home station.")
{
    public IReadOnlyList<HomeCloneTransferError> Errors { get; } = errors;
}

public sealed record HomeStationPayment(
    long Id,
    long PilotId,
    int StationId,
    long OperatorId,
    long AmountCents,
    long BalanceCents,
    long Time
);

public sealed record HomeCloneTransfer(DockedPilot Pilot, IReadOnlyList<InventoryChange> Changes);

public interface IPilotHomeStation
{
    HomeStation Read(long pilotId);
    IReadOnlyList<HomeStationCandidate> Candidates(long pilotId);
    long? NextRemoteChange(long pilotId);
    HomeStation Set(long pilotId, long stationId, bool allowRemote);
    HomeCloneTransfer SelfDestruct(long pilotId, long expectedShipId);
}

public interface IHomeStationMoveEvents
{
    void Publish(long pilotId);
}

public static class HomeStationRules
{
    // Retained for existing Clone Transfer journal entries. CCP removed the relocation fee in 19.01.
    public const long FirstJournalId = 10_000_000_000_000;
    public const int PochvenRegion = 10000070;
    public const int FirstWormholeSystem = 31000000;
    public const int LastWormholeSystem = 31999999;

    // Build 3662168 homestation.const uses timedelta(days=365).
    public const long RemoteChangeCooldownTicks = 365 * TimeSpan.TicksPerDay;

    // Build 3662168 localization 574525 specifies a pilot age under 30 days.
    public const long NewPilotRemoteResetTicks = 30 * TimeSpan.TicksPerDay;

    public static IReadOnlyList<HomeStationError> Errors(
        long stationId,
        long homeId,
        int systemId,
        int regionId,
        bool remoteCooldown = false,
        bool structure = false,
        bool factionWarfareEnemy = false
    )
    {
        List<HomeStationError> errors = [];
        if (stationId == homeId)
        {
            errors.Add(HomeStationError.AlreadyHome);
        }
        if (systemId is >= FirstWormholeSystem and <= LastWormholeSystem && (systemId != JumpCloneRules.TheraSystem || structure))
        {
            errors.Add(HomeStationError.Wormhole);
        }
        if (regionId == PochvenRegion)
        {
            errors.Add(HomeStationError.Triglavian);
        }
        if (remoteCooldown)
        {
            errors.Add(HomeStationError.RemoteCooldown);
        }
        if (factionWarfareEnemy)
        {
            errors.Add(HomeStationError.FactionWarfareEnemyStation);
        }
        return errors;
    }

    public static void CheckSelfDestruct(bool docked, bool capsule, bool atHome)
    {
        // Build 3662168 homestation.validation presents reasons in this order.
        List<HomeCloneTransferError> errors = [];
        if (docked && atHome)
        {
            errors.Add(HomeCloneTransferError.AlreadyHome);
        }
        if (!docked)
        {
            errors.Add(HomeCloneTransferError.NotDocked);
        }
        if (!capsule)
        {
            errors.Add(HomeCloneTransferError.NotCapsule);
        }
        if (errors.Count > 0)
        {
            throw new HomeCloneTransferValidationException(errors);
        }
    }
}

public sealed record NpcCorporationInfo(
    int Id,
    string Name,
    string Ticker,
    int? StationId,
    int? SystemId,
    long? FactionId,
    long? CeoId,
    double TaxRate,
    long Shares,
    long MemberLimit,
    string Url
);

public interface INpcCorporationDirectory
{
    NpcCorporationInfo Read(int id);
    IReadOnlyList<NpcCorporationInfo> Read(IReadOnlyList<int> ids);
}
