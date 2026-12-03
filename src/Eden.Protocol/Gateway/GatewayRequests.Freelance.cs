using System.Net;
using System.Security.Cryptography;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

public sealed partial class GatewayRequests
{
    private const string FreelanceCreate = "eve_public.freelance.project.api.CreateRequest";
    private const int FreelanceCreateReceiptCapacity = 512;

    // The pinned client retries the same draft up to three times with new correlation IDs and a ten-second timeout.
    private static readonly TimeSpan s_freelanceCreateReplayWindow = TimeSpan.FromSeconds(30);
    private readonly Lock _freelanceCreateGate = new();
    private readonly OrderedDictionary<FreelanceCreateKey, FreelanceCreateReceipt> _freelanceCreateReceipts = [];

    private readonly record struct FreelanceCreateKey(long AccountId, long PilotId, Guid Application, string PayloadHash);

    private sealed record FreelanceCreateReceipt(long Time, GatewayReply Reply);

    private GatewayReply? ReadFreelance(Request request, string type, ByteString payload, long? authenticatedAccount)
    {
        var context = request.AuthoritativeContext;
        long pilot = context?.Identity?.Character?.Sequential ?? 0;
        if (
            type != FreelanceCreate
            || freelance is null
            || authenticatedAccount is not long account
            || account <= 0
            || pilot <= 0
            || request.ApplicationInstanceUuid.Length != 16
        )
        {
            return FreelanceProjectRequests.Read(type, payload, context, authenticatedAccount, freelance, clock);
        }

        var key = new FreelanceCreateKey(
            account,
            pilot,
            new Guid(request.ApplicationInstanceUuid.Span),
            Convert.ToHexString(SHA256.HashData(payload.Span))
        );
        lock (_freelanceCreateGate)
        {
            long time = clock.GetTimestamp();
            while (
                _freelanceCreateReceipts.Count > 0
                && clock.GetElapsedTime(_freelanceCreateReceipts.GetAt(0).Value.Time, time) >= s_freelanceCreateReplayWindow
            )
            {
                _freelanceCreateReceipts.RemoveAt(0);
            }
            if (_freelanceCreateReceipts.TryGetValue(key, out var receipt))
            {
                return receipt.Reply;
            }

            var reply = FreelanceProjectRequests.Read(type, payload, context, account, freelance, clock);
            if (reply is { Status: HttpStatusCode.OK, Payload: Freelance.CreateResponse { Created: not null } })
            {
                if (_freelanceCreateReceipts.Count == FreelanceCreateReceiptCapacity)
                {
                    _freelanceCreateReceipts.RemoveAt(0);
                }
                _freelanceCreateReceipts.Add(key, new(clock.GetTimestamp(), reply with { Notifications = null }));
            }
            return reply;
        }
    }
}
