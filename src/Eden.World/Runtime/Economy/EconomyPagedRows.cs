using System.Numerics;

namespace Eden.World.Runtime.Economy;

// Dense SQLite identity ranges use arrays of values. Keep isolated keys sparse, even at the extremes of Int64.
internal sealed class EconomyPagedRows<T>(int pageShift)
    where T : unmanaged
{
    private readonly int _pageSize = 1 << pageShift;
    private readonly Dictionary<long, Page> _pages = [];
    private readonly Dictionary<long, T> _sparse = [];
    private readonly Dictionary<long, int> _sparseCounts = [];

    private int Slot(long key) => (int)(key & (_pageSize - 1));

    internal IEnumerable<long> Keys
    {
        get
        {
            foreach (long key in _sparse.Keys)
            {
                yield return key;
            }
            foreach (var (number, page) in _pages)
            {
                long first = number << pageShift;
                foreach (int slot in page.OccupiedSlots())
                {
                    yield return first | (uint)slot;
                }
            }
        }
    }

    internal bool TryGetValue(long key, out T value)
    {
        if (_pages.TryGetValue(key >> pageShift, out var page))
        {
            int slot = Slot(key);
            bool present = page.Contains(slot);
            value = present ? page.Values[slot] : default;
            return present;
        }
        return _sparse.TryGetValue(key, out value);
    }

    internal void Set(long key, T value)
    {
        long number = key >> pageShift;
        if (_pages.TryGetValue(number, out var page))
        {
            page.Set(Slot(key), value);
            return;
        }
        if (_sparse.ContainsKey(key))
        {
            _sparse[key] = value;
            return;
        }
        int count = _sparseCounts.GetValueOrDefault(number) + 1;
        if (count == 1)
        {
            _sparseCounts.EnsureCapacity(_sparseCounts.Count + 1);
        }
        _sparse.Add(key, value);
        _sparseCounts[number] = count;
        if (count >= _pageSize / 2)
        {
            Promote(number);
        }
    }

    private void Promote(long number)
    {
        Page page;
        try
        {
            page = new(_pageSize);
            _pages.EnsureCapacity(_pages.Count + 1);
        }
        catch (OutOfMemoryException)
        {
            // Repacking is optional. Keep every value addressable through the sparse map.
            return;
        }
        long first = number << pageShift;
        for (int slot = 0; slot < _pageSize; slot++)
        {
            if (_sparse.TryGetValue(first | (uint)slot, out var saved))
            {
                page.Set(slot, saved);
            }
        }
        _pages.Add(number, page);
        for (int slot = 0; slot < _pageSize; slot++)
        {
            if (page.Contains(slot))
            {
                _sparse.Remove(first | (uint)slot);
            }
        }
        _sparseCounts.Remove(number);
    }

    internal bool Remove(long key, out T value)
    {
        long number = key >> pageShift;
        if (!_pages.TryGetValue(number, out var page))
        {
            if (!_sparse.Remove(key, out value))
            {
                return false;
            }
            int count = _sparseCounts[number] - 1;
            if (count == 0)
            {
                _sparseCounts.Remove(number);
            }
            else
            {
                _sparseCounts[number] = count;
            }
            return true;
        }
        int slot = Slot(key);
        if (!page.Remove(slot, out value))
        {
            return false;
        }
        // A different demotion threshold keeps a batch of neighboring inserts/deletes from thrashing.
        if (page.Count < _pageSize / 4)
        {
            Demote(number, page);
        }
        return true;
    }

    private void Demote(long number, Page page)
    {
        if (page.Count > 0)
        {
            try
            {
                _sparse.EnsureCapacity(_sparse.Count + page.Count);
                _sparseCounts.EnsureCapacity(_sparseCounts.Count + 1);
            }
            catch (OutOfMemoryException)
            {
                // Leave values in the dense page until repacking can succeed.
                return;
            }
            long first = number << pageShift;
            for (int slot = 0; slot < _pageSize; slot++)
            {
                if (page.Contains(slot))
                {
                    _sparse[first | (uint)slot] = page.Values[slot];
                }
            }
            _sparseCounts[number] = page.Count;
        }
        _pages.Remove(number);
    }

    internal void Clear()
    {
        _pages.Clear();
        _sparse.Clear();
        _sparseCounts.Clear();
    }

    // A committed SQL refresh can reuse dense arrays. Only values seen again become visible.
    internal void BeginReload()
    {
        _sparse.Clear();
        _sparseCounts.Clear();
        foreach (var page in _pages.Values)
        {
            page.Clear();
        }
    }

    internal void FinishReload()
    {
        // Removing a Dictionary entry does not invalidate its enumerator.
        foreach (var (number, page) in _pages)
        {
            if (page.Count < _pageSize / 4)
            {
                Demote(number, page);
            }
        }
    }

    private sealed class Page(int size)
    {
        private readonly ulong[] _present = new ulong[size / 64];
        internal T[] Values { get; } = new T[size];
        internal int Count { get; private set; }

        private static ulong Mask(int slot) => 1UL << (slot % 64);

        internal bool Contains(int slot) => (_present[slot / 64] & Mask(slot)) != 0;

        internal void Set(int slot, T value)
        {
            if (!Contains(slot))
            {
                _present[slot / 64] |= Mask(slot);
                Count++;
            }
            Values[slot] = value;
        }

        internal bool Remove(int slot, out T value)
        {
            if (!Contains(slot))
            {
                value = default;
                return false;
            }
            value = Values[slot];
            _present[slot / 64] &= ~Mask(slot);
            Count--;
            return true;
        }

        internal void Clear()
        {
            Array.Clear(_present);
            Count = 0;
        }

        internal IEnumerable<int> OccupiedSlots()
        {
            for (int word = 0; word < _present.Length; word++)
            {
                ulong occupied = _present[word];
                while (occupied != 0)
                {
                    yield return word * 64 + BitOperations.TrailingZeroCount(occupied);
                    occupied &= occupied - 1;
                }
            }
        }
    }
}
