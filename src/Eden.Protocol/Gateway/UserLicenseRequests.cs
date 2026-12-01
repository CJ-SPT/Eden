using System.Net;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Protocol.Gateway.UserLicenses.Api;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

namespace Eden.Protocol.Gateway;

public sealed class UserLicenseNoticeCursor
{
    internal long AccountId { get; set; }
    internal AccountEntitlementState? Previous { get; set; }
}

internal static class UserLicenseRequests
{
    private const string Api = "eve_public.user.license.api.";
    private const string OmegaLicense = "eve_clonestate_omega";

    // The Windows client's datetime.fromtimestamp reads expiry_date before comparing it to now.
    // Keep the permanent-grade presentation date within the platform's year-3000 boundary.
    private static readonly DateTime s_omegaPresentationExpiry = new(2999, 12, 31, 0, 0, 0, DateTimeKind.Utc);

    internal static GatewayReply? Read(
        string type,
        ByteString payload,
        long? authenticatedAccount,
        IPilotLookup pilots,
        IAccountEntitlements? entitlements
    )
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
            if (licenseType != OmegaLicense)
            {
                return new(HttpStatusCode.NotFound);
            }
            var state = entitlements?.Read(accountId);
            if ((state?.CloneGrade ?? account.CloneGrade) != AccountCloneGrade.Omega)
            {
                return new(HttpStatusCode.NotFound);
            }
            return new(HttpStatusCode.OK, new GetResponse { License = Attributes(state) });
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }

    internal static Notice? Observe(long accountId, UserLicenseNoticeCursor cursor, IAccountEntitlements entitlements, TimeProvider clock)
    {
        var before = cursor.AccountId == accountId ? cursor.Previous : null;
        var after = entitlements.Read(accountId);
        cursor.AccountId = accountId;
        cursor.Previous = after;
        if (
            before is null
            || before.PermanentOmega
            || after.PermanentOmega
            || after.OmegaExpiresAt == 0
            || (before.CloneGrade == after.CloneGrade && before.OmegaExpiresAt == after.OmegaExpiresAt)
        )
        {
            return null;
        }

        UserLicenses.Identifier identifier = new() { LicenseType = OmegaLicense };
        IMessage? change = (before.CloneGrade, after.CloneGrade) switch
        {
            (AccountCloneGrade.Omega, AccountCloneGrade.Alpha) => new ExpiredNotice
            {
                Identifier = identifier,
                License = Attributes(after),
            },
            (AccountCloneGrade.Alpha, AccountCloneGrade.Omega) when before.OmegaExpiresAt == 0 => new CreatedNotice
            {
                Identifier = identifier,
                License = Attributes(after),
            },
            (AccountCloneGrade.Alpha, AccountCloneGrade.Omega) => new ActivatedNotice
            {
                Identifier = identifier,
                License = Attributes(after),
            },
            (AccountCloneGrade.Omega, AccountCloneGrade.Omega) when after.OmegaExpiresAt > before.OmegaExpiresAt => after.OmegaChangedAt
            >= before.OmegaExpiresAt
                ? new ActivatedNotice { Identifier = identifier, License = Attributes(after) }
                : new ExpiryDateExtendedNotice { Identifier = identifier, License = Attributes(after) },
            _ => null,
        };
        return change is null
            ? null
            : new Notice
            {
                Dispatched = Timestamp.FromDateTimeOffset(clock.GetUtcNow()),
                Uuid = ByteString.CopyFrom(Guid.NewGuid().ToByteArray(bigEndian: true)),
                InternalOrigin = "eden",
                Payload = Any.Pack(change),
            };
    }

    private static UserLicenses.Attributes Attributes(AccountEntitlementState? state)
    {
        var expiry = state is { PermanentOmega: false, OmegaExpiresAt: > 0 }
            ? DateTime.FromFileTimeUtc(state.OmegaExpiresAt)
            : s_omegaPresentationExpiry;
        var changed = state is { OmegaChangedAt: > 0 } ? DateTime.FromFileTimeUtc(state.OmegaChangedAt) : DateTime.UnixEpoch;
        return new() { ExpiryDate = Timestamp.FromDateTime(expiry), LastModified = Timestamp.FromDateTime(changed) };
    }
}
