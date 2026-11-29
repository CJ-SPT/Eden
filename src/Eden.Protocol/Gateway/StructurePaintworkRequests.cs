using System.Net;
using Eden.Protocol.Gateway.StructurePaintwork.Api;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class StructurePaintworkRequests
{
    private const string Api = "eve_public.cosmetic.structure.paintwork.api.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (type != Api + "GetAllInSolarSystemRequest")
        {
            return null;
        }

        try
        {
            _ = GetAllInSolarSystemRequest.Parser.ParseFrom(payload);
            return new(HttpStatusCode.OK, new GetAllInSolarSystemResponse());
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
