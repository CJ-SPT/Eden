using System.Net;
using Eden.Protocol.Gateway.AchievementRewards.Api;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

namespace Eden.Protocol.Gateway;

internal static class AchievementRewardRequests
{
    private const string Api = "eve_public.achievement.reward.api.";
    private const string LegacyApi = "eve_public.achievement.api.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        try
        {
            switch (type)
            {
                case Api + "GetUnclaimedRequest":
                    _ = GetUnclaimedRequest.Parser.ParseFrom(payload);
                    return new(HttpStatusCode.OK, new GetUnclaimedResponse());
                case LegacyApi + "GetUnclaimedRewardsRequest":
                    _ = Empty.Parser.ParseFrom(payload);
                    return new(HttpStatusCode.OK, new Empty());
                default:
                    return null;
            }
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
