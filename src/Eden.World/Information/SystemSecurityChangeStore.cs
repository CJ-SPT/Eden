using Eden.Gameplay.Information;
using Eden.Infrastructure.Registration;
using Eden.World.Storage;

namespace Eden.World.Information;

[Injectable(InjectionType.Singleton)]
internal sealed class SystemSecurityChangeStore(WorldDatabase database) : ISystemSecurityChanges
{
    public IReadOnlyList<SystemSecurityChange> Read() => database.Catalog.SystemSecurityChanges;
}
