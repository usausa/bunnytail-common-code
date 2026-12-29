namespace BunnyTail.CommonCode;

using System.Collections.Immutable;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[EditorBrowsable(EditorBrowsableState.Never)]
public static class EqualityHelper
{
    // ------------------------------------------------------------
    // Sequence
    // ------------------------------------------------------------

    public static bool SequenceEqual<T>(IEnumerable<T>? a, IEnumerable<T>? b)
    {
        if (a is null)
        {
            return b is null;
        }

        return (b is not null) && a.SequenceEqual(b);
    }

    public static bool SequenceEqual<T>(ImmutableArray<T> a, ImmutableArray<T> b)
    {
        if (a.IsDefault)
        {
            return b.IsDefault;
        }

        return !b.IsDefault && a.AsSpan().SequenceEqual(b.AsSpan());
    }

    public static bool SequenceEqual<T>(ArraySegment<T> a, ArraySegment<T> b)
    {
        if (a.Array is null)
        {
            return b.Array is null;
        }

        return (b.Array is not null) && ((ReadOnlySpan<T>)a).SequenceEqual(b);
    }

    public static bool ArrayEqual<T>(Array? a, Array? b)
    {
        if (a is null)
        {
            return b is null;
        }

        if (b is null)
        {
            return false;
        }

        for (var i = 0; i < a.Rank; i++)
        {
            if (a.GetLength(i) != b.GetLength(i))
            {
                return false;
            }
        }

        return AsSpan<T>(a).SequenceEqual(AsSpan<T>(b));
    }

    private static ReadOnlySpan<T> AsSpan<T>(Array array) =>
        MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<byte, T>(ref MemoryMarshal.GetArrayDataReference(array)), array.Length);

    // ------------------------------------------------------------
    // Dictionary
    // ------------------------------------------------------------

    public static bool DictionaryEqual<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>>? a, IEnumerable<KeyValuePair<TKey, TValue>>? b)
        where TKey : notnull
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if ((a is null) || (b is null))
        {
            return false;
        }

        if ((a.GetType() == typeof(Dictionary<TKey, TValue>)) && (b.GetType() == typeof(Dictionary<TKey, TValue>)))
        {
            return DictionaryEqualCore((Dictionary<TKey, TValue>)a, (Dictionary<TKey, TValue>)b);
        }

        using var left = a.GetEnumerator();
        using var right = b.GetEnumerator();
        while (left.MoveNext())
        {
            if (!right.MoveNext())
            {
                return false;
            }

            var x = left.Current;
            var y = right.Current;
            var isSameKey = EqualityComparer<TKey>.Default.Equals(x.Key, y.Key);
            if (!isSameKey || !EqualityComparer<TValue>.Default.Equals(x.Value, y.Value))
            {
                return DictionaryRestEqual(left, right, isSameKey, 0);
            }
        }

        return !right.MoveNext();
    }

    private static bool DictionaryEqualCore<TKey, TValue>(Dictionary<TKey, TValue> a, Dictionary<TKey, TValue> b)
        where TKey : notnull
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        if (a.Count == 0)
        {
            return true;
        }

        var left = a.GetEnumerator();
        var right = b.GetEnumerator();
        for (var rest = a.Count; left.MoveNext() && right.MoveNext(); rest--)
        {
            var x = left.Current;
            var y = right.Current;
            var isSameKey = EqualityComparer<TKey>.Default.Equals(x.Key, y.Key);
            if (!isSameKey || !EqualityComparer<TValue>.Default.Equals(x.Value, y.Value))
            {
                if (!CanLookUp(a.Comparer) || !CanLookUp(b.Comparer))
                {
                    return DictionaryRestEqual(left, right, isSameKey, rest);
                }

                if (isSameKey)
                {
                    return false;
                }

                do
                {
                    y = right.Current;
                    if (!a.TryGetValue(y.Key, out var value) || !EqualityComparer<TValue>.Default.Equals(value, y.Value))
                    {
                        return false;
                    }
                }
                while (right.MoveNext());

                return true;
            }
        }

        return true;
    }

    private static bool DictionaryRestEqual<TKey, TValue>(
        IEnumerator<KeyValuePair<TKey, TValue>> left,
        IEnumerator<KeyValuePair<TKey, TValue>> right,
        bool isSameKey,
        int capacity)
        where TKey : notnull
    {
        var values = new Dictionary<ValueTuple<TKey>, TValue>(capacity);
        do
        {
            var x = left.Current;
            if (!values.TryAdd(ValueTuple.Create(x.Key), x.Value))
            {
                using var rest = GetRest(values, left).GetEnumerator();
                return rest.MoveNext() && UnorderedRestEqual(rest, right, 0);
            }
        }
        while (left.MoveNext());

        if (isSameKey)
        {
            return false;
        }

        do
        {
            var y = right.Current;
            if (!values.Remove(ValueTuple.Create(y.Key), out var value) || !EqualityComparer<TValue>.Default.Equals(value, y.Value))
            {
                return false;
            }
        }
        while (right.MoveNext());

        return values.Count == 0;
    }

    private static IEnumerable<KeyValuePair<TKey, TValue>> GetRest<TKey, TValue>(Dictionary<ValueTuple<TKey>, TValue> values, IEnumerator<KeyValuePair<TKey, TValue>> left)
        where TKey : notnull
    {
        foreach (var (key, value) in values)
        {
            yield return new(key.Item1, value);
        }

        do
        {
            yield return left.Current;
        }
        while (left.MoveNext());
    }

    public static int GetDictionaryHashCode<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>> source)
        where TKey : notnull
    {
        var hash = 0;
        foreach (var item in source)
        {
            hash = unchecked(hash + GetItemHashCode(item));
        }

        return hash;
    }

    public static int GetDictionaryHashCode<TKey, TValue>(Dictionary<TKey, TValue> source)
        where TKey : notnull
    {
        if (source.GetType() != typeof(Dictionary<TKey, TValue>))
        {
            return GetDictionaryHashCode((IEnumerable<KeyValuePair<TKey, TValue>>)source);
        }

        var hash = 0;
        if (source.Count == 0)
        {
            return hash;
        }

        var items = source.GetEnumerator();
        while (items.MoveNext())
        {
            hash = unchecked(hash + GetItemHashCode(items.Current));
        }

        return hash;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetItemHashCode<TKey, TValue>(KeyValuePair<TKey, TValue> item)
        where TKey : notnull =>
        !RuntimeHelpers.IsReferenceOrContainsReferences<TValue>() && (default(TValue) is IEquatable<TValue> or Enum)
            ? HashCode.Combine(item.Key, item.Value)
            : HashCode.Combine(item.Key);

    // ------------------------------------------------------------
    // Unordered
    // ------------------------------------------------------------

    public static bool UnorderedEqual<T>(IEnumerable<T>? a, IEnumerable<T>? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if ((a is null) || (b is null))
        {
            return false;
        }

        if ((a.GetType() == typeof(HashSet<T>)) && (b.GetType() == typeof(HashSet<T>)))
        {
            return HashSetEqual((HashSet<T>)a, (HashSet<T>)b);
        }

        using var left = a.GetEnumerator();
        using var right = b.GetEnumerator();
        while (left.MoveNext())
        {
            if (!right.MoveNext())
            {
                return false;
            }

            if (!EqualityComparer<T>.Default.Equals(left.Current, right.Current))
            {
                return UnorderedRestEqual(left, right, 0);
            }
        }

        return !right.MoveNext();
    }

    private static bool HashSetEqual<T>(HashSet<T> a, HashSet<T> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        if (a.Count == 0)
        {
            return true;
        }

        var left = a.GetEnumerator();
        var right = b.GetEnumerator();
        for (var rest = a.Count; left.MoveNext() && right.MoveNext(); rest--)
        {
            if (!EqualityComparer<T>.Default.Equals(left.Current, right.Current))
            {
                if (!CanLookUp(a.Comparer) || !CanLookUp(b.Comparer))
                {
                    return UnorderedRestEqual(left, right, rest);
                }

                do
                {
                    if (!a.Contains(right.Current))
                    {
                        return false;
                    }
                }
                while (right.MoveNext());

                return true;
            }
        }

        return true;
    }

    private static bool UnorderedRestEqual<T>(IEnumerator<T> left, IEnumerator<T> right, int capacity)
    {
        var counts = new Dictionary<ValueTuple<T>, int>(capacity);
        var balance = 0;
        do
        {
            CollectionsMarshal.GetValueRefOrAddDefault(counts, ValueTuple.Create(left.Current), out _)++;
            balance++;
        }
        while (left.MoveNext());

        do
        {
            ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(counts, ValueTuple.Create(right.Current), out _);
            if (count == 0)
            {
                return false;
            }

            count--;
            balance--;
        }
        while (right.MoveNext());

        return balance == 0;
    }

    public static int GetUnorderedHashCode<T>(IEnumerable<T> source)
    {
        var hash = 0;
        foreach (var item in source)
        {
            hash = unchecked(hash + (item is null ? 0 : EqualityComparer<T>.Default.GetHashCode(item)));
        }

        return hash;
    }

    public static int GetUnorderedHashCode<T>(HashSet<T> source)
    {
        if (source.GetType() != typeof(HashSet<T>))
        {
            return GetUnorderedHashCode((IEnumerable<T>)source);
        }

        var hash = 0;
        if (source.Count == 0)
        {
            return hash;
        }

        var items = source.GetEnumerator();
        while (items.MoveNext())
        {
            var item = items.Current;
            hash = unchecked(hash + (item is null ? 0 : EqualityComparer<T>.Default.GetHashCode(item)));
        }

        return hash;
    }

    private static bool CanLookUp<T>(IEqualityComparer<T> comparer) =>
        (!RuntimeHelpers.IsReferenceOrContainsReferences<T>() || (typeof(T) == typeof(string))) &&
        (ReferenceEquals(comparer, EqualityComparer<T>.Default) || ReferenceEquals(comparer, StringComparer.Ordinal));
}
