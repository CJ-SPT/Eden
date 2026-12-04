using System.Collections;
using System.Linq.Expressions;
using System.Reflection;

namespace Eden.World.Runtime.Economy;

internal enum EconomyIndexMember
{
    FullKey,
    RowId,
}

internal class EconomyIndex<T>(
    string name,
    Func<T, object?> value,
    IEqualityComparer<object>? comparer = null,
    EconomyIndexMember member = EconomyIndexMember.FullKey,
    bool indexNull = true
)
    where T : class
{
    private static readonly object NullKey = new();
    private readonly Dictionary<object, IBucket> _keys = new(comparer);
    internal string Name => name;

    internal virtual IReadOnlyCollection<EconomyKey> Find(object? key) => _keys.TryGetValue(key ?? NullKey, out var found) ? found : [];

    internal virtual void Clear() => _keys.Clear();

    internal virtual void Add(EconomyKey id, T row) => Add(id, value(row) ?? NullKey);

    private void Add(EconomyKey id, object key)
    {
        if (!indexNull && ReferenceEquals(key, NullKey))
        {
            return;
        }
        if (!_keys.TryGetValue(key, out var keys))
        {
            _keys.Add(
                key,
                member switch
                {
                    EconomyIndexMember.RowId => new RowIdBucket(id.Id),
                    _ => new FullKeyBucket(id),
                }
            );
            return;
        }
        keys.Add(id);
    }

    internal virtual void Remove(EconomyKey id, T row) => Remove(id, value(row) ?? NullKey);

    private void Remove(EconomyKey id, object key)
    {
        if (_keys.TryGetValue(key, out var keys) && keys.Remove(id))
        {
            _keys.Remove(key);
        }
    }

    internal virtual void Replace(EconomyKey id, T before, T after)
    {
        object old = value(before) ?? NullKey;
        object next = value(after) ?? NullKey;
        if (!Equals(old, next))
        {
            Remove(id, old);
            Add(id, next);
        }
    }

    private interface IBucket : IReadOnlyCollection<EconomyKey>
    {
        void Add(EconomyKey id);
        bool Remove(EconomyKey id);
    }

    // Allocate a set only when more than one row shares a membership value.
    private sealed class FullKeyBucket(EconomyKey first) : IBucket
    {
        private EconomyKey _first = first;
        private HashSet<EconomyKey>? _many;
        public int Count => _many?.Count ?? 1;

        public void Add(EconomyKey id)
        {
            if (_many is not null)
            {
                _many.Add(id);
            }
            else if (id != _first)
            {
                _many = [_first, id];
            }
        }

        public bool Remove(EconomyKey id)
        {
            if (_many is null)
            {
                return _first == id;
            }
            _many.Remove(id);
            if (_many.Count == 1)
            {
                _first = _many.Single();
                _many = null;
            }
            return false;
        }

        public IEnumerator<EconomyKey> GetEnumerator()
        {
            if (_many is not null)
            {
                foreach (var id in _many)
                {
                    yield return id;
                }
            }
            else
            {
                yield return _first;
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // Store nearby IDs as offsets to reduce the size of large index memberships.
    // Once widened, a bucket stays wide until it returns to a single member.
    private sealed class RowIdBucket(long first) : IBucket
    {
        private long _first = first;
        private object? _many;

        public int Count =>
            _many switch
            {
                HashSet<int> offsets => offsets.Count,
                HashSet<long> ids => ids.Count,
                _ => 1,
            };

        public void Add(EconomyKey id)
        {
            long row = id.Id;
            if (_many is HashSet<int> offsets)
            {
                if (TryOffset(row, out int offset))
                {
                    offsets.Add(offset);
                    return;
                }
                HashSet<long> expanded = new(offsets.Count + 1);
                foreach (int value in offsets)
                {
                    expanded.Add(Expand(value));
                }
                expanded.Add(row);
                _many = expanded;
                return;
            }
            if (_many is HashSet<long> ids)
            {
                ids.Add(row);
                return;
            }
            if (row != _first)
            {
                _many = TryOffset(row, out int offset) ? new HashSet<int> { 0, offset } : new HashSet<long> { _first, row };
            }
        }

        public bool Remove(EconomyKey id)
        {
            if (_many is HashSet<int> offsets)
            {
                if (TryOffset(id.Id, out int offset) && offsets.Remove(offset) && offsets.Count == 1)
                {
                    _first = Expand(offsets.Single());
                    _many = null;
                }
                return false;
            }
            if (_many is HashSet<long> ids)
            {
                if (ids.Remove(id.Id) && ids.Count == 1)
                {
                    _first = ids.Single();
                    _many = null;
                }
                return false;
            }
            return _first == id.Id;
        }

        private bool TryOffset(long id, out int offset)
        {
            // Reconstruct the original ID before accepting an offset, including across signed overflow.
            offset = unchecked((int)(id - _first));
            return Expand(offset) == id;
        }

        private long Expand(int offset) => unchecked(_first + offset);

        public IEnumerator<EconomyKey> GetEnumerator()
        {
            if (_many is HashSet<int> offsets)
            {
                foreach (int offset in offsets)
                {
                    yield return new(Expand(offset));
                }
            }
            else if (_many is HashSet<long> ids)
            {
                foreach (long id in ids)
                {
                    yield return new(id);
                }
            }
            else
            {
                yield return new(_first);
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

internal sealed class EconomyPredicate(ParameterExpression row, ParameterExpression state) : ExpressionVisitor
{
    protected override Expression VisitMember(MemberExpression node) =>
        node.Expression == row ? Expression.Property(state, node.Member.Name) : base.VisitMember(node);

    protected override Expression VisitParameter(ParameterExpression node) =>
        node == row ? throw new InvalidOperationException("A row argument requires its linked private materialization.") : node;
}

internal static class EconomyCandidates
{
    internal readonly record struct Selection(IEnumerable<EconomyKey> Keys, long UpperBound)
    {
        internal Selection(IReadOnlyCollection<EconomyKey> keys)
            : this(keys, keys.Count) { }
    }

    internal static Selection? Find(
        Expression expression,
        ParameterExpression row,
        Func<string, object?, IReadOnlyCollection<EconomyKey>?> lookup
    )
    {
        if (expression is BinaryExpression { NodeType: ExpressionType.AndAlso } and)
        {
            var left = Find(and.Left, row, lookup);
            if (left is { UpperBound: 0 })
            {
                return left;
            }
            var right = Find(and.Right, row, lookup);
            return left is not { } first ? right
                : right is not { } second || first.UpperBound <= second.UpperBound ? first
                : second;
        }
        if (expression is BinaryExpression { NodeType: ExpressionType.OrElse } or)
        {
            // Either branch can admit a row. An unindexed branch requires the full
            // scan; union only complete candidate sets and keep the final predicate.
            if (Find(or.Left, row, lookup) is not { } left)
            {
                return null;
            }
            if (Find(or.Right, row, lookup) is not { } right)
            {
                return null;
            }
            if (left.UpperBound == 0)
            {
                return right;
            }
            if (right.UpperBound == 0)
            {
                return left;
            }
            // A more selective conjunct (often an item type) can discard the whole region-wide union.
            return new(left.Keys.Union(right.Keys), left.UpperBound + right.UpperBound);
        }
        if (expression is BinaryExpression { NodeType: ExpressionType.Equal } equal)
        {
            var keys = Equal(equal.Left, equal.Right) ?? Equal(equal.Right, equal.Left);
            return keys is null ? null : new(keys);
        }
        if (expression is MethodCallExpression { Method.Name: "Contains" } contains)
        {
            var argument = contains.Arguments.LastOrDefault();
            var collection = contains.Object ?? contains.Arguments.FirstOrDefault();
            if (
                argument is MemberExpression { Expression: var source } member
                && source == row
                && collection is not null
                && Independent(collection, row)
            )
            {
                var values = Expression
                    .Lambda<Func<IEnumerable>>(Expression.Convert(collection, typeof(IEnumerable)))
                    .Compile(preferInterpretation: true)();
                HashSet<EconomyKey> keys = [];
                foreach (var value in values)
                {
                    if (lookup(member.Member.Name, value) is not { } found)
                    {
                        return null;
                    }
                    keys.UnionWith(found);
                }
                return new(keys);
            }
        }
        return null;

        IReadOnlyCollection<EconomyKey>? Equal(Expression first, Expression second)
        {
            if (first is not MemberExpression { Expression: var source } member || source != row)
            {
                return null;
            }
            if (second is ConstantExpression constant)
            {
                return lookup(member.Member.Name, constant.Value);
            }
            if (second is MemberExpression { Member: FieldInfo field, Expression: ConstantExpression { Value: { } target } })
            {
                return lookup(member.Member.Name, field.GetValue(target));
            }
            if (!Independent(second, row))
            {
                return null;
            }
            var value = Expression.Lambda<Func<object?>>(Expression.Convert(second, typeof(object))).Compile(preferInterpretation: true)();
            return lookup(member.Member.Name, value);
        }
    }

    private static bool Independent(Expression expression, ParameterExpression row)
    {
        var visitor = new Dependency(row);
        visitor.Visit(expression);
        return !visitor.Found;
    }

    private sealed class Dependency(ParameterExpression row) : ExpressionVisitor
    {
        internal bool Found { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            Found |= node == row;
            return node;
        }
    }
}
