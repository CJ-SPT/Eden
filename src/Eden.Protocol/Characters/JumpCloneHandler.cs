using Eden.Gameplay.Characters;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;

namespace Eden.Protocol.Characters;

[Injectable]
internal sealed class JumpCloneHandler(
    IPilotJumpClones clones,
    DeferredRefitPrimes refits,
    PilotBrain brain,
    ImplantHandler implants,
    BoosterHandler boosters,
    IPilotShipClones shipClones,
    ShipCloneSignal signal
) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "jumpCloneSvc"
            || method
                is not (
                    "GetCloneState"
                    or "GetStationCloneState"
                    or "GetPriceForClone"
                    or "ValidateInstallJumpClone"
                    or "InstallCloneInStation"
                    or "InstallCloneInStructure"
                    or "GetNumClonesInPilotsStructure"
                    or "SetJumpCloneName"
                    or "DestroyInstalledClone"
                    or "CloneJump"
                    or "ResetLastCloneJumpTime"
                    or "GetShipCloneState"
                    or "OfferShipCloneInstallation"
                    or "AcceptShipCloneInstallation"
                    or "CancelShipCloneInstallation"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (method == "ResetLastCloneJumpTime" && (context.Roles & (long)PilotRole.QualityAssurance) == 0)
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected jump clone arguments.");
            }
            long pilot = context.Pilot.PilotId;
            switch (method, args)
            {
                case ("GetCloneState", []):
                    return new JumpCloneState(clones.Read(pilot));
                case ("GetStationCloneState", []):
                    return new JumpCloneRows(clones.ReadStationClones(pilot));
                case ("GetNumClonesInPilotsStructure", []):
                    return context.ControlledStructureId is long controlled
                        ? clones.StructureCloneCount(pilot, controlled)
                        : PilotCallResult.None;
                case ("GetPriceForClone", []):
                    long cents = context.Pilot.Position is null ? clones.Price(pilot) : shipClones.OfferPrice(pilot);
                    return (double)cents / MarketDefinitions.CentsPerIsk;
                case ("ValidateInstallJumpClone", []):
                    return context.Pilot.Position is not null || context.ControlledStructureId is not null
                        ? new JumpCloneInstallValidation(null)
                        : new JumpCloneInstallValidation(clones.CheckInstallation(pilot));
                case ("InstallCloneInStation" or "InstallCloneInStructure", []):
                    bool inStructure = method == "InstallCloneInStructure";
                    if (
                        context.Pilot.Position is not null
                        || context.Pilot.InStructure != inStructure
                        || context.ControlledStructureId is not null
                    )
                    {
                        throw new InvalidDataException("Dock at the clone installation facility first.");
                    }
                    var installed = inStructure ? clones.InstallInStructure(pilot) : clones.Install(pilot);
                    Changed(context, installed.StationId);
                    Balance(context, installed.BalanceCents);
                    return PilotCallResult.None;
                case ("SetJumpCloneName", [long id, string or byte[]]):
                    if (clones.Rename(pilot, id, BlueRead.Text(args[1])) is long station)
                    {
                        Changed(context, station);
                    }
                    else
                    {
                        context.Notifications.Add(new JumpCloneCacheInvalidated());
                    }
                    return PilotCallResult.None;
                case ("DestroyInstalledClone", [long id]):
                    var removed = clones.Destroy(pilot, id);
                    if (removed.VatHostId is long host)
                    {
                        signal.Send(removed.PilotId, new JumpCloneCacheInvalidated());
                        signal.Send(host, new ShipCloneCacheInvalidated(removed.LocationId, removed.PilotId));
                    }
                    else
                    {
                        Changed(context, removed.LocationId);
                    }
                    return PilotCallResult.None;
                case ("ResetLastCloneJumpTime", []):
                    clones.ResetCooldown(pilot);
                    context.Notifications.Add(new JumpCloneCacheInvalidated());
                    return PilotCallResult.None;
                case ("GetShipCloneState", []):
                    return new CompatibilityRowset(
                        ["jumpCloneID", "ownerID", "locationID"],
                        shipClones.ShipClones(pilot, context.Pilot.ShipId).Select(clone => new ShipCloneRow(clone)).ToArray()
                    );
                case ("OfferShipCloneInstallation", [long target]):
                    var offer = shipClones.Offer(pilot, context.Pilot.ShipId, target);
                    signal.Send(target, new ShipCloneOfferChanged("OnShipJumpCloneInstallationOffered", offer));
                    return PilotCallResult.None;
                case ("AcceptShipCloneInstallation", []):
                    var installedInShip = shipClones.Accept(pilot, context.Pilot.ShipId);
                    NotifyOffer(installedInShip.Offer, "OnShipJumpCloneInstallationDone");
                    signal.Send(installedInShip.Offer.HostId, new ShipCloneCacheInvalidated(installedInShip.Offer.ShipId, pilot));
                    context.Notifications.Add(new JumpCloneCacheInvalidated());
                    Balance(context, installedInShip.BalanceCents);
                    return PilotCallResult.None;
                case ("CancelShipCloneInstallation", []):
                    if (shipClones.Cancel(pilot) is { } canceled)
                    {
                        NotifyOffer(canceled, "OnShipJumpCloneInstallationCanceled");
                    }
                    return PilotCallResult.None;
                case ("CloneJump", [long location, long id, var price, var confirmed]) when location > 0:
                    if (context.ControlledStructureId is not null)
                    {
                        throw new InvalidDataException("Release structure control before clone jumping.");
                    }
                    bool accepted = confirmed switch
                    {
                        bool flag => flag,
                        0L => false,
                        1L => true,
                        _ => throw new InvalidDataException("Invalid clone jump confirmation."),
                    };
                    long quote = QuoteCents(price);
                    var destinationBody = clones.Read(pilot).Clones.FirstOrDefault(body => body.Id == id && body.LocationId == location);
                    bool mobile = destinationBody?.ShipId is not null;
                    if (mobile && !accepted)
                    {
                        return new PilotCallResult.NamedFailure("JumpCheckIntoShip", new ShipCloneConfirmation(location));
                    }
                    if (
                        destinationBody is { ShipId: null }
                        && location >= StructureRules.FirstStructureId
                        && location != context.Pilot.DockedLocationId
                        && !accepted
                    )
                    {
                        return new PilotCallResult.NamedFailure("JumpCheckIntoStructure", new StructureCloneConfirmation(location));
                    }
                    JumpCloneTransfer transfer;
                    if (mobile)
                    {
                        var arrival = shipClones.JumpToShip(pilot, context.Pilot.ShipId, location, id, quote);
                        transfer = arrival.Transfer;
                        signal.Send(arrival.HostId, new ShipCloneCacheInvalidated(location, pilot));
                    }
                    else
                    {
                        transfer = clones.Jump(pilot, context.Pilot.ShipId, location, id, quote);
                    }
                    refits.Clear();
                    context.ChangeShip(transfer.Pilot);
                    if (mobile)
                    {
                        context.Flight.Snapshot();
                    }
                    implants.Refresh(context);
                    boosters.ObserveCloneChange(context);
                    foreach (var change in transfer.Changes)
                    {
                        InventoryChangesWire.NotifyItemChange(context, change);
                    }
                    context.Notifications.Add(new ServerBrainUpdated(brain.Update(pilot, transfer.Pilot.ShipId)));
                    Changed(context, transfer.SourceStationId);
                    if (!mobile && transfer.Pilot.DockedLocationId != transfer.SourceStationId)
                    {
                        context.Notifications.Add(new StationJumpCloneCacheInvalidated(transfer.Pilot.DockedLocationId, pilot));
                    }
                    Balance(context, transfer.BalanceCents);
                    return PilotCallResult.None;
                default:
                    throw new InvalidDataException("Invalid jump clone request.");
            }
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static long QuoteCents(object? value)
    {
        double quote = BlueRead.Number(value);
        long cents = checked((long)Math.Round(quote * MarketDefinitions.CentsPerIsk));
        if (cents < 0 || quote != (double)cents / MarketDefinitions.CentsPerIsk)
        {
            throw new InvalidDataException("Invalid clone jump quote.");
        }
        return cents;
    }

    private void NotifyOffer(ShipCloneOffer offer, string name)
    {
        var notice = new ShipCloneOfferChanged(name, offer);
        signal.Send(offer.HostId, notice);
        signal.Send(offer.PilotId, notice);
    }

    private static void Balance(PilotCallContext context, long cents) =>
        context.Notifications.Add(new AccountBalanceChanged(context.Pilot.PilotId, (double)cents / MarketDefinitions.CentsPerIsk));

    private static void Changed(PilotCallContext context, long location)
    {
        context.Notifications.Add(new JumpCloneCacheInvalidated());
        context.Notifications.Add(new StationJumpCloneCacheInvalidated(location, context.Pilot.PilotId));
    }
}

internal sealed record JumpCloneState(JumpCloneSnapshot Snapshot) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["clones"] = new JumpCloneRows(Snapshot.Clones),
                ["implants"] = new CompatibilityRowset(
                    ["jumpCloneID", "typeID"],
                    Snapshot.Implants.Select(i => new JumpCloneImplantRow(i)).ToArray()
                ),
                ["timeLastJump"] = Snapshot.LastJump,
            }
        );
}

internal sealed record JumpCloneRows(IReadOnlyList<JumpClone> Clones) : BlueModel
{
    public override object ToBlue() =>
        new CompatibilityRowset(
            ["jumpCloneID", "locationID", "cloneName"],
            Clones.Select(clone => new JumpCloneRow(clone)).ToArray()
        ).ToBlue();
}

internal sealed record JumpCloneImplantRow(InstalledImplant Implant) : BlueModel
{
    public override object ToBlue() => new object?[] { Implant.CloneId, Implant.Profile.TypeId };
}

internal sealed record JumpCloneRow(JumpClone Body) : BlueModel
{
    public override object ToBlue() => new object?[] { Body.Id, Body.LocationId, new BlueUnicode(Body.Name) };
}

internal sealed record ShipCloneRow(ShipClone Body) : BlueModel
{
    public override object ToBlue() => new object?[] { Body.Id, Body.PilotId, Body.ShipId };
}

internal sealed record ShipCloneConfirmation(long ShipId) : BlueModel
{
    public override object ToBlue() => new Dictionary<string, object?> { ["shipID"] = ShipId };
}

internal sealed record StructureCloneConfirmation(long StructureId) : BlueModel
{
    public override object ToBlue() => new Dictionary<string, object?> { ["structureID"] = StructureId };
}

internal sealed record JumpCloneInstallValidation(JumpCloneInstallCheck? Check) : BlueModel
{
    public override object ToBlue()
    {
        if (Check is null)
        {
            return new List<object?> { "UI/CharacterSheet/CharacterSheetWindow/JumpCloneScroll/JumpNotDockedError" };
        }
        List<object?> labels = [];
        if (Check.Facility == JumpCloneFacilityStatus.NoCloneBay)
        {
            labels.Add("UI/Medical/Errors/JumpCloneValidationNoCloneBay");
        }
        else if (Check.Facility == JumpCloneFacilityStatus.Unavailable)
        {
            labels.Add("UI/Medical/Errors/UnknownValidationError");
        }
        if (Check.Capacity == 0)
        {
            labels.Add("UI/Messages/2182/JumpCharStoringMaxClonesNoneBody");
        }
        else if (Check.Count >= Check.Capacity)
        {
            labels.Add(
                new object?[]
                {
                    "UI/Messages/1016/JumpCharStoringMaxClonesBody",
                    new Dictionary<string, object?> { ["have"] = Check.Count, ["max"] = Check.Capacity },
                }
            );
        }
        return labels;
    }
}

internal sealed record JumpCloneCacheInvalidated() : PilotNotification("OnJumpCloneCacheInvalidated")
{
    public override object?[] Arguments => [];
}

internal sealed record StationJumpCloneCacheInvalidated(long StationId, long PilotId)
    : PilotNotification("OnStationJumpCloneCacheInvalidated")
{
    public override object?[] Arguments => [StationId, PilotId];
}
