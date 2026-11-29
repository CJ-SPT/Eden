using System.Net;
using Google.Protobuf;
using Corruption = Eden.Protocol.Gateway.Corruption;
using Suppression = Eden.Protocol.Gateway.Suppression;

namespace Eden.Protocol.Gateway;

internal static class PirateInsurgencyRequests
{
    private const string CorruptionApi = "eve_public.pirate.corruption.api.";
    private const string SuppressionApi = "eve_public.pirate.suppression.api.";
    private const int StageCount = 5;

    internal static GatewayReply? Read(string type, ByteString payload)
    {
        try
        {
            return type switch
            {
                CorruptionApi + "GetStageThresholdsRequest" => CorruptionThresholds(payload),
                SuppressionApi + "GetStageThresholdsRequest" => SuppressionThresholds(payload),
                SuppressionApi + "GetSystemInfoRequest" => SuppressionSystemInfo(payload),
                _ => null,
            };
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
    }

    private static GatewayReply CorruptionThresholds(ByteString payload)
    {
        _ = Corruption.GetStageThresholdsRequest.Parser.ParseFrom(payload);
        return new(HttpStatusCode.OK, new Corruption.GetStageThresholdsResponse { Thresholds = { StageThresholds() } });
    }

    private static GatewayReply SuppressionThresholds(ByteString payload)
    {
        _ = Suppression.GetStageThresholdsRequest.Parser.ParseFrom(payload);
        return new(HttpStatusCode.OK, new Suppression.GetStageThresholdsResponse { Thresholds = { StageThresholds() } });
    }

    // EVE.js uses equal fifths. The pinned client treats a stage at or above the threshold count minus one as fully corrupted.
    private static IEnumerable<Fraction> StageThresholds() =>
        Enumerable.Range(1, StageCount).Select(stage => new Fraction { Numerator = (ulong)stage, Denominator = StageCount });

    private static GatewayReply SuppressionSystemInfo(ByteString payload)
    {
        _ = Suppression.GetSystemInfoRequest.Parser.ParseFrom(payload);
        return new(
            HttpStatusCode.OK,
            new Suppression.GetSystemInfoResponse
            {
                TotalProgress = new() { Denominator = 1 },
                EveContribution = new() { Denominator = 1 },
                VanguardContribution = new() { Denominator = 1 },
            }
        );
    }
}
