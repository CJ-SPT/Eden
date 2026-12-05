using System.Net;
using Eden.Protocol.Gateway.ShipSkinListing.Admin.Api;
using Eden.Protocol.Gateway.ShipSkinListing.Api;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class ShipSkinListingRequests
{
    private const string Api = "eve_public.cosmetic.market.skin.listing.api.";
    private const string AdminApi = "eve_public.cosmetic.market.skin.listing.api.admin.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (type is not (
            Api + "GetAllRequest"
            or Api + "GetAllOwnedRequest"
            or Api + "GetRequest"
            or Api + "CancelListingRequest"
            or Api + "InitiateCreateListingRequest"
            or Api + "InitiatePurchaseListingRequest"
            or AdminApi + "SetExpirationRequest"
        ))
        {
            return null;
        }

        try
        {
            return type switch
            {
                Api + "GetAllRequest" => new(HttpStatusCode.OK, new GetAllResponse()),
                Api + "GetAllOwnedRequest" => new(HttpStatusCode.OK, new GetAllOwnedResponse()),
                Api + "GetRequest" => new(HttpStatusCode.OK, new GetResponse()),
                Api + "CancelListingRequest" => new(HttpStatusCode.OK, new CancelListingResponse()),
                Api + "InitiateCreateListingRequest" => new(HttpStatusCode.OK, new InitiateCreateListingResponse()),
                Api + "InitiatePurchaseListingRequest" => new(HttpStatusCode.OK, new InitiatePurchaseListingResponse()),
                AdminApi + "SetExpirationRequest" => new(HttpStatusCode.OK, new SetExpirationResponse()),
                _ => null,
            };
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
