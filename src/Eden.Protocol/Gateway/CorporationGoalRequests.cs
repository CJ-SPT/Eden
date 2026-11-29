using System.Net;
using Eden.Protocol.Gateway.CorporationGoals;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class CorporationGoalRequests
{
    private const string Api = "eve_public.corporationgoal.api.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (type != Api + "GetMineWithRewardsRequest")
        {
            return null;
        }

        try
        {
            _ = GetMineWithRewardsRequest.Parser.ParseFrom(payload);
            return new(HttpStatusCode.OK, new GetMineWithRewardsResponse());
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
