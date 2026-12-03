using System.Text.Json;
using System.Text.Json.Serialization;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;

namespace Eden.Data.World.Combat;

internal sealed record MissilePayload(
    MissileFlight Flight,
    MissileWarhead Warhead,
    BreacherPayload? Breacher = null,
    double EnvironmentDamage = 0,
    MissileTarget? Target = null,
    CombatParty? Source = null,
    double BlastRadius = 0
);

[JsonSerializable(typeof(MissilePayload))]
[JsonSerializable(typeof(MissileImpact))]
[JsonSourceGenerationOptions(IgnoreReadOnlyProperties = true)]
internal sealed partial class MissileJson : JsonSerializerContext;
