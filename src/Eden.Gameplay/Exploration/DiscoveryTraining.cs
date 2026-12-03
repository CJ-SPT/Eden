namespace Eden.Gameplay.Exploration;

public readonly record struct DiscoveryPoint(double X, double Y);

public sealed record DiscoveryPolygon(IReadOnlyList<DiscoveryPoint> Vertices);

public sealed record DiscoverySample(int Key, IReadOnlyList<DiscoveryPolygon> Solution, IReadOnlyList<DiscoveryPoint> Dots);

public sealed record DiscoveryTask(long Sequence, int SampleKey, int? Lesson, bool IsPinned);

public sealed record DiscoveryProgress(
    int Experience,
    bool TutorialComplete,
    int TutorialLevel,
    bool TutorialRewardAvailable,
    int RemainingBonusSamples,
    int Submitted,
    int Passed,
    double Accuracy
);

public sealed record DiscoveryAnswer(bool Skip, IReadOnlyList<DiscoveryPolygon> Polygons, string? TaskId = null);

public sealed record DiscoveryResult(
    DiscoveryTask Task,
    DiscoveryProgress Progress,
    double Score,
    int Experience,
    bool Bonus,
    bool IsReplay
);

public enum DiscoveryTutorialAction
{
    Reset,
    Skip,
    Advance,
    Claim,
}

public interface IDiscoveryTraining
{
    DiscoveryProgress Read(long pilotId);
    DiscoveryTask Issue(long pilotId, int? lesson);
    DiscoveryResult Submit(long pilotId, DiscoveryAnswer answer);
    bool Tutorial(long pilotId, DiscoveryTutorialAction action);
    void PinSample(long pilotId, int? sampleKey);
}

public static class DiscoveryTraining
{
    public const int ImageSize = 384;
    public const int SampleCount = 4096;
    public const int TutorialLessons = 5;
    public const int TutorialExperience = 100;
    public const int BonusSamples = 5;
    public const int MaxPolygons = 8;
    public const int MaxVertices = 64;
    public const int ScoreScale = 1_000_000;
    public const double PassingScore = 0.5;

    private const int VariantsPerCount = SampleCount / 4;
    private const int ScoreGrid = 64;
    private const int SolutionVertices = 10;
    private const int DotsPerPopulation = 160;
    private static readonly int[] s_lessonLayouts = [31, 1125, 1309, 3161, 2199];

    public static int LessonLayout(int lesson) => s_lessonLayouts[lesson];

    public static bool IsLessonLayout(int key) => s_lessonLayouts.Contains(key);

    public static bool Available(int key) => key is >= 0 and < SampleCount;

    public static long ExperienceForRank(int rank) => checked((long)rank * (rank - 1) * 50);

    public static int Rank(int experience) => (int)((1 + Math.Sqrt(1 + experience / 12.5)) / 2);

    public static string TaskId(long pilotId, long sequence) => FormattableString.Invariant($"eden-geometry-{pilotId}-{sequence}");

    public static DiscoverySample Sample(int key)
    {
        if (!Available(key))
        {
            throw new ArgumentOutOfRangeException(nameof(key));
        }
        uint state = (uint)key + 1;
        int populations = 2 + key / VariantsPerCount;
        List<DiscoveryPolygon> shapes = new(populations);
        List<DiscoveryPoint> dots = new(populations * DotsPerPopulation);
        for (int index = 0; index < populations; index++)
        {
            double x = (index % 3 + 0.5) / 3 + 0.09 * (Roll() - 0.5);
            double y = (index / 3 + 0.5) / 2 + 0.14 * (Roll() - 0.5);
            double radiusX = 0.066 + 0.024 * Roll();
            double radiusY = 0.072 + 0.045 * Roll();
            shapes.Add(new(Enumerable.Range(0, SolutionVertices).Select(n => At(n * Math.Tau / SolutionVertices, 1)).ToArray()));
            for (int offset = 0; offset < DotsPerPopulation; offset++)
            {
                dots.Add(At(Math.Tau * Roll(), 0.94 * Math.Sqrt(Roll())));
            }

            DiscoveryPoint At(double angle, double radius) =>
                new(x + radius * radiusX * Math.Cos(angle), y + radius * radiusY * Math.Sin(angle));
        }
        return new(key, shapes, dots);

        double Roll()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state / 4294967296d;
        }
    }

    public static double Score(DiscoverySample sample, DiscoveryAnswer answer)
    {
        if (answer.Skip)
        {
            return 0;
        }
        int union = 0;
        int overlap = 0;
        for (int y = 0; y < ScoreGrid; y++)
        {
            for (int x = 0; x < ScoreGrid; x++)
            {
                DiscoveryPoint point = new((x + 0.5) / ScoreGrid, (y + 0.5) / ScoreGrid);
                bool solution = Contains(sample.Solution, point);
                bool submitted = Contains(answer.Polygons, point);
                if (solution || submitted)
                {
                    union++;
                    if (solution && submitted)
                    {
                        overlap++;
                    }
                }
            }
        }
        int countPenalty = Math.Abs(sample.Solution.Count - answer.Polygons.Count);
        return (double)overlap / union / (1 + countPenalty);
    }

    private static bool Contains(IReadOnlyList<DiscoveryPolygon> polygons, DiscoveryPoint point)
    {
        foreach (var polygon in polygons)
        {
            if (Contains(polygon.Vertices, point))
            {
                return true;
            }
        }
        return false;
    }

    public static void Validate(DiscoveryAnswer answer)
    {
        var polygons = answer.Polygons;
        if (answer.Skip ? polygons.Count != 0 : polygons.Count is < 1 or > MaxPolygons)
        {
            throw new InvalidDataException("Submit separate polygons or skip the sample.");
        }
        foreach (var polygon in polygons)
        {
            var points = polygon.Vertices;
            if (
                points.Count is < 3 or > MaxVertices
                || points.Distinct().Count() != points.Count
                || points.Any(point =>
                    !double.IsFinite(point.X) || !double.IsFinite(point.Y) || point.X is < 0 or > 1 || point.Y is < 0 or > 1
                )
            )
            {
                throw new InvalidDataException("Draw polygons with distinct, normalized vertices.");
            }
            double area = 0;
            for (int edge = 0; edge < points.Count; edge++)
            {
                var first = points[edge];
                var next = points[(edge + 1) % points.Count];
                area += first.X * next.Y - next.X * first.Y;
                for (int other = edge + 2; other < points.Count && (edge != 0 || other != points.Count - 1); other++)
                {
                    if (Intersects(first, next, points[other], points[(other + 1) % points.Count]))
                    {
                        throw new InvalidDataException("Polygon edges must not cross.");
                    }
                }
            }
            if (Math.Abs(area) <= 1e-8)
            {
                throw new InvalidDataException("Draw an area inside each polygon.");
            }
        }
        for (int index = 0; index < polygons.Count; index++)
        {
            for (int other = index + 1; other < polygons.Count; other++)
            {
                if (Overlap(polygons[index].Vertices, polygons[other].Vertices))
                {
                    throw new InvalidDataException("Separate the polygons before submitting.");
                }
            }
        }
    }

    private static bool Overlap(IReadOnlyList<DiscoveryPoint> left, IReadOnlyList<DiscoveryPoint> right)
    {
        if (Contains(left, right[0]) || Contains(right, left[0]))
        {
            return true;
        }
        for (int i = 0; i < left.Count; i++)
        {
            for (int j = 0; j < right.Count; j++)
            {
                if (Intersects(left[i], left[(i + 1) % left.Count], right[j], right[(j + 1) % right.Count]))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool Intersects(DiscoveryPoint a, DiscoveryPoint b, DiscoveryPoint c, DiscoveryPoint d)
    {
        double first = Cross(a, b, c);
        double second = Cross(a, b, d);
        double third = Cross(c, d, a);
        double fourth = Cross(c, d, b);
        return (first > 0) != (second > 0) && (third > 0) != (fourth > 0)
            || first == 0 && OnSegment(a, b, c)
            || second == 0 && OnSegment(a, b, d)
            || third == 0 && OnSegment(c, d, a)
            || fourth == 0 && OnSegment(c, d, b);
    }

    private static bool OnSegment(DiscoveryPoint a, DiscoveryPoint b, DiscoveryPoint p) =>
        p.X >= Math.Min(a.X, b.X) && p.X <= Math.Max(a.X, b.X) && p.Y >= Math.Min(a.Y, b.Y) && p.Y <= Math.Max(a.Y, b.Y);

    private static double Cross(DiscoveryPoint a, DiscoveryPoint b, DiscoveryPoint c) =>
        (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    private static bool Contains(IReadOnlyList<DiscoveryPoint> vertices, DiscoveryPoint point)
    {
        bool inside = false;
        var previous = vertices[^1];
        foreach (var current in vertices)
        {
            if (
                (current.Y > point.Y) != (previous.Y > point.Y)
                && point.X < (previous.X - current.X) * (point.Y - current.Y) / (previous.Y - current.Y) + current.X
            )
            {
                inside = !inside;
            }
            previous = current;
        }
        return inside;
    }
}
