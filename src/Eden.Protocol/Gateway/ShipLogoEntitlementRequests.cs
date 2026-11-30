using System.Net;
using Eden.Protocol.Gateway.ShipLogoEntitlements;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class ShipLogoEntitlementRequests
{
    private const string Api = "eve_public.entitlement.character.";

    internal static GatewayReply? Read(string type, ByteString payload, AuthoritativeContext? context, long? authenticatedAccount)
    {
        if (type != Api + "GetAllRequest")
        {
            return null;
        }

        try
        {
            _ = GetAllRequest.Parser.ParseFrom(payload);
            return authenticatedAccount is > 0 && context?.Identity?.Character?.Sequential is > 0
                ? new(HttpStatusCode.OK, new GetAllResponse())
                : new(HttpStatusCode.Unauthorized);
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
