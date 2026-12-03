using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Fleets;

// Pinned build 3662168 evefleet.const.
public enum FleetFormation
{
    Point = 0,
    Sphere = 1,
    Plane = 2,
    Wall = 3,
    Arrow = 4,
    Relative = 5,
}

public enum FleetFormationSkill
{
    Formations = 57317,
    Coordination = 57318,
}

public sealed record FleetFormationSettings(FleetFormation Type, int Spacing, int Size)
{
    public const int DefaultSpacing = 1_000;
    public const int DefaultSize = 10_000;
    private static readonly int[] Spacings = [DefaultSpacing, 2_000, 3_000, 4_000, 5_000, 10_000];
    private static readonly int[] Sizes = [DefaultSize, 20_000, 30_000, 40_000, 50_000, 100_000];

    public void Validate(int formationLevel, int coordinationLevel)
    {
        int spacingLevel = Array.IndexOf(Spacings, Spacing);
        int sizeLevel = Array.IndexOf(Sizes, Size);
        if (!Enum.IsDefined(Type) || spacingLevel < 0 || sizeLevel < 0)
        {
            throw new InvalidDataException("Choose a valid fleet formation, size and spacing.");
        }
        if ((int)Type > formationLevel || spacingLevel > coordinationLevel || sizeLevel > coordinationLevel)
        {
            throw new InvalidDataException("Train the required Fleet Formations and Fleet Coordination levels first.");
        }
    }
}

public readonly record struct FleetFormationDestination(SpacePosition Anchor, SpacePosition Landing, bool Redirected = false);

public sealed record FleetWarpFormation(FleetFormationSettings Settings, FleetFormationDestination? Destination)
{
    public const int RelativePickupRange = 200_000;

    public double PickupRange => Settings.Type == FleetFormation.Relative ? RelativePickupRange : FleetRules.CommandRange;

    public FleetFormationDestination? MemberDestination(SpacePosition origin, SpacePosition member, int slot, int count)
    {
        if (Destination is not { Redirected: false } destination)
        {
            return null;
        }
        if (Settings.Type == FleetFormation.Relative)
        {
            var displacement = member - origin;
            return new(destination.Anchor + displacement, destination.Landing + displacement);
        }
        var forward = (destination.Anchor - origin).Unit;
        var vertical = Math.Abs(forward.Y) > 0.99 ? new SpacePosition(1, 0, 0) : new SpacePosition(0, 1, 0);
        var right = vertical.Cross(forward).Unit;
        var up = forward.Cross(right).Unit;
        // CCP publishes the shapes and scales. Slot placement uses Eden's deterministic layout.
        var offset = Settings.Type switch
        {
            FleetFormation.Sphere => Sphere(slot, count),
            FleetFormation.Plane => Grid(slot, right, forward, up),
            FleetFormation.Wall => Grid(slot, right, up, forward),
            FleetFormation.Arrow => Arrow(slot, right, forward, up),
            _ => SpacePosition.Zero,
        };
        return new(destination.Anchor, destination.Landing + offset);
    }

    private SpacePosition Sphere(int slot, int count)
    {
        double fraction = (slot + 0.5) / count;
        double height = 1 - 2 * fraction;
        double ring = Math.Sqrt(1 - height * height);
        double angle = Math.PI * (3 - Math.Sqrt(5)) * slot;
        double distance = Settings.Size / 2d * Math.Cbrt(fraction);
        return new SpacePosition(Math.Cos(angle) * ring, height, Math.Sin(angle) * ring) * distance;
    }

    private SpacePosition Grid(int slot, SpacePosition horizontal, SpacePosition vertical, SpacePosition normal)
    {
        int halfWidth = Settings.Size / (2 * Settings.Spacing);
        int width = 2 * halfWidth + 1;
        int capacity = width * width;
        // The commander occupies index zero. Overflow occupies parallel layers next to the main formation.
        int index = (slot + 1) % capacity;
        int layer = (slot + 1) / capacity;
        if (index == 0)
        {
            return normal * (layer * Settings.Spacing);
        }
        int ring = (int)Math.Ceiling((Math.Sqrt(index + 1) - 1) / 2);
        int edgeLength = 2 * ring;
        int edgeIndex = index - (edgeLength - 1) * (edgeLength - 1);
        int along = edgeIndex % edgeLength;
        var (x, y) = (edgeIndex / edgeLength) switch
        {
            0 => (ring, 1 - ring + along),
            1 => (ring - 1 - along, ring),
            2 => (-ring, ring - 1 - along),
            _ => (1 - ring + along, -ring),
        };
        return (horizontal * x + vertical * y + normal * layer) * Settings.Spacing;
    }

    private SpacePosition Arrow(int slot, SpacePosition right, SpacePosition forward, SpacePosition up)
    {
        int ranks = Math.Max(1, Settings.Size / (2 * Settings.Spacing));
        int capacity = ranks * 2;
        int rank = slot % capacity / 2 + 1;
        int side = slot % 2 == 0 ? 1 : -1;
        return (right * (side * rank) - forward * rank + up * (slot / capacity)) * Settings.Spacing;
    }
}
