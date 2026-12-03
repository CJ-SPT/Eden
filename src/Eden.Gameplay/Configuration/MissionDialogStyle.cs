namespace Eden.Gameplay.Configuration;

public sealed record MissionDialogStyleView(bool? Override, Task Changed);

public interface IMissionDialogStyle
{
    MissionDialogStyleView Observe();
    void Set(bool enabled);
}
