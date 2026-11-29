using System.Net;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

namespace Eden.Protocol.Gateway;

internal static class AchievementRewardRequests
{
    private const string Api = "eve_public.achievement.api.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (type != Api + "GetUnclaimedRewardsRequest")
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
