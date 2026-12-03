using Eden.Gameplay.Contracts;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Contracts;

[Injectable(InjectionType.Scoped)]
internal sealed class ContractHandler(IPilotContracts contracts, IPilotWalletReader wallet) : ISelectedPilotCallHandler
{
    private long? _pilot;
    private long _cursor;
    private long _revision;
    private bool _more;
    private readonly HashSet<long> _assignedFetched = [];
    public bool IsMonitoring => _pilot.HasValue;

    public void Enter(PilotCallContext context)
    {
        if (_pilot == context.Pilot.PilotId)
        {
            return;
        }
        _revision = contracts.Revision;
        _cursor = contracts.Observe(context.Pilot.PilotId);
        _pilot = context.Pilot.PilotId;
        _more = false;
        _assignedFetched.Clear();
    }

    public void Reset()
    {
        _pilot = null;
        _more = false;
        _assignedFetched.Clear();
    }

    public void Advance(PilotCallContext context)
    {
        if (!context.Selected)
        {
            Reset();
            return;
        }
        Enter(context);
        long revision = contracts.Revision;
        if (!_more && _revision == revision)
        {
            return;
        }
        var changes = contracts.Changes(context.Pilot.PilotId, _cursor);
        _cursor = changes.Cursor;
        _more = changes.More;
        _revision = revision;
        if (changes.Items.Any(c => c.BalanceCents is not null))
        {
            // Another transaction may have updated this wallet after the queued
            // contract event. Publish its current balance once, never an old snapshot.
            context.Notifications.Add(
                new AccountBalanceChanged(context.Pilot.PilotId, ContractWire.Isk(wallet.Balance(context.Pilot.PilotId)))
            );
        }
        foreach (var change in changes.Items)
        {
            if (change.Kind == ContractChangeKind.Assigned && _assignedFetched.Remove(change.ContractId))
            {
                continue;
            }
            foreach (var item in change.Inventory)
            {
                InventoryChangesWire.NotifyItemChange(context, item);
            }
            context.Notifications.Add(new ContractEvent(change.ContractId, change.Kind));
            if (change.Kind == ContractChangeKind.Accepted)
            {
                context.Notifications.Add(new ContractEvent(change.ContractId, ContractChangeKind.Completed));
            }
        }
    }

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "contractProxy"
            || method
                is not (
                    "CreateContract"
                    or "GetContract"
                    or "AcceptContract"
                    or "CompleteContract"
                    or "DeleteContract"
                    or "DeleteMultipleContracts"
                    or "DeleteNotification"
                    or "GetLoginInfo"
                    or "GetMyContractEscrow"
                    or "CollectMyPageInfo"
                    or "NumOutstandingContracts"
                    or "GetContractListForOwner"
                    or "GetMyExpiredContractList"
                    or "GetMyCurrentContractList"
                    or "GetMyBids"
                    or "GetCourierContractFromItemID"
                    or "PlaceBid"
                    or "FinishAuction"
                    or "DeleteContractNotification"
                    or "GM_ExpireContract"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            Enter(context);
            if (
                keywords is { Count: > 0 }
                && keywords.Keys.Any(k =>
                    method switch
                    {
                        "CreateContract" => k != "confirm",
                        "GetContractListForOwner" => k is not ("num" or "startContractID"),
                        _ => true,
                    }
                )
            )
            {
                throw new InvalidDataException("Unexpected contract arguments.");
            }
            long pilot = context.Pilot.PilotId;
            switch (method, args)
            {
                case ("CreateContract", [var draft]):
                    // Build 3662168 ContractsSvc.CreateContract always forwards its
                    // default confirm=None; only explicit confirmation values are flags.
                    if (keywords?.TryGetValue("confirm", out var confirm) == true && confirm is not null)
                    {
                        ContractRequestWire.Flag(confirm);
                    }
                    // ShowCreatedContracts consumes all IDs for bulk fitted-ship
                    // sales, and still expects a list for a single contract.
                    var request = ContractRequestWire.Draft(draft);
                    return new BlueList<long>(
                        request.MultiContract ? contracts.CreateBatch(pilot, request) : [contracts.Create(pilot, request)]
                    );
                case ("GetContract", [long id]):
                    var details = contracts.Details(pilot, id);
                    return new ContractDetailsReply(details, details.ShowCourierManifest);
                case ("AcceptContract", [long id, var corporation]):
                    return new ContractRow(contracts.Accept(pilot, id, ContractRequestWire.Flag(corporation)));
                case ("CompleteContract", [long id, (long)ContractStatus.Rejected]):
                    contracts.Reject(pilot, id);
                    return true;
                case ("DeleteContract", [long id]):
                    contracts.Delete(pilot, id);
                    return true;
                case ("GM_ExpireContract", [long id]) when id > 0:
                    return (context.Roles & (long)PilotRole.GameMasterLow) != 0 && contracts.ExpireOutstanding(id);
                case ("DeleteMultipleContracts", [List<object?> ids]) when ids.Count <= ContractRules.MaximumDeletionBatch:
                    return new ContractDeletionReply(contracts.DeleteMany(pilot, ids.Select(ContractRequestWire.Id).ToArray()));
                case ("CompleteContract", [long id, (long)ContractStatus.Finished]):
                    contracts.Complete(pilot, id);
                    return true;
                case ("CompleteContract", [long id, (long)ContractStatus.Failed]):
                    contracts.Fail(pilot, id);
                    return true;
                case ("GetCourierContractFromItemID", [long id]):
                    return contracts.Package(pilot, id) is { } package ? new CourierPackageReply(package) : PilotCallResult.None;
                case ("DeleteNotification", [long id, var corporation]):
                    contracts.Dismiss(pilot, id, ContractRequestWire.Flag(corporation));
                    return PilotCallResult.None;
                case ("GetLoginInfo", []):
                    var page = contracts.Page(pilot);
                    _assignedFetched.UnionWith(page.Assigned.Select(c => c.Id));
                    return new ContractLoginReply(page);
                case ("GetMyContractEscrow", []):
                    var escrow = contracts.Escrow(pilot);
                    return new EscrowInfo(ContractWire.Isk(escrow.IskCents), escrow.ItemsValue);
                case ("CollectMyPageInfo", []):
                    return new ContractPageReply(contracts.Page(pilot));
                case ("NumOutstandingContracts", []):
                    return new ContractLimitsReply(contracts.Page(pilot));
                case ("GetContractListForOwner", [long owner, var status, var type, var issuedTo]):
                    return new ContractListReply(
                        contracts.List(
                            pilot,
                            new(
                                owner,
                                status is null ? null : ContractRequestWire.Number(status),
                                type is null ? 0 : ContractRequestWire.Number(type),
                                issuedTo is null ? null : ContractRequestWire.Flag(issuedTo),
                                keywords?.GetValueOrDefault("num") is { } num
                                    ? ContractRequestWire.Number(num)
                                    : ContractSearchRules.PageSize,
                                keywords?.GetValueOrDefault("startContractID") is { } before ? ContractRequestWire.Id(before) : null
                            )
                        )
                    );
                case ("GetMyExpiredContractList", [var corporation]):
                    return new ContractListReply(
                        contracts.List(
                            pilot,
                            new(
                                pilot,
                                (int)ContractStatus.RequiresAttention,
                                0,
                                false,
                                ContractAssetRules.MaximumSelection,
                                null,
                                ContractRequestWire.Flag(corporation)
                            )
                        )
                    );
                case ("GetMyCurrentContractList", [var accepted, var corporation]):
                    bool forCorp = ContractRequestWire.Flag(corporation);
                    bool isAccepted = ContractRequestWire.Flag(accepted);
                    return new ContractListReply(
                        contracts.List(
                            pilot,
                            new(
                                pilot,
                                (int)ContractStatus.InProgress,
                                (int)ContractType.Courier,
                                isAccepted,
                                ContractAssetRules.MaximumSelection,
                                null,
                                forCorp
                            )
                        )
                    );
                case ("GetMyBids", [var corporation]):
                    return new ContractListReply(contracts.Bids(pilot, ContractRequestWire.Flag(corporation)));
                case ("PlaceBid", [long id, var amount, var corporation]):
                    contracts.Bid(pilot, id, ContractRequestWire.Amount(amount), ContractRequestWire.Flag(corporation));
                    return true;
                case ("FinishAuction", [long id, var issuer]):
                    contracts.FinishAuction(pilot, id, ContractRequestWire.Flag(issuer));
                    return true;
                case ("DeleteContractNotification", [long id, var corporation]):
                    contracts.ForgetAuction(pilot, id, ContractRequestWire.Flag(corporation));
                    return PilotCallResult.None;
                default:
                    return new PilotCallResult.Failure("Invalid contract request.");
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message, ShowInformationDialog: true);
        }
        catch (OverflowException)
        {
            return new PilotCallResult.Failure("This contract amount or identifier is too large.", ShowInformationDialog: true);
        }
    }
}

internal sealed record ContractEvent(long ContractId, ContractChangeKind Kind)
    : PilotNotification(
        Kind switch
        {
            ContractChangeKind.Created => "OnContractCreated",
            ContractChangeKind.Assigned => "OnContractAssigned",
            ContractChangeKind.Accepted => "OnContractAccepted",
            ContractChangeKind.Rejected => "OnContractRejected",
            ContractChangeKind.Reclaimed => "OnContractEscrowChanged",
            ContractChangeKind.Completed => "OnContractCompleted",
            ContractChangeKind.CourierAccepted => "OnContractAccepted",
            ContractChangeKind.Failed => "OnContractFailed",
            ContractChangeKind.AuctionBid => "OnContractEscrowChanged",
            ContractChangeKind.AuctionOutbid => "OnContractOutbid",
            ContractChangeKind.AuctionBuyout => "OnContractBuyout",
            _ => throw new InvalidDataException("Unknown contract change."),
        }
    )
{
    public override object?[] Arguments =>
        Kind is ContractChangeKind.Created or ContractChangeKind.Reclaimed or ContractChangeKind.AuctionBid ? [] : [ContractId];
}
