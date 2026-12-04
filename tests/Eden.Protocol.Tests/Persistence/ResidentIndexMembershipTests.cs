using Eden.World.Runtime.Economy;

namespace Eden.Protocol.Tests.Persistence;

public sealed class ResidentIndexMembershipTests
{
    [Fact]
    public void CompactRowIdsRetainMembershipAcrossGrowthAndWidening()
    {
        const long origin = 2_000_000_000_000;
        long[] nearby = [origin, origin + int.MinValue, origin + int.MaxValue, origin + 1, origin - 1];
        long[] distant = [origin + (long)int.MaxValue + 1, long.MaxValue, long.MinValue];
        EconomyIndex<Entry> index = new(nameof(Entry.Group), row => row.Group, member: EconomyIndexMember.RowId);
        Entry first = new("first");
        Entry second = new("second");

        foreach (long id in nearby)
        {
            index.Add(new(id), first);
        }
        index.Add(new(nearby[1]), first);
        index.Remove(new(distant[0]), first);
        Assert.Equal(nearby, Read(first));

        foreach (long id in distant)
        {
            index.Add(new(id), first);
        }
        index.Add(new(distant[0]), first);
        Assert.Equal(nearby.Concat(distant), Read(first));

        index.Replace(new(long.MaxValue), first, second);
        Assert.Equal([long.MaxValue], Read(second));
        foreach (long id in nearby.Append(distant[0]))
        {
            index.Remove(new(id), first);
        }
        Assert.Equal([long.MinValue], Read(first));

        // The remaining member becomes the anchor for the compact bucket.
        index.Add(new(long.MinValue + 1), first);
        index.Remove(new(long.MinValue), first);
        Assert.Equal([long.MinValue + 1], Read(first));
        index.Remove(new(long.MinValue + 1), first);
        Assert.Empty(Read(first));
        Assert.Equal([long.MaxValue], Read(second));

        long[] Read(Entry entry) => index.Find(entry.Group).Select(key => key.Id).ToArray();
    }

    private sealed record Entry(string Group);
}
