using System.Net;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

namespace Eden.Protocol.Gateway;

internal static class EmptyLoginReadRequests
{
    private static readonly HashSet<string> EmptyReads = new(StringComparer.Ordinal)
    {
        "eve_public.campaign.api.GetAllRequest",
        "eve_public.dailygoal.api.GetAllWithRewardsRequest",
        "eve_public.payment.schedule.api.GetActiveByTypeRequest",
        "eve_public.payment.schedule.api.GetRequest",
    };

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (!EmptyReads.Contains(type))
        {
            return null;
        }

        try
        {
            _ = Empty.Parser.ParseFrom(payload);
            return new(HttpStatusCode.OK, new Empty());
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
