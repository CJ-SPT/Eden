using System.Numerics;

namespace Eden.World.Runtime.Economy;

// Dense SQLite identity ranges use arrays of values. Keep isolated keys sparse, even at the extremes of Int64.
internal sealed class EconomyPagedRows<T>(int pageShift, bool packedPages = false)
    where T : unmanaged
{
    private readonly int _pageSize =
        packedPages && pageShift is < 6 or > 7 ? throw new ArgumentOutOfRangeException(nameof(pageShift)) : 1 << pageShift;
    private readonly Dictionary<long, Page> _pages = [];
    private readonly Dictionary<long, T> _sparse = [];
    private readonly Dictionary<long, int> _sparseCounts = [];

    private int PromotionThreshold => packedPages ? _pageSize / 8 : _pageSize / 2;

    private int Slot(long key) => (int)(key & (_pageSize - 1));

    internal bool ContainsKey(long key) =>
        _pages.TryGetValue(key >> pageShift, out var page) ? page.Contains(Slot(key)) : _sparse.ContainsKey(key);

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
            value = present ? page.Value(slot) : default;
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
        if (count >= PromotionThreshold)
        {
            Promote(number);
        }
    }

    private void Promote(long number)
    {
        Page page;
        try
        {
            page = packedPages ? new PackedPage(_pageSize, _sparseCounts[number]) : new DensePage(_pageSize);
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
        if (page.Count < PromotionThreshold / 2)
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
                    _sparse[first | (uint)slot] = page.Value(slot);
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
            if (page.Count < PromotionThreshold / 2)
            {
                Demote(number, page);
            }
        }
    }

    private abstract class Page
    {
        internal int Count { get; private protected set; }
        internal abstract bool Contains(int slot);
        internal abstract T Value(int slot);
        internal abstract void Set(int slot, T value);
        internal abstract bool Remove(int slot, out T value);
        internal abstract void Clear();
        internal abstract IEnumerable<int> OccupiedSlots();
    }

    private sealed class DensePage(int size) : Page
    {
        private readonly ulong[] _present = new ulong[size / 64];
        private readonly T[] _values = new T[size];

        private static ulong Mask(int slot) => 1UL << (slot % 64);

        internal override bool Contains(int slot) => (_present[slot / 64] & Mask(slot)) != 0;

        internal override T Value(int slot) => _values[slot];

        internal override void Set(int slot, T value)
        {
            if (!Contains(slot))
            {
                _present[slot / 64] |= Mask(slot);
                Count++;
            }
            _values[slot] = value;
        }

        internal override bool Remove(int slot, out T value)
        {
            if (!Contains(slot))
            {
                value = default;
                return false;
            }
            value = _values[slot];
            _present[slot / 64] &= ~Mask(slot);
            Count--;
            return true;
        }

        internal override void Clear()
        {
            Array.Clear(_present);
            Count = 0;
        }

        internal override IEnumerable<int> OccupiedSlots()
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

    // The identity slot and the compact value offset are both local to a small page.
    // Swap the tail row into deleted offsets to keep partially filled pages compact.
    private sealed class PackedPage(int size, int capacity) : Page
    {
        private readonly byte[] _indices = new byte[size];
        private byte[] _slots = new byte[capacity];
        private T[] _values = new T[capacity];

        internal override bool Contains(int slot) => _indices[slot] != 0;

        internal override T Value(int slot) => _values[_indices[slot] - 1];

        internal override void Set(int slot, T value)
        {
            int index = _indices[slot] - 1;
            if (index < 0)
            {
                if (Count == _values.Length)
                {
                    Resize(Math.Min(size, Count + Count / 2 + 1));
                }
                index = Count++;
                _indices[slot] = (byte)(index + 1);
                _slots[index] = (byte)slot;
            }
            _values[index] = value;
        }

        internal override bool Remove(int slot, out T value)
        {
            int index = _indices[slot] - 1;
            if (index < 0)
            {
                value = default;
                return false;
            }

            value = _values[index];
            _indices[slot] = 0;
            int last = --Count;
            if (index < last)
            {
                byte moved = _slots[last];
                _values[index] = _values[last];
                _slots[index] = moved;
                _indices[moved] = (byte)(index + 1);
            }
            if (_values.Length > capacity && Count * 3 <= _values.Length)
            {
                try
                {
                    Resize(Math.Max(capacity, Count * 2));
                }
                catch (OutOfMemoryException)
                {
                    // The deletion has committed to the page. Its larger arrays remain valid.
                }
            }
            return true;
        }

        private void Resize(int length)
        {
            var slots = new byte[length];
            var values = new T[length];
            Array.Copy(_slots, slots, Count);
            Array.Copy(_values, values, Count);
            _slots = slots;
            _values = values;
        }

        internal override void Clear()
        {
            Array.Clear(_indices);
            Count = 0;
        }

        internal override IEnumerable<int> OccupiedSlots()
        {
            for (int slot = 0; slot < _indices.Length; slot++)
            {
                if (_indices[slot] != 0)
                {
                    yield return slot;
                }
            }
        }
    }
}
