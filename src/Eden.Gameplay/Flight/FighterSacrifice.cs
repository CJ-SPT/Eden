using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;

namespace Eden.Gameplay.Flight;

public sealed record FighterSacrifice(DamageVector Damage, double Range, double DurationMilliseconds, DogmaAttributeId Resistance);

public sealed record FighterSacrificeCycle(long TargetId, long StartedAt = 0, long EndsAt = 0);
