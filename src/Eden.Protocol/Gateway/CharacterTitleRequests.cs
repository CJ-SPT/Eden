using System.Net;
using Eden.Protocol.Gateway.CharacterTitles.Api;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class CharacterTitleRequests
{
    private const string Api = "eve_public.cosmetic.character.title.api.";

    internal static GatewayReply? Read(string type, ByteString payload, AuthoritativeContext? context)
    {
        if (type != Api + "GetEquippedForCharacterRequest")
        {
            return null;
        }

        try
        {
            var request = GetEquippedForCharacterRequest.Parser.ParseFrom(payload);
            ulong characterId = request.Character?.Sequential ?? 0;
            characterId = characterId > 0 ? characterId : context?.Identity?.Character?.Sequential ?? 0;
            return characterId > 0
                ? new(HttpStatusCode.OK, new GetEquippedForCharacterResponse { NoTitle = true })
                : new(HttpStatusCode.BadRequest);
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
