using System.Collections.Immutable;
using Eden.Data.World.Characters;
using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Storage;

namespace Eden.World.Characters;

[Injectable(InjectionType.Singleton)]
internal sealed class PilotQaCohortStore(WorldDatabase database, CharacterQaCohortOptions options) : IPilotQaCohorts
{
    public ImmutableArray<CharacterQaCohort>? Read(long accountId, long pilotId)
    {
        if (!options.Enabled || LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        return live.Economy.Inspect(
            world =>
                world.Pilots.Find(pilotId)?.AccountId == accountId && world.Set<SavedCharacterDeletion>().Find(pilotId)?.DeletedAt is null
                    ? options.Find(accountId, pilotId)
                    : throw new InvalidDataException("Choose a current character on this account."),
            new(pilots: [pilotId])
        );
    }
}
