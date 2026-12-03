using Eden.Gameplay.Combat;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

internal sealed record AgencyEssSettings(bool MainOnly = false) : BlueModel
{
    private const double MinimumOutput = (double)DynamicBountyRules.Minimum;
    private const double MaximumOutput = (double)DynamicBountyRules.Maximum;
    private const double EquilibriumOutput = (double)DynamicBountyRules.Equilibrium;
    private const int OutputIntervalSeconds = DynamicBountyRules.IntervalSeconds;

    // Native ESS filters/tooltips require these bank defaults even when the system list is empty.
    private const double BountyCut = 0.4;
    private const int AutopaymentIntervalSeconds = EssRules.AutopaymentSeconds;
    private const int BufferSeconds = EssRules.LinkSeconds;
    private const double EarlyPayoutThreshold = 2.0 / 3;
    private const double LatePayoutThreshold = 1.0 / 3;

    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["minOutput"] = MinimumOutput,
            ["maxOutput"] = MaximumOutput,
            ["equilibriumValue"] = EquilibriumOutput,
            ["timeIntervalSeconds"] = OutputIntervalSeconds,
            ["bountiesCut"] = BountyCut,
            ["mainBankPayRatio"] = MainOnly ? 1d : (double)EssReserveRules.MainBankPayRatio,
            ["autopaymentIntervalSeconds"] = AutopaymentIntervalSeconds,
            ["bufferTimeSeconds"] = BufferSeconds,
            ["reservePulseIntervalSeconds"] = EssReserveRules.PulseSeconds,
            ["reserveBankMaxPayout"] = EssReserveRules.MaximumPayoutIsk,
            ["reserveBankTimeAccessFactor"] = EssReserveRules.TimeAccessFactor,
            ["reserveWindowAccessFactor"] = EssReserveRules.WindowAccessFactor,
            ["reservePayoutExponentLead"] = EssReserveRules.PayoutExponentLead,
            ["reservePayoutExponentTail"] = EssReserveRules.PayoutExponentTail,
            ["reservePayoutPaddingValue"] = EssReserveRules.PayoutPaddingIsk,
            ["earlyPayoutThresholdFactor"] = EarlyPayoutThreshold,
            ["latePayoutThresholdFactor"] = LatePayoutThreshold,
        };
}
