using System.Net;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Protocol.Gateway.CorporationPalette;
using Eden.Protocol.Gateway.PublicCharacter;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

namespace Eden.Protocol.Gateway;

internal static class CorporationPaletteRequests
{
    private const string Api = "eve_public.cosmetic.corporation.palette.api.";

    internal static GatewayReply? Read(
        string type,
        ByteString payload,
        AuthoritativeContext? context,
        long? account,
        ICharacterDirectory characters,
        IPlayerCorporations corporations,
        ICorporationAdministration? administration
    )
    {
        try
        {
            switch (type)
            {
                case Api + "GetRequest":
                    var id = GetRequest.Parser.ParseFrom(payload).Identifier?.Corporation?.Sequential;
                    if (id is null || id.Value <= 0 || id.Value > int.MaxValue)
                    {
                        return new(HttpStatusCode.BadRequest);
                    }
                    return corporations.Read((int)id.Value) is { } target
                        ? new(HttpStatusCode.OK, new GetResponse { Attributes = PaletteColors(target.Details) })
                        : new(HttpStatusCode.NotFound);
                case Api + "GetOwnRequest":
                    _ = GetOwnRequest.Parser.ParseFrom(payload);
                    ulong? characterId = context?.Identity?.Character?.Sequential;
                    if (characterId is null || characterId.Value == 0 || characterId.Value > (ulong)long.MaxValue)
                    {
                        return new(HttpStatusCode.Unauthorized);
                    }
                    // The client identity only selects which already-public corporation palette to read.
                    if (
                        characters.Corporation((long)characterId.Value) is not int corporationId
                        || corporations.Read(corporationId) is not { } own
                    )
                    {
                        return new(HttpStatusCode.NotFound);
                    }
                    var ownResponse = new GetOwnResponse { Attributes = PaletteColors(own.Details) };
                    if (own.Details.Palette is { } palette)
                    {
                        ownResponse.LastModifier = new Identifier { Sequential = checked((ulong)palette.LastModifierId) };
                        ownResponse.LastModified = Timestamp.FromDateTimeOffset(palette.LastModified);
                    }
                    return new(HttpStatusCode.OK, ownResponse);
                case Api + "SetRequest":
                    if (administration is null)
                    {
                        return null;
                    }
                    var set = SetRequest.Parser.ParseFrom(payload);
                    if (set.Attributes is not { } attributes || attributes.MainColor is null)
                    {
                        return new(HttpStatusCode.BadRequest);
                    }
                    if (!TryColors(attributes, out var colors) || colors is null)
                    {
                        return new(HttpStatusCode.BadRequest);
                    }
                    ulong? actor = context?.Identity?.Character?.Sequential;
                    if (actor is null || actor.Value == 0 || actor.Value > (ulong)long.MaxValue)
                    {
                        return new(HttpStatusCode.Unauthorized);
                    }
                    if (account is not long accountId || accountId <= 0)
                    {
                        return new(HttpStatusCode.Unauthorized);
                    }
                    try
                    {
                        administration.UpdatePalette(accountId, (long)actor.Value, colors);
                        return new(HttpStatusCode.OK, new SetResponse());
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return new(HttpStatusCode.Forbidden);
                    }
                    catch (InvalidDataException)
                    {
                        return new(HttpStatusCode.Forbidden);
                    }
                default:
                    return null;
            }
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }

    private static bool TryColors(Attributes attributes, out CorporationPaletteColors? colors)
    {
        colors = null;
        if (!TryColor(attributes.MainColor, out var main))
        {
            return false;
        }
        CorporationRgb? secondary;
        switch (attributes.SecondaryCase)
        {
            case Attributes.SecondaryOneofCase.SecondaryColor when TryColor(attributes.SecondaryColor, out var value):
                secondary = value;
                break;
            case Attributes.SecondaryOneofCase.NoSecondaryColor when attributes.NoSecondaryColor:
                secondary = null;
                break;
            default:
                return false;
        }
        CorporationRgb? tertiary;
        switch (attributes.TertiaryCase)
        {
            case Attributes.TertiaryOneofCase.TertiaryColor when TryColor(attributes.TertiaryColor, out var value):
                tertiary = value;
                break;
            case Attributes.TertiaryOneofCase.NoTertiaryColor when attributes.NoTertiaryColor:
                tertiary = null;
                break;
            default:
                return false;
        }
        colors = new(main, secondary, tertiary);
        return true;
    }

    private static bool TryColor(RGB? color, out CorporationRgb result)
    {
        result = default;
        if (color is null || color.Red > byte.MaxValue || color.Green > byte.MaxValue || color.Blue > byte.MaxValue)
        {
            return false;
        }
        result = new((byte)color.Red, (byte)color.Green, (byte)color.Blue);
        return true;
    }

    private static Attributes PaletteColors(CorporationDetails details)
    {
        if (details.Palette is not { } palette)
        {
            return BannerColors(details.Logo);
        }
        var attributes = new Attributes { MainColor = ToWire(palette.Colors.MainColor) };
        if (palette.Colors.SecondaryColor is { } secondary)
        {
            attributes.SecondaryColor = ToWire(secondary);
        }
        else
        {
            attributes.NoSecondaryColor = true;
        }
        if (palette.Colors.TertiaryColor is { } tertiary)
        {
            attributes.TertiaryColor = ToWire(tertiary);
        }
        else
        {
            attributes.NoTertiaryColor = true;
        }
        return attributes;
    }

    private static RGB ToWire(CorporationRgb color) =>
        new()
        {
            Red = color.Red,
            Green = color.Green,
            Blue = color.Blue,
        };

    private static Attributes BannerColors(CorporationLogo logo)
    {
        // Build 3662168 appConst.graphicCorpLogoLibColors and CORPLOGO_DEFAULT_COLOR,
        // converted to 8-bit RGB as expected by CorpColor.from_rgba_8bit.
        var (red, green, blue) = logo.Color1 switch
        {
            671 => (32u, 32u, 32u),
            672 => (150u, 128u, 89u),
            673 => (168u, 212u, 255u),
            674 => (255u, 255u, 255u),
            675 => (74u, 74u, 74u),
            676 => (168u, 255u, 255u),
            677 => (255u, 255u, 128u),
            678 => (145u, 153u, 153u),
            679 => (255u, 120u, 0u),
            680 => (150u, 0u, 0u),
            681 or 683 => (125u, 128u, 128u),
            682 => (0u, 0u, 0u),
            684 => (232u, 232u, 232u),
            685 => (255u, 179u, 61u),
            _ => (255u, 255u, 255u),
        };
        return new()
        {
            MainColor = new RGB
            {
                Red = red,
                Green = green,
                Blue = blue,
            },
            NoSecondaryColor = true,
            NoTertiaryColor = true,
        };
    }
}
