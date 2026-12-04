using System.Globalization;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Planetary;

namespace Eden.Protocol.PilotSessions;

internal static class LoginClient
{
    internal const string InformationAdapter = "Eden.Protocol.PilotSessions.information_gathering_client.py";
    private static readonly Lazy<byte[]> s_expression = new(() => Create(new(), 1, false));
    private static readonly Lazy<byte[]> s_informationExpression = new(() => Create(new(), 1, true));

    internal static byte[] For(PlanetaryPolicy policy, decimal trainingSpeedMultiplier = 1, bool informationEnrolled = false) =>
        policy == new PlanetaryPolicy() && trainingSpeedMultiplier == 1
            ? (informationEnrolled ? s_informationExpression.Value : Expression)
            : Create(policy, trainingSpeedMultiplier, informationEnrolled);

    internal static string TrainingPrelude(decimal multiplier) =>
        $"eden_training_speed = {multiplier.ToString(CultureInfo.InvariantCulture)}\n";

    internal static string PlanetaryPrelude(PlanetaryPolicy policy)
    {
        string Number(decimal value) => value.ToString(CultureInfo.InvariantCulture);
        return $"eden_planetary_policy = ('{Number(policy.CpuMultiplier)}', "
            + $"'{Number(policy.PowergridMultiplier)}', '{Number(policy.FactoryOutputMultiplier)}', "
            + $"'{Number(policy.ExtractionYieldMultiplier)}', '{Number(policy.StorageCapacityMultiplier)}', "
            + $"'{Number(policy.FactorySpeedMultiplier)}')\n"
            + $"eden_planetary_maximum = {policy.MaximumPlanets.ToString(CultureInfo.InvariantCulture)}\n"
            + $"eden_planetary_customs_type = {PlanetaryRules.CustomsOfficeType}\n"
            + $"eden_planetary_link_maximum = {PlanetaryRules.MaximumLinkLevel}\n"
            + $"eden_planetary_path_maximum = {PlanetaryRules.MaximumPathPins}\n";
    }

    internal static string InformationPrelude(bool enrolled)
    {
        string eventId = InformationGatheringHandler.EdenSettingsStartupLatencyEvent.ToString(CultureInfo.InvariantCulture);
        return $"eden_information_enrolled = {(enrolled ? "True" : "False")}\neden_information_event = {eventId}\n";
    }

    private static byte[] Create(PlanetaryPolicy policy, decimal trainingSpeedMultiplier, bool informationEnrolled) =>
        ClientExpression.CreateWithPrelude(
            "eden-login",
            PlanetaryPrelude(policy) + TrainingPrelude(trainingSpeedMultiplier) + InformationPrelude(informationEnrolled),
            "Eden.Protocol.Skills.clone_license_client.py",
            "Eden.Protocol.Characters.portrait_client.py",
            "Eden.Protocol.Characters.medal_rowset_client.py",
            "Eden.Protocol.Flight.concord_overview_client.py",
            "Eden.Protocol.Flight.npc_bounty_client.py",
            "Eden.Protocol.Docking.presence_lists_client.py",
            "Eden.Protocol.Gateway.login_ticket_client.py",
            "Eden.Protocol.Agents.event_agent_availability_client.py",
            "Eden.Protocol.Corporations.corporation_diagnostics_client.py",
            "Eden.Protocol.Skills.free_points_client.py",
            "Eden.Protocol.Skills.training_speed_client.py",
            "Eden.Protocol.Planetary.planetary_client.py",
            "Eden.Protocol.Planetary.customs_transfer_client.py",
            "Eden.Protocol.Planetary.colony_template_client.py",
            "Eden.Protocol.PilotSessions.job_board_relevance_client.py",
            InformationAdapter
        );

    internal static byte[] Expression => s_expression.Value;
}
