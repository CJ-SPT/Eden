namespace Eden.Gameplay.Information;

public sealed record SystemSecurityChange(int SystemId, double BaseSecurity, double ModifiedSecurity);

public interface ISystemSecurityChanges
{
    IReadOnlyList<SystemSecurityChange> Read();
}
