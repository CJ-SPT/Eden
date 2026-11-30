using Eden.Gameplay.Alliances;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Information;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Alliances;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class AccountCompatibilityHandler(
    TimeProvider clock,
    SharedStationGuests guests,
    ICharacterDirectory directory,
    INpcCorporationDirectory corporations,
    IPlayerCorporationDirectory players,
    IUniversalSearch search,
    IPublicLocations locations,
    IAlliances alliances,
    Eden.Gameplay.Structures.IPilotStructures structures
) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        return (service, method) switch
        {
            ("machoNet", "GetServiceInfo") => BlueEmpty.Dictionary,
            ("machoNet", "GetTime") => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
            ("authentication", "SetLanguageID") => ChangeLanguage(context, arguments, keywords),
            ("pingService", "Ping") when arguments is object?[] { Length: 0 } && keywords is null or { Count: 0 } => PilotCallResult.None,
            ("cache", "GetServerVersionAndBuild") => arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 }
                ? new ServerVersionAndBuild()
                : new PilotCallResult.Failure("Server version does not accept arguments."),
            // Build 3662168 ClientStatsSvc.OnProcessExit also sends this before pilot selection.
            // It records exit intent; the transport closing owns disconnect cleanup.
            ("eventLog", "LogPlayerRequestedDisconnect") when arguments is object?[] { Length: 0 } && keywords is null or { Count: 0 } =>
                PilotCallResult.None,
            ("config", "GetMultiOwnersEx") => OwnerRows(arguments),
            // Native location priming also runs while the character selector is loading.
            // Dynamic names remain restricted to this account's roster until pilot selection.
            ("config", "GetMultiLocationsEx") when !context.Selected => LocationRows(context, arguments, keywords),
            ("config", "GetMultiCorpTickerNamesEx") => CorporationRows(context, arguments),
            ("config", "GetMultiAllianceShortNamesEx") => AllianceRows(arguments),
            ("shipCosmeticsMgr", "GetEnabledCosmetics") when !context.Selected => BlueEmpty.Dictionary,
            ("config", "GetBlackListedPlanets" or "GetOldStationData") => BlueEmpty.List,
            ("air_npe", "is_air_npe_enabled") => false,
            ("subscriptionMgr", "GetCloneGrade") => (int)context.Account.CloneGrade,
            // Build 3662168's ConnectionLoopTest sends session.userid to prefill its account field.
            ("userSvc", "GetUserName") when (context.Roles & (long)PilotRole.QualityAssurance) != 0 => arguments
                is object?[] { Length: 1 } args
            && Equals(args[0], context.AccountId)
            && keywords is not { Count: > 0 }
                ? context.Account.UserName
                : new PilotCallResult.Failure("Choose the authenticated account."),
            ("userSvc", "GetCreateDate") => arguments is object?[] { Length: 0 } && keywords is not { Count: > 0 }
                ? context.Account.CreatedAt
                : new PilotCallResult.Failure("Account creation date does not accept arguments."),
            ("map", "GetSecurityModifiedSystems") => new CompatibilityRowset(["solarSystemID", "security", "modifiedSecurity"], []),
            ("seasonalLoginCampaignManager", "get_active_campaign") => new SeasonalCampaignState(),
            ("alert", "BeanCount") => new AlertCountReply(),
            ("loginCampaignManager", "get_client_campaign_state") => PilotCallResult.None,
            ("multiLoginBlocker", "Login") => true,
            _ => PilotCallResult.Unsupported,
        };
    }

    private static PilotCallResult ChangeLanguage(PilotCallContext context, object? arguments, Dictionary<string, object?>? keywords)
    {
        if (keywords is { Count: > 0 } || arguments is not object?[] { Length: 1 } args || SessionLanguage.Read(args[0]) is not string id)
        {
            return new PilotCallResult.Failure("Choose a supported client language.");
        }
        // GameUI updates the native session and prefs after this call returns.
        context.LanguageId = id;
        return PilotCallResult.None;
    }

    private AllianceTickerTable AllianceRows(object? arguments)
    {
        var ids = BlueRead.Tuple(arguments, 1)[0] as List<object?> ?? throw new InvalidDataException("Expected alliance IDs.");
        return new(
            ids.OfType<long>()
                .Where(id => id is > 0 and <= int.MaxValue)
                .Distinct()
                .Select(id => alliances.Read((int)id))
                .OfType<Alliance>()
                .Select(alliance => new AllianceTickerRow(alliance.Id, alliance.Details.Ticker))
                .ToArray()
        );
    }

    private PilotCallResult LocationRows(PilotCallContext context, object? arguments, Dictionary<string, object?>? keywords)
    {
        if (
            arguments is not object?[] { Length: 1 } args
            || args[0] is not List<object?> ids
            || ids.Any(id => id is not long value || value <= 0)
            || keywords is { Count: > 0 }
        )
        {
            return new PilotCallResult.Failure("Supply a list of positive location IDs.");
        }
        var requested = ids.Cast<long>().Distinct().ToHashSet();
        var known = context
            .Roster.Where(pilot => requested.Contains(pilot.ShipId))
            .Select(pilot => new LocationRow(
                pilot.ShipId,
                pilot.ShipName,
                pilot.SystemId,
                pilot.Position?.X ?? pilot.X,
                pilot.Position?.Y ?? pilot.Y,
                pilot.Position?.Z ?? pilot.Z
            ));
        return new LocationTable(
            known
                .Concat(
                    structures
                        .Names(
                            context
                                .Roster.Where(pilot => pilot.Position is null && requested.Contains(pilot.DockedLocationId))
                                .Select(pilot => pilot.DockedLocationId)
                                .Where(id => id >= Eden.Gameplay.Structures.StructureRules.FirstStructureId)
                                .ToArray()
                        )
                        .Select(location => new LocationRow(
                            location.Id,
                            location.Name,
                            location.SystemId,
                            location.Position.X,
                            location.Position.Y,
                            location.Position.Z
                        ))
                )
                .Concat(
                    locations
                        .Read(requested.ToArray())
                        .Select(location => new LocationRow(
                            location.Id,
                            location.Name,
                            location.SystemId,
                            location.Position.X,
                            location.Position.Y,
                            location.Position.Z
                        ))
                )
                .DistinctBy(location => location.Id)
                .ToArray()
        );
    }

    private IEnumerable<PilotContact> KnownPilots(PilotCallContext context) =>
        context.ActiveFlight is { } flight
            ? flight.VisiblePilots().Concat(guests.List(flight.Pilot)).DistinctBy(pilot => pilot.PilotId)
            : context.Roster.Select(PilotContact.From);

    private CorporationTickerTable CorporationRows(PilotCallContext context, object? arguments)
    {
        var values = BlueRead.Tuple(arguments, 1)[0] as List<object?> ?? throw new InvalidDataException("Expected corporation IDs.");
        var ids = values.OfType<long>().Where(id => id is > 0 and <= int.MaxValue).Select(id => (int)id).Distinct().ToArray();
        // Pilot contacts carry only a ticker. Read saved corporations first so
        // roster/visible-pilot shortcuts cannot discard their logo layers.
        var known = players.Read(ids).Select(c => new CorporationTickerRow(c.Id, c.Ticker, c.Logo)).ToArray();
        known = known
            .Concat(
                KnownPilots(context)
                    .Where(p => ids.Contains(p.CorpId) && !known.Any(c => c.CorporationId == p.CorpId))
                    .DistinctBy(p => p.CorpId)
                    .Select(p => new CorporationTickerRow(p.CorpId, p.CorporationTicker))
            )
            .ToArray();
        // Michelle primes every NPC corp before dispatching newly added balls.
        // The lookup must also work before selection and without visible pilots.
        return new(
            known
                .Concat(
                    corporations
                        .Read(ids.Except(known.Select(c => c.CorporationId)).ToArray())
                        .Select(c => new CorporationTickerRow(c.Id, c.Ticker))
                )
                .OrderBy(c => c.CorporationId)
                .ToArray()
        );
    }

    private OwnerTable OwnerRows(object? arguments)
    {
        var ids = BlueRead.Tuple(arguments, 1)[0] as List<object?> ?? throw new InvalidDataException("Expected owner IDs.");
        List<OwnerRow> rows = [];
        foreach (var pilot in directory.Read(ids.OfType<long>().ToArray()))
        {
            rows.Add(new(pilot.Id, pilot.Name, pilot.Gender, pilot.NameId, pilot.IsNpc));
        }

        var characterIds = rows.Select(row => row.Id).ToHashSet();
        var corporationIds = ids.OfType<long>()
            .Where(id => id is > 0 and <= int.MaxValue && !characterIds.Contains(id))
            .Select(id => (int)id)
            .Distinct()
            .ToArray();
        foreach (var corporation in players.Read(corporationIds))
        {
            rows.Add(new(corporation.Id, corporation.Name, 0, TypeId: CorporationRules.CorporationType));
        }
        // Search can return catalog corporations/factions outside the client's primed owner cache.
        // Build 3662168 inventorycommon.const typeFaction is distinct from the corporation type.
        const int factionType = 30;
        var missing = ids.OfType<long>().Except(rows.Select(row => row.Id)).ToArray();
        rows.AddRange(
            search
                .Owners(missing)
                .Select(owner => new OwnerRow(
                    owner.Id,
                    owner.Name,
                    0,
                    IsNpc: true,
                    TypeId: owner.Category switch
                    {
                        SearchCategory.Faction => factionType,
                        SearchCategory.Alliance => AllianceRules.AllianceTypeId,
                        _ => CorporationRules.CorporationType,
                    }
                ))
        );
        return new(rows);
    }
}
