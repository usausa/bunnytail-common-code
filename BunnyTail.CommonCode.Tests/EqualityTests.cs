// ReSharper disable GrammarMistakeInComment
namespace BunnyTail.CommonCode;

using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;

[GenerateEquality]
internal partial struct StructData
{
    public int Id { get; set; }
    public string Name { get; set; }
}

[GenerateEquality]
internal readonly partial struct ReadOnlyStructData
{
    public ReadOnlyStructData(int value, string label)
    {
        Value = value;
        Label = label;
    }

    public int Value { get; }
    public string Label { get; }
}

[GenerateEquality(DeepCollectionEquality = true)]
internal readonly partial struct CollectionStructData
{
    public List<int> Items { get; init; }
}

[GenerateEquality]
public partial class EqualityMoneyData
{
    public decimal Amount { get; init; }
    public string Currency { get; init; } = default!;

    [IgnoreEquality]
    public DateTime CapturedAt { get; init; }
}

[GenerateEquality(GenerateOperators = true, DeepCollectionEquality = true)]
public sealed partial class EqualityTaggedData
{
#pragma warning disable CA1819
    public string Name { get; init; } = default!;

    public string[] Tags { get; init; } = [];
#pragma warning restore CA1819
}

[GenerateEquality]
public partial class EqualityBaseAccount
{
    public int Id { get; init; }
}

[GenerateEquality]
public partial class EqualityMemberAccount : EqualityBaseAccount
{
    public string Name { get; init; } = default!;
}

public class EqualityShadowBase
{
    public int Value { get; init; }
}

[GenerateEquality]
public partial class EqualityShadowDerived : EqualityShadowBase
{
    public new string Value { get; init; } = default!;
}

[GenerateEquality]
public partial class EqualityIndexedData
{
    private readonly Dictionary<string, string> map = [];

    public string Name { get; init; } = default!;

    public string this[string key]
    {
        get => map[key];
        set => map[key] = value;
    }
}

public class EqualityHiddenBase
{
    public string Token { get; init; } = default!;
}

[GenerateEquality]
public partial class EqualityHiddenDerived : EqualityHiddenBase
{
    [IgnoreEquality]
    public new int Token { get; init; }

    public string Label { get; init; } = default!;
}

[GenerateEquality]
// ReSharper disable once PartialTypeWithSinglePart
internal partial record struct RecordStructData(int X);

[GenerateEquality(DeepCollectionEquality = true)]
internal sealed partial class EqualityEnumerableData
{
    public List<int> Values { get; init; } = [];
}

[GenerateEquality(DeepCollectionEquality = true)]
internal sealed partial class EqualityUnorderedData
{
    public HashSet<int> Set { get; init; } = [];

    public Dictionary<string, int> Map { get; init; } = [];
}

[GenerateEquality(DeepCollectionEquality = true)]
internal sealed partial class EqualityNullableSetData
{
    public HashSet<string?> Set { get; init; } = [];
}

[GenerateEquality]
internal sealed partial class EqualityReferenceData
{
    public List<int> Values { get; init; } = [];
}

[GenerateEquality(DeepCollectionEquality = true)]
internal sealed partial class EqualityInterfaceData
{
    public int Id { get; init; }

    public Lazy<int>? Lazy { get; init; }

    public IDictionary<string, int>? Map { get; init; }

    public ISet<int>? Set { get; init; }

    public IReadOnlyList<int>? List { get; init; }
}

[GenerateEquality(DeepCollectionEquality = true)]
internal sealed partial class EqualityMapData<TKey, TValue>
    where TKey : notnull
{
    public IReadOnlyDictionary<TKey, TValue>? Map { get; init; }
}

[GenerateEquality(DeepCollectionEquality = true)]
internal sealed partial class EqualitySetData<T>
{
    public IReadOnlySet<T>? Set { get; init; }
}

internal sealed class EqualityPairs<TKey, TValue>(params KeyValuePair<TKey, TValue>[] items) : IReadOnlyDictionary<TKey, TValue>
{
    public int Count => items.Length;

    public IEnumerable<TKey> Keys => items.Select(static x => x.Key);

    public IEnumerable<TValue> Values => items.Select(static x => x.Value);

    public TValue this[TKey key] => throw new NotSupportedException();

    public bool ContainsKey(TKey key) => throw new NotSupportedException();

    public bool TryGetValue(TKey key, out TValue value) => throw new NotSupportedException();

    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => items.AsEnumerable().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

internal sealed class EqualityVisibleMap : Dictionary<string, int>, IEnumerable<KeyValuePair<string, int>>
{
    IEnumerator<KeyValuePair<string, int>> IEnumerable<KeyValuePair<string, int>>.GetEnumerator()
    {
        foreach (var item in this)
        {
            if (item.Value >= 0)
            {
                yield return item;
            }
        }
    }
}

internal sealed class EqualityVisibleSet : HashSet<int>, IEnumerable<int>
{
    IEnumerator<int> IEnumerable<int>.GetEnumerator()
    {
        foreach (var item in this)
        {
            if (item >= 0)
            {
                yield return item;
            }
        }
    }
}

internal sealed class EqualityDerivedSet<T> : HashSet<T>;

internal sealed class EqualityCounter
{
    public int EqualsCount { get; set; }

    public int HashCount { get; set; }
}

internal sealed class EqualityCountedItem
{
    private readonly int id;

    private readonly EqualityCounter counter;

    public EqualityCountedItem(int id, EqualityCounter counter)
    {
        this.id = id;
        this.counter = counter;
    }

    public override bool Equals(object? obj)
    {
        counter.EqualsCount++;
        return (obj is EqualityCountedItem other) && (id == other.id);
    }

    public override int GetHashCode()
    {
        counter.HashCount++;
        return id;
    }
}

[GenerateEquality]
internal sealed partial class EqualityMutableItem
{
    public int Id { get; set; }
}

[GenerateEquality]
public partial record EqualityRecordData(int Id, [property: IgnoreEquality] DateTime CapturedAt);

public sealed record EqualityDerivedRecordData(int Id, DateTime CapturedAt, string Extra) : EqualityRecordData(Id, CapturedAt);

#pragma warning disable CA1819
[GenerateEquality(DeepCollectionEquality = true)]
public sealed partial record EqualitySealedRecordData(string Name, int[] Items);
#pragma warning restore CA1819

[GenerateEquality]
internal partial record struct EqualityRecordStructData(int X, [property: IgnoreEquality] int Ignored);

public class EqualityTests
{
    [Fact]
    public void WhenSetHasSameContentsInDifferentOrderThenEquals()
    {
        // Arrange
        var a = new EqualityUnorderedData { Set = [1, 2, 3], Map = new() { ["a"] = 1, ["b"] = 2 } };
        var b = new EqualityUnorderedData { Set = [3, 2, 1], Map = new() { ["b"] = 2, ["a"] = 1 } };

        // Act & Assert
        Assert.True(a.Equals(b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void WhenSetContentDiffersThenNotEquals()
    {
        // Arrange
        var a = new EqualityUnorderedData { Set = [1, 2, 3] };
        var b = new EqualityUnorderedData { Set = [1, 2, 4] };

        // Act & Assert
        Assert.False(a.Equals(b));
    }

    [Fact]
    public void WhenSetContainsNullThenComparedByContent()
    {
        // Arrange
        var a = new EqualityNullableSetData { Set = [null, "a"] };
        var b = new EqualityNullableSetData { Set = ["a", null] };
        var c = new EqualityNullableSetData { Set = ["a", "b"] };
        var derived = new EqualityNullableSetData { Set = new EqualityDerivedSet<string?> { "a", null } };

        // Act & Assert
        Assert.True(a.Equals(b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.False(a.Equals(c));
        Assert.True(a.Equals(derived));
        Assert.Equal(a.GetHashCode(), derived.GetHashCode());
    }

    [Fact]
    public void WhenMapValueDiffersThenNotEquals()
    {
        // Arrange
        var a = new EqualityUnorderedData { Map = new() { ["a"] = 1 } };
        var b = new EqualityUnorderedData { Map = new() { ["a"] = 2 } };

        // Act & Assert
        Assert.False(a.Equals(b));
    }

    public static TheoryData<string, string> MapTypes => new MatrixTheoryData<string, string>(MapTypeNames, MapTypeNames);

    private static readonly string[] MapTypeNames = ["Dictionary", "IgnoreCase", "Sorted", "Concurrent", "Immutable", "Frozen", "ReadOnly", "Pairs"];

    [Theory]
    [MemberData(nameof(MapTypes))]
    public void WhenMapsOfAnyTypeThenComparedByContents(string leftType, string rightType)
    {
        // Arrange
        var data = CreateMapData(leftType, new("a", 1), new("b", 2), new("c", 3));
        var same = CreateMapData(rightType, new("c", 3), new("b", 2), new("a", 1));
        EqualityMapData<string, int>[] others =
        [
            CreateMapData(rightType, new("a", 0), new("b", 2), new("c", 3)),
            CreateMapData(rightType, new("a", 1), new("b", 2), new("c", 0)),
            CreateMapData(rightType, new("c", 0), new("b", 2), new("a", 1)),
            CreateMapData(rightType, new("x", 1), new("b", 2), new("c", 3)),
            CreateMapData(rightType, new("a", 1), new("b", 2), new("x", 3)),
            CreateMapData(rightType, new("a", 1), new("b", 2)),
            CreateMapData(rightType, new("a", 1), new("b", 2), new("c", 3), new("d", 4)),
            CreateMapData(rightType, new("d", 4), new("c", 3), new("b", 2), new("a", 1)),
            CreateMapData(rightType)
        ];

        // Act & Assert
        Assert.True(data.Equals(same));
        Assert.True(same.Equals(data));
        Assert.Equal(data.GetHashCode(), same.GetHashCode());
        Assert.True(CreateMapData(leftType).Equals(CreateMapData(rightType)));
        Assert.False(CreateMapData(leftType, new KeyValuePair<string, int>("a", 1)).Equals(CreateMapData(rightType, new KeyValuePair<string, int>("b", 1))));
        Assert.All(others, x => Assert.False(data.Equals(x)));
        Assert.All(others, x => Assert.False(x.Equals(data)));
    }

    private static EqualityMapData<string, int> CreateMapData(string type, params KeyValuePair<string, int>[] items) =>
        new()
        {
            Map = type switch
            {
                "Dictionary" => new Dictionary<string, int>(items),
                "IgnoreCase" => new Dictionary<string, int>(items, StringComparer.OrdinalIgnoreCase),
                "Sorted" => new SortedDictionary<string, int>(new Dictionary<string, int>(items), StringComparer.Ordinal),
                "Concurrent" => new ConcurrentDictionary<string, int>(items),
                "Immutable" => ImmutableDictionary.CreateRange(items),
                "Frozen" => items.ToFrozenDictionary(),
                "ReadOnly" => new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(items)),
                _ => new EqualityPairs<string, int>(items)
            }
        };

    public static TheoryData<string, string> SetTypes => new MatrixTheoryData<string, string>(SetTypeNames, SetTypeNames);

    private static readonly string[] SetTypeNames = ["HashSet", "IgnoreCase", "Sorted", "Immutable", "Frozen"];

    [Theory]
    [MemberData(nameof(SetTypes))]
    public void WhenSetsOfAnyTypeThenComparedByContents(string leftType, string rightType)
    {
        // Arrange
        var data = CreateSetData(leftType, "a", "b", "c");
        var same = CreateSetData(rightType, "c", "b", "a");
        EqualitySetData<string>[] others =
        [
            CreateSetData(rightType, "x", "b", "c"),
            CreateSetData(rightType, "a", "b", "x"),
            CreateSetData(rightType, "a", "b"),
            CreateSetData(rightType, "a", "b", "c", "d"),
            CreateSetData(rightType, "d", "c", "b", "a"),
            CreateSetData(rightType)
        ];

        // Act & Assert
        Assert.True(data.Equals(same));
        Assert.True(same.Equals(data));
        Assert.Equal(data.GetHashCode(), same.GetHashCode());
        Assert.True(CreateSetData(leftType).Equals(CreateSetData(rightType)));
        Assert.False(CreateSetData(leftType, "a").Equals(CreateSetData(rightType, "b")));
        Assert.All(others, x => Assert.False(data.Equals(x)));
        Assert.All(others, x => Assert.False(x.Equals(data)));
    }

    private static EqualitySetData<string> CreateSetData(string type, params string[] items) =>
        new()
        {
            Set = type switch
            {
                "HashSet" => new HashSet<string>(items),
                "IgnoreCase" => new HashSet<string>(items, StringComparer.OrdinalIgnoreCase),
                "Sorted" => new SortedSet<string>(items, StringComparer.Ordinal),
                "Immutable" => ImmutableHashSet.Create(items),
                _ => items.ToFrozenSet()
            }
        };

    [Fact]
    public void WhenDeepCollectionEqualityIsNotSetThenCollectionsAreComparedByReference()
    {
        // Arrange
        List<int> values = [1, 2];
        var data = new EqualityReferenceData { Values = values };

        // Act & Assert
        Assert.True(data.Equals(new EqualityReferenceData { Values = values }));
        Assert.False(data.Equals(new EqualityReferenceData { Values = [1, 2] }));
    }

    [Fact]
    public void WhenCollectionsAreDeclaredAsInterfaceThenComparedByContents()
    {
        // Arrange
        var lazy = new Lazy<int>(1);
        var data = CreateInterfaceData(1, lazy, ["a", "b"], [1, 2], [1, 2]);
        var same = CreateInterfaceData(1, lazy, ["b", "a"], [2, 1], [1, 2]);
        EqualityInterfaceData[] others =
        [
            CreateInterfaceData(2, lazy, ["a", "b"], [1, 2], [1, 2]),
            CreateInterfaceData(1, new Lazy<int>(1), ["a", "b"], [1, 2], [1, 2]),
            CreateInterfaceData(1, lazy, ["a", "c"], [1, 2], [1, 2]),
            CreateInterfaceData(1, lazy, ["a", "b"], [1, 3], [1, 2]),
            CreateInterfaceData(1, lazy, ["a", "b"], [1, 2], [2, 1])
        ];

        // Act & Assert
        Assert.True(data.Equals(same));
        Assert.Equal(data.GetHashCode(), same.GetHashCode());
        Assert.All(others, x => Assert.False(data.Equals(x)));
    }

    private static EqualityInterfaceData CreateInterfaceData(int id, Lazy<int> lazy, IEnumerable<string> keys, IEnumerable<int> set, int[] list) =>
        new()
        {
            Id = id,
            Lazy = lazy,
            Map = keys.ToDictionary(static x => x, static x => x.Length),
            Set = set.ToHashSet(),
            List = list
        };

    [Fact]
    public void WhenOnlyOneCollectionIsNullThenNotEquals()
    {
        // Arrange
        var list = new CollectionStructData { Items = [] };
        var nullList = default(CollectionStructData);
        var map = CreateMapData("Dictionary");
        var nullMap = new EqualityMapData<string, int>();
        var set = CreateSetData("HashSet");
        var nullSet = new EqualitySetData<string>();

        // Act & Assert
        Assert.False(list.Equals(nullList));
        Assert.False(nullList.Equals(list));
        Assert.True(nullList.Equals(default));
        Assert.False(map.Equals(nullMap));
        Assert.False(nullMap.Equals(map));
        Assert.True(nullMap.Equals(new EqualityMapData<string, int>()));
        Assert.False(set.Equals(nullSet));
        Assert.False(nullSet.Equals(set));
        Assert.True(nullSet.Equals(new EqualitySetData<string>()));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void WhenComparerIgnoresCaseThenStillComparedByCase(bool isLeftIgnored, bool isRightIgnored)
    {
        // Arrange
        var leftComparer = isLeftIgnored ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var rightComparer = isRightIgnored ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var map = new EqualityMapData<string, int> { Map = new Dictionary<string, int>(leftComparer) { ["A"] = 1, ["b"] = 2 } };
        var sameMap = new EqualityMapData<string, int> { Map = new Dictionary<string, int>(rightComparer) { ["b"] = 2, ["A"] = 1 } };
        var otherMap = new EqualityMapData<string, int> { Map = new Dictionary<string, int>(rightComparer) { ["b"] = 2, ["a"] = 1 } };
        var set = new EqualitySetData<string> { Set = new HashSet<string>(leftComparer) { "A", "b" } };
        var sameSet = new EqualitySetData<string> { Set = new HashSet<string>(rightComparer) { "b", "A" } };
        var otherSet = new EqualitySetData<string> { Set = new HashSet<string>(rightComparer) { "b", "a" } };

        // Act & Assert
        Assert.True(map.Equals(sameMap));
        Assert.Equal(map.GetHashCode(), sameMap.GetHashCode());
        Assert.False(map.Equals(otherMap));
        Assert.False(otherMap.Equals(map));
        Assert.True(set.Equals(sameSet));
        Assert.Equal(set.GetHashCode(), sameSet.GetHashCode());
        Assert.False(set.Equals(otherSet));
        Assert.False(otherSet.Equals(set));
    }

    [Fact]
    public void WhenMapHasEqualKeysThenPairsAreCounted()
    {
        // Arrange
        var data = CreateEqualKeyMap(new("a", 1), new("a", 2), new("b", 3));
        EqualityMapData<string, int>[] same =
        [
            CreateEqualKeyMap(new("a", 2), new("a", 1), new("b", 3)),
            CreateEqualKeyMap(new("b", 3), new("a", 1), new("a", 2)),
            new() { Map = new EqualityPairs<string, int>(new("a", 2), new("b", 3), new("a", 1)) }
        ];
        EqualityMapData<string, int>[] others =
        [
            CreateEqualKeyMap(new("a", 1), new("a", 1), new("b", 3)),
            CreateEqualKeyMap(new("a", 2), new("a", 2), new("b", 3)),
            CreateEqualKeyMap(new("a", 1), new("b", 3), new("b", 3)),
            CreateEqualKeyMap(new("a", 1), new("c", 2), new("b", 3)),
            CreateEqualKeyMap(new("a", 2), new("b", 3)),
            new() { Map = new EqualityPairs<string, int>(new("a", 2), new("a", 1), new("b", 3), new("a", 1)) }
        ];

        // Act & Assert
        Assert.All(same, x => Assert.True(data.Equals(x)));
        Assert.All(same, x => Assert.True(x.Equals(data)));
        Assert.All(same, x => Assert.Equal(data.GetHashCode(), x.GetHashCode()));
        Assert.All(others, x => Assert.False(data.Equals(x)));
        Assert.All(others, x => Assert.False(x.Equals(data)));
        Assert.False(CreateMapData("Dictionary", new("a", 1), new("b", 3)).Equals(CreateEqualKeyMap(new("b", 3), new("b", 3))));
        Assert.False(CreateEqualKeyMap(new("b", 3), new("b", 3)).Equals(CreateMapData("Dictionary", new("a", 1), new("b", 3))));
    }

    private static EqualityMapData<string, int> CreateEqualKeyMap(params KeyValuePair<string, int>[] items)
    {
        var map = new Dictionary<string, int>(ReferenceEqualityComparer.Instance);
        foreach (var (key, value) in items)
        {
            map.Add(new string(key.AsSpan()), value);
        }

        return new EqualityMapData<string, int> { Map = map };
    }

    [Fact]
    public void WhenSetHasEqualItemsThenItemsAreCounted()
    {
        // Arrange
        var data = CreateEqualItemSet("a", "a", "b");
        var same = CreateEqualItemSet("b", "a", "a");
        EqualitySetData<string>[] others =
        [
            CreateEqualItemSet("a", "b", "b"),
            CreateEqualItemSet("b", "a", "b"),
            CreateEqualItemSet("a", "a", "c"),
            CreateEqualItemSet("a", "b"),
            CreateSetData("HashSet", "a", "b"),
            CreateSetData("Sorted", "a", "b", "c")
        ];

        // Act & Assert
        Assert.True(data.Equals(same));
        Assert.Equal(data.GetHashCode(), same.GetHashCode());
        Assert.All(others, x => Assert.False(data.Equals(x)));
        Assert.All(others, x => Assert.False(x.Equals(data)));
        Assert.False(CreateSetData("HashSet", "a", "b").Equals(CreateEqualItemSet("b", "b")));
        Assert.False(CreateEqualItemSet("b", "b").Equals(CreateSetData("HashSet", "a", "b")));
    }

    private static EqualitySetData<string> CreateEqualItemSet(params string[] items) =>
        new() { Set = new HashSet<string>(items.Select(static x => new string(x.AsSpan())), ReferenceEqualityComparer.Instance) };

    [Fact]
    public void WhenItemChangedAfterAddedThenComparedByCurrentContents()
    {
        // Arrange
        var (set, map) = CreateData(1, 2, 1);
        var (duplicatedSet, duplicatedMap) = CreateData(1, 2, 2);
        var (sameSet, sameMap) = CreateData(3, 1, 2);

        // Act & Assert
        Assert.False(set.Equals(duplicatedSet));
        Assert.False(duplicatedSet.Equals(set));
        Assert.True(set.Equals(sameSet));
        Assert.True(sameSet.Equals(set));
        Assert.False(map.Equals(duplicatedMap));
        Assert.False(duplicatedMap.Equals(map));
        Assert.True(map.Equals(sameMap));
        Assert.True(sameMap.Equals(map));

        static (EqualitySetData<EqualityMutableItem> Set, EqualityMapData<EqualityMutableItem, int> Map) CreateData(int first, int second, int changed)
        {
            var item = new EqualityMutableItem { Id = first };
            var other = new EqualityMutableItem { Id = second };
            var data = (
                new EqualitySetData<EqualityMutableItem> { Set = new HashSet<EqualityMutableItem> { item, other } },
                new EqualityMapData<EqualityMutableItem, int> { Map = new Dictionary<EqualityMutableItem, int> { [item] = 0, [other] = 0 } });
            item.Id = changed;
            return data;
        }
    }

    [Fact]
    public void WhenDerivedTypeHidesItemsThenVisibleItemsAreCompared()
    {
        // Arrange
        var map = new EqualityMapData<string, int> { Map = new EqualityVisibleMap { ["a"] = 1, ["b"] = -1 } };
        var visibleMap = new EqualityMapData<string, int> { Map = new EqualityVisibleMap { ["c"] = -2, ["d"] = -3, ["a"] = 1 } };
        var plainMap = new EqualityMapData<string, int> { Map = new Dictionary<string, int> { ["a"] = 1 } };
        var set = new EqualitySetData<int> { Set = new EqualityVisibleSet { 1, -1 } };
        var visibleSet = new EqualitySetData<int> { Set = new EqualityVisibleSet { -2, -3, 1 } };
        var plainSet = new EqualitySetData<int> { Set = new HashSet<int> { 1 } };
        var declared = new EqualityUnorderedData { Map = new EqualityVisibleMap { ["a"] = 1, ["b"] = -1 }, Set = new EqualityVisibleSet { 1, -1 } };
        var plainDeclared = new EqualityUnorderedData { Map = new() { ["a"] = 1 }, Set = [1] };

        // Act & Assert
        Assert.True(map.Equals(visibleMap));
        Assert.True(map.Equals(plainMap));
        Assert.True(plainMap.Equals(map));
        Assert.Equal(map.GetHashCode(), plainMap.GetHashCode());
        Assert.True(set.Equals(visibleSet));
        Assert.True(set.Equals(plainSet));
        Assert.True(plainSet.Equals(set));
        Assert.Equal(set.GetHashCode(), plainSet.GetHashCode());
        Assert.True(declared.Equals(plainDeclared));
        Assert.True(plainDeclared.Equals(declared));
        Assert.Equal(declared.GetHashCode(), plainDeclared.GetHashCode());
    }

    [Fact]
    public void WhenKeyIsNullThenComparedByContents()
    {
        // Arrange
        var data = new EqualityMapData<string, int> { Map = new EqualityPairs<string, int>(new(null!, 1), new("a", 2)) };
        var same = new EqualityMapData<string, int> { Map = new EqualityPairs<string, int>(new("a", 2), new(null!, 1)) };
        var other = new EqualityMapData<string, int> { Map = new EqualityPairs<string, int>(new("a", 2), new("b", 1)) };

        // Act & Assert
        Assert.True(data.Equals(same));
        Assert.Equal(data.GetHashCode(), same.GetHashCode());
        Assert.False(data.Equals(other));
        Assert.False(other.Equals(data));
    }

    [Fact]
    public void WhenSameCollectionInstanceThenEqualsWithoutComparingItems()
    {
        // Arrange
        var counter = new EqualityCounter();
        var map = new Dictionary<int, EqualityCountedItem> { [1] = new(1, counter) };
        var set = new HashSet<EqualityCountedItem> { new(1, counter) };

        // Act
        var mapResult = new EqualityMapData<int, EqualityCountedItem> { Map = map }.Equals(new EqualityMapData<int, EqualityCountedItem> { Map = map });
        var setResult = new EqualitySetData<EqualityCountedItem> { Set = set }.Equals(new EqualitySetData<EqualityCountedItem> { Set = set });

        // Assert
        Assert.True(mapResult);
        Assert.True(setResult);
        Assert.Equal(0, counter.EqualsCount);
    }

    [Theory]
    [InlineData("Dictionary")]
    [InlineData("IgnoreCase")]
    [InlineData("Sorted")]
    public void WhenMapsAreComparedThenEachValueIsComparedOnce(string type)
    {
        // Arrange
        var counter = new EqualityCounter();
        var data = CreateCountedMap(type, counter, 1, 2, 3, 4);
        var same = CreateCountedMap(type, counter, 1, 2, 3, 4);
        var reversed = CreateCountedMap(type == "Sorted" ? "Pairs" : type, counter, 4, 3, 2, 1);
        var different = CreateCountedMap(type, counter, 0, 2, 3, 4);

        // Act & Assert
        Assert.Equal((true, 4), Compare(same));
        Assert.Equal((true, 4), Compare(reversed));
        Assert.Equal((false, 1), Compare(different));

        (bool Result, int Count) Compare(EqualityMapData<string, EqualityCountedItem> other)
        {
            counter.EqualsCount = 0;
            return (data.Equals(other), counter.EqualsCount);
        }
    }

    private static EqualityMapData<string, EqualityCountedItem> CreateCountedMap(string type, EqualityCounter counter, params int[] ids)
    {
        var items = ids.Select(x => KeyValuePair.Create(x is 0 or 1 ? "a" : $"key{x}", new EqualityCountedItem(x, counter))).ToArray();
        return new EqualityMapData<string, EqualityCountedItem>
        {
            Map = type switch
            {
                "Dictionary" => new Dictionary<string, EqualityCountedItem>(items),
                "IgnoreCase" => new Dictionary<string, EqualityCountedItem>(items, StringComparer.OrdinalIgnoreCase),
                "Sorted" => new SortedDictionary<string, EqualityCountedItem>(new Dictionary<string, EqualityCountedItem>(items), StringComparer.Ordinal),
                _ => new EqualityPairs<string, EqualityCountedItem>(items)
            }
        };
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenSetsAreInSameOrderThenEachItemIsComparedOnce(bool isHashSet)
    {
        // Arrange
        var counter = new EqualityCounter();
        EqualityCountedItem[] items = [new(1, counter), new(2, counter), new(3, counter)];
        EqualityCountedItem[] sameItems = [new(1, counter), new(2, counter), new(3, counter)];
        var data = new EqualitySetData<EqualityCountedItem> { Set = isHashSet ? new HashSet<EqualityCountedItem>(items) : ImmutableHashSet.Create(items) };
        var same = new EqualitySetData<EqualityCountedItem> { Set = isHashSet ? new HashSet<EqualityCountedItem>(sameItems) : ImmutableHashSet.Create(sameItems) };
        counter.EqualsCount = 0;
        counter.HashCount = 0;

        // Act
        var result = data.Equals(same);

        // Assert
        Assert.True(result);
        Assert.Equal(3, counter.EqualsCount);
        Assert.Equal(0, counter.HashCount);
    }

    [Fact]
    public void GetHashCodeOfMapDoesNotReadReferenceValues()
    {
        // Arrange
        var counter = new EqualityCounter();
        var map = new EqualityMapData<int, EqualityCountedItem> { Map = new Dictionary<int, EqualityCountedItem> { [1] = new(1, counter) } };
        var tupleMap = new EqualityMapData<int, (int, EqualityCountedItem)> { Map = new Dictionary<int, (int, EqualityCountedItem)> { [1] = (1, new(1, counter)) } };

        // Act
        _ = map.GetHashCode();
        _ = tupleMap.GetHashCode();

        // Assert
        Assert.Equal(0, counter.HashCount);
    }

    [Fact]
    public void GetHashCodeOfMapDependsOnKeysAndStructValues()
    {
        // Arrange
        static int Hash<TValue>(params KeyValuePair<int, TValue>[] items) =>
            new EqualityMapData<int, TValue> { Map = new Dictionary<int, TValue>(items) }.GetHashCode();

        // Act & Assert
        Assert.NotEqual(Hash<string>(new(1, "a"), new(4, "b")), Hash<string>(new(2, "a"), new(3, "b")));
        Assert.NotEqual(Hash<int>(new(1, 1), new(2, 2)), Hash<int>(new(1, 1), new(2, 3)));
        Assert.NotEqual(Hash<DayOfWeek>(new(1, DayOfWeek.Monday), new(2, DayOfWeek.Monday)), Hash<DayOfWeek>(new(1, DayOfWeek.Monday), new(2, DayOfWeek.Friday)));
        Assert.NotEqual(new EqualityUnorderedData { Map = new() { ["a"] = 1 } }.GetHashCode(), new EqualityUnorderedData { Map = new() { ["a"] = 2 } }.GetHashCode());
    }

    [Fact]
    public void GetHashCodeOfSetDependsOnItems()
    {
        Assert.NotEqual(new EqualitySetData<int> { Set = new HashSet<int> { 1 } }.GetHashCode(), new EqualitySetData<int> { Set = new HashSet<int> { 2 } }.GetHashCode());
        Assert.NotEqual(new EqualityUnorderedData { Set = [1] }.GetHashCode(), new EqualityUnorderedData { Set = [2] }.GetHashCode());
    }

    [Fact]
    public void EqualsOfDictionaryAndHashSetDoesNotAllocate()
    {
        // Arrange
        var data = new EqualityUnorderedData { Set = [1, 2, 3], Map = new() { ["a"] = 1, ["b"] = 2 } };
        var same = new EqualityUnorderedData { Set = [1, 2, 3], Map = new() { ["a"] = 1, ["b"] = 2 } };
        var reversed = new EqualityUnorderedData { Set = [3, 2, 1], Map = new(StringComparer.Ordinal) { ["b"] = 2, ["a"] = 1 } };
        var different = new EqualityUnorderedData { Set = [3, 2, 1], Map = new() { ["b"] = 2, ["a"] = 0 } };
        var expected = (data.Equals(same), data.Equals(reversed), data.Equals(different));

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = (data.Equals(same), data.Equals(reversed), data.Equals(different));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert
        Assert.Equal((true, true, false), expected);
        Assert.Equal(expected, result);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void WhenSameValuesThenEquals()
    {
        // Arrange
        var a = new EqualityMoneyData { Amount = 1.5m, Currency = "USD" };
        var b = new EqualityMoneyData { Amount = 1.5m, Currency = "USD" };

        // Act
        var result = a.Equals(b);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void WhenDifferentValuesThenNotEquals()
    {
        // Arrange
        var a = new EqualityMoneyData { Amount = 1.5m, Currency = "USD" };
        var b = new EqualityMoneyData { Amount = 2.0m, Currency = "USD" };

        // Act
        var result = a.Equals(b);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void WhenIgnoredPropertyDiffersThenEquals()
    {
        // Arrange
        var a = new EqualityMoneyData { Amount = 1m, Currency = "USD", CapturedAt = DateTime.MinValue };
        var b = new EqualityMoneyData { Amount = 1m, Currency = "USD", CapturedAt = DateTime.MaxValue };

        // Act
        var result = a.Equals(b);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void GetHashCodeConsistentWithEquals()
    {
        // Arrange
        var a = new EqualityMoneyData { Amount = 1.5m, Currency = "USD" };
        var b = new EqualityMoneyData { Amount = 1.5m, Currency = "USD" };

        // Act
        var hashA = a.GetHashCode();
        var hashB = b.GetHashCode();

        // Assert
        Assert.Equal(hashA, hashB);
    }

    [Fact]
    public void GetHashCodeDependsOnValues()
    {
        // Arrange
        var data = new EqualityTaggedData { Name = "x", Tags = ["a"] };
        var otherName = new EqualityTaggedData { Name = "y", Tags = ["a"] };
        var otherTags = new EqualityTaggedData { Name = "x", Tags = ["b"] };

        // Act & Assert
        Assert.NotEqual(data.GetHashCode(), otherName.GetHashCode());
        Assert.NotEqual(data.GetHashCode(), otherTags.GetHashCode());
    }

    [Fact]
    public void GetHashCodeWithNullCollections()
    {
        // Arrange
        var tagged = new EqualityTaggedData { Name = "x", Tags = null! };
        var unordered = new EqualityUnorderedData { Set = null!, Map = null! };

        // Act & Assert
        Assert.Equal(tagged.GetHashCode(), new EqualityTaggedData { Name = "x", Tags = null! }.GetHashCode());
        Assert.Equal(unordered.GetHashCode(), new EqualityUnorderedData { Set = null!, Map = null! }.GetHashCode());
    }

    [Fact]
    public void OperatorEqualWhenSameValues()
    {
        // Arrange
        var a = new EqualityTaggedData { Name = "x", Tags = ["a", "b"] };
        var b = new EqualityTaggedData { Name = "x", Tags = ["a", "b"] };

        // Act & Assert
        Assert.True(a == b);
        Assert.False(a != b);
    }

    [Fact]
    public void OperatorNotEqualWhenDifferentTags()
    {
        // Arrange
        var a = new EqualityTaggedData { Name = "x", Tags = ["a"] };
        var b = new EqualityTaggedData { Name = "x", Tags = ["b"] };

        // Act
        var result = a != b;

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void DeepCollectionEqualityWithNullTags()
    {
        // Arrange
        var a = new EqualityTaggedData { Name = "x", Tags = null! };
        var b = new EqualityTaggedData { Name = "x", Tags = null! };

        // Act
        var result = a == b;

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void WhenInheritedThenComparesOwnAndInheritedMembers()
    {
        // Arrange
        var a = new EqualityMemberAccount { Id = 1, Name = "Alice" };
        var b = new EqualityMemberAccount { Id = 1, Name = "Alice" };
        var differentInherited = new EqualityMemberAccount { Id = 2, Name = "Alice" };
        var differentOwn = new EqualityMemberAccount { Id = 1, Name = "Bob" };

        // Act & Assert
        Assert.True(a.Equals(b));
        Assert.False(a.Equals(differentInherited)); // Detects difference in inherited Id (flat comparison)
        Assert.False(a.Equals(differentOwn));       // Detects difference in own Name
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void WhenComparedAsBaseTypeThenComparesDerivedMembers()
    {
        // Arrange
        EqualityBaseAccount a = new EqualityMemberAccount { Id = 1, Name = "Alice" };
        EqualityBaseAccount b = new EqualityMemberAccount { Id = 1, Name = "Alice" };
        EqualityBaseAccount differentOwn = new EqualityMemberAccount { Id = 1, Name = "Bob" };
        var baseAccount = new EqualityBaseAccount { Id = 1 };
        var list = new List<EqualityBaseAccount> { a };

        // Act & Assert
        Assert.True(a.Equals(b));
        Assert.True(a == b);
        Assert.Equal(0, list.IndexOf(b));
        Assert.False(a.Equals(differentOwn));
        Assert.False(a == differentOwn);
        Assert.Equal(-1, list.IndexOf(differentOwn));
        Assert.False(a.Equals(baseAccount));
        Assert.False(baseAccount.Equals(a));
    }

    [Fact]
    public void EqualsOfBaseTypeIsSealedInDerivedType()
    {
        // Act
        var equals = typeof(EqualityMemberAccount).GetMethod(nameof(Equals), [typeof(EqualityBaseAccount)]);

        // Assert
        Assert.NotNull(equals);
        Assert.Equal(typeof(EqualityMemberAccount), equals.DeclaringType);
        Assert.True(equals.IsFinal);
    }

    [Fact]
    public void WhenBasePropertyShadowedThenUsesDerivedDeclaration()
    {
        // Arrange
        var a = new EqualityShadowDerived { Value = "x" };
        var b = new EqualityShadowDerived { Value = "x" };
        var c = new EqualityShadowDerived { Value = "y" };

        // Act & Assert
        Assert.True(a.Equals(b));
        Assert.False(a.Equals(c));
    }

    [Fact]
    public void WhenTypeHasIndexerThenIndexerIsExcluded()
    {
        // Arrange
        var a = new EqualityIndexedData { Name = "x" };
        var b = new EqualityIndexedData { Name = "x" };
        a["k"] = "1";
        b["k"] = "2"; // Indexer content differs but is excluded from comparison

        // Act
        var result = a.Equals(b);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void WhenBasePublicHiddenByIgnoredNewThenNameIsExcluded()
    {
        // Arrange
        // The fact that this type compiles is itself a regression guard (changing to opt-in registration would pass int to EqualityComparer<string> and fail to compile)
        var a = new EqualityHiddenDerived { Token = 1, Label = "L" };
        var b = new EqualityHiddenDerived { Token = 2, Label = "L" };
        var c = new EqualityHiddenDerived { Token = 1, Label = "M" };

        // Act & Assert
        Assert.True(a.Equals(b));  // Hidden Token is excluded from comparison
        Assert.False(a.Equals(c)); // Determined by Label
    }

    [Fact]
    public void StructDataSameValuesThenEquals()
    {
        // Arrange
        var a = new StructData { Id = 1, Name = "Alice" };
        var b = new StructData { Id = 1, Name = "Alice" };

        // Act & Assert
        Assert.True(a.Equals(b));
        Assert.True(a == b);
        Assert.False(a != b);
    }

    [Fact]
    public void StructDataDifferentValuesThenNotEquals()
    {
        // Arrange
        var a = new StructData { Id = 1, Name = "Alice" };
        var b = new StructData { Id = 2, Name = "Alice" };

        // Act & Assert
        Assert.False(a.Equals(b));
        Assert.False(a == b);
        Assert.True(a != b);
    }

    [Fact]
    public void StructDataGetHashCodeConsistentWithEquals()
    {
        // Arrange
        var a = new StructData { Id = 42, Name = "Bob" };
        var b = new StructData { Id = 42, Name = "Bob" };

        // Act & Assert
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void StructDataEquatableInterfaceWorks()
    {
        // Arrange
        var a = new StructData { Id = 7, Name = "X" };
        var b = new StructData { Id = 7, Name = "X" };

        // Act & Assert — verify IEquatable<StructData> is callable via interface dispatch
        // Box through object so the static analyzer cannot infer the concrete type
        object boxed = a;
        Assert.True(((IEquatable<StructData>)boxed).Equals(b));
    }

    [Fact]
    public void StructDataEqualsObjectWithDifferentTypeFalse()
    {
        // Arrange
        var a = new StructData { Id = 1, Name = "A" };

        // Act & Assert
        // ReSharper disable once SuspiciousTypeConversion.Global
        Assert.False(a.Equals(obj: "not a StructData"));
    }

    [Fact]
    public void ReadOnlyStructDataSameValuesThenEquals()
    {
        // Arrange
        var a = new ReadOnlyStructData(10, "hello");
        var b = new ReadOnlyStructData(10, "hello");

        // Act & Assert
        Assert.True(a.Equals(b));
        Assert.True(a == b);
    }

    [Fact]
    public void ReadOnlyStructDataDifferentValuesThenNotEquals()
    {
        // Arrange
        var a = new ReadOnlyStructData(10, "hello");
        var b = new ReadOnlyStructData(99, "hello");

        // Act & Assert
        Assert.False(a.Equals(b));
        Assert.False(a == b);
        Assert.True(a != b);
    }

    [Fact]
    public void CollectionStructDataSameElementsDifferentInstancesThenEquals()
    {
        // Arrange
        var a = new CollectionStructData { Items = [1, 2, 3] };
        var b = new CollectionStructData { Items = [1, 2, 3] };

        // Act & Assert — DeepCollectionEquality compares element-by-element
        Assert.True(a.Equals(b));
    }

    [Fact]
    public void WhenRecordStructSameValuesThenEquals()
    {
        // Arrange
        var a = new RecordStructData(5);
        var b = new RecordStructData(5);
        var c = new RecordStructData(6);

        // Act & Assert
        Assert.True(a == b);
        Assert.True(a.Equals(b));
        Assert.False(a == c);
    }

    [Fact]
    public void EnumerableDataSameElementsDifferentListInstancesThenEquals()
    {
        // Arrange
        var a = new EqualityEnumerableData { Values = [10, 20, 30] };
        var b = new EqualityEnumerableData { Values = [10, 20, 30] };

        // Act & Assert — IsCollectionType fix: IEnumerable<T> itself is recognised as collection
        Assert.True(a.Equals(b));
    }

    [Fact]
    public void WhenRecordIgnoredPropertyDiffersThenEquals()
    {
        // Arrange
        var a = new EqualityRecordData(1, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var b = new EqualityRecordData(1, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));

        // Act & Assert
        Assert.True(a == b);
        Assert.True(a.Equals(b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void WhenRecordComparedWithDerivedRecordThenNotEquals()
    {
        // Arrange
        var time = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var a = new EqualityRecordData(1, time);
        EqualityRecordData b = new EqualityDerivedRecordData(1, time, "extra");

        // Act & Assert
        Assert.False(a.Equals(b));
        Assert.False(b.Equals(a));
    }

    [Fact]
    public void WhenSealedRecordCollectionContentsSameThenEquals()
    {
        // Arrange
        var a = new EqualitySealedRecordData("name", [1, 2]);
        var b = new EqualitySealedRecordData("name", [1, 2]);

        // Act & Assert
        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void WhenRecordStructIgnoredPropertyDiffersThenEquals()
    {
        // Arrange
        var a = new EqualityRecordStructData(1, 2);
        var b = new EqualityRecordStructData(1, 3);

        // Act & Assert
        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }
}
