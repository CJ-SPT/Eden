using System.Net;
using Eden.Protocol.Gateway.StargateLocks.Api;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class StargateLockRequests
{
    private const string Api = "eve_public.stargate.lock.api.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (type != Api + "GetRestrictedSystemsRequest")
        {
            return null;
        }

        try
        {
            _ = GetRestrictedSystemsRequest.Parser.ParseFrom(payload);
            return new(HttpStatusCode.OK, new GetRestrictedSystemsResponse());
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
