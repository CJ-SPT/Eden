using System.Net;
using Eden.Protocol.Gateway.AchievementScore;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class AchievementScoreRequests
{
    private const string Api = "eve_public.achievement.showcase.api.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (type != Api + "GetCharacterScoreRequest")
        {
            return null;
        }

        try
        {
            var request = GetCharacterScoreRequest.Parser.ParseFrom(payload);
            return request.Character is { Sequential: > 0 } ? new(HttpStatusCode.NotFound) : new(HttpStatusCode.BadRequest);
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
