using System.Net;
using Eden.Protocol.Gateway.ShipSkinData.Api;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class ShipSkinDataRequests
{
    private const string Api = "eve_public.cosmetic.ship.skin.thirdparty.api.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (type != Api + "GetRequest")
        {
            return null;
        }
        try
        {
            GetRequest.Parser.ParseFrom(payload);
            return new(HttpStatusCode.OK, new GetResponse());
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
