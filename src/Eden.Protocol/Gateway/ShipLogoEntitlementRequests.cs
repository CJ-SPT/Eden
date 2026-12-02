using System.Net;
using Eden.Gameplay.Market;
using Eden.Protocol.Gateway.ShipLogoEntitlements;
using Google.Protobuf;
using AllianceLogo = Eden.Protocol.Gateway.ShipLogoEntitlements.Alliance;
using CorporationLogo = Eden.Protocol.Gateway.ShipLogoEntitlements.Corporation;

namespace Eden.Protocol.Gateway;

internal static class ShipLogoEntitlementRequests
{
    private const string Api = "eve_public.entitlement.character.";

    internal static GatewayReply? Read(
        string type,
        ByteString payload,
        AuthoritativeContext? context,
        long? authenticatedAccount,
        IShipEmblemLicenses? licenses
    )
    {
        if (type != Api + "GetAllRequest")
        {
            return null;
        }

        try
        {
            _ = GetAllRequest.Parser.ParseFrom(payload);
            long pilot = context?.Identity?.Character?.Sequential ?? 0;
            if (authenticatedAccount is not (> 0 and long account) || pilot <= 0 || licenses?.ReadOwned(account, pilot) is not { } owned)
            {
                return new(HttpStatusCode.Unauthorized);
            }
            var response = new GetAllResponse();
            response.Entitlements.Add(owned.Select(license => Entitlement(pilot, license)));
            return new(HttpStatusCode.OK, response);
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }

    internal static IMessage Granted(long pilotId, ShipEmblemLicense license)
    {
        var entitlement = Entitlement(pilotId, license);
        return entitlement.CorporationLogo is { } corporation
            ? new CorporationLogo.GrantedNotice { Entitlement = corporation }
            : new AllianceLogo.GrantedNotice { Entitlement = entitlement.AllianceLogo };
    }

    private static GetAllResponse.Types.Entitlement Entitlement(long pilotId, ShipEmblemLicense license)
    {
        var character = new PublicCharacter.Identifier { Sequential = checked((ulong)pilotId) };
        var ship = new ShipTypes.Identifier { Sequential = checked((uint)license.HullTypeId) };
        return license.Kind == ShipEmblemKind.Corporation
            ? new()
            {
                CorporationLogo = new() { Character = character, ShipType = ship },
            }
            : new()
            {
                AllianceLogo = new() { Character = character, ShipType = ship },
            };
    }
}
