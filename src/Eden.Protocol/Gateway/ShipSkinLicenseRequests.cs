using System.Net;
using Eden.Gameplay.Docking;
using Eden.Protocol.Gateway.ShipSkinLicenses.Api;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

namespace Eden.Protocol.Gateway;

internal static class ShipSkinLicenseRequests
{
    private const string Api = "eve_public.cosmetic.ship.skin.thirdparty.license.api.";

    internal static GatewayReply? Read(
        string type,
        ByteString payload,
        AuthoritativeContext? context,
        long? authenticatedAccount,
        IPilotShipSkinLicenses? licenses
    )
    {
        if (type != Api + "GetOwnedRequest")
        {
            return null;
        }
        if (licenses is null)
        {
            return null;
        }
        if (authenticatedAccount is not long accountId || context?.Identity?.Character is not { } character)
        {
            return new(HttpStatusCode.Unauthorized);
        }
        long pilotId = character.Sequential;

        try
        {
            GetOwnedRequest.Parser.ParseFrom(payload);
            var owned = licenses.List(pilotId);
            var response = new GetOwnedResponse();
            response.Licenses.AddRange(
                owned.Select(license => new SkinLicense
                {
                    SkinId = license.SkinId,
                    Expires = license.Expires is long fileTime
                        ? Timestamp.FromDateTime(DateTime.FromFileTimeUtc(fileTime))
                        : new Timestamp(),
                    IsSingleUse = license.IsSingleUse,
                })
            );
            return new(HttpStatusCode.OK, response);
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
