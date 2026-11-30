using System.Net;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

internal static class FreelanceProjectRequests
{
    private const string Api = "eve_public.freelance.project.api.";

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        if (type is not (Api + "GetAllActiveRequest" or Api + "GetCreationLimitsRequest" or Api + "GetCreationPricesRequest"))
        {
            return null;
        }

        try
        {
            if (type == Api + "GetAllActiveRequest")
            {
                _ = Freelance.GetAllActiveRequest.Parser.ParseFrom(payload);
                return new(HttpStatusCode.OK, new Freelance.GetAllActiveResponse());
            }

            if (type == Api + "GetCreationPricesRequest")
            {
                _ = Freelance.GetCreationPricesRequest.Parser.ParseFrom(payload);
                return new(HttpStatusCode.OK, new Freelance.GetCreationPricesResponse { Prices = new() });
            }

            _ = Freelance.GetCreationLimitsRequest.Parser.ParseFrom(payload);
            return new(HttpStatusCode.OK, new Freelance.GetCreationLimitsResponse());
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }
}
