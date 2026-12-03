using System.Globalization;
using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Characters;

[Injectable]
internal sealed class PilotActivityPreferencesStore(WorldDatabase database) : IPilotActivityPreferences
{
    private const string SeenKey = "eden.activities.seen";
    private const string PopupKey = "eden.activities.autoPopup";

    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("The resident world is unavailable.");

    public IReadOnlyList<long> ReadSeen(long pilotId)
    {
        var activities = database.Catalog.Pin(CatalogData.Client.Newactivities);
        return Economy.Inspect(world => ReadSeen(world, pilotId).Where(activities.ContainsKey).Order().ToArray());
    }

    public bool MarkSeen(long pilotId, long activityId)
    {
        var activities = database.Catalog.Pin(CatalogData.Client.Newactivities);
        if (activityId <= 0 || !activities.ContainsKey(activityId))
        {
            return false;
        }

        using var action = Economy.Begin(new(pilots: [pilotId]));
        var seen = ReadSeen(action, pilotId);
        if (seen.Add(activityId))
        {
            string value = string.Join(
                ',',
                seen.Where(activities.ContainsKey).Order().Select(id => id.ToString(CultureInfo.InvariantCulture))
            );
            PilotCharacterSettingsStore.Save(action, pilotId, new(SeenKey, new CharacterSettingValue.Text(value)));
            action.Commit();
        }
        return true;
    }

    public bool AutoPopup(long pilotId) => Economy.Inspect(world => ReadText(world, pilotId, PopupKey) != "0");

    public void SetAutoPopup(long pilotId, bool enabled)
    {
        using var action = Economy.Begin(new(pilots: [pilotId]));
        PilotCharacterSettingsStore.Save(action, pilotId, new(PopupKey, new CharacterSettingValue.Text(enabled ? "1" : "0")));
        action.Commit();
    }

    private static HashSet<long> ReadSeen(WorldAction world, long pilotId)
    {
        HashSet<long> seen = [];
        foreach (string token in (ReadText(world, pilotId, SeenKey) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (long.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0)
            {
                seen.Add(id);
            }
        }
        return seen;
    }

    private static string? ReadText(WorldAction world, long pilotId, string key) =>
        (PilotCharacterSettingsStore.Read(world, pilotId, key)?.Value as CharacterSettingValue.Text)?.Value;
}
