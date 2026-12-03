using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable(InjectionType.Scoped)]
internal sealed class PopulationCapHandler(IPopulationRelocation relocation, IPilotLookup pilots, TimeProvider clock) : IPilotCallHandler
{
    internal const string BindingPrefix = "@populationCap:";
    private const long CharacterGroup = 1; // Build 3662168 inventorycommon.const.pyj.

    private sealed record Offer(
        PilotCallContext Context,
        PopulationRelocationOffer Travel,
        long ExpiresAt,
        IReadOnlyDictionary<int, string> Slots,
        int? Selected = null
    );

    private Offer? _offer;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords = null
    )
    {
        bool bound = service.StartsWith(BindingPrefix, StringComparison.Ordinal);
        if (context.Selected || (service != "populationCap" && !bound))
        {
            return PilotCallResult.Unsupported;
        }
        if (arguments is not object?[] args || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Character load slots do not accept options.");
        }
        try
        {
            return (service, method, args) switch
            {
                ("populationCap", "MachoResolveObject", [object?[] location]) => Resolve(context, location),
                ("populationCap", "MachoBindObject", [object?[] location, var call]) => Bind(context, location, call),
                (_, "GetCharacterLoadSlot", [long pilot]) when service == Binding(pilot) => Quote(context, pilot),
                (_, "MoveCharacterToNewSystem", [long pilot, long system, var token]) when service == Binding(pilot) => Move(
                    context,
                    pilot,
                    checked((int)system),
                    BlueRead.Text(token)
                ),
                _ => new PilotCallResult.Failure("Choose the authenticated character's load slot."),
            };
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static PilotCallResult Resolve(PilotCallContext context, object?[] location)
    {
        _ = PilotId(context, location);
        return PilotLogin.NodeId;
    }

    private PilotCallResult Bind(PilotCallContext context, object?[] location, object? call)
    {
        long pilot = PilotId(context, location);
        BlueModel? nested = call switch
        {
            null => null,
            object?[] { Length: 2 or 3 } command
                when BlueRead.Text(command[0]) == "GetCharacterLoadSlot"
                    && command[1] is object?[] parameters
                    && parameters is [long id]
                    && id == pilot
                    && (command.Length == 2 || command[2] is null or Dictionary<string, object?> { Count: 0 }) => Quote(context, pilot),
            _ => throw new InvalidDataException("Bind only the selected account's character load slot."),
        };
        return new PopulationSlotBinding(context.Reference(Binding(pilot), PilotBindingLifetime.Account), nested);
    }

    private PopulationSlots Quote(PilotCallContext context, long pilot)
    {
        context.Roster = pilots.ListPilots(context.AccountId);
        int current =
            context.Roster.FirstOrDefault(character => character.PilotId == pilot)?.SystemId
            ?? throw new InvalidDataException("Choose a character on this account.");
        var available = relocation.Offer(context.AccountId, pilot);
        if (available is null)
        {
            _offer = null;
            return new(new Dictionary<int, string> { [current] = "" });
        }
        long now = Now;
        if (
            _offer is { Selected: null } held
            && ReferenceEquals(held.Context, context)
            && held.ExpiresAt > now
            && held.Travel.PilotId == available.PilotId
            && held.Travel.ShipId == available.ShipId
            && held.Travel.OriginStationId == available.OriginStationId
            && held.Travel.Destinations.SequenceEqual(available.Destinations)
        )
        {
            return new(held.Slots);
        }
        var slots = available.Destinations.ToDictionary(destination => destination.SystemId, _ => Guid.NewGuid().ToString("D"));
        _offer = new(context, available, checked(now + PopulationRelocationOffer.LifetimeTicks), slots);
        return new(slots);
    }

    private PilotCallResult Move(PilotCallContext context, long pilot, int system, string token)
    {
        if (
            _offer is not { } offer
            || !ReferenceEquals(offer.Context, context)
            || offer.Travel.PilotId != pilot
            || offer.ExpiresAt <= Now
            || offer.Selected is int used && used != system
            || !offer.Slots.TryGetValue(system, out string? offered)
            || !string.Equals(offered, token, StringComparison.Ordinal)
        )
        {
            throw new InvalidDataException("This login destination was not offered to your connection or has expired.");
        }
        if (offer.Selected is null)
        {
            relocation.Relocate(context.AccountId, offer.Travel, system, offer.ExpiresAt);
            _offer = offer with { Selected = system };
        }
        return PilotCallResult.None;
    }

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private static long PilotId(PilotCallContext context, object?[] location) =>
        location is [long pilot, CharacterGroup] && context.Roster.Any(character => character.PilotId == pilot)
            ? pilot
            : throw new InvalidDataException("Choose a character on this account.");

    private static string Binding(long pilot) => FormattableString.Invariant($"{BindingPrefix}{pilot}");
}

internal sealed record PopulationSlotBinding(BlueObjectReference Reference, BlueModel? Nested) : BlueModel
{
    public override object ToBlue() => new object?[] { Reference, Nested };
}

internal sealed record PopulationSlots(IReadOnlyDictionary<int, string> Slots) : BlueModel
{
    public override object ToBlue() => new BlueMap<int, string>(Slots);
}
