using System.Collections.Immutable;
using Eden.Gameplay.Market;

namespace Eden.Gameplay.Docking;

[Flags]
public enum ShipEmblemAppearance
{
    None = 0,
    Corporation = 1,
    Alliance = 2,
}

public sealed record ShipEmblemSlot(int Index, ShipEmblemKind Kind);

public sealed record ShipEmblemFitting(long ShipId, ImmutableArray<ShipEmblemSlot> Slots)
{
    public ShipEmblemAppearance Appearance =>
        Slots.Aggregate(
            ShipEmblemAppearance.None,
            (appearance, slot) =>
                appearance | (slot.Kind == ShipEmblemKind.Corporation ? ShipEmblemAppearance.Corporation : ShipEmblemAppearance.Alliance)
        );
}

public interface IPilotShipEmblems
{
    ShipEmblemFitting? Read(long accountId, long? pilotId, long shipId);
    ShipEmblemAppearance ReadAppearance(long pilotId, long shipId);
    void Apply(long accountId, long pilotId, long shipId, int backendSlot, ShipEmblemKind? kind);
}
