using System.Net;
using Eden.Protocol.Gateway.StructurePaintwork.Api;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class StructurePaintworkRequests
{
    private const string Api = "eve_public.cosmetic.structure.paintwork.api.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (type is not (Api + "GetAllInSolarSystemRequest" or Api + "GetAllOwnedByCorporationRequest"))
        {
            return null;
        }

        try
        {
            if (type == Api + "GetAllInSolarSystemRequest")
            {
                _ = GetAllInSolarSystemRequest.Parser.ParseFrom(payload);
                return new(HttpStatusCode.OK, new GetAllInSolarSystemResponse());
            }
            _ = GetAllOwnedByCorporationRequest.Parser.ParseFrom(payload);
            return new(HttpStatusCode.OK, new GetAllOwnedByCorporationResponse());
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
