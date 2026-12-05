using Eden.Gameplay.Capsuleers;

namespace Eden.Server.Administration;

public sealed partial class SettingsForm
{
    internal CapsuleerPreparationPolicy PreparationRoutine { get; set; } = new();

    public bool BotPreparationPrepareHighsec
    {
        get => PreparationRoutine.PrepareHighsec;
        set => PreparationRoutine = PreparationRoutine with { PrepareHighsec = value };
    }

    public bool BotPreparationPrepareLowsec
    {
        get => PreparationRoutine.PrepareLowsec;
        set => PreparationRoutine = PreparationRoutine with { PrepareLowsec = value };
    }

    public bool BotPreparationPrepareNullsec
    {
        get => PreparationRoutine.PrepareNullsec;
        set => PreparationRoutine = PreparationRoutine with { PrepareNullsec = value };
    }

    public bool BotPreparationFavorFrontierBorders
    {
        get => PreparationRoutine.FavorFrontierBorders;
        set => PreparationRoutine = PreparationRoutine with { FavorFrontierBorders = value };
    }

    public CapsuleerPreparationPriority BotPreparationPriority
    {
        get => PreparationRoutine.Priority;
        set => PreparationRoutine = PreparationRoutine with { Priority = value };
    }
}
