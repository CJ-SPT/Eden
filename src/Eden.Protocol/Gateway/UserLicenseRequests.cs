using System.Net;
using Eden.Gameplay.Docking;
using Eden.Protocol.Gateway.UserLicenses.Api;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

namespace Eden.Protocol.Gateway;

internal static class UserLicenseRequests
{
    private const string Api = "eve_public.user.license.api.";
    private const string OmegaLicense = "eve_clonestate_omega";

    // The Windows client's datetime.fromtimestamp reads expiry_date before comparing it to now.
    // Keep the permanent-grade presentation date within the platform's year-3000 boundary.
    private static readonly DateTime s_omegaPresentationExpiry = new(2999, 12, 31, 0, 0, 0, DateTimeKind.Utc);

    internal static GatewayReply? Read(string type, ByteString payload, long? authenticatedAccount, IPilotLookup pilots)
    {
        if (type != Api + "GetRequest")
        {
            return null;
        }
        if (authenticatedAccount is not long accountId || pilots.FindAccount(accountId) is not { } account)
        {
            return new(HttpStatusCode.Unauthorized);
        }

        try
        {
            var request = GetRequest.Parser.ParseFrom(payload);
            if (request.License?.LicenseType is not { Length: > 0 } licenseType)
            {
                return new(HttpStatusCode.BadRequest);
            }
            if (licenseType != OmegaLicense || account.CloneGrade != AccountCloneGrade.Omega)
            {
                return new(HttpStatusCode.NotFound);
            }

            return new(
                HttpStatusCode.OK,
                new GetResponse
                {
                    License = new()
                    {
                        ExpiryDate = Timestamp.FromDateTime(s_omegaPresentationExpiry),
                        LastModified = Timestamp.FromDateTime(DateTime.UnixEpoch),
                    },
                }
            );
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
