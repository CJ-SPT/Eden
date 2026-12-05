using Eden.Gameplay.Docking;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Development;
using Eden.Protocol.Gateway;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Docking;

[Injectable]
internal sealed class ShipCosmeticsHandler(IPilotShipSkinLicenses licenses, IPilotShipSkins skins, ShipSkinGateway gateway)
    : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        // Build 3662168's two remote collection reads use "Licenced".
        if (
            service != "shipCosmeticsMgr"
            || method
                is not (
                    "GetLicencedSkins"
                    or "GetLicencedSkinsForShipType"
                    or "GetFirstPartySkinData"
                    or "GiveSkin"
                    or "ActivateSkinLicense"
                    or "ApplySkinToShip"
                    or "RemoveSkin"
                    or "GMExpireSkinLicense"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose valid pilot and skin information.");
        }

        long pilotId = context.Pilot.PilotId;
        try
        {
            return (method, args) switch
            {
                ("GetLicencedSkins", []) => List(pilotId),
                ("GetLicencedSkinsForShipType", [long licenseeId, long typeId])
                    when licenseeId == pilotId && typeId is > 0 and <= int.MaxValue => List(pilotId, (int)typeId),
                // Applied skins may be previewed by another pilot.
                ("GetFirstPartySkinData", [long licenseeId, long skinId]) when licenseeId > 0 && skinId is > 0 and <= int.MaxValue => Read(
                    licenseeId,
                    (int)skinId
                ),
                ("GiveSkin", [long skinId])
                    when (context.Roles & (long)DeveloperCommands.WorldTools) != 0 && skinId is > 0 and <= int.MaxValue => GiveSkin(
                    context,
                    (int)skinId
                ),
                ("GiveSkin", _) => new PilotCallResult.Failure("GiveSkin requires development permissions and a valid skin ID."),
                ("RemoveSkin", [long skinId, long licenseeId]) when licenseeId == pilotId && skinId is > 0 and <= int.MaxValue => Remove(
                    context,
                    (int)skinId,
                    expire: false
                ),
                ("GMExpireSkinLicense", [long skinId]) when skinId is > 0 and <= int.MaxValue => Remove(context, (int)skinId, expire: true),
                ("ActivateSkinLicense", [List<object?> items]) => Activate(context, items),
                ("ApplySkinToShip", [long shipId, null]) when shipId > 0 => Apply(context, shipId, null),
                ("ApplySkinToShip", [long shipId, long skinId]) when shipId > 0 && skinId is > 0 and <= int.MaxValue => Apply(
                    context,
                    shipId,
                    (int)skinId
                ),
                _ => new PilotCallResult.Failure("Choose valid pilot and skin information."),
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
        catch (InvalidOperationException error)
        {
            // The resident world may not be loaded (e.g. no LiveWorld for this save path).
            // Return a clean failure instead of letting it surface as a ServerException;
            // the client expects a proper error response, not an unexpected exception.
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private BlueList<ShipSkinLicenseReply> List(long pilotId, int? hullTypeId = null) =>
        new(licenses.List(pilotId, hullTypeId).Select(license => new ShipSkinLicenseReply(license)).ToArray());

    private PilotCallResult Read(long licenseeId, int skinId) =>
        licenses.Read(licenseeId, skinId) is { } license ? new ShipSkinLicenseReply(license) : PilotCallResult.None;

    private PilotCallResult GiveSkin(PilotCallContext context, int skinId)
    {
        long pilotId = context.Pilot.PilotId;
        if (licenses.GivePermanent(pilotId, skinId))
        {
            context.Notifications.Add(new ShipSkinLicenseActivated(skinId, pilotId));
        }
        return PilotCallResult.None;
    }

    private PilotCallResult Apply(PilotCallContext context, long shipId, int? skinId)
    {
        long pilotId = context.Pilot.PilotId;
        var application = skins.Apply(pilotId, shipId, skinId);
        if (!application.Changed)
        {
            return new PilotCallResult.NamedFailure("SkinAlreadyApplied", BlueEmpty.Dictionary);
        }

        gateway.Applied(context.AccountId, pilotId, context.Pilot.ShipId, application.State.ShipId);
        return PilotCallResult.None;
    }

    private PilotCallResult Remove(PilotCallContext context, int skinId, bool expire)
    {
        if ((context.Roles & (long)PilotRole.GameMasterLow) == 0)
        {
            return new PilotCallResult.Failure("Managing SKIN licenses this way requires game master permissions.");
        }
        long pilotId = context.Pilot.PilotId;
        foreach (var removal in licenses.Remove(pilotId, skinId, expire))
        {
            context.Notifications.Add(new ShipSkinLicenseRemoved(skinId, removal.ShipId, removal.HullTypeId, pilotId));
        }
        return PilotCallResult.None;
    }

    private PilotCallResult Activate(PilotCallContext context, List<object?> items)
    {
        if (items.Count == 0)
        {
            return PilotCallResult.None;
        }
        long pilotId = context.Pilot.PilotId;
        foreach (var activation in licenses.Activate(pilotId, BlueRead.PositiveIds(items, "SKIN license item IDs")))
        {
            InventoryChangesWire.NotifyOwnedItemChange(context, activation.ItemChange);
            context.Notifications.Add(new ShipSkinLicenseActivated(activation.License.SkinId, pilotId));
        }
        return PilotCallResult.None;
    }
}
