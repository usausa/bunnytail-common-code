namespace BunnyTail.CommonCode;

using BunnyTail.CommonCode.Generator;

using Microsoft.CodeAnalysis.CSharp;

public class GeneratedCodeTests
{
    // ------------------------------------------------------------
    // Member selection
    // ------------------------------------------------------------

    [Fact]
    public void StaticMembersAreNotUsed()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            [GenerateToString]
            public partial class Money
            {
                public static Money Zero { get; } = new();

                public decimal Amount { get; set; }
            }

            [GenerateDeepClone]
            public partial class Settings : IDeepCloneable<Settings>
            {
                public static int Version { get; set; }

                public int Value { get; set; }
            }

            public class KeyedBase
            {
                [CompareKey]
                public int Id { get; set; }
            }

            [GenerateCompareTo]
            public partial class KeyedDerived : KeyedBase
            {
                [CompareKey]
                public static int Bias { get; set; }

                [CompareKey(Order = 1)]
                public string Name { get; set; } = "";
            }

            [GenerateCompareTo]
            public partial class KeyedByField
            {
                [CompareKey]
                public int Id;
            }

            public static class Program
            {
                public static string Run() =>
                    new Money { Amount = 1 }.Equals(new Money { Amount = 1 }) + "/" +
                    new Settings { Value = 3 }.DeepClone().Value + "/" +
                    new KeyedDerived { Id = 2, Name = "a" }.CompareTo(new KeyedDerived { Id = 1, Name = "b" }) + "/" +
                    new KeyedByField { Id = 1 }.CompareTo(new KeyedByField { Id = 2 });
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True/3/1/-1", result);
    }

    [Fact]
    public void MemberHiddenByDerivedDeclarationIsNotUsed()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base
            {
                public int Value { get; set; }

                public string Label { get; set; } = "";
            }

            [GenerateToString]
            public partial class DerivedStatic : Base
            {
                public static new int Value { get; set; }
            }

            [GenerateEquality]
            public partial class DerivedField : Base
            {
                public new long Label;
            }

            public static class Program
            {
                public static string Run() =>
                    new DerivedStatic { Label = "x" } + "/" +
                    new DerivedField { Value = 1, Label = 1 }.Equals(new DerivedField { Value = 1, Label = 2 });
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("DerivedStatic { Label = x }/True", result);
    }

    [Fact]
    public void PropertyOverridingOnlySetterIsUsed()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base
            {
                public virtual int Id { get; set; }

                public virtual int Count { get; set; }
            }

            public class Middle : Base
            {
                public override int Count
                {
                    set => base.Count = value * 10;
                }
            }

            [GenerateToString]
            [GenerateEquality]
            [GenerateCompareTo]
            public partial class Data : Middle
            {
                [CompareKey]
                public override int Id
                {
                    set => base.Id = value + 1;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Id = 1, Count = 2 };
                    return $"{data} {data.Equals(new Data { Id = 1, Count = 2 })} {data.Equals(new Data { Id = 2, Count = 2 })} {data.Equals(new Data { Id = 1, Count = 3 })} {data.CompareTo(new Data { Id = 2 })}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Data { Count = 20, Id = 2 } True False False -1", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.OtherFrameworkProject)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void AttributesOfOverriddenPropertyAreInherited(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;
            using Common = BunnyTail.CommonCode;

            namespace Library;

            public partial class Entity<T>
            {
                [CompareKeyAttribute(Order = 2)]
                public virtual int Id { get; set; }

                [BunnyTail.CommonCode.CompareKey(Order = 1)]
                [ToStringFormat("D3")]
                public virtual int Code { get; set; }

                [Common::IgnoreToString, ShallowClone]
                public virtual List<int>? Shared { get; set; }

                [IgnoreEquality]
                public virtual partial T Cache { get; set; }

                private T? cache;

                [IgnoreClone]
                public virtual partial T Cache { get => cache!; set => cache = value; }
            }

            public class DerivedEntity : Entity<int>
            {
                public override int Id { get; set; }
            }
            """;
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;
            using Library;

            namespace Test;

            [GenerateToString]
            [GenerateEquality]
            [GenerateDeepClone]
            [GenerateCompareTo]
            public partial class Data : DerivedEntity, IDeepCloneable<Data>
            {
                public override int Id { get; set; }

                public override int Code { get; set; }

                public override List<int>? Shared { get; set; }

                public override int Cache { get; set; }
            }

            [GenerateToString]
            [GenerateEquality]
            [GenerateDeepClone]
            public partial class HidingData : DerivedEntity, IDeepCloneable<HidingData>
            {
                public new int Code { get; set; }

                public new List<int>? Shared { get; set; }

                public new int Cache { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Id = 1, Code = 2, Shared = [3], Cache = 4 };
                    var clone = data.DeepClone();
                    var hiding = new HidingData { Id = 1, Code = 2, Shared = [3], Cache = 4 };
                    var hidingClone = hiding.DeepClone();
                    return $"{data} {data.Equals(clone)} {clone.Cache} {ReferenceEquals(data.Shared, clone.Shared)} {data.CompareTo(new Data { Id = 2, Code = 1 })} {data.CompareTo(new Data { Id = 2, Code = 2 })} " +
                           $"{hiding} {hiding.Equals(new HidingData { Id = 1, Code = 2, Shared = hiding.Shared })} {hidingClone.Cache} {ReferenceEquals(hiding.Shared, hidingClone.Shared)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("Data { Id = 1, Code = 002, Cache = 4 } True 0 True 1 -1 HidingData { Id = 1, Code = 2, Shared = [3], Cache = 4 } False 4 False", result);
    }

    [Fact]
    public void KeywordNamesAreEscaped()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            [GenerateEquality]
            public partial class Style
            {
                public string @class { get; set; } = "";
            }

            public interface IHandler
            {
                string Handle(string @event);
            }

            public sealed class Handler : IHandler
            {
                public string Handle(string @event) => "handled:" + @event;
            }

            [GenerateDelegateTo]
            public partial class HandlerFacade : IHandler
            {
                [DelegateTo]
                private readonly IHandler @base = new Handler();
            }

            public static class Program
            {
                public static string Run() =>
                    new Style { @class = "x" } + "/" + new Style { @class = "x" }.Equals(new Style { @class = "x" }) + "/" + new HandlerFacade().Handle("e");
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Style { class = x }/True/handled:e", result);
    }

    [Fact]
    public void MembersNamedLikeGeneratedVariablesAreUsed()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            [GenerateDeepClone]
            [GenerateCompareTo]
            public partial class Data : IDeepCloneable<Data>, IComparable<Data>
            {
                public int[] item { get; set; } = [];

                public int[] hash { get; set; } = [];

                public int[] handler { get; set; } = [];

                [CompareKey]
                public int other { get; set; }

                [CompareKey(Order = 1)]
                public int clone { get; set; }
            }

            public static class Program
            {
                private static Data Create(int value) => new() { item = [1, value], hash = [2], handler = [3], other = 4, clone = 5 };

                public static string Run()
                {
                    var data = Create(1);
                    var clone = data.DeepClone();
                    return $"{data.Equals(clone)} {data.GetHashCode() == clone.GetHashCode()} {data.CompareTo(clone)} {data.Equals(Create(2))} {clone}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True 0 False Data { item = [1, 1], hash = [2], handler = [3], other = 4, clone = 5 }", result);
    }

    [Fact]
    public void NullableTypeArgumentsAreKept()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class Doc
            {
                public Dictionary<string, object?> Values { get; init; } = new();

                public List<string?> Tags { get; init; } = new();
            }

            [GenerateDeepClone]
            public partial class Draft : IDeepCloneable<Draft>
            {
                public List<string?>? Tags { get; set; } = new();

                public string?[] Names { get; set; } = [];
            }

            [GenerateCompareTo]
            public partial class Key
            {
                [CompareKey]
                public string? Name { get; set; }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Empty(problems);
    }

    // ------------------------------------------------------------
    // ToString
    // ------------------------------------------------------------

    [Fact]
    public void ToStringOfValueTypesIsNotNullChecked()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Shapes
            {
                public (int X, int Y) Point { get; set; }

                public KeyValuePair<string, int> Pair { get; set; }

                public ImmutableArray<int> Items { get; set; } = ImmutableArray<int>.Empty;
            }

            [GenerateToString]
            public partial class Config
            {
                public Dictionary<string, int> Values { get; set; } = new() { ["a"] = 1 };

                public List<(int X, int Y)> Points { get; set; } = [(1, 2)];
            }

            public static class Program
            {
                public static string Run() => new Shapes { Point = (1, 2), Pair = new("a", 1) } + "/" + new Config();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Shapes { Point = (1, 2), Pair = [a, 1], Items = [] }/Config { Values = [[a, 1]], Points = [(1, 2)] }", result);
    }

    [Fact]
    public void ToStringLiteralWithControlCharacterIsEscaped()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Masked
            {
                [ToStringFormat(MaskPattern = "a\nb")]
                public string Secret { get; set; } = "";
            }

            public static class Program
            {
                public static string Run() => new Masked().ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Masked { Secret = a\nb }", result);
    }

    [Fact]
    public void ToStringIgnoresFormatOfTypeNotFormattable()
    {
        // Arrange
        const string source =
            """
            #pragma warning disable BTCC0108
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public ref partial struct Data
            {
                [ToStringFormat("X2")]
                public string Name { get; set; }

                [ToStringFormat("X2", MaxLength = 2)]
                public string Short { get; set; }

                [ToStringFormat("X2", MaxLength = 2)]
                public bool Flag { get; set; }

                [ToStringFormat("X2", MaskChar = '*')]
                public bool? None { get; set; }

                [ToStringFormat("X2", MaskPattern = "##**")]
                public (int, int) Pair { get; set; }

                [ToStringFormat("X2", MaskPattern = "**##")]
                public int[] Values { get; set; }

                [ToStringFormat("X2")]
                public ReadOnlySpan<char> Text { get; set; }

                [ToStringFormat("X2", MaxLength = 2)]
                public Span<char> Buffer { get; set; }
            }

            public static class Program
            {
                public static string Run() =>
                    new Data { Name = "abc", Short = "abc", Flag = true, Pair = (1, 2), Values = [1], Text = "abc", Buffer = new[] { 'a', 'b', 'c' } }.ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Data { Name = abc, Short = ab, Flag = Tr, None = null, Pair = (1**, Values = **[], Text = abc, Buffer = ab }", result);
    }

    [Fact]
    public void ToStringUsesFormatOfTypeParameter()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data<T>
                where T : struct
            {
                [ToStringFormat("X4")]
                public T Value { get; set; }

                [ToStringFormat("X4")]
                public T? Nullable { get; set; }

                [ToStringFormat("X4", MaxLength = 3)]
                public T? Short { get; set; }
            }

            public static class Program
            {
                public static string Run() =>
                    new Data<int> { Value = 255, Nullable = 255, Short = 255 } + "/" + new Data<bool> { Value = true, Nullable = true, Short = true };
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Data<int> { Value = 00FF, Nullable = 00FF, Short = 00F }/Data<bool> { Value = True, Nullable = True, Short = Tru }", result);
    }

    [Fact]
    public void ToStringUsesFormatOfTypeMadeFormattableByOtherGenerator()
    {
        // Arrange
        const string otherSource =
            """
            #nullable enable
            using System;

            namespace Test;

            partial struct Id : IFormattable
            {
                public string ToString(string? format, IFormatProvider? provider) => Value.ToString(format, provider);
            }

            partial class Code : IFormattable
            {
                public string ToString(string? format, IFormatProvider? provider) => Value.ToString(format, provider);
            }

            public sealed class Made : IFormattable
            {
                public string ToString(string? format, IFormatProvider? provider) => 5.ToString(format, provider);
            }
            """;
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public partial struct Id
            {
                public int Value { get; set; }
            }

            public partial class Code
            {
                public int Value { get; set; }
            }

            public sealed class SubCode : Code;

            public partial struct Plain
            {
                public override string ToString() => "plain";
            }

            [GenerateToString]
            public partial class Data
            {
                [ToStringFormat("D4")]
                public Id Whole { get; set; } = new() { Value = 1 };

                [ToStringFormat("D4", MaxLength = 3)]
                public Id Short { get; set; } = new() { Value = 20 };

                [ToStringFormat("D4", MaskPattern = "**##")]
                public Id? Masked { get; set; } = new Id { Value = 3 };

                [ToStringFormat("D4", MaxLength = 3)]
                public Id? None { get; set; }

                [ToStringFormat("D4", MaxLength = 3)]
                public SubCode Derived { get; set; } = new() { Value = 40 };

                [ToStringFormat("D4", MaxLength = 4)]
                public Made Made { get; set; } = new();

                [ToStringFormat("D4", MaxLength = 3)]
                public Plain Plain { get; set; }
            }

            public static class Program
            {
                public static string Run() => new Data().ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(otherSource, source);

        // Assert
        Assert.Equal("Data { Whole = 0001, Short = 002, Masked = **03, None = null, Derived = 004, Made = 0005, Plain = pla }", result);
    }

    [Fact]
    public void ToStringOfCyclicReferenceThrowsInsufficientExecutionStack()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Node
            {
                public Node? Next { get; set; }
            }

            [GenerateToString]
            public partial struct Bag
            {
                public List<object> Items { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var node = new Node();
                    node.Next = node;
                    var items = new List<object>();
                    var bag = new Bag { Items = items };
                    items.Add(bag);
                    return Format(node) + "/" + Format(bag);
                }

                private static string Format(object value)
                {
                    try
                    {
                        return value.ToString()!;
                    }
                    catch (InsufficientExecutionStackException)
                    {
                        return "stopped";
                    }
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("stopped/stopped", result);
    }

    // ------------------------------------------------------------
    // DeepClone
    // ------------------------------------------------------------

    [Fact]
    public void DeepCloneOfDerivedTypeCopiesBaseMembersAndIsVirtual()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Person : IDeepCloneable<Person>
            {
                public string Name { get; set; } = "";
            }

            [GenerateDeepClone]
            public partial class Employee : Person, IDeepCloneable<Employee>
            {
                public string Company { get; set; } = "";
            }

            public static class Program
            {
                public static string Run()
                {
                    var employee = new Employee { Name = "Alice", Company = "Contoso" };
                    var clone = employee.DeepClone();
                    Person person = employee;
                    var viaBase = person.DeepClone();
                    return clone.Name + "/" + clone.Company + "/" + viaBase.GetType().Name + "/" + ((Employee)viaBase).Company;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Alice/Contoso/Employee/Contoso", result);
    }

    [Fact]
    public void DeepCloneSetsRequiredAndInitMembersInInitializer()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Customer : IDeepCloneable<Customer>
            {
                public required string Name { get; set; }

                public int Age { get; set; }

                public string Code { get; init; } = "";
            }

            public static class Program
            {
                public static string Run()
                {
                    var clone = new Customer { Name = "Bob", Age = 3, Code = "c1" }.DeepClone();
                    return clone.Name + "/" + clone.Age + "/" + clone.Code;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Bob/3/c1", result);
    }

    [Fact]
    public void DeepCloneCopiesElementsOfGetOnlyList()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Basket : IDeepCloneable<Basket>
            {
                public List<string> Items { get; } = ["initial"];
            }

            public static class Program
            {
                public static string Run()
                {
                    var basket = new Basket();
                    basket.Items.Clear();
                    basket.Items.Add("apple");
                    basket.Items.Add("pear");
                    var clone = basket.DeepClone();
                    clone.Items.Add("x");
                    return String.Join(",", clone.Items) + "/" + String.Join(",", basket.Items);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("apple,pear,x/apple,pear", result);
    }

    [Fact]
    public void DeepCloneCopiesGetOnlyProperties()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Window : IDeepCloneable<Window>
            {
                public int Width { get; set; } = 800;
            }

            [GenerateDeepClone]
            public partial class Settings : IDeepCloneable<Settings>
            {
                public Guid Id { get; } = Guid.NewGuid();

                public string? Theme { get; }

                public Window Window { get; } = new();

                public Window? Dialog { get; } = new();

                public int[]? Sizes { get; } = [1];

                [ShallowClone]
                public Dictionary<string, int> Keys { get; } = [];

                [IgnoreClone]
                public object Gate { get; } = new();

                public Settings()
                {
                }

                public Settings(string theme)
                {
                    Theme = theme;
                    Dialog = null;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var settings = new Settings("dark");
                    settings.Window.Width = 1920;
                    settings.Sizes![0] = 2;
                    var clone = settings.DeepClone();
                    settings.Window.Width = 0;
                    settings.Sizes[0] = 0;
                    return $"{clone.Id == settings.Id} {clone.Theme} {clone.Window.Width} {clone.Dialog is null} {clone.Sizes![0]} " +
                           $"{ReferenceEquals(clone.Keys, settings.Keys)} {ReferenceEquals(clone.Gate, settings.Gate)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True dark 1920 True 2 True False", result);
    }

    [Fact]
    public void DeepCloneCopiesPrivateSettersOfBaseType()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public abstract class Entity
            {
                private int version;

                public int Id { get; private set; }

                public string? Code { get; private init; }

                public int Version
                {
                    get => version;
                    private set => version = value;
                }

                public int[]? Marks { get; private set; }

                public List<int>? Late { get; private set; }

                public List<int> Early { get; private set; } = [];

                protected Entity()
                {
                }

                protected Entity(int id)
                {
                    Id = id;
                    Code = "c" + id;
                    Version = id + 1;
                    Marks = [id];
                    Late = [id];
                    Early.Add(id);
                }
            }

            [GenerateDeepClone]
            public partial class User : Entity, IDeepCloneable<User>
            {
                public User()
                {
                }

                public User(int id)
                    : base(id)
                {
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var user = new User(7);
                    var clone = user.DeepClone();
                    user.Marks![0] = 0;
                    user.Late!.Clear();
                    user.Early.Clear();
                    return $"{clone.Id} {clone.Code} {clone.Version} {clone.Marks![0]} {clone.Late!.Count} {clone.Early.Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("7 c7 8 7 1 1", result);
    }

    [Fact]
    public void DeepCloneCopiesMembersOfGenericBaseTypes()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public abstract class Entity<TKey>
                where TKey : notnull, IEquatable<TKey>
            {
                private TKey? parent;

                public TKey? Id { get; private set; }

                public TKey? Parent
                {
                    get => parent;
                    private set => parent = value;
                }

                public DateTime CreatedAt { get; } = DateTime.UtcNow;

                public List<TKey>? Children { get; private set; }

                public void Assign(TKey id)
                {
                    Id = id;
                    Parent = id;
                    Children = [id];
                }
            }

            public class Outer<TItem>
                where TItem : struct
            {
                public class Middle<TList> : Entity<string>
                    where TList : class, ICollection<TItem>, new()
                {
                    public TItem First { get; init; }

                    [ShallowClone]
                    public TList Items { get; } = new();

                    public TItem[] Values { get; } = [default];
                }
            }

            [GenerateDeepClone]
            public partial class Order<T> : Outer<int>.Middle<List<int>>, IDeepCloneable<Order<T>>
                where T : struct
            {
                public T Value { get; }

                public Order()
                {
                }

                public Order(T value)
                {
                    Value = value;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var order = new Order<long>(5) { First = 3 };
                    order.Assign("k");
                    order.Values[0] = 4;
                    var clone = order.DeepClone();
                    order.Values[0] = 0;
                    order.Children!.Clear();
                    return $"{clone.Id} {clone.Parent} {clone.CreatedAt == order.CreatedAt} {clone.Children!.Count} " +
                           $"{clone.First} {ReferenceEquals(clone.Items, order.Items)} {clone.Values[0]} {clone.Value}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("k k True 1 3 True 4 5", result);
    }

    [Fact]
    public void DeepCloneOfConstrainedGenericBaseTypes()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public class RefBase<T>
                where T : allows ref struct
            {
                [ShallowClone]
                public Func<T>? Factory { get; }

                public int Value { get; }

                public RefBase()
                {
                }

                public RefBase(int value)
                {
                    Value = value;
                }
            }

            public class UnmanagedBase<@struct>
                where @struct : unmanaged
            {
                public @struct Value { get; }

                public UnmanagedBase()
                {
                }

                public UnmanagedBase(@struct value)
                {
                    Value = value;
                }
            }

            public class KeyBase<TKey, TOwner, TNote>
                where TKey : notnull
                where TOwner : class?
            {
                public TKey? Key { get; private set; }

                public TOwner? Owner { get; private set; }

                public TNote? Note { get; private set; }

                public void Update(TKey key, TOwner owner, TNote note)
                {
                    Key = key;
                    Owner = owner;
                    Note = note;
                }
            }

            [GenerateDeepClone]
            public partial class KeyData : KeyBase<string, string?, string?>, IDeepCloneable<KeyData>
            {
            }

            [GenerateDeepClone]
            public partial class RefData : RefBase<Span<int>>, IDeepCloneable<RefData>
            {
                public RefData()
                {
                }

                public RefData(int value)
                    : base(value)
                {
                }
            }

            [GenerateDeepClone]
            public partial class UnmanagedData : UnmanagedBase<Guid>, IDeepCloneable<UnmanagedData>
            {
                public UnmanagedData()
                {
                }

                public UnmanagedData(Guid value)
                    : base(value)
                {
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var id = Guid.NewGuid();
                    var data = new KeyData();
                    data.Update("k", "o", "n");
                    var clone = data.DeepClone();
                    return $"{new RefData(3).DeepClone().Value} {new UnmanagedData(id).DeepClone().Value == id} {clone.Key} {clone.Owner} {clone.Note}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("3 True k o n", result);
    }

    [Fact]
    public void DeepCloneCopiesAllFieldsOfStruct()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public readonly partial struct Point(int x, List<int>? items) : IDeepCloneable<Point>
            {
                public int X { get; } = x;

                public List<int>? Items { get; } = items;
            }

            [GenerateDeepClone]
            public partial struct Counter : IDeepCloneable<Counter>
            {
                private int hidden;

                public int Field;

                public int Value { get; set; }

                public int[]? Marks { get; set; }

                public void Hide(int value) => hidden = value;

                public readonly int Reveal() => hidden;
            }

            public static class Program
            {
                public static string Run()
                {
                    var point = new Point(1, [2]);
                    var clone = point.DeepClone();
                    point.Items!.Clear();
                    var counter = new Counter { Field = 3, Value = 4, Marks = [5] };
                    counter.Hide(6);
                    var other = counter.DeepClone();
                    counter.Marks[0] = 0;
                    return $"{clone.X} {clone.Items!.Count} {default(Point).DeepClone().Items is null} {other.Field} {other.Value} {other.Marks![0]} {other.Reveal()}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 1 True 3 4 5 6", result);
    }

    [Fact]
    public void DeepCloneOfRecordSeparatesGetOnlyCollections()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public abstract record RecordBase
            {
                public List<int>? Later { get; private set; } = [1];

                public int[] Marks { get; } = [2];
            }

            [GenerateDeepClone]
            public partial record Data(string Name) : RecordBase, IDeepCloneable<Data>
            {
                public List<int> Items { get; } = [3];

                [ShallowClone]
                public List<int> Shared { get; } = [4];
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data("a");
                    var clone = data.DeepClone();
                    data.Later!.Clear();
                    data.Marks[0] = 0;
                    data.Items.Clear();
                    data.Shared.Clear();
                    return $"{clone.Name} {clone.Later!.Count} {clone.Marks[0]} {clone.Items.Count} {clone.Shared.Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("a 1 2 1 0", result);
    }

    [Fact]
    public void DeepCloneSetsIgnoredMembersToDefaultOrInitialValue()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class ClassData : IDeepCloneable<ClassData>
            {
                [IgnoreClone]
                public int Value { get; set; } = -1;
            }

            [GenerateDeepClone]
            public partial struct StructData : IDeepCloneable<StructData>
            {
                [IgnoreClone]
                public int Value { get; set; }
            }

            [GenerateDeepClone]
            public partial record RecordData : IDeepCloneable<RecordData>
            {
                [IgnoreClone]
                public int Value { get; set; } = -1;

                [IgnoreClone]
                public string? Key { get; } = "k";

                [IgnoreClone]
                public int Twice => Value * 2;
            }

            public static class Program
            {
                public static string Run()
                {
                    var record = new RecordData { Value = 5 }.DeepClone();
                    return $"{new ClassData { Value = 5 }.DeepClone().Value} {new StructData { Value = 5 }.DeepClone().Value} {record.Value} {record.Key is null}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("-1 0 0 True", result);
    }

    [Fact]
    public void DeepCloneOfRecordWithCopyConstructorCopiesEveryProperty()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public abstract record RecordBase
            {
                protected RecordBase()
                {
                }

                protected RecordBase(RecordBase original)
                {
                }
            }

            [GenerateDeepClone]
            public partial record Data(string Name) : RecordBase, IDeepCloneable<Data>
            {
                public int Version { get; set; }

                public Guid Id { get; } = Guid.NewGuid();

                public List<int> Items { get; } = [1];

                protected Data(Data original)
                    : base(original)
                {
                    Name = "copied " + original.Name;
                }
            }

            [GenerateDeepClone]
            public partial record DerivedData(string Name) : Data(Name), IDeepCloneable<DerivedData>
            {
                public int Rank { get; } = 9;
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new DerivedData("a") { Version = 2 };
                    var clone = data.DeepClone();
                    data.Items.Clear();
                    return $"{clone.Name} {clone.Version} {clone.Id == data.Id} {clone.Items.Count} {clone.Rank}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("a 2 True 1 9", result);
    }

    [Fact]
    public void DeepCloneFillsListOfComputedProperty()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Basket : IDeepCloneable<Basket>
            {
                private readonly List<string> items = [];

                public List<string> Items => items;

                public int Count => items.Count;
            }

            public static class Program
            {
                public static string Run()
                {
                    var basket = new Basket();
                    basket.Items.Add("apple");
                    var clone = basket.DeepClone();
                    clone.Items.Add("x");
                    return String.Join(",", clone.Items) + "/" + String.Join(",", basket.Items) + "/" + clone.Count;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("apple,x/apple/2", result);
    }

    [Fact]
    public void DeepCloneDoesNotClearSharedList()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using BunnyTail.CommonCode;

            namespace Test;

            public class Wrapper
            {
                public List<int> Items { get; } = [1, 2];
            }

            public struct Bag
            {
                public List<int>? Items;
            }

            #pragma warning disable BTCC0304
            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                private static readonly List<int> Common = [1, 2];

                [ShallowClone]
                private readonly Wrapper shared = new();

                [IgnoreClone]
                private readonly Wrapper ignored = new();

                private Bag bag;

                public Wrapper Wrapper { get; set; } = new();

                public List<int> WrapperItems => Wrapper.Items;

                public List<int> SharedItems => shared.Items;

                public List<int>? BagItems => bag.Items;

                public List<int> IgnoredItems => ignored.Items;

                public List<int> CommonItems { get; } = Common;

                public void Fill()
                {
                    bag.Items = [1, 2];
                    ignored.Items.Add(3);
                }
            }
            #pragma warning restore BTCC0304

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data();
                    data.Fill();
                    var clone = data.DeepClone();
                    return String.Join(",", ((List<int>?[])[data.WrapperItems, data.SharedItems, data.BagItems, data.IgnoredItems, data.CommonItems]).Select(static x => x!.Count)) + " " +
                           String.Join(",", ((List<int>?[])[clone.WrapperItems, clone.SharedItems, clone.BagItems, clone.IgnoredItems, clone.CommonItems]).Select(static x => x!.Count)) + " " +
                           $"{ReferenceEquals(data.WrapperItems, clone.WrapperItems)} {ReferenceEquals(data.IgnoredItems, clone.IgnoredItems)} {ReferenceEquals(data.CommonItems, clone.CommonItems)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("2,2,2,3,2 2,2,2,3,2 True False False", result);
    }

    [Fact]
    public void DeepCloneOfGetOnlyListHandlesNull()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                public List<int>? Empty { get; }

                public List<int>? Filled { get; } = [9];

                public Data()
                {
                }

                public Data(List<int>? empty, List<int>? filled)
                {
                    Empty = empty;
                    Filled = filled;
                }
            }

            public static class Program
            {
                private static string Text(List<int>? list) => list is null ? "null" : String.Join(",", list);

                public static string Run()
                {
                    var data = new Data([1, 2], null);
                    var clone = data.DeepClone();
                    data.Empty!.Clear();
                    var other = new Data(null, [3]).DeepClone();
                    return $"{Text(clone.Empty)} {Text(clone.Filled)} {Text(other.Empty)} {Text(other.Filled)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1,2 null null 3", result);
    }

    [Fact]
    public void DeepCloneCopiesFieldOfLazyProperty()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                private static int count;

                public string Text => field ??= "loaded" + (++count);

                public partial int Rank { get; }

                public Data()
                {
                }

                public Data(int rank)
                {
                    Rank = rank;
                }
            }

            public partial class Data
            {
                public partial int Rank { get => field; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data(4);
                    var before = data.DeepClone();
                    return $"{data.Text} {before.Text} {data.DeepClone().Text} {before.Rank}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("loaded1 loaded2 loaded1 4", result);
    }

    [Fact]
    public void DeepCloneKeepsStateChangedBySetters()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public class Tracked
            {
                public bool IsDirty { get; private set; }

                public List<string> States { get; } = [];

                public string State
                {
                    get;
                    private set
                    {
                        field = value;
                        States.Add(value);
                    }
                } = "";

                public void Accept()
                {
                    State = "accepted";
                    IsDirty = false;
                }

                protected void Touch() => IsDirty = true;
            }

            [GenerateDeepClone]
            public partial class Document : Tracked, IDeepCloneable<Document>
            {
                private double raw;

                public double Scale { get; } = 1;

                public double Value
                {
                    get => raw / Scale;
                    set => raw = value * Scale;
                }

                public List<string> Log { get; } = [];

                public string Title
                {
                    get;
                    set
                    {
                        field = value;
                        Log.Add(value);
                        Touch();
                    }
                } = "";

                public Document()
                {
                }

                public Document(double scale)
                {
                    Scale = scale;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var document = new Document(4) { Value = 3, Title = "a" };
                    document.Accept();
                    var clone = document.DeepClone();
                    return $"{clone.Scale} {clone.Value} {String.Join(",", clone.Log)} {clone.IsDirty} {String.Join(",", clone.States)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("4 3 a False accepted", result);
    }

    [Fact]
    public void DeepCloneOfArrayKeepsRuntimeType()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public sealed class Item
            {
            }

            [GenerateDeepClone]
            public partial class Data<T, TValue> : IDeepCloneable<Data<T, TValue>>
                where TValue : struct
            {
                public object?[]? Objects { get; set; }

                public T[]? Items { get; set; }

                public TValue[]? Values { get; set; }

                public Item?[]? Sealed { get; set; }

                public Action<string>[]? Actions { get; set; }

                public DayOfWeek[]? Days { get; set; }

                public int[,]? Grid { get; set; }

                public int[][]? Jagged { get; set; }

                public int[]? Empty { get; set; }
            }

            public static class Program
            {
                private static string Compare(Array? original, Array? clone) =>
                    original is null ? $"{clone is null}" : $"{!ReferenceEquals(original, clone) && (original.GetType() == clone!.GetType()) && (original.Length == clone.Length)}";

                public static string Run()
                {
                    var data = new Data<object, int>
                    {
                        Objects = new string[] { "a" },
                        Items = new string[] { "b" },
                        Values = [1, 2],
                        Sealed = [null, new Item()],
                        Actions = new Action<object>[] { static _ => { } },
                        Days = [DayOfWeek.Friday],
                        Grid = new int[1, 2],
                        Jagged = [[1], [2]],
                        Empty = []
                    };
                    var clone = data.DeepClone();
                    var empty = new Data<object, int>().DeepClone();
                    return $"{Compare(data.Objects, clone.Objects)} {Compare(data.Items, clone.Items)} {Compare(data.Values, clone.Values)} {clone.Values![1]} " +
                           $"{Compare(data.Sealed, clone.Sealed)} {ReferenceEquals(data.Sealed[1], clone.Sealed![1])} {Compare(data.Actions, clone.Actions)} " +
                           $"{Compare(data.Days, clone.Days)} {Compare(data.Grid, clone.Grid)} {Compare(data.Jagged, clone.Jagged)} {Compare(data.Empty, clone.Empty)} " +
                           $"{Compare(null, empty.Objects)} {Compare(null, empty.Values)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True True 2 True True True True True True True True True", result);
    }

    [Theory]
    [InlineData("int[]", true)]
    [InlineData("DayOfWeek[]", true)]
    [InlineData("string[]", true)]
    [InlineData("TValue[]", true)]
    [InlineData("T[]", false)]
    [InlineData("object[]", false)]
    [InlineData("IComparable[]", false)]
    [InlineData("int[][]", false)]
    [InlineData("int[,]", false)]
    public void DeepCloneCopiesArrayDirectlyWhenElementTypeIsInvariant(string type, bool expected)
    {
        // Arrange
        var source =
            $$"""
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data<T, TValue> : IDeepCloneable<Data<T, TValue>>
                where TValue : struct
            {
                public {{type}}? Values { get; set; }
            }
            """;

        // Act
        var generated = GeneratorTestHelper.GetGeneratedSource<DeepCloneGenerator>(source);

        // Assert
        Assert.Equal(expected, generated.Contains("__CopyArray(this.Values)", StringComparison.Ordinal));
    }

    [Fact]
    public void DeepCloneAccessorIsGeneratedOnlyWhenNeeded()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base<T>
            {
                public int X { get; private set; }

                public int Y { get; private set; }

                public int Z { get; protected set; }
            }

            public record BaseRecord<T>
            {
                public T? Value { get; private set; }
            }

            [GenerateDeepClone]
            public partial class Data : Base<int>, IDeepCloneable<Data>
            {
                public int Value { get; private set; }

                public partial int Rank { get; set; }

                public partial int Rank
                {
                    get => field;
                    set => field = value;
                }

                private int limited;

                private int passed;

                public int Limited
                {
                    get => limited;
                    set => limited = value < 0 ? 0 : value;
                }

                public int Passed
                {
                    get { return this.passed; }
                    set { this.passed = value; }
                }
            }

            [GenerateDeepClone]
            public partial record RecordData : BaseRecord<int>, IDeepCloneable<RecordData>;
            """;

        // Act
        var generated = GeneratorTestHelper.GetAllGeneratedSource(source);

        // Assert
        Assert.Equal(2, generated.Split("UnsafeAccessor(").Length - 1);
        Assert.Equal(2, generated.Split("file static class ").Length);
        Assert.Contains("clone.limited = this.limited;", generated, StringComparison.Ordinal);
        Assert.Contains("clone.Passed = this.Passed;", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void DeepCloneOfRecordRunsAccessorsOnlyOfClonedMembers()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public static class Counter
            {
                public static int Calls { get; set; }
            }

            [GenerateDeepClone]
            public partial record RecordData(string Name) : IDeepCloneable<RecordData>
            {
                public int Value
                {
                    get;
                    init
                    {
                        field = value;
                        Counter.Calls++;
                    }
                }

                [ShallowClone]
                public List<int>? Shared
                {
                    get;
                    init
                    {
                        field = value;
                        Counter.Calls++;
                    }
                }

                public List<int>? Items
                {
                    get;
                    init
                    {
                        field = value;
                        Counter.Calls++;
                    }
                }
            }

            [GenerateDeepClone]
            public partial record struct StructData : IDeepCloneable<StructData>
            {
                public int Value
                {
                    get;
                    set
                    {
                        field = value;
                        Counter.Calls++;
                    }
                }

                public StructData(StructData other)
                {
                    Value = other.Value;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var record = new RecordData("a") { Value = 1, Shared = [2], Items = [3] };
                    var data = new StructData(new StructData { Value = 4 });
                    Counter.Calls = 0;
                    var clone = record.DeepClone();
                    var other = data.DeepClone();
                    return $"{Counter.Calls} {clone.Name} {clone.Value} {clone.Shared!.Count} {clone.Items!.Count} {other.Value}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 a 1 1 1 4", result);
    }

    [Fact]
    public void DeepCloneFillsListCreatedByConstructor()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using System.Collections.ObjectModel;
            using BunnyTail.CommonCode;

            namespace Test;

            public class BaseData
            {
                public List<int> BaseItems { get; private set; } = [];

                [IgnoreClone]
                public ReadOnlyCollection<int> BaseView { get; }

                public BaseData()
                {
                    BaseView = BaseItems.AsReadOnly();
                }
            }

            [GenerateDeepClone]
            public partial class Data : BaseData, IDeepCloneable<Data>
            {
                public List<int> Items { get; } = [];

                [IgnoreClone]
                public ReadOnlyCollection<int> View { get; }

                public Data()
                {
                    View = Items.AsReadOnly();
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data();
                    data.BaseItems.Add(1);
                    data.Items.AddRange([2, 3]);
                    var clone = data.DeepClone();
                    data.BaseItems.Clear();
                    data.Items.Clear();
                    clone.BaseItems.Add(4);
                    clone.Items.Add(5);
                    return $"{clone.BaseItems.Count} {clone.BaseView.Count} {clone.Items.Count} {clone.View.Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("2 2 3 3", result);
    }

    [Fact]
    public void DeepCloneOfPropertyNamedCloneCopiesValue()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class SetData : IDeepCloneable<SetData>
            {
                public int clone { get; set; }
            }

            [GenerateDeepClone]
            public partial class InitData : IDeepCloneable<InitData>
            {
                public int clone { get; init; }
            }

            [GenerateDeepClone]
            public partial class ListData : IDeepCloneable<ListData>
            {
                public List<int> clone { get; } = [];
            }

            public static class Program
            {
                public static string Run() =>
                    $"{new SetData { clone = 1 }.DeepClone().clone} {new InitData { clone = 2 }.DeepClone().clone} {new ListData { clone = { 3 } }.DeepClone().clone[0]}";
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 2 3", result);
    }

    [Fact]
    public void DeepCloneCopiesMembersOfReferencedType()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Derived : DeepCloneReferencedData<int[]>, IDeepCloneable<Derived>
            {
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Derived();
                    data.Update([1], 2);
                    var text = data.Text;
                    var clone = data.DeepClone();
                    data.Value![0] = 0;
                    data.Items.Clear();
                    return $"{clone.Value![0]} {clone.Rank} {clone.Version} {clone.Id == data.Id} {clone.Items.Count} {clone.Text == text}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 2 2 True 1 True", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.OtherFrameworkProject)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DeepCloneCopiesMembersOfReferencedProject(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Library;

            [GenerateDeepClone]
            public partial class Catalog : IDeepCloneable<Catalog>
            {
                public Dictionary<int, int> Map { get; } = [];

                public virtual Catalog DeepClone() => new();
            }

            public record Row
            {
                public static int Calls { get; private set; }

                public int Value
                {
                    get;
                    init
                    {
                        field = value;
                        Calls++;
                    }
                }
            }

            public class Entity<T>
            {
                private readonly List<T> tags = [];

                public T? Id { get; private set; }

                public int Version { get; }

                public int Twice => Version * 2;

                public List<T>? Children { get; internal set; }

                public int TagCount => tags.Count;

                protected List<T> Tags => tags;

                public Entity()
                {
                }

                public Entity(T id, int version)
                {
                    Id = id;
                    Version = version;
                    Children = [id];
                    tags.Add(id);
                }
            }
            """;
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;
            using Library;

            namespace Test;

            [GenerateDeepClone]
            public partial class LocalCatalog : Catalog, IDeepCloneable<LocalCatalog>
            {
            }

            [GenerateDeepClone]
            public partial record LocalRow(List<int> Items) : Row, IDeepCloneable<LocalRow>;

            [GenerateDeepClone]
            public partial class User : Entity<string>, IDeepCloneable<User>
            {
                public User()
                {
                }

                public User(string id, int version)
                    : base(id, version)
                {
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var user = new User("k", 3);
                    var clone = user.DeepClone();
                    user.Children!.Clear();
                    var catalog = new LocalCatalog();
                    var row = new LocalRow([1]) { Value = 5 }.DeepClone();
                    return $"{clone.Id} {clone.Version} {clone.Twice} {clone.Children!.Count} {clone.TagCount} {ReferenceEquals(catalog.Map, catalog.DeepClone().Map)} {row.Value} {Row.Calls}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("k 3 6 1 1 True 5 1", result);
    }

    [Theory]
    [InlineData("IDeepCloneable<T>")]
    [InlineData("INode<T>")]
    [InlineData("Node<T>")]
    public void DeepCloneOfConstrainedTypeParameterChecksNull(string constraint)
    {
        // Arrange
        var source =
            $$"""
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface INode<T> : IDeepCloneable<T>
            {
            }

            public abstract class Node<T> : INode<T>
            {
                public abstract T DeepClone();
            }

            [GenerateDeepClone]
            public partial class Leaf : Node<Leaf>, IDeepCloneable<Leaf>
            {
                public int Id { get; set; }
            }

            [GenerateDeepClone]
            public partial class Box<T> : IDeepCloneable<Box<T>>
                where T : {{constraint}}
            {
                public T Value { get; set; } = default!;
            }

            public static class Program
            {
                public static string Run()
                {
                    var empty = new Box<Leaf>().DeepClone();
                    var leaf = new Leaf { Id = 1 };
                    var full = new Box<Leaf> { Value = leaf }.DeepClone();
                    return (empty.Value is null) + "/" + full.Value.Id + "/" + ReferenceEquals(full.Value, leaf);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True/1/False", result);
    }

    [Fact]
    public void DeepClonePropertyOfDerivedTypeIsCopiedShallow()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Node : IDeepCloneable<Node>
            {
                public string Name { get; set; } = "";
            }

            public class SpecialNode : Node
            {
            }

            [GenerateDeepClone]
            public partial class Tree : IDeepCloneable<Tree>
            {
                public SpecialNode Root { get; set; } = new();
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Equal(["BTCC0304"], problems);
    }

    [Fact]
    public void DeepCloneOfAbstractClassIsImplementedByDerivedType()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public abstract class Entity<T>
            {
                private T? key;

                public T? Key => key;

                public void SetKey(T value) => key = value;
            }

            [GenerateDeepClone]
            public abstract partial class Shape : Entity<int>, IDeepCloneable<Shape>
            {
                public int Id { get; set; }

                public List<int> Tags { get; } = [];
            }

            [GenerateDeepClone]
            public abstract partial class Polygon : Shape, IDeepCloneable<Polygon>
            {
                public int Sides { get; set; }
            }

            [GenerateDeepClone]
            public sealed partial class Square : Polygon, IDeepCloneable<Square>
            {
                public int Size { get; set; }
            }

            public sealed class Custom : Shape
            {
                public override Custom DeepClone() => new() { Id = Id + 100 };
            }

            [GenerateDeepClone]
            public partial class Holder : IDeepCloneable<Holder>
            {
                public Shape? Shape { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var holder = new Holder { Shape = new Square { Id = 1, Sides = 4, Size = 3 } };
                    holder.Shape.Tags.Add(5);
                    holder.Shape.SetKey(6);
                    var square = (Square)holder.DeepClone().Shape!;
                    holder.Shape.Tags.Clear();
                    var custom = new Holder { Shape = new Custom { Id = 1 } }.DeepClone();
                    return $"{square.Id} {square.Sides} {square.Size} {square.Tags.Count} {square.Key} {custom.Shape!.Id}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);
        var sources = GeneratorTestHelper.Run<DeepCloneGenerator>(source).GeneratedSources;

        // Assert
        Assert.Equal("1 4 3 1 6 101", result);
        Assert.Single(sources, static x => x.Value.Contains("__DeepCloneAccessor", StringComparison.Ordinal));
    }

    [Fact]
    public void DeepCloneOfTypeWithoutParameterlessConstructorCopiesMembers()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IHolder
            {
                List<int>? Held { get; set; }
            }

            [GenerateDeepClone]
            public partial class Person(string name, int age) : IHolder, IDeepCloneable<Person>
            {
                public string Name { get; } = name;

                public int Age { get; set; } = age;

                public List<string> Tags { get; init; } = [];

                public int[] Scores { get; } = [1];

                public Address? Address { get; set; }

                [IgnoreClone]
                public string? Cache { get; set; } = "cache";

                public required List<int> Required { get; set; }

                List<int>? IHolder.Held { get; set; }

                public int WriteOnly
                {
                    set => Age = value;
                }
            }

            [GenerateDeepClone]
            public partial class Address : IDeepCloneable<Address>
            {
                public string? City { get; set; }
            }

            [GenerateDeepClone]
            public partial class Order : IDeepCloneable<Order>
            {
                public int Id { get; }

                public List<int> Lines { get; } = [];

                public Order(int id)
                {
                    Id = id;
                }
            }

            [GenerateDeepClone]
            public partial class RankedOrder : Order, IDeepCloneable<RankedOrder>
            {
                public int Rank { get; }

                public RankedOrder(int id, int rank)
                    : base(id)
                {
                    Rank = rank;
                }
            }

            [GenerateDeepClone]
            public partial class Pair<T>(T value) : IDeepCloneable<Pair<T>>
                where T : struct
            {
                public T Value { get; } = value;

                public T[] Values { get; } = [value];
            }

            public static class Program
            {
                public static string Run()
                {
                    var person = new Person("name", 1) { Age = 2, Tags = ["tag"], Address = new Address { City = "city" }, Required = [1] };
                    ((IHolder)person).Held = [1];
                    var clone = person.DeepClone();
                    person.Tags.Clear();
                    person.Scores[0] = 9;
                    person.Address.City = null;
                    person.Required.Clear();
                    ((IHolder)person).Held!.Clear();
                    var order = new RankedOrder(3, 4);
                    order.Lines.Add(5);
                    var other = order.DeepClone();
                    order.Lines.Clear();
                    var pair = new Pair<int>(6).DeepClone();
                    return $"{clone.Name} {clone.Age} {clone.Tags.Count} {clone.Scores[0]} {clone.Address!.City} {clone.Cache is null} {clone.Required.Count} {((IHolder)clone).Held!.Count} " +
                           $"{other.Id} {other.Rank} {other.Lines.Count} {pair.Value} {pair.Values[0]}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("name 2 1 1 city True 1 1 3 4 1 6 6", result);
    }

    [Fact]
    public void DeepCloneUsesConstructorCallableWithoutArguments()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Diagnostics.CodeAnalysis;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Optional : IDeepCloneable<Optional>
            {
                public static int Created { get; set; }

                public int Value { get; }

                public Optional(int value = 1)
                {
                    Value = value;
                    Created++;
                }
            }

            [GenerateDeepClone]
            public partial class NonPublic : IDeepCloneable<NonPublic>
            {
                public static int Created { get; set; }

                public int Value { get; }

                private NonPublic()
                {
                    Created++;
                }

                public NonPublic(int value)
                {
                    Value = value;
                }
            }

            [GenerateDeepClone]
            public partial class Ambiguous : IDeepCloneable<Ambiguous>
            {
                public int Value { get; }

                public Ambiguous(int value = 1)
                {
                    Value = value;
                }

                public Ambiguous(string value = "")
                {
                    Value = value.Length;
                }
            }

            [GenerateDeepClone]
            public partial class Several : IDeepCloneable<Several>
            {
                public static int Created { get; set; }

                public int Value { get; }

                public Several()
                {
                    Created++;
                }

                public Several(int value = 0)
                {
                    Value = value;
                }
            }

            [GenerateDeepClone]
            public partial class Params : IDeepCloneable<Params>
            {
                public static int Created { get; set; }

                public int Value { get; }

                public Params(params int[] values)
                {
                    Value = values.Length;
                    Created++;
                }
            }

            [GenerateDeepClone]
            public partial class Old : IDeepCloneable<Old>
            {
                public static int Created { get; set; }

                public int Value { get; }

                [Obsolete("old")]
                public Old()
                {
                    Created++;
                }

                public Old(int value)
                {
                    Value = value;
                }
            }

            [GenerateDeepClone]
            public partial class Removed : IDeepCloneable<Removed>
            {
                public int Value { get; }

                [Obsolete("removed", true)]
                public Removed()
                {
                }

                public Removed(int value)
                {
                    Value = value;
                }
            }

            [GenerateDeepClone]
            public partial class RemovedPart : IDeepCloneable<RemovedPart>
            {
                public int Value { get; }

                public partial RemovedPart();

                [Obsolete("removed", true)]
                public partial RemovedPart()
                {
                }

                public RemovedPart(int value)
                {
                    Value = value;
                }
            }

            [GenerateDeepClone]
            public partial class Required : IDeepCloneable<Required>
            {
                public required int Value { get; init; }

                [SetsRequiredMembers]
                public Required(int value)
                {
                    Value = value;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var optional = new Optional(2);
                    var nonPublic = new NonPublic(3);
                    var values = new Params(0, 0, 0, 0, 0, 0, 0, 0);
                    Optional.Created = 0;
                    Params.Created = 0;
                    return $"{optional.DeepClone().Value} {Optional.Created} {nonPublic.DeepClone().Value} {NonPublic.Created} " +
                           $"{new Ambiguous(4).DeepClone().Value} {new Removed(5).DeepClone().Value} {new Required(6).DeepClone().Value} " +
                           $"{new Several(7).DeepClone().Value} {Several.Created} {values.DeepClone().Value} {Params.Created} {new Old(9).DeepClone().Value} {Old.Created} " +
                           $"{new RemovedPart(10).DeepClone().Value}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("2 1 3 1 4 5 6 7 1 8 1 9 1 10", result);
    }

    [Fact]
    public void DeepCloneCopiesPublicFields()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base
            {
                public readonly int Id;

                public List<int>? BaseItems;

                public Base()
                {
                }

                public Base(int id)
                {
                    Id = id;
                }
            }

            [GenerateDeepClone]
            public partial class Data : Base, IDeepCloneable<Data>
            {
                public static int Shared = 1;

                public const int Fixed = 2;

                public required int Number;

                public readonly string? Text;

                public List<int>? Items;

                public int[]? Array;

                public Child? Child;

                [ShallowClone]
                public List<int>? Same;

                [IgnoreClone]
                public int Skipped = -1;

                [IgnoreClone]
                public required int SkippedRequired;

                public Data()
                {
                }

                public Data(int id, string text)
                    : base(id)
                {
                    Text = text;
                }
            }

            [GenerateDeepClone]
            public partial class Child : IDeepCloneable<Child>
            {
                public int Value;
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data(1, "text")
                    {
                        BaseItems = [2],
                        Number = 3,
                        Items = [4],
                        Array = [5],
                        Child = new Child { Value = 6 },
                        Same = [7],
                        Skipped = 8,
                        SkippedRequired = 9
                    };
                    var clone = data.DeepClone();
                    data.BaseItems.Clear();
                    data.Items.Clear();
                    data.Array[0] = 0;
                    data.Child.Value = 0;
                    return $"{clone.Id} {clone.BaseItems!.Count} {clone.Number} {clone.Text} {clone.Items!.Count} {clone.Array![0]} " +
                           $"{clone.Child!.Value} {ReferenceEquals(data.Same, clone.Same)} {clone.Skipped} {clone.SkippedRequired}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 1 3 text 1 5 6 True -1 0", result);
    }

    [Fact]
    public void DeepCloneCopiesNonPublicFields()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public abstract class Entity
            {
                private readonly List<string> events = [];

                private int version;

                public string State => $"{events.Count}{version}";

                public void Raise(string value)
                {
                    events.Add(value);
                    version++;
                }
            }

            [GenerateDeepClone]
            public partial class Order : Entity, IDeepCloneable<Order>
            {
                private readonly List<int> lines = [];

                private int[]? cache;

                private Child? child;

                public IReadOnlyList<int> Lines => lines;

                public int Cached => cache![0];

                public int Value => child!.Value;

                public void Add(int value)
                {
                    lines.Add(value);
                    cache ??= [0];
                    cache[0]++;
                    child ??= new Child();
                    child.Value++;
                }
            }

            [GenerateDeepClone]
            public partial class NamedOrder(string name) : Entity, IDeepCloneable<NamedOrder>
            {
                private readonly List<int> lines = [];

                public string Name { get; } = name;

                public int Count => lines.Count;

                public void Add(int value) => lines.Add(value);
            }

            [GenerateDeepClone]
            public partial record OrderRecord(string Name) : IDeepCloneable<OrderRecord>
            {
                private readonly List<int> lines = [];

                public int Count => lines.Count;

                public void Add(int value) => lines.Add(value);
            }

            [GenerateDeepClone]
            public readonly partial struct Buffer : IDeepCloneable<Buffer>
            {
                private readonly int[] values;

                public int this[int index]
                {
                    get => values[index];
                    set => values[index] = value;
                }

                public Buffer(int[] values)
                {
                    this.values = values;
                }
            }

            [GenerateDeepClone]
            public partial class Child : IDeepCloneable<Child>
            {
                public int Value { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var order = new Order();
                    order.Add(1);
                    order.Raise("a");
                    var clone = order.DeepClone();
                    order.Add(2);
                    order.Raise("b");

                    var named = new NamedOrder("name");
                    named.Add(1);
                    named.Raise("a");
                    var namedClone = named.DeepClone();
                    named.Add(2);
                    named.Raise("b");

                    var record = new OrderRecord("name");
                    record.Add(1);
                    var recordClone = record.DeepClone();
                    record.Add(2);

                    var buffer = new Buffer([1]);
                    var bufferClone = buffer.DeepClone();
                    buffer[0] = 2;
                    return $"{clone.Lines.Count} {clone.Cached} {clone.Value} {clone.State} {namedClone.Name} {namedClone.Count} {namedClone.State} " +
                           $"{recordClone.Count} {bufferClone[0]}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 1 1 11 name 1 11 1 1", result);
    }

    [Fact]
    public void DeepCloneCopiesCapturedParameters()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Cart(List<int> items, string clone, int source) : IDeepCloneable<Cart>
            {
                public int Count => items.Count;

                public string Text => clone + source;

                public void Add(int value) => items.Add(value);
            }

            [GenerateDeepClone]
            public partial class Limited(int max = 10) : IDeepCloneable<Limited>
            {
                private readonly int min;

                public int Value
                {
                    get;
                    set => field = (value >= min) && (value <= max) ? value : -1;
                }

                public Limited(int min, int max)
                    : this(max)
                {
                    this.min = min;
                }
            }

            public class Store<TKey>(List<TKey> keys)
                where TKey : notnull
            {
                public int Count => keys.Count;

                public void Put(TKey key) => keys.Add(key);
            }

            [GenerateDeepClone]
            public partial class NamedStore(List<string> keys) : Store<string>(keys), IDeepCloneable<NamedStore>;

            public static class Program
            {
                public static string Run()
                {
                    var cart = new Cart([1], "text", 2);
                    var clone = cart.DeepClone();
                    cart.Add(3);
                    var store = new NamedStore(["a"]);
                    var storeClone = store.DeepClone();
                    store.Put("b");
                    return $"{clone.Count} {clone.Text} {new Limited(20, 30) { Value = 25 }.DeepClone().Value} {new Limited(-30, -20) { Value = -25 }.DeepClone().Value} {storeClone.Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 text2 25 -25 1", result);
    }

    [Fact]
    public void DeepCloneDoesNotCopyEventHandlers()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public abstract class Notifier<T>
            {
                public static event Action? Shared;

                public abstract event Action? Closed;

                public event Action<T>? Notified;

                public event Action<T>? Custom
                {
                    add => Notified += value;
                    remove => Notified -= value;
                }

                public static void Share() => Shared?.Invoke();

                public void Notify(T value) => Notified?.Invoke(value);
            }

            [GenerateDeepClone]
            public partial class Data : Notifier<string>, IDeepCloneable<Data>
            {
                public override event Action? Closed;

                public event Action? Changed;

                public int Value { get; set; }

                public void Change() => Changed?.Invoke();

                public void Close() => Closed?.Invoke();
            }

            [GenerateDeepClone]
            public partial class NamedData(string name) : Notifier<string>, IDeepCloneable<NamedData>
            {
                public override event Action? Closed;

                public event Action? Changed;

                public event Action? CustomChanged
                {
                    add => Changed += value;
                    remove => Changed -= value;
                }

                public string Name { get; } = name;

                public void Change() => Changed?.Invoke();

                public void Close() => Closed?.Invoke();
            }

            [GenerateDeepClone]
            public partial record DataRecord(int Value) : IDeepCloneable<DataRecord>
            {
                public static event Action? Shared;

                public event Action? Changed;

                public event Action? Custom
                {
                    add => Changed += value;
                    remove => Changed -= value;
                }

                public static void Share() => Shared?.Invoke();

                public void Change() => Changed?.Invoke();
            }

            [GenerateDeepClone]
            public partial struct DataStruct : IDeepCloneable<DataStruct>
            {
                public event Action? Changed;

                public int Value { get; set; }

                public readonly void Change() => Changed?.Invoke();
            }

            public static class Program
            {
                public static string Run()
                {
                    var log = new List<string>();

                    var data = new Data { Value = 1 };
                    data.Changed += () => log.Add("class");
                    data.Notified += log.Add;
                    data.Closed += () => log.Add("closed class");
                    var clone = data.DeepClone();
                    clone.Change();
                    clone.Notify("base of class");
                    clone.Close();

                    var named = new NamedData("name");
                    named.Changed += () => log.Add("named class");
                    named.Notified += log.Add;
                    named.Closed += () => log.Add("closed named class");
                    Notifier<string>.Shared += () => log.Add("shared");
                    var namedClone = named.DeepClone();
                    namedClone.Change();
                    namedClone.Notify("base of named class");
                    namedClone.Close();

                    var record = new DataRecord(2);
                    record.Changed += () => log.Add("record");
                    DataRecord.Shared += () => log.Add("shared record");
                    var recordClone = record.DeepClone();
                    recordClone.Change();

                    var value = new DataStruct { Value = 3 };
                    value.Changed += () => log.Add("struct");
                    var valueClone = value.DeepClone();
                    valueClone.Change();

                    var copied = String.Join(",", log);
                    log.Clear();
                    data.Change();
                    named.Change();
                    named.Notify("base");
                    record.Change();
                    value.Change();
                    named.Close();
                    Notifier<string>.Share();
                    DataRecord.Share();
                    return $"[{copied}] {clone.Value} {namedClone.Name} {recordClone.Value} {valueClone.Value} {String.Join(",", log)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("[] 1 name 2 3 class,named class,base,record,struct,closed named class,shared,shared record", result);
    }

    [Fact]
    public void DeepCloneCopiesFieldsOfSameNameInBaseTypes()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public class First
            {
                private List<int> items = [];

                private int @class = 1;

                public string FirstState => $"{items.Count}{@class}";

                public void AddFirst(int count)
                {
                    items = [.. new int[count]];
                    @class = count;
                }
            }

            public class Second : First
            {
                private List<int> items = [];

                private int @class = 2;

                public string SecondState => $"{items.Count}{@class}";

                public void AddSecond(int count)
                {
                    items = [.. new int[count]];
                    @class = count;
                }
            }

            [GenerateDeepClone]
            public partial class Data : Second, IDeepCloneable<Data>
            {
                private readonly List<int> items = [];

                private int @class = 3;

                private int clone;

                public string State => $"{items.Count}{@class}{clone}";

                public void Add(int count)
                {
                    items.AddRange(new int[count]);
                    @class = count;
                    clone = count;
                }
            }

            [GenerateDeepClone]
            public partial class NamedData(string name) : Second, IDeepCloneable<NamedData>
            {
                private readonly List<int> items = [];

                public string State => $"{items.Count}{name}";

                public void Add(int count) => items.AddRange(new int[count]);
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data();
                    data.AddFirst(4);
                    data.AddSecond(5);
                    data.Add(6);
                    var clone = data.DeepClone();

                    var named = new NamedData("name");
                    named.AddFirst(4);
                    named.AddSecond(5);
                    named.Add(6);
                    var namedClone = named.DeepClone();
                    named.Add(1);
                    return $"{clone.FirstState} {clone.SecondState} {clone.State} {namedClone.FirstState} {namedClone.SecondState} {namedClone.State}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("44 55 666 44 55 6name", result);
    }

    [Fact]
    public void DeepCloneCopiesHiddenAndNonPublicProperties()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IHolder
            {
                List<int>? Held { get; set; }
            }

            public interface IHolder<T>
            {
                T? Value { get; set; }
            }

            public class Base
            {
                public int Id { get; set; }

                public virtual List<int>? Items { get; set; }

                public virtual int Count { get; set; }

                public virtual List<int>? Replaced { get; set; }

                public int Hidden { private get; set; }

                public Dictionary<int, int>? Map { get; set; }

                public string BaseState => $"{Id}{Replaced!.Count}{Hidden}";
            }

            [GenerateDeepClone]
            public partial class Data : Base, IHolder, IHolder<int[]>, IDeepCloneable<Data>
            {
                public new string? Id { get; set; }

                public new int Map { get; set; }

                public string? EqualityContract { get; set; }

                public int WriteOnly
                {
                    set => EqualityContract = $"contract{value}";
                }

                public override List<int>? Items
                {
                    get => base.Items;
                    set => base.Items = value;
                }

                public override int Count
                {
                    get => base.Count;
                }

                List<int>? IHolder.Held { get; set; }

                int[]? IHolder<int[]>.Value { get; set; }

                internal List<int>? Internal { get; set; }

                protected List<int>? Protected { get; private set; }

                private List<int> Private { get; } = [];

                public string State => $"{((IHolder)this).Held!.Count}{Internal!.Count}{Protected!.Count}{Private.Count}{((IHolder<int[]>)this).Value!.Length}";

                public static Data Create() =>
                    Fill(new Data());

                private static Data Fill(Data data)
                {
                    ((Base)data).Id = 1;
                    ((Base)data).Count = 2;
                    data.Replaced = [0, 0, 0];
                    data.Hidden = 4;
                    data.Id = "id";
                    ((Base)data).Map = [];
                    data.Map = 5;
                    data.WriteOnly = 6;
                    data.Items = [0];
                    ((IHolder)data).Held = [0];
                    ((IHolder<int[]>)data).Value = [0, 0, 0, 0, 0];
                    data.Internal = [0, 0];
                    data.Protected = [0, 0, 0];
                    data.Private.AddRange([0, 0, 0, 0]);
                    return data;
                }

                public void Clear()
                {
                    Items!.Clear();
                    Replaced!.Clear();
                    ((IHolder)this).Held!.Clear();
                    Internal!.Clear();
                    Protected!.Clear();
                    Private.Clear();
                }
            }

            [GenerateDeepClone]
            public partial record DataRecord(int Id) : IHolder, IDeepCloneable<DataRecord>
            {
                List<int>? IHolder.Held { get; set; }

                internal List<int>? Internal { get; init; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = Data.Create();
                    var clone = data.DeepClone();
                    data.Clear();
                    var record = new DataRecord(5) { Internal = [0] };
                    ((IHolder)record).Held = [0];
                    var recordClone = record.DeepClone();
                    record.Internal!.Clear();
                    ((IHolder)record).Held!.Clear();
                    return $"{clone.BaseState} {clone.Id} {clone.Count} {clone.Items!.Count} {clone.State} {recordClone.Id} {recordClone.Internal!.Count} {((IHolder)recordClone).Held!.Count} " +
                           $"{ReferenceEquals(((Base)data).Map, ((Base)clone).Map)} {clone.Map} {clone.EqualityContract}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("134 id 2 1 12345 5 1 1 True 5 contract6", result);
    }

    [Fact]
    public void DeepCloneCopiesPropertiesOverridingOneAccessor()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using System.Runtime.CompilerServices;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Store
            {
                private readonly Dictionary<string, object?> values = [];

                public T? Get<T>([CallerMemberName] string name = "") => values.TryGetValue(name, out var value) ? (T?)value : default;

                public void Set(object? value, [CallerMemberName] string name = "") => values[name] = value;
            }

            public interface IData
            {
                string? Name { get; set; }

                int Count { get; set; }

                List<int>? Items { get; set; }

                List<int>? Stored { get; set; }

                int Restricted { get; }

                int Marked { get; }

                void Restrict(int value);
            }

            #pragma warning disable BTCC0304, BTCC0305
            public class Base : IData
            {
                private readonly Store store = new();

                public virtual string? Name { get => store.Get<string>(); set => store.Set(value); }

                public virtual int Count { get => store.Get<int>(); set => store.Set(value); }

                public virtual List<int>? Items { get => store.Get<List<int>>(); set => store.Set(value); }

                public virtual List<int>? Stored { get; set; }

                public virtual int Restricted { get => store.Get<int>(); private set => store.Set(value); }

                public virtual int Marked { get => store.Get<int>(); [Obsolete("removed", true)] set => store.Set(value); }

                [Obsolete("restrict")]
                public void Restrict(int value)
                {
                    Restricted = value;
                    Marked = value + 1;
                }
            }

            public class Middle : Base
            {
                public override int Count { set => base.Count = value; }
            }

            [GenerateDeepClone]
            public partial class Data : Middle, IDeepCloneable<Data>
            {
                public override string? Name { get => base.Name + "!"; }

                public override int Count { get => base.Count; }

                public override List<int>? Items { set => base.Items = value; }

                public override List<int>? Stored { set => base.Stored = value; }

                public override int Restricted { get => base.Restricted; }

                public override int Marked { get => base.Marked; }
            }

            [GenerateDeepClone]
            public partial class SeedData(int seed) : Middle, IDeepCloneable<SeedData>
            {
                public int Seed { get; } = seed;

                public override string? Name { get => base.Name + "!"; }

                public override int Count { get => base.Count; }

                public override List<int>? Items { set => base.Items = value; }

                public override List<int>? Stored { set => base.Stored = value; }

                public override int Restricted { get => base.Restricted; }

                public override int Marked { get => base.Marked; }
            }

            public record RecordBase : IData
            {
                private readonly Store store = new();

                public virtual string? Name { get => store.Get<string>(); set => store.Set(value); }

                public virtual int Count { get => store.Get<int>(); set => store.Set(value); }

                public virtual List<int>? Items { get => store.Get<List<int>>(); set => store.Set(value); }

                public virtual List<int>? Stored { get; set; }

                public virtual int Restricted { get => store.Get<int>(); private set => store.Set(value); }

                public virtual int Marked { get => store.Get<int>(); [Obsolete("removed", true)] set => store.Set(value); }

                [Obsolete("restrict")]
                public void Restrict(int value)
                {
                    Restricted = value;
                    Marked = value + 1;
                }
            }

            [GenerateDeepClone]
            public partial record RecordData : RecordBase, IDeepCloneable<RecordData>
            {
                public override string? Name { get => base.Name + "!"; }

                public override List<int>? Items { get => base.Items; }

                public override List<int>? Stored { set => base.Stored = value; }

                public override int Restricted { get => base.Restricted; }

                public override int Marked { get => base.Marked; }
            }

            [GenerateDeepClone]
            public partial record SetterRecordData : RecordBase, IDeepCloneable<SetterRecordData>
            {
                public override List<int>? Items { set => base.Items = value; }

                public override List<int>? Stored { get => base.Stored; }
            }
            #pragma warning restore BTCC0304, BTCC0305

            public static class Program
            {
                private static string Compare<T>(T data, Func<T, T> deepClone)
                    where T : IData
                {
                    List<int> items = [0];
                    data.Name = "name";
                    data.Count = 1;
                    data.Items = items;
                    data.Stored = [0, 0];
                    data.Restrict(3);
                    var clone = deepClone(data);
                    return $"{clone.Name} {clone.Count} {clone.Items!.Count} {clone.Stored!.Count} {clone.Restricted} {clone.Marked} {ReferenceEquals(items, data.Items)} {ReferenceEquals(items, clone.Items)} {ReferenceEquals(data.Stored, clone.Stored)}";
                }

                public static string Run() =>
                    String.Join(
                        ", ",
                        Compare(new Data(), static x => x.DeepClone()),
                        Compare(new SeedData(1), static x => x.DeepClone()),
                        Compare(new RecordData(), static x => x.DeepClone()),
                        Compare(new SetterRecordData(), static x => x.DeepClone()));
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal(
            "name! 1 1 2 3 4 True False False, " +
            "name! 1 1 2 3 4 True True False, " +
            "name! 1 1 2 3 4 True True False, " +
            "name 1 1 2 3 4 True True False",
            result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.OtherFrameworkProject)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DeepCloneCopiesPropertiesOverridingAccessorsOfReferencedProject(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            using System;
            using System.Collections.Generic;

            namespace Library;

            [Obsolete("removed", true)]
            public struct OldValue
            {
            }

            public partial class Entity
            {
                private static int last;

                public virtual string? Name { get; set; }

                public virtual string? Initial { get; init; }

                public virtual string? Restricted { get; private set; }

                public virtual int Fixed { get; } = ++last;

                public virtual List<int>? Items { get; set; }

                public virtual int Count { get; set; }

                public virtual int Amount { get; set; }

                public virtual int Id => 0;

                public int Total { set => Count = value; }

                public int Hidden { internal get; set; }

                public virtual int Removed { [Obsolete("removed", true)] get; } = ++last;

                public List<int> RemovedItems { [Obsolete("removed", true)] get; } = [++last];

                public partial int RemovedPart { get; set; }

                public partial int RemovedPart { [Obsolete("removed", true)] get => Count; set => Count = value; }

                public void Restrict(string? value) => Restricted = value;

                [Obsolete("compare")]
                public bool IsSame(Entity other) => (Removed == other.Removed) && (RemovedItems[0] == other.RemovedItems[0]) && !ReferenceEquals(RemovedItems, other.RemovedItems);
            }

            public abstract class NamedEntity : Entity
            {
                public abstract override string? Name { get; }

                [Obsolete("removed", true)]
                public override string? Initial { init => base.Initial = value; }

                public override List<int>? Items { [Obsolete("removed", true)] get => base.Items; }

                public override int Count { [Obsolete("removed", true)] get; set; }

                public override int Amount { [Obsolete("removed", true)] get; set; }
            }

            public record RecordEntity
            {
                public virtual List<int>? Items { get; set; }

                public virtual List<int>? Initial { get; init; }

                public List<int> Removed { [Obsolete("removed", true)] get; } = [0];

                [Obsolete("compare")]
                public bool IsSeparated(RecordEntity other) => !ReferenceEquals(Removed, other.Removed) && (Removed.Count == other.Removed.Count);
            }
            """;
        const string source =
            """
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            using Library;

            namespace Test;

            #pragma warning disable BTCC0305
            [GenerateDeepClone]
            public partial class Data : Entity, IDeepCloneable<Data>
            {
                private static int last;

                private int id = ++last;

                public override int Id => id;

                public override string? Name => base.Name + "!";

                public override string? Initial => base.Initial + "!";

                public override string? Restricted => base.Restricted + "!";

                public override int Fixed => base.Fixed * 10;

                public override List<int> Items => [.. base.Items!, 0];

                public override int Count { set => base.Count = value; }

                public override int Amount { get => base.Amount * 2; set => base.Amount = value / 2; }

                [Obsolete("removed", true)]
                public OldValue Old { get; }
            }
            #pragma warning restore BTCC0305

            [GenerateDeepClone]
            public partial class FixedNameData : NamedEntity, IDeepCloneable<FixedNameData>
            {
                public override string? Name => "fixed";

                public override string? Initial => "fixed";

                public override int Amount { [Obsolete("aging")] get => base.Amount; }
            }

            [GenerateDeepClone]
            public partial record RecordData : RecordEntity, IDeepCloneable<RecordData>
            {
                public override List<int> Items => [.. base.Items!, 0];

                public override List<int> Initial => [.. base.Initial!, 0];
            }

            public static class Program
            {
                [Obsolete("run")]
                public static string Run()
                {
                    var data = new Data { Name = "name", Initial = "initial", Items = [0], Total = 3, Hidden = 4, Amount = 8 };
                    data.Restrict("restricted");
                    var clone = data.DeepClone();
                    var fixedName = new FixedNameData { Items = [0], Count = 5, Amount = 6 }.DeepClone();
                    var record = new RecordData { Items = [0], Initial = [0, 0] };
                    var clonedRecord = record.DeepClone();
                    return $"{clone.Name} {clone.Initial} {clone.Restricted} {clone.Fixed == data.Fixed} {clone.Items.Count} {clone.Count} {clone.Amount} {clone.Id == data.Id} {clone.IsSame(data)} {fixedName.Items!.Count} {fixedName.Count} {fixedName.Amount} {clonedRecord.Items.Count} {clonedRecord.Initial.Count} {clonedRecord.IsSeparated(record)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("name! initial! restricted! True 2 3 8 True True 1 5 6 2 3 True", result);
    }

    [Theory]
    [InlineData("class Data", "new Data()")]
    [InlineData("class Data(int seed)", "new Data(1)")]
    [InlineData("record Data", "new Data()")]
    [InlineData("struct Data()", "new Data()")]
    public void DeepCloneCopiesPropertiesWithAccessorObsoleteAsError(string declaration, string creation)
    {
        // Arrange
        var source =
            $$"""
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial {{declaration}} : IDeepCloneable<Data>
            {
                private static int last;

                public List<int> Getter { [Obsolete("removed", true)] get; set; } = [++last];

                public List<int> Setter { get; [Obsolete("removed", true)] set; } = [++last];

                public List<int> Initial { get; [Obsolete("removed", true)] init; } = [++last];

                [Obsolete("removed", true)]
                public List<int> Marked { get; set; } = [++last];

                [Obsolete("compare")]
                public bool IsSeparated(Data other) =>
                    !ReferenceEquals(Getter, other.Getter) && !ReferenceEquals(Setter, other.Setter) && !ReferenceEquals(Initial, other.Initial) && !ReferenceEquals(Marked, other.Marked);

                [Obsolete("state")]
                public string GetState() => $"{Getter[0]} {Setter[0]} {Initial[0]} {Marked[0]}";
            }

            public static class Program
            {
                [Obsolete("run")]
                public static string Run()
                {
                    var data = {{creation}};
                    var clone = data.DeepClone();
                    return $"{clone.GetState() == data.GetState()} {clone.IsSeparated(data)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True", result);
    }

    [Fact]
    public void DeepCloneWithoutConstructorDoesNotRunSetters()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Parent(string name) : IDeepCloneable<Parent>
            {
                private Child? child;

                private Detail? detail;

                private List<int> items = [];

                private bool frozen;

                public event Action? Changed;

                public string Name { get; } = name;

                public Child? Child
                {
                    get => child;
                    set
                    {
                        child?.Attach(null);
                        child = value;
                        child?.Attach(this);
                    }
                }

                public Detail? Detail
                {
                    get => detail;
                    set
                    {
                        if (detail != value)
                        {
                            detail = value;
                            Changed?.Invoke();
                        }
                    }
                }

                public List<int> Items
                {
                    get => items;
                    set => items = frozen ? throw new InvalidOperationException() : value;
                }

                public List<int> Marks
                {
                    get;
                    set
                    {
                        field.Clear();
                        field = value;
                    }
                } = [];

                public List<int> Codes
                {
                    get;
                    init
                    {
                        field.Clear();
                        field = value;
                    }
                } = [];

                public List<int> Tags
                {
                    get;
                    set => field = frozen ? throw new InvalidOperationException() : value;
                } = [];

                public void Freeze() => frozen = true;
            }

            [GenerateDeepClone]
            public partial class Child : IDeepCloneable<Child>
            {
                [IgnoreClone]
                private Parent? parent;

                public int Value { get; set; }

                public string? ParentName => parent?.Name;

                public void Attach(Parent? value) => parent = value;
            }

            public sealed record Detail(int Value) : IDeepCloneable<Detail>
            {
                public Detail DeepClone() => new(Value);
            }

            public static class Program
            {
                public static string Run()
                {
                    var changed = 0;
                    var parent = new Parent("name") { Child = new Child { Value = 1 }, Detail = new Detail(2), Items = [3], Marks = [4], Codes = [5], Tags = [6] };
                    parent.Changed += () => changed++;
                    parent.Freeze();
                    var clone = parent.DeepClone();
                    var original = $"{parent.Child!.ParentName} {changed} {parent.Items.Count} {parent.Marks.Count} {parent.Codes.Count}";
                    parent.Child.Value = 0;
                    parent.Items.Clear();
                    parent.Marks.Clear();
                    parent.Codes.Clear();
                    parent.Tags.Clear();
                    return $"{original} {clone.Child!.Value} {clone.Detail!.Value} {ReferenceEquals(parent.Detail, clone.Detail)} {clone.Items.Count} {clone.Marks.Count} {clone.Codes.Count} {clone.Tags.Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("name 0 1 1 1 1 2 False 1 1 1 1", result);
    }

    [Fact]
    public void DeepCloneRestoresFieldsChangedBySetters()
    {
        // Arrange
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface ICounter
            {
                int Count { get; set; }
            }

            [GenerateDeepClone]
            public partial class Data : ICounter, IDeepCloneable<Data>
            {
                private readonly int limit;

                private int value;

                private int level;

                private int changes;

                private string last = "none";

                public static int Levels { get; private set; }

                public Data(int limit = 1)
                {
                    this.limit = limit;
                }

                public int Value
                {
                    get => value;
                    set
                    {
                        this.value = Math.Min(value, limit);
                        changes++;
                        last = "value";
                        ((ICounter)this).Count++;
                    }
                }

                internal int Level
                {
                    get => level;
                    set
                    {
                        level = value;
                        Levels++;
                    }
                }

                int ICounter.Count { get; set; }

                public string State => $"{limit} {value} {level} {changes} {last} {((ICounter)this).Count}";

                public void Reset() => last = "reset";
            }

            [GenerateDeepClone]
            public partial class Captured(int limit = 1) : IDeepCloneable<Captured>
            {
                public int Value
                {
                    get;
                    set => field = Math.Min(value, limit);
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data(9) { Value = 3, Level = 4 };
                    data.Value = 5;
                    data.Reset();
                    return $"{data.DeepClone().State} {Data.Levels} {new Captured(9) { Value = 6 }.DeepClone().Value}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("9 5 4 2 reset 2 1 6", result);
    }

    [Fact]
    public void DeepCloneCopiesValuesWithoutRunningSetters()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public class GenericBase<T>
            {
                private T value = default!;

                private int lower;

                public T Value
                {
                    get => value;
                    set
                    {
                        this.value = value;
                        BaseChanges++;
                    }
                }

                public int Lower
                {
                    get => lower;
                    set => lower = Math.Max(value, 3);
                }

                public int BaseChanges { get; private set; }

                public void ResetLower() => lower = 1;
            }

            [GenerateDeepClone]
            public partial class Child : IDeepCloneable<Child>;

            public sealed class Box
            {
                public int Value;

                public static explicit operator int(Box? box) => box?.Value ?? 0;
            }

            [GenerateDeepClone]
            public partial class Data : GenericBase<string>, IDeepCloneable<Data>
            {
                private int maximum = 10;

                private int limited;

                private int validated;

                private string? name;

                private double rate;

                private int notified;

                private string pattern = "";

                [IgnoreClone]
                private Uri? cache;

                private int reset;

                internal Box? box;

                public int Reset
                {
                    get => reset;
                    set => reset = maximum;
                }

                public int Boxed
                {
                    get => (int)box;
                    set => box = new Box { Value = value };
                }

                public partial int Completed { get; set; }

                public partial int Completed
                {
                    get => field;
                    set => field = Math.Min(value, maximum);
                }

                public int Limited
                {
                    get => limited;
                    set => limited = Math.Min(value, maximum);
                }

                public int Validated
                {
                    get { return validated; }
                    set
                    {
                        if (value > maximum)
                        {
                            throw new ArgumentOutOfRangeException(nameof(value));
                        }

                        validated = value;
                    }
                }

                public required int Required
                {
                    get;
                    init => field = Math.Min(value, maximum);
                }

                public int Maximum
                {
                    get => maximum;
                    set => maximum = value;
                }

                public string Name
                {
                    get => name ?? "none";
                    set => name = value;
                }

                public int Rate
                {
                    get => (int)rate;
                    set => rate = value;
                }

                public int Doubled
                {
                    get => field * 2;
                    set => field = value;
                }

                public bool Inverted
                {
                    get;
                    init => field = !value;
                }

                public int Hits { get; private set; }

                public string Note { get; private set; } = "";

                public int Notified
                {
                    get => notified;
                    set
                    {
                        notified = value;
                        Hits++;
                    }
                }

                public string Pattern
                {
                    get => pattern;
                    set
                    {
                        pattern = value;
                        cache = new Uri("https://example.com/" + value);
                    }
                }

                public Child? Child
                {
                    get;
                    set
                    {
                        field = value;
                        Hits++;
                        Note += "changed";
                        Later++;
                        limited = 0;
                    }
                }

                public int Later { get; set; }

                public string State => $"{name is null} {rate} {cache is null}";

                public static Data Create()
                {
                    var data = new Data { Required = 5, Maximum = 100, Boxed = 7, Completed = 70, Limited = 50, Validated = 60, Doubled = 3, Inverted = true, Notified = 4, Pattern = "a", Value = "b" };
                    data.ResetLower();
                    data.rate = 1.5;
                    data.Child = new Child();
                    data.limited = 50;
                    data.maximum = 40;
                    data.reset = 8;
                    data.Later = 9;
                    return data;
                }
            }

            public static class Program
            {
                private static string Format(Data x) =>
                    $"{x.Limited} {x.Validated} {x.Required} {x.Maximum} {x.Name} {x.Rate} {x.Doubled} {x.Inverted} {x.Hits} {x.Note} {x.Notified} {x.Pattern} {x.Later} {x.Value} {x.Lower} {x.BaseChanges} {x.Reset} {x.Boxed} {x.Completed}";

                public static string Run()
                {
                    var data = Data.Create();
                    var clone = data.DeepClone();
                    return $"{Format(data) == Format(clone)} {ReferenceEquals(data.Child, clone.Child)} {Format(clone)} {data.State} {clone.State} {ReferenceEquals(data.box, clone.box)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True False 50 60 5 40 none 1 6 False 2 changed 4 a 9 b 1 1 8 7 70 True 1.5 False True 1.5 True False", result);
    }

    [Fact]
    public void DeepCloneRestoresRequiredValuesChangedBySetters()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                private int maximum = 10;

                public required int First { get; set; }

                public required int Second
                {
                    get;
                    set
                    {
                        field = Math.Min(value, maximum);
                        First++;
                    }
                }

                public int Maximum
                {
                    get => maximum;
                    set => maximum = value;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { First = 1, Second = 2, Maximum = 100 };
                    data.Second = 50;
                    data.First = 1;
                    var clone = data.DeepClone();
                    return $"{clone.First} {clone.Second} {clone.Maximum}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 50 100", result);
    }

    [Fact]
    public void DeepCloneRestoresValuesChangedBySettersOfReferences()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public struct Bag
            {
                public List<int>? Items;
            }

            public record RecordBase<T>
            {
                private T id = default!;

                public T Id
                {
                    get => id;
                    private set => id = value;
                }

                public int Changes { get; private set; }

                public void Change(T value)
                {
                    Id = value;
                    Changes++;
                }
            }

            [GenerateDeepClone]
            public partial record RecordData : RecordBase<int>, IDeepCloneable<RecordData>
            {
                private readonly int fixedValue = 3;

                private int limited;

                private int initial;

                public int Limited
                {
                    get => limited;
                    set => limited = Math.Min(value, 10);
                }

                public int Initial
                {
                    get => initial;
                    init => initial = value;
                }

                public string? Tag { get; set; }

                public Bag Bag { get; set; }

                public List<int>? Items
                {
                    get => Bag.Items;
                    set
                    {
                        Bag = new Bag { Items = value };
                        limited = 0;
                        initial = 0;
                        Tag = "changed";
                        Change(0);
                    }
                }

                public int FixedValue => fixedValue;

                public static RecordData Create()
                {
                    var data = new RecordData { Items = [1], Tag = "a" };
                    data.limited = 50;
                    data.initial = 6;
                    data.Change(7);
                    return data;
                }
            }

            [GenerateDeepClone]
            public partial struct StructData : IDeepCloneable<StructData>
            {
                private List<int>? items;

                public int Selected { get; set; }

                public List<int>? Items
                {
                    get => items;
                    set
                    {
                        items = value;
                        Selected = -1;
                    }
                }
            }

            [GenerateDeepClone]
            public partial record CopiedData : IDeepCloneable<CopiedData>
            {
                private int maximum = 10;

                private int limited;

                private List<int>? items;

                public CopiedData()
                {
                }

                protected CopiedData(CopiedData original)
                {
                }

                public int Limited
                {
                    get => limited;
                    set => limited = Math.Min(value, maximum);
                }

                public int Maximum
                {
                    get => maximum;
                    set => maximum = value;
                }

                public int Selected { get; set; }

                public List<int>? Items
                {
                    get => items;
                    set
                    {
                        items = value;
                        Selected = -1;
                    }
                }
            }

            [GenerateDeepClone]
            public partial class ClassData : IDeepCloneable<ClassData>
            {
                private int initial;

                public Bag Bag { get; set; }

                public int Initial
                {
                    get => initial;
                    init => initial = value;
                }

                public List<int>? Items
                {
                    get => Bag.Items;
                    set
                    {
                        Bag = new Bag { Items = value };
                        initial = 0;
                    }
                }

                public void SetInitial(int value) => initial = value;
            }

            [GenerateDeepClone]
            public partial record InitialData : IDeepCloneable<InitialData>
            {
                private readonly int changes;

                private List<int>? items;

                private List<int>? others;

                [IgnoreClone]
                public int Ignored { get; set; }

                public List<int>? Items
                {
                    get => items;
                    init
                    {
                        items = value;
                        changes++;
                    }
                }

                public List<int>? Others
                {
                    get => others;
                    set => others = value is null ? null : new List<int>(value);
                }

                public int Changes => changes;
            }

            [GenerateDeepClone]
            public partial struct FieldData : IDeepCloneable<FieldData>
            {
                public int Limited
                {
                    get;
                    set => field = Math.Max(value, 0);
                }

                public List<int>? Items
                {
                    get;
                    set
                    {
                        field = value;
                        Limited = 100;
                    }
                }
            }

            [GenerateDeepClone]
            public readonly partial struct ReadOnlyData : IDeepCloneable<ReadOnlyData>
            {
                public string? Name { get; init; }

                public List<int>? Items
                {
                    get;
                    init
                    {
                        field = value;
                        Name = "changed";
                    }
                }
            }

            [GenerateDeepClone]
            public partial class RequiredData : IDeepCloneable<RequiredData>
            {
                public required int Selected { get; init; }

                public List<int>? Items
                {
                    get;
                    init
                    {
                        field = value;
                        Selected = -1;
                    }
                }
            }

            public static class Program
            {
                private static string Format(RecordData x) =>
                    $"{x.Id} {x.Changes} {x.Limited} {x.Initial} {x.Tag} {x.FixedValue} {x.Items?.Count}";

                private static bool IsSeparated(List<int>? source, List<int>? clone) =>
                    !ReferenceEquals(source, clone) && (source!.Count == clone!.Count);

                public static string Run()
                {
                    var data = RecordData.Create();
                    var clone = data.DeepClone();
                    var value = new StructData { Items = [1], Selected = 1 };
                    var valueClone = value.DeepClone();
                    var copied = new CopiedData { Maximum = 100, Limited = 50, Items = [1], Selected = 2 };
                    var copiedClone = copied.DeepClone();
                    var instance = new ClassData { Items = [1] };
                    instance.SetInitial(5);
                    var instanceClone = instance.DeepClone();
                    var initialClone = new InitialData { Items = [1], Others = [1], Ignored = 1 }.DeepClone();
                    var fieldClone = new FieldData { Items = [1], Limited = 3 }.DeepClone();
                    var readOnlyClone = new ReadOnlyData { Items = [1], Name = "a" }.DeepClone();
                    var requiredClone = new RequiredData { Items = [1], Selected = 4 }.DeepClone();
                    return $"{Format(data) == Format(clone)} {Format(clone)} {IsSeparated(data.Items, clone.Items)} {valueClone.Selected} {IsSeparated(value.Items, valueClone.Items)} " +
                           $"{copiedClone.Limited} {copiedClone.Maximum} {copiedClone.Selected} {IsSeparated(copied.Items, copiedClone.Items)} {instanceClone.Initial} {IsSeparated(instance.Items, instanceClone.Items)} {initialClone.Changes} {initialClone.Ignored} " +
                           $"{fieldClone.Limited} {readOnlyClone.Name} {requiredClone.Selected}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True 7 2 50 6 a 3 1 True 1 True 50 100 2 True 5 True 1 0 3 a 4", result);
    }

    [Fact]
    public void DeepCloneUsesSetterWhenFieldCannotBeWritten()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public static partial class Program
            {
                private class GenericBase<T>
                {
                    private T value = default!;

                    public T Value
                    {
                        get => value;
                        set
                        {
                            this.value = value;
                            Changed?.Invoke();
                        }
                    }

                    public T Other
                    {
                        get => other;
                        set
                        {
                            other = value;
                            Changed?.Invoke();
                        }
                    }

                    private T other = default!;

                    public static Action? Changed { get; set; }
                }

                private class ItemsBase<T>
                {
                    [ShallowClone]
                    public List<object?> Values { get; set; } = [null];

                    protected readonly List<int> items = [];

                    public List<int> Items
                    {
                        get => items;
                        init
                        {
                            items = value;
                            Values[0] = value;
                        }
                    }
                }

                [GenerateDeepClone]
                private partial class Data : GenericBase<int>, IDeepCloneable<Data>;

                [GenerateDeepClone]
                private partial class ItemsData : ItemsBase<int>, IDeepCloneable<ItemsData>;

                public static string Run()
                {
                    var data = new Data { Value = 3, Other = 4 };
                    var changes = 0;
                    GenericBase<int>.Changed = () => changes++;
                    var clone = data.DeepClone();
                    var items = new ItemsData { Items = [5] };
                    var itemsClone = items.DeepClone();
                    return $"{clone.Value} {clone.Other} {changes} {itemsClone.Items.Count} {ReferenceEquals(items.Items, itemsClone.Items)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("3 4 2 1 False", result);
    }

    [Fact]
    public void DeepCloneSetsPropertiesWrittenIntoClonedFields()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public struct Bag
            {
                public List<int>? Items;
            }

            public class Child : IDeepCloneable<Child>
            {
                public List<int>? Items { get; set; }

                public Child DeepClone() => new() { Items = Items is null ? null : [.. Items] };
            }

            #pragma warning disable BTCC0304
            [GenerateDeepClone]
            public partial class Data<T> : IDeepCloneable<Data<T>>
            {
                private object?[] values = new object?[1];

                private Bag bag;

                private Child? child;

                [ShallowClone]
                private Child shared = new();

                private readonly List<int> copiedItems = [];

                private List<string> log = [];

                private T? last;

                public static int Copied { get; set; }

                public List<int>? ArrayItems
                {
                    get => (List<int>?)values[0];
                    set => values[0] = value;
                }

                public List<int>? BagItems
                {
                    get => bag.Items;
                    set => bag.Items = value;
                }

                public List<int>? ChildItems
                {
                    get => child!.Items;
                    set => child!.Items = value;
                }

                public List<int>? SharedItems
                {
                    get => shared.Items;
                    set => shared.Items = value;
                }

                public int Count
                {
                    get;
                    set
                    {
                        field = value;
                        log.Add("changed");
                        last = default;
                    }
                }

                public List<int> CopiedItems
                {
                    get => copiedItems;
                    set
                    {
                        copiedItems.Clear();
                        copiedItems.AddRange(value);
                        Copied++;
                    }
                }

                public string State => $"{log.Count} {last}";

                public void Initialize(T value)
                {
                    child = new Child();
                    ArrayItems = [1];
                    BagItems = [1];
                    ChildItems = [1];
                    SharedItems = [1];
                    Count = 1;
                    CopiedItems = [1];
                    last = value;
                    Copied = 0;
                }
            }
            #pragma warning restore BTCC0304

            public static class Program
            {
                private static bool IsSeparated(List<int>? source, List<int>? clone) =>
                    !ReferenceEquals(source, clone) && (source!.Count == 1) && (clone!.Count == 1);

                public static string Run()
                {
                    var data = new Data<int>();
                    data.Initialize(5);
                    var shared = data.SharedItems;
                    var clone = data.DeepClone();
                    return $"{IsSeparated(data.ArrayItems, clone.ArrayItems)} {IsSeparated(data.BagItems, clone.BagItems)} {IsSeparated(data.ChildItems, clone.ChildItems)} {IsSeparated(data.CopiedItems, clone.CopiedItems)} " +
                           $"{ReferenceEquals(data.SharedItems, shared)} {ReferenceEquals(clone.SharedItems, shared)} {data.State} {clone.State} {Data<int>.Copied}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True True True True True 1 5 1 5 1", result);
    }

    [Fact]
    public void DeepCloneOfRecordDoesNotChangeSource()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public abstract record RecordBase
            {
                private List<string> baseLog = [];

                public int BaseLogged => baseLog.Count;

                protected void Log() => baseLog.Add("changed");
            }

            [GenerateDeepClone]
            public partial record DataRecord : RecordBase, IDeepCloneable<DataRecord>
            {
                private readonly object?[] values = new object?[1];

                private readonly List<string> log = [];

                private readonly List<int> copied = [];

                private readonly List<int> initial = [];

                public event Action? Changed;

                public static int Assigned { get; set; }

                public int Logged => log.Count;

                public List<int>? ArrayItems
                {
                    get => (List<int>?)values[0];
                    set => values[0] = value;
                }

                public List<int> Items
                {
                    get;
                    set
                    {
                        field = value;
                        log.Add("changed");
                        Log();
                        Changed?.Invoke();
                    }
                } = [];

                public List<int> Copied
                {
                    get => copied;
                    set
                    {
                        copied.Clear();
                        copied.AddRange(value);
                    }
                }

                public List<int> Initial
                {
                    get => initial;
                    init
                    {
                        initial = value;
                        Assigned++;
                    }
                }
            }

            [GenerateDeepClone]
            public partial struct DataStruct : IDeepCloneable<DataStruct>
            {
                private readonly object?[] values;

                public DataStruct()
                {
                    values = new object?[1];
                }

                public List<int>? ArrayItems
                {
                    get => (List<int>?)values[0];
                    set => values[0] = value;
                }
            }

            public static class Program
            {
                private static bool IsSeparated(List<int>? source, List<int>? clone) =>
                    !ReferenceEquals(source, clone) && (source!.Count == 1) && (clone!.Count == 1);

                public static string Run()
                {
                    var changed = 0;
                    var data = new DataRecord { ArrayItems = [1], Items = [1], Copied = [1], Initial = [1] };
                    data.Changed += () => changed++;
                    var arrayItems = data.ArrayItems;
                    DataRecord.Assigned = 0;
                    var clone = data.DeepClone();
                    var value = new DataStruct { ArrayItems = [1] };
                    var valueItems = value.ArrayItems;
                    var valueClone = value.DeepClone();
                    return $"{IsSeparated(data.ArrayItems, clone.ArrayItems)} {IsSeparated(data.Items, clone.Items)} {IsSeparated(data.Copied, clone.Copied)} {IsSeparated(data.Initial, clone.Initial)} {IsSeparated(value.ArrayItems, valueClone.ArrayItems)} " +
                           $"{ReferenceEquals(data.ArrayItems, arrayItems)} {ReferenceEquals(value.ArrayItems, valueItems)} {data.Logged} {data.BaseLogged} {changed} {DataRecord.Assigned}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True True True True True True 1 1 0 1", result);
    }

    [Fact]
    public void DeepCloneDoesNotWriteIntoSharedMembers()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Store
            {
                private readonly Dictionary<string, object?> values = [];

                public List<int>? Items;

                public List<int>? Get(string name) => (List<int>?)values.GetValueOrDefault(name);

                public void Set(string name, List<int>? value) => values[name] = value;

                public void Log(string message) => values["Log"] = message;
            }

            public struct Bag
            {
                public List<int>? Items;
            }

            public static class Registry
            {
                public static int Count { get; private set; }

                public static void Register(List<int>? value) => Count += value?.Count ?? 0;
            }

            #pragma warning disable BTCC0304, BTCC0305
            [GenerateDeepClone]
            public partial record Data : IDeepCloneable<Data>
            {
                private readonly Dictionary<string, object?> values = [];

                [ShallowClone]
                private readonly Store store = new();

                private readonly object?[] array = new object?[1];

                private Bag bag;

                public Store PublicStore { get; } = new();

                public List<int>? DictionaryItems
                {
                    get => (List<int>?)values.GetValueOrDefault("Items");
                    init => values.Add("Items", value);
                }

                public List<int>? FieldItems
                {
                    get => store.Items;
                    set => this.store.Items = value;
                }

                public List<int>? MethodItems
                {
                    get => store.Get("Items");
                    set => store.Set("Items", value);
                }

                public List<int>? PropertyItems
                {
                    get => PublicStore.Items;
                    set => (PublicStore!).Items = value;
                }

                public List<int>? HelperItems
                {
                    get => store.Get("Helper");
                    set => SetHelper(value);
                }

                [IgnoreClone]
                public List<int>? Ignored
                {
                    get => store.Get("Ignored");
                    set => store.Set("Ignored", value);
                }

                public List<int>? ArrayItems
                {
                    get => (List<int>?)array[0];
                    set
                    {
                        store.Log("changed");
                        array[0] = value;
                    }
                }

                public List<int>? BagItems
                {
                    get => bag.Items;
                    set => bag.Items = value;
                }

                private void SetHelper(List<int>? value) => store.Set("Helper", value);
            }

            [GenerateDeepClone]
            public partial struct DataStruct : IDeepCloneable<DataStruct>
            {
                private readonly Dictionary<string, object?> values = [];

                public DataStruct()
                {
                }

                public List<int>? Items
                {
                    get => (List<int>?)values.GetValueOrDefault("Items");
                    set => values["Items"] = value;
                }
            }

            [GenerateDeepClone]
            public partial record HandleData(nint Handle) : IDeepCloneable<HandleData>
            {
                private readonly nint handle = Handle;

                private Bag bag;

                public bool IsValid => handle == Handle;

                public List<int>? Items
                {
                    get => bag.Items;
                    set => SetBag(value);
                }

                private void SetBag(List<int>? value) => bag.Items = value;
            }

            [GenerateDeepClone]
            public partial record CopiedData : IDeepCloneable<CopiedData>
            {
                private readonly Dictionary<string, object?> values = [];

                [ShallowClone]
                private readonly Store store = new();

                public CopiedData()
                {
                }

                protected CopiedData(CopiedData original)
                {
                    values = new(original.values);
                }

                public List<int>? Items
                {
                    get => (List<int>?)values.GetValueOrDefault("Items");
                    set => values["Items"] = value;
                }

                public List<int>? SharedItems
                {
                    get => store.Items;
                    set => store.Items = value;
                }
            }

            [GenerateDeepClone]
            public partial class DataClass : IDeepCloneable<DataClass>
            {
                private readonly Dictionary<string, object?> values = [];

                [ShallowClone]
                private readonly Store store = new();

                public Store PublicStore { get; } = new();

                public Store SettableStore { get; set; } = new();

                public List<int>? Items
                {
                    get => (List<int>?)values.GetValueOrDefault("Items");
                    set
                    {
                        store.Log("changed");
                        Registry.Register(value);
                        SetItems(value);
                    }
                }

                public List<int>? SharedItems
                {
                    get => store.Items;
                    set => this.store.Items = value;
                }

                public List<int>? PropertyItems
                {
                    get => PublicStore.Items;
                    set => (PublicStore!).Items = value;
                }

                public List<int>? SettableItems
                {
                    get => SettableStore.Items;
                    set => SettableStore.Items = value;
                }

                private void SetItems(List<int>? value) => values["Items"] = value;
            }
            #pragma warning restore BTCC0304, BTCC0305

            public static class Program
            {
                private static string Compare(List<int>? initial, List<int>? source, List<int>? clone) =>
                    $"{(ReferenceEquals(source, initial) ? "same" : "changed")}-{(ReferenceEquals(source, clone) ? "shared" : clone!.Count)}";

                public static string Run()
                {
                    List<int> items = [1];
                    var data = new Data { DictionaryItems = items, FieldItems = items, MethodItems = items, PropertyItems = items, HelperItems = items, Ignored = items, ArrayItems = items, BagItems = items };
                    var clone = data.DeepClone();
                    var value = new DataStruct { Items = items };
                    var valueClone = value.DeepClone();
                    var copied = new CopiedData { Items = items, SharedItems = items };
                    var copiedClone = copied.DeepClone();
                    var handle = new HandleData(1) { Items = items };
                    var handleClone = handle.DeepClone();
                    var instance = new DataClass { Items = items, SharedItems = items, PropertyItems = items, SettableItems = items };
                    var instanceClone = instance.DeepClone();
                    return $"{Compare(items, data.DictionaryItems, clone.DictionaryItems)} {Compare(items, data.FieldItems, clone.FieldItems)} {Compare(items, data.MethodItems, clone.MethodItems)} {Compare(items, data.PropertyItems, clone.PropertyItems)} " +
                           $"{Compare(items, data.HelperItems, clone.HelperItems)} {Compare(items, data.Ignored, clone.Ignored)} {Compare(items, data.ArrayItems, clone.ArrayItems)} {Compare(items, data.BagItems, clone.BagItems)} " +
                           $"{Compare(items, value.Items, valueClone.Items)} {Compare(items, copied.Items, copiedClone.Items)} {Compare(items, copied.SharedItems, copiedClone.SharedItems)} " +
                           $"{Compare(items, instance.Items, instanceClone.Items)} {Compare(items, instance.SharedItems, instanceClone.SharedItems)} {Compare(items, instance.PropertyItems, instanceClone.PropertyItems)} {Compare(items, instance.SettableItems, instanceClone.SettableItems)} {Compare(items, handle.Items, handleClone.Items)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("same-shared same-shared same-shared same-shared same-shared same-shared same-1 same-1 same-shared same-1 same-shared same-1 same-shared same-shared same-shared same-1", result);
    }

    [Fact]
    public void DeepCloneWritesFieldsWhenSettersWriteIntoSharedMembers()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Store
            {
                public object? Last;
            }

            public readonly struct ItemList(List<int> values)
            {
                private readonly List<int> values = values;

                public static implicit operator List<int>(ItemList value) => value.values;

                public static implicit operator ItemList(List<int> value) => new(value);
            }

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                [ShallowClone]
                public readonly Store Store = new();

                private readonly int[]? array;

                private List<int>? items;

                private List<int> required = [];

                [ShallowClone]
                public readonly Store Other = new();

                private ItemList values = new([]);

                public List<int> Values
                {
                    get => values;
                    set
                    {
                        values = value;
                        Other.Last = value;
                    }
                }

                public int[]? Array
                {
                    get => array;
                    init
                    {
                        array = value;
                        Store.Last = value;
                    }
                }

                public List<int>? Items
                {
                    get => items;
                    set
                    {
                        items = value;
                        Store.Last = value;
                    }
                }

                public required List<int> Required
                {
                    get => required;
                    set
                    {
                        required = value;
                        Store.Last = value;
                    }
                }

                [ShallowClone]
                public List<int>? Shared
                {
                    get;
                    set
                    {
                        field = value;
                        Store.Last = value;
                    }
                }
            }

            [GenerateDeepClone]
            public partial record RecordData : IDeepCloneable<RecordData>
            {
                [ShallowClone]
                public readonly Store Store = new();

                private List<int>? items;

                private List<int> required = [];

                [IgnoreClone]
                public List<int>? Ignored
                {
                    get;
                    set
                    {
                        field = value;
                        Store.Last = value;
                    }
                }

                public required List<int> Required
                {
                    get => required;
                    set
                    {
                        required = value;
                        Store.Last = value;
                    }
                }

                public List<int>? Items
                {
                    get => items;
                    set
                    {
                        items = value;
                        Store.Last = value;
                    }
                }
            }

            public static class Program
            {
                private static string Compare(IReadOnlyCollection<int>? source, IReadOnlyCollection<int>? clone) =>
                    ReferenceEquals(source, clone) ? "shared" : $"{clone?.Count}";

                public static string Run()
                {
                    var data = new Data { Required = [1], Shared = [1], Array = [1], Values = [1], Items = [1] };
                    var last = data.Items;
                    var clone = data.DeepClone();
                    var value = new RecordData { Required = [1], Ignored = [1], Items = [1] };
                    var valueLast = value.Items;
                    var valueClone = value.DeepClone();
                    return $"{ReferenceEquals(data.Store.Last, last)} {Compare(data.Array, clone.Array)} {Compare(data.Items, clone.Items)} {Compare(data.Required, clone.Required)} {Compare(data.Shared, clone.Shared)} {Compare(data.Values, clone.Values)} " +
                           $"{ReferenceEquals(value.Store.Last, valueLast)} {valueClone.Ignored is null} {Compare(value.Required, valueClone.Required)} {Compare(value.Items, valueClone.Items)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True 1 1 1 shared 1 True True 1 1", result);
    }

    [Fact]
    public void DeepCloneKeepsValuesSetBySettersOfClones()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                [IgnoreClone]
                public int CountBefore { get; private set; }

                [ShallowClone]
                public ReadOnlyCollection<int>? ViewBefore { get; private set; }

                public List<int> Values
                {
                    get;
                    set
                    {
                        field = value;
                        CountBefore = value.Count;
                        CountAfter = value.Count;
                        ViewBefore = new(value);
                        ViewAfter = new(value);
                        view = new(value);
                    }
                } = [];

                [ShallowClone]
                public ReadOnlyCollection<int>? ViewAfter { get; private set; }

                [ShallowClone]
                private ReadOnlyCollection<int>? view;

                [IgnoreClone]
                public int CountAfter { get; private set; }

                public string Describe() => $"{CountBefore} {CountAfter} {ViewBefore?.Count} {ViewAfter?.Count} {view?.Count}";
            }

            [GenerateDeepClone]
            public partial record DataRecord : IDeepCloneable<DataRecord>
            {
                [IgnoreClone]
                public int CountBefore { get; private set; }

                public List<int> Values
                {
                    get;
                    set
                    {
                        field = value;
                        CountBefore = value.Count;
                        CountAfter = value.Count;
                        View = new(value);
                    }
                } = [];

                [ShallowClone]
                public ReadOnlyCollection<int>? View { get; private set; }

                [IgnoreClone]
                public int CountAfter { get; private set; }

                public string Describe() => $"{CountBefore} {CountAfter} {View?.Count}";
            }

            [GenerateDeepClone]
            public partial class Number : IDeepCloneable<Number>
            {
                private int stored;

                public int Value
                {
                    get => stored - 1;
                    set
                    {
                        stored = value + 1;
                        Tag = null;
                    }
                }

                [ShallowClone]
                public object? Tag { get; set; }
            }

            [GenerateDeepClone]
            public partial class Logged : IDeepCloneable<Logged>
            {
                [IgnoreClone]
                public string Log { get; private set; } = "";

                public List<int> Values
                {
                    get;
                    set
                    {
                        field = value;
                        Log += "V";
                    }
                } = [];

                [ShallowClone]
                public object? Tag
                {
                    get;
                    set
                    {
                        field = value;
                        Log += "T";
                    }
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Values = [1, 2] }.DeepClone();
                    data.Values.Add(3);
                    var record = new DataRecord { Values = [1, 2] }.DeepClone();
                    record.Values.Add(3);
                    var number = new Number { Value = 5, Tag = "a" }.DeepClone();
                    return $"{data.Describe()} | {record.Describe()} | {number.Value} {number.Tag} | {new Logged { Tag = "b" }.DeepClone().Log}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("2 2 3 3 3 | 2 2 3 | 5 a | VT", result);
    }

    [Fact]
    public void DeepCloneUsesAttributesOfPrimaryConstructorParameters()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Service
            {
            }

            [GenerateDeepClone]
            public partial class Data([ShallowClone] Service service, [IgnoreClone] List<int>? ignored, [ShallowClone] List<int> shared, List<int> cloned) : IDeepCloneable<Data>
            {
                public Service Service => service;

                public List<int>? Ignored() => ignored;

                public List<int> Shared() => shared;

                public List<int> Cloned() => cloned;
            }

            [GenerateDeepClone]
            public partial struct DataStruct([ShallowClone] List<int> shared, List<int> cloned) : IDeepCloneable<DataStruct>
            {
                public List<int> Shared() => shared;

                public List<int> Cloned() => cloned;
            }

            [GenerateDeepClone]
            public partial record DataRecord([ShallowClone] List<int> Shared, [IgnoreClone] List<int>? Ignored, [property: ShallowClone] List<int> SharedProperty, List<int> Cloned) : IDeepCloneable<DataRecord>;

            public class Base<T>([ShallowClone] T value)
            {
                public T Value() => value;
            }

            [GenerateDeepClone]
            public partial class Derived(Service service) : Base<Service>(service), IDeepCloneable<Derived>
            {
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data(new Service(), [1], [2], [3]);
                    var dataClone = data.DeepClone();
                    var dataStruct = new DataStruct([1], [2]);
                    var structClone = dataStruct.DeepClone();
                    var record = new DataRecord([1], [2], [3], [4]);
                    var recordClone = record.DeepClone();
                    var derived = new Derived(new Service());
                    return $"{ReferenceEquals(data.Service, dataClone.Service)} {dataClone.Ignored() is null} {ReferenceEquals(data.Shared(), dataClone.Shared())} {ReferenceEquals(data.Cloned(), dataClone.Cloned())} | " +
                           $"{ReferenceEquals(dataStruct.Shared(), structClone.Shared())} {ReferenceEquals(dataStruct.Cloned(), structClone.Cloned())} | " +
                           $"{ReferenceEquals(record.Shared, recordClone.Shared)} {recordClone.Ignored is null} {ReferenceEquals(record.SharedProperty, recordClone.SharedProperty)} {ReferenceEquals(record.Cloned, recordClone.Cloned)} | " +
                           $"{ReferenceEquals(derived.Value(), derived.DeepClone().Value())}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True True False | True False | True True True False | True", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DeepCloneUsesAttributesOfPrimaryConstructorParametersOfReferencedRecord(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Library;

            public record Entity([ShallowClone] List<int> Shared, List<int> Cloned);
            """;
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            using Library;

            namespace Test;

            [GenerateDeepClone]
            public partial record Data(List<int> Shared, List<int> Cloned) : Entity(Shared, Cloned), IDeepCloneable<Data>;

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data([1], [2]);
                    var clone = data.DeepClone();
                    return $"{ReferenceEquals(data.Shared, clone.Shared)} {ReferenceEquals(data.Cloned, clone.Cloned)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("True False", result);
    }

    [Fact]
    public void DeepCloneRunsSettersReplacingSharedMembers()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Store
            {
                public List<int> Items = [];

                public event Action? Changed;

                public void Raise() => Changed?.Invoke();
            }

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                private Store? store;

                [ShallowClone]
                private Store last = new();

                [ShallowClone]
                private readonly List<int> values = [];

                [IgnoreClone]
                public int Hits { get; private set; }

                [ShallowClone]
                public Store? Store
                {
                    get => store;
                    set
                    {
                        store = value;
                        this.last = value!;
                        value!.Changed += OnChanged;
                    }
                }

                [ShallowClone]
                public List<int> Values
                {
                    get => values;
                    set
                    {
                        values.Clear();
                        values.AddRange(value);
                    }
                }

                private void OnChanged() => Hits += last.Items.Count;
            }

            [GenerateDeepClone]
            public partial record DataRecord : IDeepCloneable<DataRecord>
            {
                [ShallowClone]
                private Store store = new();

                public List<int> Items
                {
                    get => store.Items;
                    set => store = new Store { Items = value };
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var store = new Store { Items = [1] };
                    var data = new Data { Store = store, Values = [1] };
                    var clone = data.DeepClone();
                    store.Raise();
                    var value = new DataRecord { Items = [1] };
                    var valueClone = value.DeepClone();
                    return $"{data.Hits} {clone.Hits} {data.Values.Count} {clone.Values.Count} {ReferenceEquals(value.Items, valueClone.Items)} {valueClone.Items.Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 1 1 1 False 1", result);
    }

    [Fact]
    public void DeepCloneUsesAttributesOfFieldAndPropertiesReturningIt()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IHolder
            {
                IReadOnlyList<int>? Ignored { get; }
            }

            [GenerateDeepClone]
            public partial class Data : IHolder, IDeepCloneable<Data>
            {
                private List<int>? ignored;

                private List<int>? copied;

                private List<int>? shared;

                [ShallowClone]
                private List<int>? marked;

                private List<int>? lazy;

                private List<int>? ignoredInternal;

                private int count;

                [IgnoreClone]
                public IReadOnlyList<int>? Ignored => ignored;

                IReadOnlyList<int>? IHolder.Ignored => ignored;

                public List<int>? Copied => copied;

                [IgnoreClone]
                public IReadOnlyList<int>? CopiedView => copied;

                [ShallowClone]
                public List<int>? Shared => shared;

                [IgnoreClone]
                public IReadOnlyList<int>? SharedView => shared;

                public List<int>? Marked
                {
                    get => marked;
                    set => marked = value;
                }

                [field: ShallowClone]
                public List<int>? MarkedAuto { get; set; }

                [IgnoreClone]
                public List<int> Lazy
                {
                    get
                    {
                        if (!IsEmpty())
                        {
                            return lazy!;
                        }

                        lazy = new Func<List<int>>(() => { return []; })();
                        return lazy;

                        bool IsEmpty()
                        {
                            return lazy is null;
                        }
                    }
                }

                [IgnoreClone]
                internal IReadOnlyList<int>? IgnoredInternal => ignoredInternal;

                [IgnoreClone]
                public int Twice => count * 2;

                public void Fill()
                {
                    ignored = [1];
                    copied = [1];
                    shared = [1];
                    lazy = [1];
                    ignoredInternal = [1];
                    count = 1;
                }
            }

            public class Base
            {
                private readonly List<int>? items = [1];

                [IgnoreClone]
                public IReadOnlyList<int>? BaseItems => items;
            }

            [GenerateDeepClone]
            public partial class NamedData(string name) : Base, IDeepCloneable<NamedData>
            {
                private readonly List<int>? items = [1];

                private List<int>? ignored = [1];

                private List<int>? Auto { get; } = [1];

                [IgnoreClone]
                public IReadOnlyList<int>? AutoView => Auto;

                [ShallowClone]
                public IReadOnlyList<int>? Items => items;

                public string Name { get; } = name;

                [IgnoreClone]
                public List<int>? Ignored
                {
                    get => ignored;
                    set => ignored = value;
                }

                [ShallowClone]
                public List<int> Shared { get; init; } = [1];
            }

            [GenerateDeepClone]
            public partial record DataRecord(string Name) : IDeepCloneable<DataRecord>
            {
                private List<int>? ignored = [1];

                [IgnoreClone]
                public IReadOnlyList<int>? Ignored => ignored;

                public void Clear() => ignored = null;
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Marked = [1], MarkedAuto = [1] };
                    data.Fill();
                    var clone = data.DeepClone();
                    var named = new NamedData("name");
                    var namedClone = named.DeepClone();
                    return $"{clone.Ignored is null} {clone.Copied!.Count} {ReferenceEquals(data.Copied, clone.Copied)} {ReferenceEquals(data.Shared, clone.Shared)} " +
                           $"{ReferenceEquals(data.Marked, clone.Marked)} {ReferenceEquals(data.MarkedAuto, clone.MarkedAuto)} {clone.Lazy.Count} {clone.Twice} {clone.IgnoredInternal is null} " +
                           $"{namedClone.Ignored is null} {named.Ignored!.Count} {ReferenceEquals(named.Shared, namedClone.Shared)} {namedClone.BaseItems is null} {ReferenceEquals(named.Items, namedClone.Items)} {namedClone.AutoView!.Count} " +
                           $"{new DataRecord("name").DeepClone().Ignored is null}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True 1 False True True True 0 2 True True 1 True True True 1 True", result);
    }

    [Theory]
    [InlineData("items", true)]
    [InlineData("this.items", true)]
    [InlineData("(items)", true)]
    [InlineData("(IReadOnlyList<int>)items", true)]
    [InlineData("items!", true)]
    [InlineData("items ?? []", true)]
    [InlineData("items ??= []", true)]
    [InlineData("other.items", false)]
    [InlineData("items.AsReadOnly()", false)]
    public void DeepCloneUsesAttributeOfPropertyReturningField(string expression, bool expected)
    {
        // Arrange
        var source =
            $$"""
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public class Holder
            {
                public List<int> items = [];
            }

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                private List<int> items = [1];

                [ShallowClone]
                private readonly Holder other = new();

                [ShallowClone]
                public IReadOnlyList<int> Items => {{expression}};

                public bool IsShared(Data data) => ReferenceEquals(items, data.items) && ReferenceEquals(other, data.other);
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data();
                    return $"{data.IsShared(data.DeepClone())}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal($"{expected}", result);
    }

    [Theory]
    [InlineData("var items = this.items; if (items is null) { items = []; this.items = items; } return items;", true)]
    [InlineData("var items = this.items; if (items is null) { this.items = items = []; } return items;", true)]
    [InlineData("if (items is null) { var items = new List<int>(); this.items = items; } return items;", true)]
    [InlineData("var items = Volatile.Read(ref this.items); return items!;", true)]
    [InlineData("var items = this.items; return items!;", true)]
    [InlineData("var items = this.items; count++; return items!;", true)]
    [InlineData("List<int>? items; lock (this) { items = this.items; } return items!;", true)]
    [InlineData("lock (this) { return items!; }", true)]
    [InlineData("lock (this) { var items = this.items; return items!; }", true)]
    [InlineData("lock (this) { var count = this.count; if (items is null) { items = new List<int>(count); } return items; }", true)]
    [InlineData("if (this.items is not { } items) { throw new InvalidOperationException(); } return items;", true)]
    [InlineData("foreach (var items in new[] { 1 }) { _ = items; } return this.items!;", true)]
    [InlineData("if (items is null) { var list = new List<int>(); items = list; } return items;", true)]
    [InlineData("var count = this.count; if (items is null) { items = new List<int>(count); } return items;", true)]
    [InlineData("if (items is null) { items = []; } { var items = this.items; return items; }", true)]
    [InlineData("var items = this.items!.ToList(); return items;", false)]
    [InlineData("var items = this.items; items = items!.ToList(); return items;", false)]
    [InlineData("var items = new List<int>(); if (count > 5) { items = this.items; } return items!;", false)]
    [InlineData("var items = new List<int>(); if (count > 5) { return items; } return this.items!;", false)]
    [InlineData("{ var items = this.items; _ = items; } { var items = Find(); return items!; }", false)]
    [InlineData("{ var items = new List<int>(); if (count > 5) { return items; } } { var items = this.items; return items!; }", false)]
    [InlineData("if (Find() is { } items) { return items; } throw new InvalidOperationException();", false)]
    [InlineData("foreach (var items in new[] { Find() }) { return items!; } throw new InvalidOperationException();", false)]
    [InlineData("this.items = Find(); { var items = new List<int>(); return items; }", false)]
    [InlineData("if (count > 5) { return spare; } return items!;", false)]
    [InlineData("if (count > 5) { return []; } return items!;", false)]
    [InlineData("if (items!.Count > 0) { return items; } return [];", false)]
    [InlineData("throw new InvalidOperationException();", false)]
    public void DeepCloneUsesAttributeOfPropertyWithGetterBody(string body, bool expected)
    {
        // Arrange
        var source =
            $$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Threading;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                private List<int>? items = [1];

                private List<int> spare = [];

                private int count = 1;

                [ShallowClone]
                public IReadOnlyList<int> Items
                {
                    get { {{body}} }
                }

                public List<int>? Find() => items;
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data();
                    return $"{ReferenceEquals(data.Find(), data.DeepClone().Find())}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal($"{expected}", result);
    }

    [Theory]
    [InlineData("var count = this.count * 2; return count;")]
    [InlineData("int count; count = this.count * 2; return count;")]
    [InlineData("var count = this.count; count += 2; return count;")]
    [InlineData("var count = this.count; count++; return count;")]
    [InlineData("var count = this.count; count--; return count;")]
    [InlineData("var count = this.count; ++count; return count;")]
    [InlineData("var count = this.count; --count; return count;")]
    [InlineData("var count = this.count; Interlocked.Increment(ref count); return count;")]
    [InlineData("var count = this.count; _ = Int32.TryParse(\"5\", out count); return count;")]
    [InlineData("_ = Int32.TryParse(\"5\", out var count); return count;")]
    public void DeepCloneCopiesFieldWhenGetterReturnsChangedLocal(string body)
    {
        // Arrange
        var source =
            $$"""
            using System;
            using System.Threading;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                private int count = 1;

                public int Count
                {
                    get { {{body}} }
                    set => count = value;
                }

                public int GetCount() => count;
            }

            public static class Program
            {
                public static string Run() => $"{new Data().DeepClone().GetCount()}";
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1", result);
    }

    [Fact]
    public void DeepCloneIsGeneratedWhenLocalRefersToItself()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                private int count;

                public int Count
                {
                    get { var count = count; return count; }
                    set => this.count = value;
                }
            }
            """;

        // Act
        var ids = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Equal(["CS0841"], ids);
    }

    [Fact]
    public void DeepCloneCopiesMembersCompletedByOtherGenerator()
    {
        // Arrange
        const string otherSource =
            """
            #nullable enable

            namespace Test;

            partial class Data
            {
                public System.Collections.Generic.List<int>? Items
                {
                    get => items;
                    set => items = value;
                }

                public int Count
                {
                    get => count;
                    set => count = value;
                }

                public partial System.Collections.Generic.List<int>? Tags
                {
                    get => field;
                    set
                    {
                        field = value;
                        Changes++;
                    }
                }

                internal partial System.Collections.Generic.List<int>? Marks
                {
                    get => field;
                    set => field = value;
                }
            }

            partial class GenericBase<T>
            {
                internal partial System.Collections.Generic.List<T>? Marks
                {
                    get => field;
                    set => field = value;
                }
            }

            partial class NamedData
            {
                public partial System.Collections.Generic.List<int>? Tags
                {
                    get => field;
                    set => field = value;
                }

                public partial System.Collections.Generic.List<int>? Codes
                {
                    get => field;
                    init => field = value;
                }
            }
            """;
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                public int Changes { get; private set; }

                private List<int>? items;

                private int count;

                public partial List<int>? Tags { get; set; }

                internal partial List<int>? Marks { get; set; }

                private List<int>? codes;

                public partial IReadOnlyList<int>? Codes { get; }

                public partial IReadOnlyList<int>? Codes => codes;

                public void Fill() => codes = [0, 0];
            }

            public partial class GenericBase<T>
            {
                internal partial List<T>? Marks { get; set; }
            }

            [GenerateDeepClone]
            public partial class DerivedData : GenericBase<int>, IDeepCloneable<DerivedData>;

            [GenerateDeepClone]
            public partial class NamedData(string name) : IDeepCloneable<NamedData>
            {
                public string Name { get; } = name;

                public partial List<int>? Tags { get; set; }

                public partial List<int>? Codes { get; init; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Items = [1], Count = 2, Tags = [3], Marks = [4] };
                    data.Fill();
                    var clone = data.DeepClone();
                    data.Items.Clear();
                    data.Tags.Clear();
                    data.Marks.Clear();
                    var derived = new DerivedData { Marks = [7] };
                    var derivedClone = derived.DeepClone();
                    derived.Marks.Clear();
                    var named = new NamedData("name") { Tags = [5], Codes = [6] };
                    var namedClone = named.DeepClone();
                    named.Tags.Clear();
                    named.Codes.Clear();
                    return $"{clone.Items!.Count} {clone.Count} {clone.Tags!.Count} {clone.Marks!.Count} {clone.Codes!.Count} {derivedClone.Marks!.Count} {namedClone.Name} {namedClone.Tags!.Count} {namedClone.Codes!.Count} {clone.Changes}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(otherSource, source);

        // Assert
        Assert.Equal("1 2 1 1 2 1 name 1 1 1", result);
    }

    [Fact]
    public void DeepCloneCopiesPartialPropertiesOfGenericBase()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public sealed class Child : IDeepCloneable<Child>
            {
                public static int Cloned { get; private set; }

                public Child DeepClone()
                {
                    Cloned++;
                    return new Child();
                }
            }

            public partial class Base<T>
            {
                private T? ignored;

                [IgnoreClone]
                public partial T? Ignored { get; set; }

                public partial T? Ignored
                {
                    get => ignored;
                    set => ignored = value;
                }

                public partial Child? Child { get; set; }

                public partial Child? Child
                {
                    get => field;
                    set
                    {
                        field = value;
                        Changed++;
                    }
                }

                public int Changed { get; set; }
            }

            [GenerateDeepClone]
            public partial class Data : Base<int>, IDeepCloneable<Data>;

            [GenerateDeepClone]
            public partial class FixedData(int value) : Base<int>, IDeepCloneable<FixedData>
            {
                public int Value { get; } = value;
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Ignored = 1, Child = new Child() };
                    var clone = data.DeepClone();
                    var cloned = Child.Cloned;
                    var fixedData = new FixedData(2) { Ignored = 1, Child = new Child() };
                    var fixedClone = fixedData.DeepClone();
                    return $"{clone.Ignored} {clone.Changed} {cloned} {fixedClone.Ignored} {fixedClone.Changed} {fixedClone.Value} {Child.Cloned - cloned}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("0 1 1 0 1 2 1", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.OtherFrameworkProject)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DeepCloneCopiesVisibleFieldsOfReferencedProject(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            using System;
            using System.Collections.Generic;

            namespace Library;

            public class Entity
            {
                protected readonly List<int> fixedItems = [];

                protected List<int>? items;

                private List<int>? body;

                private int hidden;

                private protected int restricted;

                public string? EqualityContract { get; set; }

                public event EventHandler? Changed;

                public List<int>? Field;

                public List<int>? Body
                {
                    get => body;
                    set
                    {
                        body = value;
                        Changed?.Invoke(this, EventArgs.Empty);
                    }
                }

                public virtual List<int>? Virtual { get; set; }

                public virtual int Number { get; set; }

                protected List<int>? Auto { get; set; }

                public string State => $"{fixedItems.Count}{items!.Count}{body!.Count}{Field!.Count}{Virtual!.Count}{Number}{Auto!.Count}";

                public string HiddenState => $"{hidden}{restricted}";

                public void Fill()
                {
                    fixedItems.AddRange([0]);
                    items = [0, 0];
                    body = [0, 0, 0];
                    Field = [0, 0, 0, 0];
                    Virtual = [0, 0, 0, 0, 0];
                    Number = 6;
                    Auto = [0, 0, 0, 0, 0, 0, 0];
                    hidden = 8;
                    restricted = 9;
                    EqualityContract = "contract";
                }

                public void Clear()
                {
                    fixedItems.Clear();
                    items!.Clear();
                    body!.Clear();
                    Field!.Clear();
                    Virtual!.Clear();
                    Number = 0;
                    Auto!.Clear();
                }
            }
            """;
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;
            using Library;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : Entity, IDeepCloneable<Data>
            {
                public List<int>? Items
                {
                    get => items;
                    set => items = value;
                }

                public override List<int>? Virtual
                {
                    get => base.Virtual;
                    set => base.Virtual = value;
                }

                public override int Number
                {
                    get => base.Number;
                }
            }

            [GenerateDeepClone]
            public partial class NamedData(string name) : Entity, IDeepCloneable<NamedData>
            {
                public string Name { get; } = name;

                public List<int>? Items
                {
                    get => items;
                    set => items = value;
                }

                public override List<int>? Virtual
                {
                    get => base.Virtual;
                    set => base.Virtual = value;
                }

                public override int Number
                {
                    get => base.Number;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var changed = 0;
                    var data = new Data();
                    data.Fill();
                    data.Changed += (_, _) => changed++;
                    var clone = data.DeepClone();
                    clone.Body = clone.Body;
                    data.Clear();
                    var named = new NamedData("name");
                    named.Fill();
                    named.Changed += (_, _) => changed++;
                    var namedClone = named.DeepClone();
                    namedClone.Body = namedClone.Body;
                    named.Clear();
                    return $"{clone.State} {clone.HiddenState} {namedClone.Name} {namedClone.State} {namedClone.HiddenState} {changed} {clone.EqualityContract} {namedClone.EqualityContract}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("1234567 00 name 1234567 89 0 contract contract", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.OtherFrameworkProject)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DeepCloneCopiesOverriddenPropertiesOfReferencedProject(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            using System.Collections.Generic;

            namespace Library;

            public static class Sequence
            {
                private static int last;

                public static int Next() => ++last;
            }

            public abstract class Entity
            {
                private int custom = Sequence.Next();

                public virtual int Own { get; } = Sequence.Next();

                public virtual int Passed { get; } = Sequence.Next();

                public virtual int Overridden { get; } = Sequence.Next();

                public virtual int Custom
                {
                    get => custom;
                    set => custom = value;
                }

                public virtual List<int> Local { get; } = [];

                public virtual List<int> Marked { get; } = [];

                public virtual List<int> Items { get; } = [];

                protected virtual List<int>? Guarded { get; set; }

                protected abstract List<int>? Stored { get; set; }

                public string State => $"{Own} {Passed} {Overridden} {Custom} {Items.Count} {Guarded!.Count} {Stored!.Count}";

                public void Fill()
                {
                    Items.Add(0);
                    Guarded = [0];
                    Stored = [0];
                }

                public void Clear()
                {
                    Items.Clear();
                    Guarded!.Clear();
                }
            }

            public abstract class Document : Entity
            {
                public override int Own { get; } = Sequence.Next();

                public override int Passed => base.Passed;
            }
            """;
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;
            using Library;

            namespace Test;

            [GenerateDeepClone]
            public partial class Plain : Document, IDeepCloneable<Plain>
            {
                private readonly List<int> local = [];

                public override int Overridden { get; } = Sequence.Next();

                [ShallowClone]
                public override List<int> Local => local;

                protected override List<int>? Stored { get; set; }
            }

            public abstract class Middle : Document
            {
                private readonly List<int>?[] values = new List<int>?[1];

                public static int Changed { get; set; }

                public override int Overridden => base.Overridden;

                protected override List<int>? Guarded
                {
                    get => base.Guarded;
                    set => base.Guarded = value;
                }

                protected override List<int>? Stored
                {
                    get => values[0];
                    set
                    {
                        values[0] = value;
                        Changed++;
                    }
                }
            }

            [GenerateDeepClone]
            public partial class Data : Middle, IDeepCloneable<Data>
            {
                public override int Own => base.Own;

                public override int Passed => base.Passed;

                public override int Overridden => base.Overridden;

                public override int Custom => base.Custom;

                [ShallowClone]
                public override List<int> Marked => base.Marked;

                public override List<int> Items => base.Items;

                protected override List<int>? Guarded
                {
                    get => base.Guarded;
                    set => base.Guarded = value;
                }
            }

            [GenerateDeepClone]
            public partial class NamedData(string name) : Middle, IDeepCloneable<NamedData>
            {
                public string Name { get; } = name;

                public override List<int> Items => base.Items;
            }

            public static class Program
            {
                private static bool IsCopied(Entity source, Entity clone)
                {
                    var state = source.State;
                    source.Clear();
                    return clone.State == state;
                }

                public static string Run()
                {
                    var plain = new Plain();
                    plain.Fill();
                    var data = new Data();
                    data.Fill();
                    var named = new NamedData("name");
                    named.Fill();
                    Middle.Changed = 0;
                    return $"{IsCopied(plain, plain.DeepClone())} {IsCopied(data, data.DeepClone())} {IsCopied(named, named.DeepClone())} {Middle.Changed} {ReferenceEquals(plain.Local, plain.DeepClone().Local)} {ReferenceEquals(data.Marked, data.DeepClone().Marked)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("True True True 0 True True", result);
    }

    [Fact]
    public void DeepCloneDoesNotFollowReferenceToOwner()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            #pragma warning disable BTCC0304, BTCC0305
            [GenerateDeepClone]
            public partial class Node : IDeepCloneable<Node>
            {
                private Node? parent;

                private Node? child;

                public int Value { get; set; }

                public Node? Parent => parent;

                public Node? Child
                {
                    get => child;
                    set
                    {
                        child = value;
                        child?.parent = this;
                    }
                }
            }

            [GenerateDeepClone]
            public partial class NamedNode(string name) : IDeepCloneable<NamedNode>
            {
                private NamedNode? parent;

                public string Name { get; } = name;

                public NamedNode? Parent => parent;

                public List<NamedNode> Children { get; } = [];

                public void Add(NamedNode node)
                {
                    node.parent = this;
                    Children.Add(node);
                }
            }

            [GenerateDeepClone]
            public partial class Order : IDeepCloneable<Order>
            {
                public OrderLine Line { get; }

                public Order()
                {
                    Line = new OrderLine(this);
                }
            }

            [GenerateDeepClone]
            public partial class OrderLine(Order order) : IDeepCloneable<OrderLine>
            {
                public Order Order => order;
            }

            [GenerateDeepClone]
            public partial class Editor : IDeepCloneable<Editor>
            {
                private readonly Action save;

                private readonly Dictionary<int, int> cache = [];

                public int Saved { get; private set; }

                public int Cached => cache.Count;

                public Editor()
                {
                    save = () => Saved++;
                }

                public void Save()
                {
                    save();
                    cache[Saved] = Saved;
                }
            }
            #pragma warning restore BTCC0304, BTCC0305

            public static class Program
            {
                public static string Run()
                {
                    var node = new Node { Value = 1, Child = new Node { Value = 2 } };
                    var clone = node.DeepClone();
                    var root = new NamedNode("root");
                    root.Add(new NamedNode("child"));
                    var named = root.Children[0].DeepClone();
                    var order = new Order().DeepClone();
                    var editor = new Editor();
                    editor.Save();
                    var editorClone = editor.DeepClone();
                    editorClone.Save();
                    return $"{clone.Child!.Value} {ReferenceEquals(clone.Child.Parent, clone)} {ReferenceEquals(node.Child.Parent, node)} {named.Name} {ReferenceEquals(named.Parent, root)} " +
                           $"{ReferenceEquals(order.Line.Order, order)} {editor.Saved} {editorClone.Saved} {editorClone.Cached}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("2 True True child True True 1 2 1", result);
    }

    [Fact]
    public void DeepCloneFollowsReferenceWhoseBackReferenceIsMarked()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            #pragma warning disable BTCC0304, BTCC0305
            [GenerateDeepClone]
            public partial class Owner : IDeepCloneable<Owner>
            {
                private FieldPart? fieldPart;

                private PropertyPart? propertyPart;

                private ReturningPart? returningPart;

                private MiddlePart? middlePart;

                private UnmarkedPart? unmarkedPart;

                public string State => $"{fieldPart?.State} {propertyPart?.State} {returningPart?.State} {middlePart?.State} {unmarkedPart?.State}";

                public Owner Fill()
                {
                    fieldPart = new FieldPart(this);
                    propertyPart = new PropertyPart(this);
                    returningPart = new ReturningPart(this);
                    middlePart = new MiddlePart(new LastPart(this));
                    unmarkedPart = new UnmarkedPart(this);
                    return this;
                }
            }

            [GenerateDeepClone]
            public partial class FieldPart(Owner? value) : IDeepCloneable<FieldPart>
            {
                [IgnoreClone]
                private readonly Owner? owner = value;

                public string State => $"field{owner is null}";
            }

            [GenerateDeepClone]
            public partial class PropertyPart(Owner? value) : IDeepCloneable<PropertyPart>
            {
                [ShallowClone]
                public Owner? Owner { get; } = value;

                public string State => $"property{Owner is null}";
            }

            [GenerateDeepClone]
            public partial class ReturningPart(Owner? value) : IDeepCloneable<ReturningPart>
            {
                private readonly Owner? owner = value;

                [IgnoreClone]
                public Owner? Owner => owner;

                public string State => $"returning{owner is null}";
            }

            [GenerateDeepClone]
            public partial class MiddlePart(LastPart? value) : IDeepCloneable<MiddlePart>
            {
                public LastPart? Last { get; } = value;

                public string State => $"middle{Last?.State}";
            }

            [GenerateDeepClone]
            public partial class LastPart(Owner? value) : IDeepCloneable<LastPart>
            {
                [IgnoreClone]
                public Owner? Owner { get; } = value;

                public string State => $"last{Owner is null}";
            }

            [GenerateDeepClone]
            public partial class UnmarkedPart(Owner? value) : IDeepCloneable<UnmarkedPart>
            {
                [ShallowClone]
                public Owner? Owner { get; } = value;

                [ShallowClone]
                private readonly Owner? other = value;

                private readonly Owner? last = value;

                public string State => $"unmarked{other is null}{last is null}";
            }
            #pragma warning restore BTCC0304, BTCC0305

            public static class Program
            {
                public static string Run() => new Owner().Fill().DeepClone().State;
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("fieldTrue propertyFalse returningTrue middlelastTrue ", result);
    }

    [Theory]
    [InlineData("", "public partial class Base { public virtual Base DeepClone() => new(); }", "DeepClone()", "Leaf")]
    [InlineData("", "public abstract partial class Base { public abstract Base DeepClone(); }", "DeepClone()", "Leaf")]
    [InlineData("", "public class Root { public virtual Root DeepClone() => new(); } public partial class Base : Root { public override Root DeepClone() => new Base(); }", "DeepClone()", "Leaf")]
    [InlineData("", "public class Root { public virtual Root DeepClone() => new(); } public partial class Base : Root { public sealed override Root DeepClone() => new Base(); }", "DeepClone()", "Base")]
    [InlineData("", "public partial class Base { public Base DeepClone() => new(); }", "DeepClone()", "Base")]
    [InlineData("", "public partial class Base { public static Base DeepClone() => new(); }", "DeepClone()", "Base")]
    [InlineData("", "public partial class Base { private Base DeepClone() => new(); }", "DeepClone()", "Base")]
    [InlineData("", "public partial class Base { public Base DeepClone(int depth) => new(); }", "DeepClone(1)", "Base")]
    [InlineData("", "public partial class Base { public T DeepClone<T>() where T : new() => new(); }", "DeepClone<Base>()", "Base")]
    [InlineData("abstract ", "public partial class Base { public virtual Base DeepClone() => new(); }", "DeepClone()", "Leaf")]
    [InlineData("abstract ", "public partial class Base { public Base DeepClone() => new(); }", "DeepClone()", "Base")]
    public void DeepCloneOverridesOrHidesMethodOfBase(string modifier, string declaration, string call, string expected)
    {
        // Arrange
        var source =
            $$"""
            using BunnyTail.CommonCode;

            namespace Test;

            {{declaration}}

            public partial class Base
            {
                public object Call() => {{call}};
            }

            [GenerateDeepClone]
            public {{modifier}}partial class Middle : Base, IDeepCloneable<Middle>
            {
                public int Value { get; set; }
            }

            [GenerateDeepClone]
            public partial class Leaf : Middle, IDeepCloneable<Leaf>
            {
                public int Number { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    Middle original = new Leaf { Value = 1, Number = 2 };
                    var clone = original.DeepClone();
                    return $"{original.Call().GetType().Name} {clone.Value} {((Leaf)clone).Number}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal($"{expected} 1 2", result);
    }

    [Fact]
    public void DeepCloneOfSealedClassIsGenerated()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base
            {
                public Base DeepClone() => new();
            }

            [GenerateDeepClone]
            public sealed partial class Data : IDeepCloneable<Data>
            {
                public int Value { get; set; }
            }

            [GenerateDeepClone]
            public sealed partial class DerivedData : Base, IDeepCloneable<DerivedData>
            {
                public int Value { get; set; }
            }

            public static class Program
            {
                public static string Run() =>
                    $"{new Data { Value = 1 }.DeepClone().Value} {new DerivedData { Value = 2 }.DeepClone().Value}";
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 2", result);
    }

    [Theory]
    [InlineData("Tree<Tree<T>>")]
    [InlineData("Tree<T[]>")]
    [InlineData("Outer<T>.Inner")]
    public void DeepCloneOfTypeWithInfinitelyNestedTypeArgumentsIsGenerated(string type)
    {
        // Arrange
        var source =
            $$"""
            using BunnyTail.CommonCode;

            namespace Test;

            #pragma warning disable BTCC0305
            [GenerateDeepClone]
            public partial class Tree<T> : IDeepCloneable<Tree<T>>
            {
                private {{type}}? next;

                public int Value { get; set; }

                public bool IsEmpty => next is null;

                public Tree<T> Fill()
                {
                    next = new {{type}}();
                    return this;
                }
            }

            public partial class Outer<T>
            {
                [GenerateDeepClone]
                public partial class Inner : IDeepCloneable<Inner>
                {
                    public Outer<Inner>.Inner? Next { get; set; }
                }
            }
            #pragma warning restore BTCC0305

            public static class Program
            {
                public static string Run()
                {
                    var clone = new Tree<int> { Value = 1 }.Fill().DeepClone();
                    return $"{clone.Value} {clone.IsEmpty}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 True", result);
    }

    [Fact]
    public void DeepCloneClonesMemberOfTypesReferringToEachOther()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Owner(Left value) : IDeepCloneable<Owner>
            {
                private readonly Left left = value;

                public int Value
                {
                    get => left.Value;
                    set => left.Value = value;
                }
            }

            #pragma warning disable BTCC0305
            [GenerateDeepClone]
            public partial class Left : IDeepCloneable<Left>
            {
                internal Right? Right { get; set; }

                public int Value { get; set; }
            }

            [GenerateDeepClone]
            public partial class Right : IDeepCloneable<Right>
            {
                internal Left? Left { get; set; }
            }
            #pragma warning restore BTCC0305

            public static class Program
            {
                public static string Run()
                {
                    var original = new Owner(new Left { Value = 1 });
                    var clone = original.DeepClone();
                    clone.Value = 2;
                    return $"{original.Value} {clone.Value}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 2", result);
    }

    [Fact]
    public void DeepCloneCopiesFieldsOfVariousTypes()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public class Outer<TItem>
                where TItem : class
            {
                public class Middle<TValue>
                    where TValue : struct, IComparable<TValue>
                {
                    private readonly List<TItem> items = [];

                    private TValue value;

                    private TItem[]? array;

                    public string BaseState => $"{items.Count}{value}{array!.Length}";

                    public void Fill(TItem item, TValue value)
                    {
                        items.Add(item);
                        this.value = value;
                        array = [item];
                    }

                    public void Clear()
                    {
                        items.Clear();
                        array![0] = default!;
                    }
                }
            }

            [GenerateDeepClone]
            public partial class Data : Outer<string>.Middle<int>, IDeepCloneable<Data>
            {
                private sealed class Item
                {
                    public int Value { get; set; }
                }

                private enum Mode
                {
                    None,
                    Active
                }

                private readonly List<Item> items = [];

                private readonly Item[]? array = [new Item { Value = 1 }];

                private Mode mode;

                private volatile int number;

                private DateTime? date;

                private (int Id, string Text) pair;

                public string State => $"{items.Count}{array!.Length}{mode}{number}{date!.Value.Year}{pair.Id}{pair.Text}";

                public void Fill()
                {
                    items.Add(new Item());
                    mode = Mode.Active;
                    number = 1;
                    date = new DateTime(2000, 1, 1);
                    pair = (2, "text");
                }
            }

            [GenerateDeepClone]
            public partial class NamedData<T>(T name) : Outer<string>.Middle<long>, IDeepCloneable<NamedData<T>>
                where T : struct
            {
                private readonly List<T> values = [];

                public string State => $"{name}{values.Count}";

                public void Add(T value) => values.Add(value);
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data();
                    data.Fill("a", 5);
                    data.Fill();
                    var clone = data.DeepClone();
                    data.Clear();
                    var named = new NamedData<int>(6);
                    named.Fill("a", 7);
                    named.Add(8);
                    var namedClone = named.DeepClone();
                    named.Clear();
                    named.Add(9);
                    return $"{clone.BaseState} {clone.State} {namedClone.BaseState} {namedClone.State}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("151 11Active120002text 171 61", result);
    }

    [Fact]
    public void DeepCloneDoesNotWriteToSharedInitialList()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            using BunnyTail.CommonCode;

            namespace Test;

            public static class Defaults
            {
                public static List<string> Shared { get; } = [];
            }

            [GenerateDeepClone]
            public partial class ConstructorData : IDeepCloneable<ConstructorData>
            {
                private static readonly List<string> None = [];

                private readonly List<string> items;

                public int Count => items.Count;

                public ConstructorData()
                {
                    items = None;
                }

                public ConstructorData(List<string> items)
                {
                    this.items = items;
                }
            }

            [GenerateDeepClone]
            public partial class InitializerData : IDeepCloneable<InitializerData>
            {
                public List<string> Items { get; } = Defaults.Shared;

                public int Count => Items.Count;

                public InitializerData()
                {
                }

                public InitializerData(List<string> items)
                {
                    Items = items;
                }
            }

            [GenerateDeepClone]
            public partial class OptionalData : IDeepCloneable<OptionalData>
            {
                private static readonly List<string> None = [];

                private readonly List<string> items;

                public int Count => items.Count;

                public OptionalData(List<string>? items = null)
                {
                    this.items = items ?? None;
                }
            }

            [GenerateDeepClone]
            public partial class ChainedData : IDeepCloneable<ChainedData>
            {
                private static readonly List<string> None = [];

                private readonly List<string> items;

                public int Count => items.Count;

                public ChainedData()
                    : this(None)
                {
                }

                public ChainedData(List<string> items)
                {
                    this.items = items;
                }
            }

            [GenerateDeepClone]
            public partial class OtherConstructorData : IDeepCloneable<OtherConstructorData>
            {
                private static readonly List<string> None = [];

                private readonly List<string> items;

                public int Count => items.Count;

                public OtherConstructorData()
                    : this(1)
                {
                }

                public OtherConstructorData(int count)
                {
                    items = count == 1 ? None : ["a", "b"];
                }
            }

            public class DataBase
            {
                private static readonly List<string> None = [];

                private readonly List<string> items;

                public int Count => items.Count;

                public DataBase()
                {
                    items = None;
                }

                public DataBase(List<string> items)
                {
                    this.items = items;
                }
            }

            [GenerateDeepClone]
            public partial class DerivedData : DataBase, IDeepCloneable<DerivedData>
            {
                public DerivedData()
                {
                }

                public DerivedData(List<string> items)
                    : base(items)
                {
                }
            }

            [GenerateDeepClone]
            public partial class ViewData : IDeepCloneable<ViewData>
            {
                private static readonly List<string> Seed = ["a"];

                private readonly List<string> items = new(Seed);

                [IgnoreClone]
                private readonly ReadOnlyCollection<string> view;

                public int Count => view.Count;

                public ViewData()
                {
                    view = items.AsReadOnly();
                }

                public void Add(string value) => items.Add(value);
            }

            public static class Program
            {
                public static string Run()
                {
                    var constructed = new ConstructorData(["a", "b"]).DeepClone();
                    var initialized = new InitializerData(["a", "b"]).DeepClone();
                    var optional = new OptionalData(["a", "b"]).DeepClone();
                    var chained = new ChainedData(["a", "b"]).DeepClone();
                    var other = new OtherConstructorData(2).DeepClone();
                    var derived = new DerivedData(["a", "b"]).DeepClone();
                    var view = new ViewData();
                    view.Add("b");
                    return $"{constructed.Count}{initialized.Count}{optional.Count}{chained.Count}{other.Count}{derived.Count} " +
                           $"{new ConstructorData().Count}{new InitializerData().Count}{new OptionalData().Count}{new ChainedData().Count}{new OtherConstructorData().Count}{new DerivedData().Count} " +
                           view.DeepClone().Count;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("222222 000000 2", result);
    }

    [Fact]
    public void DeepCloneOfStructAndRecordKeepsSharedMemberOfSource()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial struct StructData : IDeepCloneable<StructData>
            {
                [ShallowClone]
                private readonly Dictionary<int, int> cache = [];

                private List<int> items = [];

                public List<int> Items
                {
                    get => items;
                    set
                    {
                        items = value;
                        cache.Clear();
                    }
                }

                public int Count => cache.Count;

                public StructData()
                {
                }

                public void Add(int value) => cache[value] = value;
            }

            [GenerateDeepClone]
            public partial record RecordData : IDeepCloneable<RecordData>
            {
                [ShallowClone]
                private readonly Dictionary<int, int> cache = [];

                private List<int> items = [];

                public List<int> Items
                {
                    get => items;
                    set
                    {
                        items = value;
                        Reset();
                    }
                }

                public int Count => cache.Count;

                public void Add(int value) => cache[value] = value;

                private void Reset() => cache.Clear();
            }

            [GenerateDeepClone]
            public partial class Child : IDeepCloneable<Child>
            {
                [ShallowClone]
                public object? Parent { get; set; }
            }

            [GenerateDeepClone]
            public partial record ParentData : IDeepCloneable<ParentData>
            {
                [ShallowClone]
                private readonly Dictionary<int, int> cache = [];

                private Child child = new();

                public Child Child
                {
                    get => child;
                    set
                    {
                        child = value;
                        child.Parent = this;
                        Touch();
                    }
                }

                public int Count => cache.Count;

                private void Touch()
                {
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var value = new StructData { Items = [1] };
                    value.Add(1);
                    var valueClone = value.DeepClone();
                    var record = new RecordData { Items = [1] };
                    record.Add(1);
                    var recordClone = record.DeepClone();
                    var parent = new ParentData { Child = new Child() }.DeepClone();
                    return $"{value.Count}{valueClone.Items.Count}{ReferenceEquals(value.Items, valueClone.Items)} " +
                           $"{record.Count}{recordClone.Items.Count}{ReferenceEquals(record.Items, recordClone.Items)} " +
                           ReferenceEquals(parent.Child.Parent, parent);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("11False 11False True", result);
    }

    [Fact]
    public void DeepCloneKeepsStateChangedByPrivateSetterOfBaseList()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public class DataBase
            {
                private List<string>? items;

                public int Selected { get; set; }

                public List<string>? Items
                {
                    get => items;
                    private set
                    {
                        items = value;
                        Selected = -1;
                    }
                }

                public void Load(List<string> values) => Items = values;
            }

            [GenerateDeepClone]
            public partial class Data : DataBase, IDeepCloneable<Data>;

            public class ListBase
            {
                private List<string> items = [];

                public int Selected { get; set; }

                public List<string> Items
                {
                    get => items;
                    private set
                    {
                        items = value;
                        Selected = -1;
                    }
                }
            }

            [GenerateDeepClone]
            public partial class ListData : ListBase, IDeepCloneable<ListData>;

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data();
                    data.Load(["a", "b"]);
                    data.Selected = 1;
                    var clone = data.DeepClone();
                    var list = new ListData { Selected = 2 };
                    list.Items.Add("a");
                    var listClone = list.DeepClone();
                    return $"{clone.Selected}{clone.Items!.Count}{ReferenceEquals(data.Items, clone.Items)} " +
                           $"{listClone.Selected}{listClone.Items.Count}{ReferenceEquals(list.Items, listClone.Items)} " +
                           new Data { Selected = 3 }.DeepClone().Selected;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("12False 21False 3", result);
    }

    [Fact]
    public void DeepCloneOfMembersWithNullAttributesCompilesWithoutWarning()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using System.Diagnostics.CodeAnalysis;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data<T> : IDeepCloneable<Data<T>>
                where T : struct
            {
                [DisallowNull]
                public string? Text { get; set; }

                [DisallowNull]
                public List<int>? Items { get; set; }

                [DisallowNull]
                public int? Number { get; set; }

                [DisallowNull]
                public string? Name { get; private set; }

                [DisallowNull]
                public string? field;

                [MaybeNull]
                public string Value { get; set; } = string.Empty;

                [MaybeNull]
                [AllowNull]
                public T Key { get; set; }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Empty(problems);
    }

    [Fact]
    public void DeepCloneCallsDeepCloneOfTypeWithSeveralImplementations()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IShape : IDeepCloneable<IShape>;

            public interface ICircle : IShape, IDeepCloneable<ICircle>;

            public class Circle : ICircle
            {
                public ICircle DeepClone() => new Circle();

                IShape IDeepCloneable<IShape>.DeepClone() => null!;
            }

            public class Square : IShape, IDeepCloneable<Square>
            {
                public Square DeepClone() => new();

                IShape IDeepCloneable<IShape>.DeepClone() => null!;
            }

            public abstract class Node<T> : IDeepCloneable<T>
                where T : Node<T>
            {
                T IDeepCloneable<T>.DeepClone() => (T)MemberwiseClone();
            }

            public class Leaf : Node<Leaf>;

            [GenerateDeepClone]
            public partial class Data<TNode, TShape> : IDeepCloneable<Data<TNode, TShape>>
                where TNode : Node<TNode>
                where TShape : class, IShape, IDeepCloneable<TShape>
            {
                public ICircle? Circle { get; set; }

                public TNode? Node { get; set; }

                public TShape? Shape { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data<Leaf, Square> { Circle = new Circle(), Node = new Leaf(), Shape = new Square() };
                    var clone = data.DeepClone();
                    return IsCloned(data.Circle, clone.Circle) + IsCloned(data.Node, clone.Node) + IsCloned(data.Shape, clone.Shape);
                }

                private static string IsCloned(object? source, object? clone) =>
                    (clone is not null) && !ReferenceEquals(source, clone) ? "1" : "0";
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("111", result);
    }

    // ------------------------------------------------------------
    // DelegateTo
    // ------------------------------------------------------------

    [Fact]
    public void DelegateToRepeatsSignature()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using System.Diagnostics.CodeAnalysis;
            using System.Linq;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IMisc
            {
                string? Find(string? key);

                bool TryGet(string key, [NotNullWhen(true)] out string? value);

                T Create<T>()
                    where T : class, new();

                int Sum(params int[] values);

                int Max(params ReadOnlySpan<int> values);

                ReadOnlySpan<char> Skip(ReadOnlySpan<char> value, scoped ReadOnlySpan<char> prefix);

                string Log(string message, int level = 0);

                int Peek(ref readonly int value);

                event EventHandler? Changed;
            }

            public sealed class Misc : IMisc
            {
                public string? Find(string? key) => key;

                public bool TryGet(string key, [NotNullWhen(true)] out string? value)
                {
                    value = key;
                    return true;
                }

                public T Create<T>()
                    where T : class, new() => new();

                public int Sum(params int[] values) => values.Sum();

                public int Max(params ReadOnlySpan<int> values) => values.ToArray().Max();

                public ReadOnlySpan<char> Skip(ReadOnlySpan<char> value, scoped ReadOnlySpan<char> prefix) => value[prefix.Length..];

                public string Log(string message, int level = 0) => message + ":" + level;

                public int Peek(ref readonly int value) => value;

                public event EventHandler? Changed;

                public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
            }

            [GenerateDelegateTo]
            public partial class MiscFacade : IMisc
            {
                [DelegateTo]
                private readonly Misc inner = new();

                public void Raise() => inner.Raise();
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new MiscFacade();
                    var raised = 0;
                    facade.Changed += (_, _) => raised++;
                    facade.Raise();
                    var value = 5;
                    return (facade.Find(null) is null) + "/" + facade.TryGet("k", out var found) + found + "/" + facade.Create<List<int>>().Count + "/" +
                           facade.Sum(1, 2, 3) + "/" + facade.Max(4, 9, 7) + "/" + facade.Skip("-t", "-").ToString() + "/" +
                           facade.Log("m") + "/" + facade.Peek(in value) + "/" + raised;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True/Truek/0/6/9/t/m:0/5/1", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.OtherFrameworkProject)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DelegateToCopiesAttributesForCallersAndAnalyzers(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            using System;
            using System.Diagnostics.CodeAnalysis;
            using System.Runtime.CompilerServices;
            using System.Runtime.Versioning;
            using System.Text.RegularExpressions;

            namespace Library;

            [AttributeUsage(AttributeTargets.All)]
            public sealed class LabelAttribute(string name) : Attribute
            {
                public string Name => name;
            }

            [InterpolatedStringHandler]
            public readonly struct LogHandler(int literalLength, int formattedCount, IContract contract, int level)
            {
                public int Length => literalLength + formattedCount + level + (contract.Count ?? 0);

                public void AppendLiteral(string value)
                {
                }
            }

            public interface IContract
            {
                [Label("count")]
                int? Count { get; }

                void Write([CallerMemberName] string? member = null, [CallerFilePath] string? path = null, [CallerLineNumber] int line = 0);

                void Check([DoesNotReturnIf(false)] bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null);

                void Log(int level, [InterpolatedStringHandlerArgument("", nameof(level))] LogHandler handler);

                [OverloadResolutionPriority(-1)]
                void Log(int level, string message);

                [Label("open"), MemberNotNull(nameof(Count))]
                void Open();

                [global::System.Diagnostics.CodeAnalysis.DoesNotReturn]
                void Fail();

                [RequiresUnreferencedCode("a \"b\"", Url = "https://example.com/")]
                void Load();

                [RequiresDynamicCodeAttribute("emit")]
                void Emit();

                [RequiresAssemblyFiles("file")]
                void Locate();

                [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicFields)]
                Type GetTarget();

                void Create<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] T>();

                [return: MaybeNull, NotNullIfNotNull(nameof(value))]
                T Convert<T>([AllowNull] T value);

                bool TryGet(string key, [MaybeNullWhen(false)] out string value, [NotNullWhen(true)] out string? text);

                void Set([DisallowNull] string? value, [NotNull] ref string? other);

                [MemberNotNullWhen(true, nameof(Count), nameof(Reader))]
                bool IsOpen { get; }

                bool IsClosed { [MemberNotNullWhen(false, nameof(Count))] get; }

                object? Reader { [RequiresUnreferencedCode("read")] get; }

                object? Writer { [RequiresUnreferencedCode("write"), RequiresDynamicCode("write")] set; }

                int this[int index, [CallerMemberName] string? member = null] { get; }

                int this[string key] { [RequiresDynamicCode("index")] get; }

                [Obsolete]
                int Old { get; }

                int Older { get; [Obsolete("older", true)] set; }

                [Obsolete("oldest", DiagnosticId = "OLD001", UrlFormat = "https://example.com/{0}")]
                void Oldest();

                [Experimental("EXP001", UrlFormat = "https://example.com/{0}")]
                void Try();

                [RequiresPreviewFeatures("preview", Url = "https://example.com/")]
                void Preview();

                [SupportedOSPlatform("windows"), SupportedOSPlatform("linux")]
                [ObsoletedOSPlatform("windows10.0", "draw", Url = "https://example.com/")]
                void Draw();

                [SupportedOSPlatformGuard("windows"), UnsupportedOSPlatformGuard("browser")]
                bool CanDraw { get; }

                [UnsupportedOSPlatform("browser"), Label("drawn")]
                event EventHandler? Drawn, Erased;

                [StringSyntax(StringSyntaxAttribute.Regex)]
                string Pattern { get; set; }

                void Match([StringSyntax(StringSyntaxAttribute.Regex, "options", RegexOptions.IgnoreCase)] string pattern, [ConstantExpected(Min = 1, Max = 3)] int count);
            }
            """;
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Reflection;
            using BunnyTail.CommonCode;
            using Library;

            namespace Test;

            [GenerateDelegateTo]
            public partial class Facade(IContract contract) : IContract
            {
                [DelegateTo]
                private readonly IContract contract = contract;
            }

            public static class Program
            {
                private static IEnumerable<string> Describe(Type type)
                {
                    const BindingFlags flags = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public;
                    return type.GetProperties(flags).SelectMany(static x => Describe(x, x.GetCustomAttributesData()))
                        .Concat(type.GetEvents(flags).SelectMany(static x => Describe(x, x.GetCustomAttributesData())))
                        .Concat(type.GetMethods(flags).SelectMany(static x => Describe(x, x.GetCustomAttributesData())
                            .Concat(Describe(x, x.ReturnParameter.GetCustomAttributesData()))
                            .Concat(x.GetParameters().SelectMany(p => Describe(x.Name + p, p.GetCustomAttributesData())))
                            .Concat(x.GetGenericArguments().SelectMany(p => Describe(x.Name + p, p.GetCustomAttributesData())))));
                }

                private static IEnumerable<string> Describe(object member, IList<CustomAttributeData> attributes) =>
                    attributes
                        .Where(static x => x.AttributeType.Name is not ("NullableAttribute" or "NullableContextAttribute" or "OptionalAttribute" or "CompilerGeneratedAttribute"))
                        .Select(x => member + ": " + x);

                public static string Run()
                {
                    var expected = Describe(typeof(IContract)).ToList();
                    var actual = Describe(typeof(Facade)).ToList();
                    return String.Join(", ", expected.Except(actual)) + "/" + String.Join(", ", actual.Except(expected)) + "/" + actual.Count;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("System.Nullable`1[System.Int32] Count: [Library.LabelAttribute(\"count\")], System.EventHandler Drawn: [Library.LabelAttribute(\"drawn\")], System.EventHandler Erased: [Library.LabelAttribute(\"drawn\")], Void Open(): [Library.LabelAttribute(\"open\")]//46", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DelegateToForwardsMembersObsoleteAsErrorAndExperimental(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            using System;
            using System.Diagnostics.CodeAnalysis;
            using System.Runtime.Versioning;

            namespace Library;

            public interface IBaseContract
            {
                [Obsolete("base", true)]
                object Read();

                [Experimental("EXP001")]
                object Peek { get; }

                [Obsolete("base", DiagnosticId = "OLD001")]
                event Action Closed;

                [SupportedOSPlatform("windows")]
                object Draw();
            }

            public interface IContract : IBaseContract
            {
                [Obsolete("contract", true)]
                new string Read();

                [Experimental("EXP001")]
                new string Peek { get; }

                [Obsolete("contract", true)]
                new event Action<string> Closed;

                new string Draw();

                int Count { get; [Obsolete("count", true)] set; }

                [Obsolete("index", DiagnosticId = "OLD001")]
                int this[int index] { get; }
            }
            """;
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;
            using Library;

            namespace Test;

            public sealed class Contract : IContract
            {
                public string Log { get; set; } = string.Empty;

                public int Count { get; set; }

                public int this[int index] => index;

                string IContract.Read() => "read";

                object IBaseContract.Read() => "base read";

                string IContract.Peek => "peek";

                object IBaseContract.Peek => "base peek";

                string IContract.Draw() => "draw";

                object IBaseContract.Draw() => "base draw";

                event Action<string> IContract.Closed { add => Log += "+"; remove => Log += "-"; }

                event Action IBaseContract.Closed { add => Log += "base+"; remove => Log += "base-"; }
            }

            [GenerateDelegateTo]
            public partial class Facade(IContract contract) : IContract
            {
                [DelegateTo]
                private readonly IContract contract = contract;
            }

            #pragma warning disable EXP001
            [Obsolete]
            public static class Program
            {
                public static string Run()
                {
                    var contract = new Contract();
                    var facade = new Facade(contract);
                    IBaseContract target = facade;
                    facade.Closed += static _ => { };
                    target.Closed -= static () => { };
                    facade.Count = 2;
                    return $"{facade.Read()} {target.Read()} {facade.Peek} {target.Peek} {facade.Draw()} {target.Draw()} {contract.Log} {facade.Count} {facade[3]}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("read base read peek base peek draw base draw +base- 2 3", result);
    }

    [Fact]
    public void DelegateToCallsInterfaceWhenMemberOfClassRejectsCallers()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Diagnostics.CodeAnalysis;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface IStore
            {
                event Action Changed;

                event Action Renamed;

                int Total { get; }

                int Count { get; set; }

                int Limit { get; }

                int Size { set; }

                int this[int index] { get; }

                int Load();

                T Convert<T>(T value)
                    where T : class;

                int Preview();

                int Old();

                int Inherited();

                int Direct();
            }

            public class StoreBase
            {
                [Obsolete("Use IStore.", true)]
                public virtual int Inherited() => 0;

                [Obsolete("Use IStore.", true)]
                public virtual int Total => 0;

                [Obsolete("Use IStore.", true)]
                public virtual event Action Renamed
                {
                    add { }
                    remove { }
                }
            }

            public partial class Store : StoreBase, IStore
            {
                private Action? changed;

                [Obsolete("Use IStore.", true)]
                public event Action Changed
                {
                    add => changed += value;
                    remove => changed -= value;
                }

                public int Count { get; [Obsolete("Use IStore.", true)] set; } = 1;

                public int Limit { [Experimental("TEST1")] get; } = 2;

                public int Size { [Obsolete("Use IStore.", true)] get; set; }

                [Obsolete("Use IStore.", true)]
                public int this[int index] => index;

                [Obsolete("Use IStore.", true)]
                public partial int Load();

                public partial int Load() => 4;

                [Obsolete("Use IStore.", true)]
                public T Convert<T>(T value)
                    where T : class =>
                    value;

                [Experimental("TEST1")]
                public int Preview() => 5;

                [Obsolete("Use IStore.", DiagnosticId = "TEST2")]
                public int Old() => 6;

                public override int Inherited() => 7;

                public override int Total => 9;

                public override event Action Renamed
                {
                    add => changed += value;
                    remove => changed -= value;
                }

                [Obsolete("Use IStore.")]
                public int Direct() => 8;

                public void Raise() => changed?.Invoke();
            }

            [GenerateDelegateTo]
            public partial class Data : IStore
            {
                [DelegateTo]
                private readonly Store store = new();

                public void Raise() => store.Raise();
            }

            [GenerateDelegateTo]
            public partial class GenericData<T>(T store) : IStore
                where T : Store
            {
                [DelegateTo]
                private readonly T store = store;
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data();
                    IStore x = data;
                    IStore y = new GenericData<Store>(new Store());
                    var raised = 0;
                    x.Changed += () => raised++;
                    x.Renamed += () => raised++;
                    data.Raise();
                    x.Count++;
                    return $"{x.Count} {x.Limit} {x[3]} {x.Load()} {x.Convert("a")} {x.Preview()} {x.Old()} {x.Inherited()} {x.Direct()} {raised} {x.Total} {y.Load()}";
                }
            }
            """;

        // Act & Assert
        Assert.Equal("2 2 3 4 a 5 6 7 8 2 9 4", GeneratorTestHelper.Execute(source));
        var generated = GeneratorTestHelper.GetAllGeneratedSource(source);
        Assert.Contains("this.store.Direct()", generated, StringComparison.Ordinal);
        Assert.Contains("this.store.Size = value", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void DelegateToCallsStructDirectlyEvenIfItsMemberRejectsCallers()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface ICounter
            {
                int Next();
            }

            public struct Counter : ICounter
            {
                private int value;

                [Obsolete("Use ICounter.", true)]
                public int Next() => ++value;
            }

            [GenerateDelegateTo]
            public partial class Data : ICounter
            {
                [DelegateTo]
                private Counter counter = new();
            }
            """;

        // Act & Assert
        Assert.Equal(["CS0619"], GeneratorTestHelper.GetProblemIds(source));
        Assert.Contains("this.counter.Next()", GeneratorTestHelper.GetAllGeneratedSource(source), StringComparison.Ordinal);
    }

    [Fact]
    public void DelegateToCallsMemberDirectlyWhenInterfaceMemberHasSameAttribute()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Diagnostics.CodeAnalysis;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface IStore
            {
                [Obsolete("Use another.", true)]
                int Load();

                [Experimental("TEST1")]
                int Preview();

                [Experimental("TEST1")]
                int Save();
            }

            public class Store : IStore
            {
                [Obsolete("Use another.", true)]
                public int Load() => 1;

                [Experimental("TEST1")]
                public int Preview() => 2;

                [Obsolete("Use IStore.", true)]
                public int Save() => 3;
            }

            [GenerateDelegateTo]
            public partial class Data : IStore
            {
                [DelegateTo]
                private readonly Store store = new();
            }

            public static class Program
            {
                public static string Run() => "compiled";
            }
            """;

        // Act & Assert
        Assert.Equal("compiled", GeneratorTestHelper.Execute(source));
        var generated = GeneratorTestHelper.GetAllGeneratedSource(source);
        Assert.Contains("this.store.Load()", generated, StringComparison.Ordinal);
        Assert.Contains("this.store.Preview()", generated, StringComparison.Ordinal);
        Assert.Contains("((global::Test.IStore)this.store).Save()", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void DelegateToCopiesOnlyObsoleteAndExperimentalToExplicitImplementation()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Diagnostics.CodeAnalysis;
            using System.Runtime.Versioning;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IBaseContract
            {
                [Obsolete("read"), SupportedOSPlatform("windows"), RequiresPreviewFeatures]
                object Read([StringSyntax("Regex")] string pattern, [ConstantExpected] int count);

                [Experimental("EXP001"), UnsupportedOSPlatform("browser"), StringSyntax("Json")]
                object Text { get; }

                [Obsolete("closed"), SupportedOSPlatform("windows")]
                event Action Closed;
            }

            public interface IContract : IBaseContract
            {
                new string Read(string pattern, int count);

                new string Text { get; }

                new event Action<string> Closed;
            }

            [GenerateDelegateTo]
            public partial class Facade(IContract contract) : IContract
            {
                [DelegateTo]
                private readonly IContract contract = contract;
            }
            """;

        // Act
        var generated = GeneratorTestHelper.GetAllGeneratedSource(source).ReplaceLineEndings("\n");

        // Assert
        Assert.Contains("    }\n\n    [global::System.ObsoleteAttribute(\"read\")]\n    object global::Test.IBaseContract.Read(string pattern, int count)\n", generated, StringComparison.Ordinal);
        Assert.Contains("    }\n\n    [global::System.Diagnostics.CodeAnalysis.ExperimentalAttribute(\"EXP001\")]\n    object global::Test.IBaseContract.Text\n", generated, StringComparison.Ordinal);
        Assert.Contains("    }\n\n    [global::System.ObsoleteAttribute(\"closed\")]\n    event global::System.Action global::Test.IBaseContract.Closed\n", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void DelegateToGivesCallersSameResultAsInterface()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using System.Diagnostics.CodeAnalysis;
            using System.Runtime.CompilerServices;
            using BunnyTail.CommonCode;

            namespace Test;

            [InterpolatedStringHandler]
            public readonly struct LogHandler(int literalLength, int formattedCount, ILog log, int level)
            {
                public string Text => log.Name + level + literalLength + formattedCount;

                public void AppendLiteral(string value)
                {
                }

                public void AppendFormatted<T>(T value)
                {
                }
            }

            public interface ILog
            {
                string Name { get; }

                string Write(string message, [CallerMemberName] string? member = null, [CallerFilePath] string? path = null, [CallerLineNumber] int line = 0);

                string Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null);

                string Log(int level, [InterpolatedStringHandlerArgument("", nameof(level))] LogHandler handler);

                [OverloadResolutionPriority(1)]
                string Put(IEnumerable<int>? value);

                string Put(IComparable? value);

                string this[int index, [CallerMemberName] string? member = null] { get; }
            }

            public sealed class Log : ILog
            {
                public string Name => "log";

                public string Write(string message, string? member = null, string? path = null, int line = 0) => message + member + (path is null) + line;

                public string Check(bool condition, string? expression = null) => expression + condition;

                string ILog.Log(int level, LogHandler handler) => handler.Text;

                public string Put(IEnumerable<int>? value) => "sequence";

                public string Put(IComparable? value) => "comparable";

                public string this[int index, string? member = null] => member + index;
            }

            [GenerateDelegateTo]
            public partial class Facade : ILog
            {
                [DelegateTo]
                private readonly ILog log = new Log();
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new Facade();
                    ILog log = facade;
                    var size = 3;
                    string[] expected = [log.Write("a"), log.Check(size > 2), log.Log(1, $"b{size}c"), log.Put(null), log[4]]; string[] actual = [facade.Write("a"), facade.Check(size > 2), facade.Log(1, $"b{size}c"), facade.Put(null), facade[4]];
                    return String.Join(" ", actual[1..]) + " " + actual.AsSpan().SequenceEqual(expected);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("size > 2True log121 sequence Run4 True", result);
    }

    [Fact]
    public void DelegateToKeepsNullStateOfCallers()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Diagnostics.CodeAnalysis;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IResult
            {
                [MemberNotNullWhen(true, nameof(Value))]
                [MemberNotNullWhen(false, nameof(Error), nameof(Detail))]
                bool IsSuccess { get; }

                string? Value { get; }

                string? Error { get; }

                string? Detail { get; }

                [MemberNotNull(nameof(Error))]
                void Reject();

                [MemberNotNull((string[])null!)]
                void Accept();

                [DoesNotReturn]
                void Throw();

                void Assert([DoesNotReturnIf(false)] bool condition);
            }

            public sealed class Failure : IResult
            {
                [MemberNotNullWhen(true, nameof(Value))]
                [MemberNotNullWhen(false, nameof(Error), nameof(Detail))]
                public bool IsSuccess => false;

                public string? Value => null;

                public string Error => "error";

                public string Detail => "detail";

                public void Reject()
                {
                }

                public void Accept()
                {
                }

            #pragma warning disable CS8770
                public void Throw() => throw new InvalidOperationException();
            #pragma warning restore CS8770

                public void Assert(bool condition)
                {
                    if (!condition)
                    {
                        throw new InvalidOperationException();
                    }
                }
            }

            [GenerateDelegateTo]
            public partial class Facade : IResult
            {
                [DelegateTo]
                private readonly Failure result = new();
            }

            [GenerateDelegateTo]
            public partial class Explicit : IResult
            {
                [DelegateTo]
                private readonly Failure result = new();

                string? IResult.Value => "explicit";

                string? IResult.Error => "explicit";
            }

            public static class Program
            {
                private static int GetLength(Facade facade) => facade.IsSuccess ? facade.Value.Length : facade.Error.Length + facade.Detail.Length;

                private static int GetErrorLength(Facade facade)
                {
                    facade.Reject();
                    return facade.Error.Length;
                }

                private static int GetLengthOrThrow(Facade facade, string? value)
                {
                    if (value is null)
                    {
                        facade.Throw();
                    }

                    return value.Length;
                }

                private static int GetLengthOrAssert(Facade facade, string? value)
                {
                    facade.Assert(value is not null);
                    return value.Length;
                }

                public static string Run()
                {
                    var facade = new Facade();
                    facade.Accept();
                    return $"{GetLength(facade)} {GetErrorLength(facade)} {GetLengthOrThrow(facade, "a")} {GetLengthOrAssert(facade, "ab")} {((IResult)new Explicit()).Value}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("11 5 1 2 explicit", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.OtherFrameworkProject)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DelegateToKeepsNullAnnotationsOfProperty(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            #nullable enable
            using System.Diagnostics.CodeAnalysis;

            namespace Library;

            public interface IContract
            {
                [AllowNull]
                string Name { get; set; }

                [DisallowNull]
                string? Key { get; set; }

                [MaybeNull]
                string Text { get; }

                [NotNull]
                string? Id { get; }

                [NotNull]
                int? Size { get; }

                int Count { get; set; }

                string? this[string? key]
                {
                    [return: NotNullIfNotNull(nameof(key))]
                    get;
                    set;
                }
            }

            public sealed class Contract : IContract
            {
                private string name = "none";

                [AllowNull]
                public string Name
                {
                    get => name;
                    set => name = value ?? "null";
                }

                [DisallowNull]
                public string? Key { get; set; }

                [MaybeNull]
                public string Text => null!;

                [NotNull]
                public string? Id => "id";

                [NotNull]
                public int? Size => 3;

                public int Count { get; set; }

                public string? this[string? key]
                {
                    [return: NotNullIfNotNull(nameof(key))]
                    get => key;
                    set => name = value ?? "empty";
                }
            }
            """;
        const string source =
            """
            #nullable enable
            using System;
            using System.Linq;
            using System.Reflection;

            using BunnyTail.CommonCode;

            using Library;

            namespace Test;

            [GenerateDelegateTo]
            public partial class Facade(IContract inner) : IContract
            {
                [DelegateTo]
                private readonly IContract inner = inner;
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new Facade(new Contract());
                    facade.Name = null;
                    facade.Key = "key";
                    facade.Count = facade.Size.Value;
                    return facade.Name + "/" + facade.Key?.Length + "/" + (facade.Text is null) + "/" + facade.Id.Length + "/" + facade.Count + "/" + facade["key"].Length + "/" +
                           (Describe(typeof(Facade)) == Describe(typeof(IContract)));
                }

                private static string Describe(Type type) =>
                    String.Join(";", type.GetProperties().OrderBy(x => x.Name).Select(x =>
                        x.Name + ":" + GetNames(x) + ":" + GetNames(x.GetMethod?.ReturnParameter) + ":" + GetNames(x.SetMethod?.GetParameters()[^1])));

                private static string GetNames(ICustomAttributeProvider? provider) =>
                    String.Join(",", provider?.GetCustomAttributes(false).Select(x => x.GetType()).Where(x => x.Namespace == "System.Diagnostics.CodeAnalysis").Select(x => x.Name) ?? []);
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("null/3/True/2/3/3/True", result);
    }

    [Fact]
    public void DelegateToForwardsUnscopedRef()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Diagnostics.CodeAnalysis;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IBuffer
            {
                [UnscopedRef]
                ref int Current();

                [UnscopedRef]
                ref int Value { get; }

                ref int this[int index] { [UnscopedRef] get; }

                ReadOnlySpan<int> Get([UnscopedRef] out int value);
            }

            public struct Buffer : IBuffer
            {
                private int current;

                [UnscopedRef]
                public ref int Current() => ref current;

                [UnscopedRef]
                public ref int Value => ref current;

                public ref int this[int index]
                {
                    [UnscopedRef]
                    get => ref current;
                }

                public ReadOnlySpan<int> Get([UnscopedRef] out int value)
                {
                    value = 3;
                    return new ReadOnlySpan<int>(in value);
                }
            }

            [GenerateDelegateTo]
            public partial struct StructFacade : IBuffer
            {
                [DelegateTo]
                private Buffer buffer;
            }

            [GenerateDelegateTo]
            public partial class ClassFacade : IBuffer
            {
                [DelegateTo]
                private Buffer buffer;
            }

            public static class Program
            {
                public static string Run()
                {
                    var first = new StructFacade();
                    first.Current() = 1;
                    first.Value++;
                    first[0]++;
                    var second = new ClassFacade();
                    second.Current() = 5;
                    second.Value++;
                    second[0]++;
                    return $"{first.Current()} {first.Get(out _)[0]} {second.Current()} {second.Get(out _)[0]}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("3 3 7 3", result);
    }

    [Fact]
    public void DelegateToOmitsAttributesForCallersInExplicitImplementation()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Diagnostics.CodeAnalysis;
            using System.Linq;
            using System.Reflection;
            using System.Runtime.CompilerServices;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IFinder
            {
                [OverloadResolutionPriority(1)]
                [RequiresUnreferencedCode("find")]
                object Find([CallerMemberName] string? name = null);

                [OverloadResolutionPriority(1)]
                object this[int index, [CallerMemberName] string? member = null] { [DoesNotReturn] get; }
            }

            public interface IFinder<out T> : IFinder
            {
                new T Find(string? name = null);

                new T this[int index, string? member = null] { get; }
            }

            public sealed class Finder : IFinder<string>
            {
                public string Find(string? name = null) => "s" + name;

                [RequiresUnreferencedCode("find")]
                object IFinder.Find(string? name) => "o" + name;

                public string this[int index, string? member = null] => "s" + index;

                object IFinder.this[int index, string? member]
                {
                    [DoesNotReturn]
                    get => throw new InvalidOperationException();
                }
            }

            [GenerateDelegateTo]
            public partial class Facade : IFinder<string>
            {
                [DelegateTo]
                private readonly IFinder<string> finder = new Finder();
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new Facade();
                    var method = typeof(Facade).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).Single(static x => x.Name.EndsWith(".Find", StringComparison.Ordinal));
                    return facade.Find("a") + " " + ((IFinder)facade).Find() + " " + facade[1] + " " + method.GetCustomAttribute<RequiresUnreferencedCodeAttribute>()!.Message;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("sa oRun s1 find", result);
    }

    [Fact]
    public void DelegateToCopiesAttributesOfPartialMember()
    {
        // Arrange
        const string source =
            """
            using System.Diagnostics.CodeAnalysis;
            using System.Reflection;
            using BunnyTail.CommonCode;

            namespace Test;

            public partial interface ILoader
            {
                public virtual partial string Load(string name);
            }

            public partial interface ILoader
            {
                [RequiresUnreferencedCode("load")]
                public virtual partial string Load(string name) => "loaded " + name;
            }

            public sealed class Loader : ILoader;

            [GenerateDelegateTo]
            public partial class Facade : ILoader
            {
                [DelegateTo]
                private readonly ILoader loader = new Loader();
            }

            public static class Program
            {
                public static string Run() =>
                    new Facade().Load("a") + " " + typeof(Facade).GetMethod("Load")!.GetCustomAttribute<RequiresUnreferencedCodeAttribute>()!.Message;
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("loaded a load", result);
    }

    [Fact]
    public void DelegateToForwardsRefPropertyAndOmitsInitAccessor()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface ISlot
            {
                ref int Value { get; }

                string Name { get; init; }

                int Code { init; }

                int Step { set; }
            }

            public sealed class Slot : ISlot
            {
                private int value;

                public ref int Value => ref value;

                public string Name { get; init; } = "a";

                public int Code { init => this.value = value; }

                public int Step { set => this.value += value; }
            }

            [GenerateDelegateTo]
            public partial class Facade
            {
                [DelegateTo]
                private readonly ISlot slot = new Slot { Code = 1 };
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new Facade();
                    var value = facade.Value;
                    facade.Value = 2;
                    facade.Step = 3;
                    return $"{value} {facade.Value} {facade.Name} {typeof(Facade).GetProperty("Name")!.CanWrite} {typeof(Facade).GetProperty("Code") is null}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1 5 a False True", result);
    }

    [Fact]
    public void DelegateToLeavesInitPropertyOfImplementedInterfaceToType()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface ISlot
            {
                int Id { get; }

                string Name { get; init; }
            }

            [GenerateDelegateTo]
            public partial class Facade : ISlot
            {
                [DelegateTo]
                private readonly ISlot slot;

                public Facade(ISlot slot) => this.slot = slot;
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<DelegateToGenerator>(source);

        // Assert
        Assert.Equal(["CS0535"], result.CompilationErrors.Select(static x => x.Id));
        Assert.DoesNotContain("Name", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void DelegateToCallsExplicitAndDefaultImplementationThroughInterface()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IGreeter
            {
                string Hello();

                string Bye() => "bye";

                static string Describe() => "greeter";
            }

            public sealed class Greeter : IGreeter
            {
                string IGreeter.Hello() => "hello";
            }

            [GenerateDelegateTo]
            public partial class GreeterFacade : IGreeter
            {
                [DelegateTo]
                private readonly Greeter inner = new();
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new GreeterFacade();
                    IGreeter greeter = facade;
                    return facade.Hello() + "/" + facade.Bye() + "/" + greeter.Bye() + "/" + IGreeter.Describe();
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("hello/bye/bye/greeter", result);
    }

    [Fact]
    public void DelegateToImplementsMemberDifferingOnlyInTypeExplicitly()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public sealed class Counter : IEnumerator, IEnumerator<int>
            {
                private int current;

                public int Current => current;

                object IEnumerator.Current => current;

                public bool MoveNext() => ++current < 3;

                public void Reset() => current = 0;

                public void Dispose()
                {
                }
            }

            [GenerateDelegateTo]
            public partial class CounterFacade : IEnumerator<int>
            {
                [DelegateTo]
                private readonly Counter inner = new();
            }

            [GenerateDelegateTo]
            public partial class Tags : IEnumerable<string>
            {
                [DelegateTo(InterfaceType = typeof(IEnumerable<string>))]
                private readonly List<string> items = ["a", "b"];
            }

            [GenerateDelegateTo]
            public partial class Names
            {
                [DelegateTo(InterfaceType = typeof(IReadOnlyList<string>))]
                private readonly List<string> items = ["a", "b"];
            }

            public interface ITable
            {
                object this[int row, int column = 1] { get; }

                object Find(string name = "a");
            }

            public interface ITable<T> : ITable
            {
                new T this[int row, int column = 1] { get; }

                new T Find(string name = "a");
            }

            public sealed class Table : ITable<string>
            {
                public string this[int row, int column = 1] => "s" + row + column;

                object ITable.this[int row, int column] => "o" + row + column;

                public string Find(string name = "a") => "s" + name;

                object ITable.Find(string name) => "o" + name;
            }

            [GenerateDelegateTo]
            public partial class TableFacade : ITable<string>
            {
                [DelegateTo]
                private readonly Table inner = new();
            }

            public static class Program
            {
                public static string Run()
                {
                    var counter = new CounterFacade();
                    counter.MoveNext();
                    IEnumerator enumerator = counter;
                    var tags = new List<string>();
                    foreach (var tag in (IEnumerable)new Tags())
                    {
                        tags.Add((string)tag);
                    }

                    var names = new Names();
                    var table = new TableFacade();
                    ITable untyped = table;
                    return counter.Current + "/" + enumerator.Current + "/" + String.Join(",", tags) + "/" + names[1] + names.Count + "/" +
                           table.Find() + table[2] + untyped.Find() + untyped[3];
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1/1/a,b/b2/sas21oao31", result);
    }

    [Fact]
    public void DelegateToGeneratesSharedMemberOnce()
    {
        // Arrange
        const string source =
            """
            #pragma warning disable BTCC0404
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader : IDisposable
            {
                string Read();
            }

            public interface IWriter : IDisposable
            {
                void Write(string value);
            }

            public sealed class Reader : IReader
            {
                public bool Disposed { get; private set; }

                public string Read() => "r";

                public void Dispose() => Disposed = true;
            }

            public sealed class Writer : IWriter
            {
                public bool Disposed { get; private set; }

                public string Last { get; private set; } = "";

                public void Write(string value) => Last = value;

                public void Dispose() => Disposed = true;
            }

            [GenerateDelegateTo]
            public partial class Channel : IReader, IWriter
            {
                [DelegateTo]
                private readonly IReader reader;

                [DelegateTo]
                private readonly IWriter writer;

                public Channel(IReader reader, IWriter writer)
                {
                    this.reader = reader;
                    this.writer = writer;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var reader = new Reader();
                    var writer = new Writer();
                    var channel = new Channel(reader, writer);
                    channel.Write("x");
                    channel.Dispose();
                    return reader.Disposed + "/" + writer.Disposed + "/" + channel.Read() + "/" + writer.Last;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True/False/r/x", result);
    }

    [Fact]
    public void DelegateToForwardsEachInterfaceToItsMember()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                string Name { get; }

                string this[int index] { get; }

                void Close();

                event EventHandler? Closed;
            }

            public interface IWriter
            {
                string Name { get; }

                string this[int index] { get; }

                void Close();

                event EventHandler? Closed;
            }

            public interface ICounter
            {
                int Close();
            }

            public sealed class Part(string name) : IReader, IWriter, ICounter
            {
                public string Name => name;

                public string this[int index] => name + index;

                public void Close() => Program.Log.Add(name + ".Close");

                int ICounter.Close() => name.Length;

                public event EventHandler? Closed
                {
                    add => Program.Log.Add(name + ".add");
                    remove => Program.Log.Add(name + ".remove");
                }
            }

            [GenerateDelegateTo]
            public partial class Channel : IReader, IWriter, ICounter
            {
                [DelegateTo]
                private readonly IReader reader = new Part("r");

                [DelegateTo]
                private static readonly IWriter writer = new Part("w");

                [DelegateTo]
                private ICounter Counter { get; } = new Part("counter");
            }

            [GenerateDelegateTo]
            public readonly partial struct ValueChannel() : IReader, IWriter
            {
                [DelegateTo]
                private readonly IReader reader = new Part("r");

                [DelegateTo]
                private readonly IWriter writer = new Part("w");
            }

            public static class Program
            {
                public static List<string> Log { get; } = [];

                public static string Run()
                {
                    var channel = new Channel();
                    channel.Close();
                    Use(channel, channel);
                    var value = new ValueChannel();
                    Use(value, value);
                    return ((ICounter)channel).Close() + "/" + channel.Name + "/" + String.Join(",", Log);
                }

                private static void Use(IReader reader, IWriter writer)
                {
                    reader.Close();
                    reader.Closed += static (_, _) => { };
                    writer.Close();
                    writer.Closed += static (_, _) => { };
                    writer.Closed -= static (_, _) => { };
                    Log.Add(reader.Name + reader[1] + writer.Name + writer[2]);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("7/r/r.Close,r.Close,r.add,w.Close,w.add,w.remove,rr1ww2,r.Close,r.add,w.Close,w.add,w.remove,rr1ww2", result);
    }

    [Fact]
    public void DelegateToForwardsEachInterfaceToItsGenericMember()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IFirst
            {
                object Get<T>(T value);

                T? Pick<T>(T? value);

                T? Reference<T>(T? value)
                    where T : class;

                T? Value<T>(T? value)
                    where T : struct;

                T? Derived<T, TBase>(T? value, TBase item)
                    where T : TBase
                    where TBase : class;
            }

            public interface ISecond
            {
                string Get<T>(T value);

                T? Pick<T>(T? value);

                T? Reference<T>(T? value)
                    where T : class;

                T? Value<T>(T? value)
                    where T : struct;

                T? Derived<T, TBase>(T? value, TBase item)
                    where T : TBase
                    where TBase : class;
            }

            public sealed class First : IFirst
            {
                public object Get<T>(T value) => "f" + value;

                public T? Pick<T>(T? value) => value;

                public T? Reference<T>(T? value)
                    where T : class => value;

                public T? Value<T>(T? value)
                    where T : struct => value;

                public T? Derived<T, TBase>(T? value, TBase item)
                    where T : TBase
                    where TBase : class => value;
            }

            public sealed class Second : ISecond
            {
                public string Get<T>(T value) => "s" + value;

                public T? Pick<T>(T? value) => default;

                public T? Reference<T>(T? value)
                    where T : class => null;

                public T? Value<T>(T? value)
                    where T : struct => null;

                public T? Derived<T, TBase>(T? value, TBase item)
                    where T : TBase
                    where TBase : class => default;
            }

            [GenerateDelegateTo]
            public partial class Facade<T> : IFirst, ISecond
            {
                [DelegateTo]
                private readonly First first = new();

                [DelegateTo]
                private readonly Second second = new();
            }

            public static class Program
            {
                public static string Run()
                {
                    IFirst first = new Facade<int>();
                    ISecond second = new Facade<int>();
                    return first.Get(1) + "," + first.Pick(2) + "," + first.Reference("x") + "," + first.Value<int>(3) + "," + first.Derived("y", (object)4) + "/" +
                           second.Get(1) + "," + second.Pick(2) + "," + second.Reference("x") + "," + second.Value<int>(3) + "," + second.Derived("y", (object)4);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("f1,2,x,3,y/s1,0,,,", result);
    }

    [Fact]
    public void DelegateToForwardsEachInterfaceToItsImplementation()
    {
        // Arrange
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IFoo
            {
                string Name { get; }

                string this[int index] { get; }

                string Get();

                object Make<T>(T value);

                event EventHandler? Changed;
            }

            public interface IBar
            {
                string Name { get; }

                string this[int index] { get; }

                string Get();

                string Make<T>(T value);

                event EventHandler? Changed;
            }

            public interface IBoth : IFoo, IBar
            {
                new string Get();
            }

            public sealed class Part : IBoth
            {
                string IFoo.Name => "foo";

                string IBar.Name => "bar";

                string IFoo.this[int index] => "foo" + index;

                string IBar.this[int index] => "bar" + index;

                string IFoo.Get() => "foo";

                string IBar.Get() => "bar";

                public string Get() => "both";

                object IFoo.Make<T>(T value) => "foo" + value;

                string IBar.Make<T>(T value) => "bar" + value;

                event EventHandler? IFoo.Changed
                {
                    add => Program.Log += "foo;";
                    remove => Program.Log += "foo;";
                }

                event EventHandler? IBar.Changed
                {
                    add => Program.Log += "bar;";
                    remove => Program.Log += "bar;";
                }
            }

            [GenerateDelegateTo]
            public partial class ByClass : IBoth
            {
                [DelegateTo]
                private readonly Part part = new();
            }

            [GenerateDelegateTo]
            public partial class ByInterface : IBoth
            {
                [DelegateTo]
                private readonly IBoth part = new Part();
            }

            [GenerateDelegateTo]
            public partial class ByTypeParameter<T>(T part) : IFoo, IBar
                where T : IFoo, IBar
            {
                [DelegateTo]
                private readonly T part = part;
            }

            public static class Program
            {
                public static string Log { get; set; } = "";

                public static string Run()
                {
                    var byClass = new ByClass();
                    var byInterface = new ByInterface();
                    var byTypeParameter = new ByTypeParameter<Part>(new Part());
                    return byClass.Get() + byInterface.Get() + "/" +
                           Use(byClass, byClass) + "/" + Use(byInterface, byInterface) + "/" + Use(byTypeParameter, byTypeParameter) + "/" + Log;
                }

                private static string Use(IFoo foo, IBar bar)
                {
                    foo.Changed += static (_, _) => { };
                    bar.Changed -= static (_, _) => { };
                    return foo.Get() + foo.Name + foo[1] + foo.Make(2) + "," + bar.Get() + bar.Name + bar[1] + bar.Make(2);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("bothboth/foofoofoo1foo2,barbarbar1bar2/foofoofoo1foo2,barbarbar1bar2/foofoofoo1foo2,barbarbar1bar2/foo;bar;foo;bar;foo;bar;", result);
    }

    [Fact]
    public void DelegateToUsesMemberTheTypeAlreadyHasForAllInterfaces()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader : IDisposable
            {
                void Close();

                string Name { get; }
            }

            public interface IWriter : IDisposable
            {
                void Close();

                string Name { get; }
            }

            public sealed class Part(string name) : IReader, IWriter
            {
                public string Name => name;

                public void Close() => Program.Log.Add(name + ".Close");

                public void Dispose() => Program.Log.Add(name + ".Dispose");
            }

            [GenerateDelegateTo]
            public partial class Channel : IReader, IWriter
            {
                [DelegateTo]
                private readonly IReader reader = new Part("r");

                [DelegateTo]
                private readonly IWriter writer = new Part("w");

                string IWriter.Name => "hand";

                public void Close()
                {
                    reader.Close();
                    writer.Close();
                }

                public void Dispose()
                {
                    writer.Dispose();
                    reader.Dispose();
                }
            }

            public static class Program
            {
                public static List<string> Log { get; } = [];

                public static string Run()
                {
                    using (var channel = new Channel())
                    {
                        ((IWriter)channel).Close();
                        Log.Add(((IWriter)channel).Name + channel.Name);
                    }

                    return String.Join(",", Log);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("r.Close,w.Close,handr,w.Dispose,r.Dispose", result);
    }

    [Fact]
    public void DelegateToGeneratesFirstMemberWhenInterfaceIsNotImplemented()
    {
        // Arrange
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            public sealed class First : IEquatable<int>
            {
                public bool Equals(int other) => other == 1;
            }

            public interface IMatcher
            {
                bool Equals(int other);

                bool Match(int other);
            }

            public sealed class Second : IMatcher
            {
                public bool Equals(int other) => other == 2;

                public bool Match(int other) => other == 2;
            }

            [GenerateDelegateTo]
            public partial class Facade
            {
                [DelegateTo]
                private readonly First first = new();

                [DelegateTo]
                private readonly Second second = new();
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new Facade();
                    return facade.Equals(1) + "/" + facade.Equals(2) + "/" + facade.Match(2);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True/False/True", result);
    }

    [Fact]
    public void DelegateToSkipsInterfaceTheTypeCannotAccess()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IShown
            {
                string Show();
            }

            public partial class Outer
            {
                private interface IHidden
                {
                    void Hide();

                    string Text { get; }
                }

                public sealed class Part : IHidden, IShown
                {
                    void IHidden.Hide()
                    {
                    }

                    string IHidden.Text => "";

                    public string Show() => "shown";
                }

                [GenerateDelegateTo]
                public partial class Inner : IHidden, IShown
                {
                    [DelegateTo]
                    private readonly Part part = new();
                }

                public static bool IsHidden(object value) => value is IHidden { Text: "" };
            }

            [GenerateDelegateTo]
            public partial class Facade : IShown
            {
                [DelegateTo]
                private readonly Outer.Part part = new();
            }

            public static class Program
            {
                public static string Run() => new Facade().Show() + "/" + new Outer.Inner().Show() + "/" + Outer.IsHidden(new Outer.Inner());
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("shown/shown/True", result);
    }

    [Fact]
    public void DelegateToForwardsInterfacesOfSameTypeSeparately()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                int Position { get; }

                void Move();
            }

            public interface IWriter
            {
                int Position { get; set; }

                void Move();
            }

            public sealed class Part : IReader, IWriter
            {
                public int Position { get; set; }

                public void Move() => Position++;
            }

            [GenerateDelegateTo]
            public partial class Single : IReader, IWriter
            {
                [DelegateTo]
                private readonly Part part = new();
            }

            [GenerateDelegateTo]
            public partial class Pair : IReader, IWriter
            {
                [DelegateTo(InterfaceType = typeof(IReader))]
                private readonly Part reader = new();

                [DelegateTo(InterfaceType = typeof(IWriter))]
                private readonly Part writer = new();
            }

            public static class Program
            {
                public static string Run()
                {
                    var single = new Single();
                    var pair = new Pair();
                    return Use(single, single) + "/" + Use(pair, pair);
                }

                private static string Use(IReader reader, IWriter writer)
                {
                    writer.Position = 5;
                    reader.Move();
                    writer.Move();
                    return reader.Position + "," + writer.Position;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("7,7/1,6", result);
    }

    [Fact]
    public void DelegateToUpdatesStructOfEachInterface()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                int Position { get; }

                int this[int index] { get; set; }

                void Move();
            }

            public interface IWriter
            {
                int Position { get; }

                int this[int index] { get; set; }

                void Move();
            }

            public struct ReaderCounter : IReader
            {
                public int Position { get; private set; }

                public int this[int index]
                {
                    get => Position + index;
                    set => Position = value;
                }

                public void Move() => Position++;
            }

            public struct WriterCounter : IWriter
            {
                public int Position { get; private set; }

                public int this[int index]
                {
                    get => Position + index;
                    set => Position = value;
                }

                public void Move() => Position += 10;
            }

            public struct SharedCounter(int[] values) : IWriter
            {
                public int Position => values[0];

                public int this[int index]
                {
                    get => values[index];
                    set => values[index] = value;
                }

                public void Move() => values[0]++;
            }

            [GenerateDelegateTo]
            public partial class Counters : IReader, IWriter
            {
                [DelegateTo]
                private ReaderCounter reader;

                [DelegateTo]
                private WriterCounter writer;
            }

            [GenerateDelegateTo]
            public partial class Counters<TReader, TWriter> : IReader, IWriter
                where TReader : IReader, new()
                where TWriter : IWriter, new()
            {
                [DelegateTo]
                private TReader reader = new();

                [DelegateTo]
                private TWriter writer = new();
            }

            [GenerateDelegateTo]
            public partial class SharedCounters : IReader, IWriter
            {
                [DelegateTo]
                private ReaderCounter reader;

                [DelegateTo]
                private SharedCounter Writer { get; } = new([0]);
            }

            [GenerateDelegateTo]
            public partial class ReadOnlyCounters : IReader, IWriter
            {
                [DelegateTo]
                private ReaderCounter reader;

                [DelegateTo]
                private readonly SharedCounter writer = new([0]);
            }

            public static class Program
            {
                public static string Run()
                {
                    var counters = new Counters();
                    var generic = new Counters<ReaderCounter, WriterCounter>();
                    var shared = new SharedCounters();
                    var readOnly = new ReadOnlyCounters();
                    return Use(counters, counters) + "/" + Use(generic, generic) + "/" + Use(shared, shared) + "/" + Use(readOnly, readOnly);
                }

                private static string Use(IReader reader, IWriter writer)
                {
                    reader.Move();
                    writer.Move();
                    var moved = reader.Position + "," + writer.Position;
                    reader[0] = 5;
                    writer[0] = 6;
                    return moved + "," + reader.Position + "," + writer.Position;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1,10,5,6/1,10,5,6/1,1,5,6/1,1,5,6", result);
    }

    [Fact]
    public void DelegateToCallsImplementationHiddenByMemberOfDerivedType()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                string Name { get; }

                string Get(int value);

                string Text(int value);
            }

            public interface IWriter
            {
                string Name { get; }

                string Get(int value);

                string Text(int value);
            }

            public class Reader : IReader
            {
                public string Name => "reader";

                public string Get(int value) => "reader" + value;

                public virtual string Text(int value) => "reader" + value;
            }

            public class Part : Reader, IWriter
            {
                public new string Name => "part";

                public new string Get(int value) => "part" + value;

                public override string Text(int value) => "part" + value;
            }

            [GenerateDelegateTo]
            public partial class Facade : IReader, IWriter
            {
                [DelegateTo]
                private readonly Part part = new();
            }

            [GenerateDelegateTo]
            public partial class ReaderFacade : IReader
            {
                [DelegateTo(InterfaceType = typeof(IReader))]
                private readonly Part part = new();
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new Facade();
                    IReader reader = facade;
                    IWriter writer = facade;
                    IReader only = new ReaderFacade();
                    return reader.Name + reader.Get(1) + reader.Text(2) + "/" + writer.Name + writer.Get(1) + writer.Text(2) + "/" + only.Name + only.Get(1) + only.Text(2);
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("readerreader1part2/partpart1part2/readerreader1part2", result);
    }

    [Fact]
    public void DelegateToCallsInterfaceImplementedByConstraintOfTypeParameter()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface ICounter
            {
                int Count { get; }

                int Next();
            }

            public class Unrelated
            {
                public int Count => 100;

                public int Next() => 100;
            }

            public class Counter : Unrelated, ICounter
            {
                int ICounter.Count => 1;

                int ICounter.Next() => 2;
            }

            public class Middle : Unrelated;

            public class MiddleCounter : Middle, ICounter
            {
                int ICounter.Count => 3;

                int ICounter.Next() => 4;
            }

            [GenerateDelegateTo]
            public partial class ByClass<T>(T inner) : ICounter
                where T : Counter
            {
                [DelegateTo]
                private readonly T inner = inner;
            }

            [GenerateDelegateTo]
            public partial class ByInterface<T>(T inner) : ICounter
                where T : Middle, ICounter
            {
                [DelegateTo]
                private readonly T inner = inner;
            }

            [GenerateDelegateTo]
            public partial class ByTypeParameter<T, TBase>(T inner) : ICounter
                where T : TBase
                where TBase : Counter
            {
                [DelegateTo]
                private readonly T inner = inner;
            }

            public static class Program
            {
                public static string Run() =>
                    Use(new ByClass<Counter>(new Counter())) + "/" +
                    Use(new ByInterface<MiddleCounter>(new MiddleCounter())) + "/" +
                    Use(new ByTypeParameter<Counter, Counter>(new Counter()));

                private static string Use(ICounter counter) => counter.Count + "," + counter.Next();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1,2/3,4/1,2", result);
    }

    [Fact]
    public void DelegateToLeavesInterfaceDeclaredOnlyByBaseToBase()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                string Name { get; }
            }

            public interface IWriter
            {
                string Name { get; }
            }

            public interface IDerivedWriter : IWriter
            {
            }

            public sealed class Part(string name) : IReader, IDerivedWriter
            {
                public string Name => name;
            }

            [GenerateDelegateTo]
            public partial class Generated : IReader, IWriter
            {
                [DelegateTo]
                private readonly IReader first = new Part("first");

                [DelegateTo]
                private readonly IWriter second = new Part("second");
            }

            [GenerateDelegateTo]
            public partial class Silent : Generated
            {
                [DelegateTo]
                private readonly IReader third = new Part("third");

                [DelegateTo]
                private readonly IWriter fourth = new Part("fourth");
            }

            [GenerateDelegateTo]
            public partial class Again : Generated, IReader, IDerivedWriter
            {
                [DelegateTo]
                private readonly IReader third = new Part("third");

                [DelegateTo]
                private readonly IWriter fourth = new Part("fourth");
            }

            [GenerateDelegateTo]
            public partial class Direct : Generated, IReader, IWriter
            {
                [DelegateTo]
                private readonly IReader third = new Part("third");

                [DelegateTo]
                private readonly IWriter fourth = new Part("fourth");
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);
        var generated = GeneratorTestHelper.GetAllGeneratedSource(source);

        // Assert
        Assert.Empty(problems);
        Assert.Equal(4, generated.Split(" global::Test.IWriter.Name").Length);
    }

    [Fact]
    public void DelegateToSkipsMembersTheTypeAlreadyHas()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            #nullable disable
            public interface ILegacyStore
            {
                void Save(string key);
            }
            #nullable restore

            public interface IStore
            {
                void Set<T>(T value);

                void Move((int X, int Y) delta);
            }

            public sealed class Store : IStore, ILegacyStore
            {
                public void Set<T>(T value)
                {
                }

                public void Move((int X, int Y) delta)
                {
                }

                public void Save(string key)
                {
                }
            }

            [GenerateDelegateTo]
            public partial class StoreFacade : IStore, ILegacyStore
            {
                [DelegateTo]
                private readonly Store inner = new();

                public void Set<TValue>(TValue value)
                {
                }

                public void Save(string? key)
                {
                }
            }

            [GenerateDelegateTo]
            public partial class MoveFacade
            {
                [DelegateTo(InterfaceType = typeof(IStore))]
                private readonly Store inner = new();

                public void Move((int, int) delta)
                {
                }
            }

            public interface IService
            {
                string GetMessage();

                string Name();
            }

            public sealed class ServiceCore : IService
            {
                public string GetMessage() => "core";

                public string Name() => "core";
            }

            public abstract class ServiceBase
            {
                public virtual string GetMessage() => "base";
            }

            [GenerateDelegateTo]
            public partial class Service : ServiceBase, IService
            {
                [DelegateTo]
                private readonly IService inner = new ServiceCore();
            }

            [GenerateDelegateTo]
            public partial class Manual : IService
            {
                [DelegateTo]
                private readonly ServiceCore inner = new();

                public string GetMessage() => "manual";

                public string Name() => "manual";
            }

            [GenerateDelegateTo]
            public partial class Generic<T>
                where T : IService
            {
                [DelegateTo]
                private readonly T inner;

                public Generic(T inner)
                {
                    this.inner = inner;
                }
            }

            public static class Program
            {
                public static string Run() =>
                    ((IService)new Service()).GetMessage() + "/" + new Service().Name() + "/" + new Manual().GetMessage() + "/" + new Generic<ServiceCore>(new ServiceCore()).GetMessage();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("base/core/manual/core", result);
    }

    [Fact]
    public void DelegateToImplementsMemberHiddenByStaticMember()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface IFactory
            {
                int Count { get; }

                string Create(int id);
            }

            public class Factory : IFactory
            {
                public int Count => 3;

                public string Create(int id) => "factory" + id;
            }

            public class Base
            {
                public static int Count => 9;

                public static string Create(int id) => "base" + id;
            }

            [GenerateDelegateTo]
            public partial class Derived : Base, IFactory
            {
                [DelegateTo]
                private readonly Factory inner = new();
            }

            [GenerateDelegateTo]
            public partial class Facade : IFactory
            {
                [DelegateTo]
                private readonly IFactory inner = new Factory();

                public static string Create(int id) => "facade" + id;
            }

            [GenerateDelegateTo]
            public partial class Comparer : IEqualityComparer
            {
                [DelegateTo]
                private readonly StringComparer inner = StringComparer.OrdinalIgnoreCase;
            }

            public static class Program
            {
                public static string Run()
                {
                    IFactory derived = new Derived();
                    IFactory facade = new Facade();
                    IEqualityComparer comparer = new Comparer();
                    return derived.Create(1) + derived.Count + "/" + facade.Create(2) + facade.Count + "/" +
                           Derived.Create(3) + Facade.Create(4) + "/" +
                           comparer.Equals("a", "A") + (comparer.GetHashCode("a") == comparer.GetHashCode("A"));
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("factory13/factory23/base3facade4/TrueTrue", result);
    }

    [Fact]
    public void DelegateToForwardsObjectMembersOfInterface()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IValue
            {
                bool Equals(object? other);

                int GetHashCode();

                string? ToString();
            }

            public class Value : IValue
            {
                public override bool Equals(object? other) => true;

                public override int GetHashCode() => 5;

                public override string ToString() => "value";
            }

            [GenerateDelegateTo]
            public partial class Facade : IValue
            {
                [DelegateTo]
                private readonly IValue inner = new Value();
            }

            [GenerateDelegateTo]
            public partial struct FacadeStruct(Value inner) : IValue
            {
                [DelegateTo]
                private readonly Value inner = inner;
            }

            [GenerateDelegateTo]
            public partial class Facade<T>(T inner) : IValue
                where T : IValue
            {
                [DelegateTo]
                private readonly T inner = inner;
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new Facade();
                    return Use(facade) + "/" + Use(new FacadeStruct(new Value())) + "/" + Use(new Facade<Value>(new Value())) + "/" +
                           facade.ToString() + "," + facade.Equals(null);
                }

                private static string Use(IValue value) => value.ToString() + "," + value.Equals(null) + "," + value.GetHashCode();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("value,True,5/value,True,5/value,True,5/Test.Facade,False", result);
    }

    [Fact]
    public void DelegateToUsesObjectMembersOfTypeItself()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IValue
            {
                bool Equals(object? other);

                int GetHashCode();

                string? ToString();
            }

            public class Value : IValue
            {
                public override bool Equals(object? other) => true;

                public override int GetHashCode() => 5;

                public override string ToString() => "value";
            }

            [GenerateDelegateTo]
            [GenerateToString]
            public partial class WithToString : IValue
            {
                [DelegateTo]
                private readonly Value inner = new();

                public int Id => 1;
            }

            [GenerateDelegateTo]
            [GenerateEquality]
            public partial class WithEquality : IValue
            {
                [DelegateTo]
                private readonly Value inner = new();

                public int Id => 2;
            }

            [GenerateToString]
            [GenerateEquality]
            public partial class Base
            {
                public int Id => 3;
            }

            [GenerateDelegateTo]
            public partial class Derived : Base, IValue
            {
                [DelegateTo]
                private readonly Value inner = new();
            }

            [GenerateDelegateTo]
            public partial record Record : IValue
            {
                [DelegateTo]
                private readonly Value inner = new();

                public int Id => 4;
            }

            [GenerateDelegateTo]
            public partial class Written : IValue
            {
                [DelegateTo]
                private readonly Value inner = new();

                public override string ToString() => "written";
            }

            public class ImplementedBase : IValue;

            [GenerateDelegateTo]
            public partial class ImplementedByBase : ImplementedBase
            {
                [DelegateTo]
                private readonly Value inner = new();
            }

            [GenerateDelegateTo]
            public partial class NotImplemented
            {
                [DelegateTo]
                private readonly Value inner = new();

                public int Id => 5;
            }

            public static class Program
            {
                public static string Run() =>
                    Use(new WithToString()) + "/" + Use(new WithEquality()) + "/" + Use(new Derived()) + "/" + Use(new Record()) + "/" + Use(new Written()) + "/" +
                    Use(new ImplementedByBase()) + "/" + new NotImplemented().Equals(null);

                private static string Use(IValue value) => value.ToString() + "," + value.Equals(null);
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("WithToString { Id = 1 },True/value,False/Base { Id = 3 },False/Record { Id = 4 },False/written,True/Test.ImplementedByBase,False/False", result);
    }

    [Fact]
    public void DelegateToForwardsToStaticMembers()
    {
        // Arrange
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface ICounter
            {
                event Action? Changed;

                int Count { get; set; }

                int Add(int counter);
            }

            public interface INamed
            {
                string Name { get; }
            }

            public sealed class Counter : ICounter
            {
                public event Action? Changed;

                public int Count { get; set; }

                public int Add(int counter)
                {
                    Count += counter;
                    Changed?.Invoke();
                    return Count;
                }
            }

            public sealed class Named : INamed
            {
                string INamed.Name => "named";
            }

            public class Base
            {
                public string Facade => "base";
            }

            public partial class Outer<T>
            {
                [GenerateDelegateTo]
                public partial class Facade : Base, ICounter, INamed, IComparable<string>
                {
                    [DelegateTo]
                    private static readonly ICounter counter = new Counter();

                    [DelegateTo]
                    private static Named Inner { get; } = new();

                    [DelegateTo(InterfaceType = typeof(IComparable<string>))]
                    private const string Text = "b";
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var first = new Outer<int>.Facade();
                    var second = new Outer<int>.Facade();
                    var other = new Outer<string>.Facade();
                    var raised = 0;
                    Action handler = () => raised++;
                    first.Changed += handler;
                    var added = second.Add(2);
                    second.Changed -= handler;
                    second.Count++;
                    return $"{added} {first.Add(0)} {raised} {other.Count} {other.Add(4)} {first.Count} {first.Name} {first.CompareTo("a")}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("2 3 1 0 4 3 named 1", result);
    }

    [Fact]
    public void DelegateToForwardsToStaticMemberOfSameConstructedType()
    {
        // Arrange
        const string source =
            """
            #pragma warning disable CS0693
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface ICache
            {
                int Count { get; }

                void Set<T>(string key, T value);
            }

            public sealed class Cache : ICache
            {
                private readonly Dictionary<string, object?> values = [];

                public int Count => values.Count;

                public void Set<T>(string key, T value) => values[key] = value;
            }

            [GenerateDelegateTo]
            public partial class Repository<T> : ICache
                where T : notnull
            {
                [DelegateTo]
                private static readonly ICache cache = new Cache();
            }

            public partial class Outer<T>
            {
                [GenerateDelegateTo]
                public partial class Repository<TKey> : ICache
                {
                    [DelegateTo]
                    private static readonly ICache cache = new Cache();
                }

                [GenerateDelegateTo]
                public partial class Hiding<T> : ICache
                {
                    [DelegateTo]
                    private static readonly ICache cache = new Cache();

                    [GenerateDelegateTo]
                    public partial class Nested : ICache
                    {
                        [DelegateTo]
                        private static readonly ICache cache = new Cache();
                    }
                }
            }

            public static class Program
            {
                private static string Count(ICache target, params ICache[] others)
                {
                    target.Set("a", "x");
                    var result = target.Count + ":";
                    foreach (var other in others)
                    {
                        result += other.Count;
                    }

                    return result;
                }

                public static string Run() =>
                    Count(new Repository<int>(), new Repository<string>()) + " " +
                    Count(new Outer<int>.Repository<int>(), new Outer<string>.Repository<int>(), new Outer<int>.Repository<string>()) + " " +
                    Count(new Outer<int>.Hiding<string>(), new Outer<string>.Hiding<string>(), new Outer<int>.Hiding<int>()) + " " +
                    Count(new Outer<int>.Hiding<string>.Nested(), new Outer<string>.Hiding<string>.Nested(), new Outer<int>.Hiding<int>.Nested());
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("1:0 1:00 1:00 1:00", result);
    }

    [Theory]
    [InlineData("private static readonly")]
    [InlineData("private readonly")]
    public void DelegateToRenamesTypeParameterHidingThatOfType(string modifiers)
    {
        // Arrange
        var source =
            $$"""
            using System;
            using System.Collections.Generic;
            using System.Diagnostics.CodeAnalysis;
            using BunnyTail.CommonCode;

            namespace Test;

            public sealed class Holder<T>
            {
                public enum Kind
                {
                    First,
                    Second
                }
            }

            [AttributeUsage(AttributeTargets.GenericParameter)]
            public sealed class LabelAttribute : Attribute
            {
            }

            public interface IMapper<TSource>
            {
                TSource Map<T, U>(T value, List<U> items)
                    where T : IEnumerable<U>
                    where U : struct, IComparable<U>;

                string Text<T>(string value, T T2 = default!);

                string T2<T>(T value = default, Holder<T>.Kind kind = Holder<T>.Kind.Second, int count = 3)
                    where T : struct;

                (T Value, T2 Other) Pair<T, T2>(T value, T2 other);

                string Many<T, T1>(T T2, T1 T3, int T4, int T5, int T6, int T7, int T8, int T9, int T10);

                string Describe<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] T, [Label] T1, @class>();
            }

            public sealed class Mapper<TSource> : IMapper<TSource>
            {
                public TSource Map<T, U>(T value, List<U> items)
                    where T : IEnumerable<U>
                    where U : struct, IComparable<U>
                {
                    items.AddRange(value);
                    return default!;
                }

                public string Text<T>(string value, T T2 = default!) => value + typeof(T).Name + (T2 is null);

                public string T2<T>(T value = default, Holder<T>.Kind kind = Holder<T>.Kind.Second, int count = 3)
                    where T : struct => $"{value}{kind}{count}";

                public (T Value, T2 Other) Pair<T, T2>(T value, T2 other) => (value, other);

                public string Many<T, T1>(T T2, T1 T3, int T4, int T5, int T6, int T7, int T8, int T9, int T10) => typeof(T).Name + typeof(T1).Name;

                public string Describe<T, T1, @class>() => typeof(T).Name + typeof(T1).Name + typeof(@class).Name;
            }

            [GenerateDelegateTo]
            public partial class Facade<T, T1> : IMapper<T>
            {
                [DelegateTo]
                {{modifiers}} Mapper<T> mapper = new();
            }

            public static class Program
            {
                public static string Run()
                {
                    var facade = new Facade<string, int>();
                    var items = new List<int> { 1 };
                    return (facade.Map(new[] { 2, 3 }, items) is null) + " " + items.Count + " " + facade.Text<Uri>("n") + " " + facade.T2<int>() + " " +
                           facade.Pair(1, "a") + " " + facade.Many('a', 1, 4, 5, 6, 7, 8, 9, 10) + " " + facade.Describe<Uri, int, string>();
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);
        var generated = GeneratorTestHelper.GetAllGeneratedSource(source);

        // Assert
        Assert.Equal("True 3 nUriTrue 0Second3 (1, a) CharInt32 UriInt32String", result);
        Assert.Contains("T Map<T2, U>(T2 value, global::System.Collections.Generic.List<U> items)", generated, StringComparison.Ordinal);
        Assert.Contains("string Text<T3>(string value, T3 T2 = default!)", generated, StringComparison.Ordinal);
        Assert.Contains("string T2<T3>(T3 value = default!, global::Test.Holder<T3>.Kind kind = (global::Test.Holder<T3>.Kind)(1), int count = 3)", generated, StringComparison.Ordinal);
        Assert.Contains("(T3 Value, T2 Other) Pair<T3, T2>(T3 value, T2 other)", generated, StringComparison.Ordinal);
        Assert.Contains("string Many<T11, T12>(T11 T2, T12 T3, ", generated, StringComparison.Ordinal);
        Assert.Contains("mapper.Describe<T2, T11, @class>()", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("private static readonly")]
    [InlineData("private readonly")]
    public void DelegateToCastsToInterfaceOfSameConstructedType(string modifiers)
    {
        // Arrange
        var source =
            $$"""
            using BunnyTail.CommonCode;

            namespace Test;

            public interface ITagged<TItem>
            {
                string Describe<T>();
            }

            public sealed class Tagged<TItem> : ITagged<TItem>
            {
                string ITagged<TItem>.Describe<T>() => typeof(TItem).Name + "/" + typeof(T).Name;
            }

            [GenerateDelegateTo]
            public partial class Repository<T> : ITagged<T>
            {
                [DelegateTo]
                {{modifiers}} Tagged<T> tagged = new();
            }

            public partial class Outer<T>
            {
                [GenerateDelegateTo]
                public partial class Repository : ITagged<T>
                {
                    [DelegateTo]
                    {{modifiers}} Tagged<T> tagged = new();
                }
            }

            public static class Program
            {
                public static string Run() =>
                    new Repository<int>().Describe<string>() + " " + new Outer<int>.Repository().Describe<string>();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Int32/String Int32/String", result);
    }

    [Fact]
    public void DelegateToUpdatesValueOfTypeParameter()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                int Count { get; set; }

                int this[int index] { get; set; }

                event Action Changed;

                int Next();

                ref int Find(ref int value, out int count);

                T Echo<T>(T value)
                    where T : class;
            }

            public interface IWriter
            {
                int Count { get; set; }

                int this[int index] { get; set; }

                event Action Changed;

                int Next();

                ref int Find(ref int value, out int count);

                T Echo<T>(T value)
                    where T : class;
            }

            public struct Counter : IReader, IWriter
            {
                private int count;

                public int Count
                {
                    get => count;
                    set => count = value;
                }

                public int this[int index]
                {
                    get => count + index;
                    set => count = value + index;
                }

                public event Action Changed
                {
                    add => count++;
                    remove => count--;
                }

                public int Next() => ++count;

                public ref int Find(ref int value, out int count)
                {
                    count = ++this.count;
                    return ref value;
                }

                public T Echo<T>(T value)
                    where T : class
                {
                    count++;
                    return value;
                }
            }

            [GenerateDelegateTo]
            public partial class StructData<T> : IReader, IWriter
                where T : struct, IReader, IWriter
            {
                [DelegateTo]
                private T inner = default;
            }

            [GenerateDelegateTo]
            public partial class AnyData<T> : IReader, IWriter
                where T : IReader, IWriter
            {
                [DelegateTo]
                private T inner;

                public AnyData(T inner)
                {
                    this.inner = inner;
                }
            }

            [GenerateDelegateTo]
            public partial class NullableData<T> : IReader, IWriter
                where T : IReader, IWriter
            {
                [DelegateTo]
                private T? inner;

                public NullableData(T inner)
                {
                    this.inner = inner;
                }
            }

            [GenerateDelegateTo]
            public partial struct ValueData<T> : IReader, IWriter
                where T : struct, IReader, IWriter
            {
                [DelegateTo]
                private T inner;
            }

            [GenerateDelegateTo]
            public partial class StaticData<T> : IReader, IWriter
                where T : struct, IReader, IWriter
            {
                [DelegateTo]
                private static T inner;
            }

            public static class Program
            {
                public static string Run() =>
                    Use(new StructData<Counter>()) + " " +
                    Use(new AnyData<Counter>(default)) + " " +
                    Use(new NullableData<Counter>(default)) + " " +
                    Use(new ValueData<Counter>()) + " " +
                    Use(new StaticData<Counter>());

                private static string Use(object target)
                {
                    var reader = (IReader)target;
                    reader.Next();
                    reader.Count += 10;
                    reader[1] += 1;
                    reader.Changed += static () => { };
                    var value = 1;
                    reader.Find(ref value, out var count) = 7;
                    return reader.Echo("a") + reader.Next() + "," + count + "," + value + "," + ((IWriter)target).Next();
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("a18,16,7,19 a18,16,7,19 a18,16,7,19 a18,16,7,19 a18,16,7,19", result);
    }

    [Fact]
    public void DelegateToUpdatesStructImplementingInterfaceExplicitly()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Diagnostics.CodeAnalysis;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface ICounter
            {
                int Count { get; set; }

                [UnscopedRef]
                ref int Value { get; }

                int Next();

                Span<int> Slice(Span<int> values);
            }

            public struct Counter : ICounter
            {
                private int count;

                int ICounter.Count
                {
                    get => count;
                    set => count = value;
                }

                [UnscopedRef]
                ref int ICounter.Value => ref count;

                int ICounter.Next() => ++count;

                Span<int> ICounter.Slice(Span<int> values) => values[count..];
            }

            public ref struct RefCounter : ICounter
            {
                private int count;

                int ICounter.Count
                {
                    get => count;
                    set => count = value;
                }

                [UnscopedRef]
                ref int ICounter.Value => ref count;

                int ICounter.Next() => ++count;

                Span<int> ICounter.Slice(Span<int> values) => values[count..];
            }

            [GenerateDelegateTo]
            public partial struct StructData : ICounter
            {
                [DelegateTo]
                private Counter inner;
            }

            [GenerateDelegateTo]
            public ref partial struct RefStructData : ICounter
            {
                [DelegateTo]
                private RefCounter inner;
            }

            public static class Program
            {
                public static string Run() =>
                    Use(new StructData()) + " " + Use(new RefStructData());

                private static string Use<T>(T counter)
                    where T : ICounter, allows ref struct
                {
                    counter.Next();
                    counter.Count += 1;
                    counter.Value += 1;
                    int[] values = [1, 2, 3, 4, 5];
                    return counter.Next() + "," + counter.Slice(values).Length;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("4,1 4,1", result);
    }

    [Fact]
    public void DelegateToCallsMemberOfInterfaceInsteadOfOtherOverload()
    {
        // Arrange
        const string source =
            """
            using System.Threading;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                string Get(int id);

                string Log(string value);

                string Add(int value);

                string this[int index] { get; }
            }

            public interface IWriter : IReader
            {
                string Get(int id, CancellationToken cancel = default);

                string Log<T>(T value);

                string Add(params int[] values);

                string this[long index] { get; }
            }

            public class Writer : IWriter
            {
                public string Get(int id) => "get";

                public string Get(int id, CancellationToken cancel = default) => "other";

                public string Log(string value) => "log";

                public string Log<T>(T value) => "other";

                public string Add(int value) => "add";

                public string Add(params int[] values) => "other";

                public string this[int index] => "item";

                public string this[long index] => "other";
            }

            public abstract class ReaderBase : IReader
            {
                public abstract string Get(int id);

                public abstract string Log(string value);

                public abstract string Add(int value);

                public abstract string this[int index] { get; }
            }

            public class Reader : ReaderBase, IReader
            {
                public override string Get(int id) => "get";

                public string Get(int id, CancellationToken cancel = default) => "other";

                public override string Log(string value) => "log";

                public string Log<T>(T value) => "other";

                public override string Add(int value) => "add";

                public string Add(params int[] values) => "other";

                public override string this[int index] => "item";

                public string this[long index] => "other";
            }

            [GenerateDelegateTo]
            public partial class InterfaceData : IWriter
            {
                [DelegateTo]
                private readonly IWriter inner = new Writer();
            }

            [GenerateDelegateTo]
            public partial class ClassData : IReader
            {
                [DelegateTo]
                private readonly Reader inner = new();
            }

            [GenerateDelegateTo]
            public partial class GenericData<T> : IReader
                where T : Reader, new()
            {
                [DelegateTo]
                private readonly T inner = new();
            }

            public static class Program
            {
                public static string Run() =>
                    Use(new InterfaceData()) + " " + Use(new ClassData()) + " " + Use(new GenericData<Reader>());

                private static string Use(IReader reader) => reader.Get(1) + reader.Log("a") + reader.Add(1) + reader[1];
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("getlogadditem getlogadditem getlogadditem", result);
    }

    [Fact]
    public void DelegateToCallsMemberDirectlyWhenOtherOverloadCannotBeUsed()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                string Get(int id);
            }

            public class Reader : IReader
            {
                public virtual string Get(int id) => "get";

                public string Get(string name) => "name";

                public string Get(int id, int count) => "count";
            }

            public class DerivedReader : Reader
            {
                public string Get(string name, int count) => "derived";
            }

            [GenerateDelegateTo]
            public partial class Data : IReader
            {
                [DelegateTo]
                private readonly DerivedReader inner = new();
            }

            [GenerateDelegateTo]
            public partial class ListData : ICollection<int>
            {
                [DelegateTo]
                private readonly ICollection<int> items = new List<int>();
            }
            """;

        // Act
        var generated = GeneratorTestHelper.GetAllGeneratedSource(source);

        // Assert
        Assert.Contains("this.inner.Get(id)", generated, StringComparison.Ordinal);
        Assert.Contains("this.items.Add(item)", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void DelegateToForwardsToPropertyWhoseFieldIsMarked()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                string Read();
            }

            public class Reader(string name) : IReader
            {
                public string Read() => name;
            }

            [GenerateDelegateTo]
            public partial class Data : IReader
            {
                [field: DelegateTo]
                public Reader Inner { get; } = new("property");
            }

            [GenerateDelegateTo]
            public partial class StaticData : IReader
            {
                [field: DelegateTo]
                public static Reader @class { get; } = new("static");
            }

            [GenerateDelegateTo]
            public partial record RecordData([field: DelegateTo] Reader Inner) : IReader;

            public static class Program
            {
                public static string Run() =>
                    new Data().Read() + " " + new StaticData().Read() + " " + new RecordData(new Reader("record")).Read();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("property static record", result);
    }

    [Fact]
    public void DelegateToNullableMemberCompilesWithoutWarning()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                int Count { get; set; }

                int this[int index] { get; }

                event Action Changed;

                void Read();
            }

            public interface IOther
            {
                void Read();
            }

            public abstract class Reader : IReader
            {
                public int Count { get; set; }

                public int this[int index] => index;

                public abstract event Action Changed;

                void IReader.Read()
                {
                }
            }

            [GenerateDelegateTo]
            public partial class InterfaceData : IReader
            {
                [DelegateTo]
                public IReader? Inner { get; set; }
            }

            [GenerateDelegateTo]
            public partial class ClassData : IReader
            {
                [DelegateTo]
                private Reader? inner;

                public void Set(Reader? value) => inner = value;
            }

            [GenerateDelegateTo]
            public partial class GenericData<T> : IReader, IOther
                where T : class, IReader, IOther
            {
                [DelegateTo]
                public T? Inner { get; set; }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Empty(problems);
    }

    [Fact]
    public void DelegateToOmitsAccessorTheTypeCannotCall()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                int Count { get; internal set; }

                int Length { get; protected set; }

                int Size { get => 1; private set { } }

                int Width { protected get; set; }
            }

            [GenerateDelegateTo]
            public partial class Data
            {
                [DelegateTo]
                private readonly IReader inner = default!;
            }

            public interface IWriter
            {
                int Count { get; internal set; }

                int Size { get => 1; private set { } }
            }

            public class Writer : IWriter
            {
                public int Count { get; set; }

                public int Size => 3;
            }

            [GenerateDelegateTo]
            public partial class WriterData : IWriter
            {
                [DelegateTo]
                private readonly Writer inner = new();
            }

            public static class Program
            {
                public static string Run()
                {
                    IWriter writer = new WriterData();
                    writer.Count = 2;
                    var type = typeof(Data);
                    return $"{writer.Count}{writer.Size} {type.GetProperty("Count")!.CanWrite} {type.GetProperty("Length")!.CanWrite} {type.GetProperty("Width")!.CanRead}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("23 True False False", result);
    }

    [Fact]
    public void DelegateToLeavesInterfaceMemberTheTypeCannotCallToType()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IReader
            {
                int Length { get; protected set; }

                void Read();
            }

            [GenerateDelegateTo]
            public partial class Data : IReader
            {
                [DelegateTo]
                private readonly IReader inner = default!;
            }

            public interface IWriter
            {
                string Length { get; }
            }

            [GenerateDelegateTo]
            public partial class OtherData : IWriter, IReader
            {
                [DelegateTo]
                private readonly IWriter writer = default!;

                [DelegateTo]
                private readonly IReader reader = default!;
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblems(source);

        // Assert
        Assert.Equal(["CS0535 13", "CS0738 25"], problems.Select(static x => $"{x.Id} {x.Location.GetLineSpan().StartLinePosition.Line + 1}").Order(StringComparer.Ordinal));
    }

    // ------------------------------------------------------------
    // Ref struct
    // ------------------------------------------------------------

    [Fact]
    public void RefStructCharSpanIsWritten()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public ref partial struct Data
            {
                public ReadOnlySpan<char> Name { get; set; }

                public int Id { get; set; }
            }

            public static class Program
            {
                public static string Run() => new Data { Name = "abc".AsSpan(), Id = 1 }.ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Data { Name = abc, Id = 1 }", result);
    }

    [Fact]
    public void EqualityOnRefStructCompares()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public ref partial struct Point
            {
                public int X { get; set; }

                public int Y { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var a = new Point { X = 1, Y = 2 };
                    var b = new Point { X = 1, Y = 2 };
                    var c = new Point { X = 1, Y = 3 };
                    return $"{a.Equals(b)} {a == c} {a != c} {a.Equals(null)} {a.GetHashCode() == b.GetHashCode()}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True False True False True", result);
    }

    [Fact]
    public void DeepCollectionEqualityComparesMultiDimensionalArrays()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Data<T>
            {
                public int[,]? Numbers { get; set; }

                public string?[,,]? Names { get; set; }

                public T[,]? Items { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data<object> { Numbers = new[,] { { 1, 2 }, { 3, 4 } }, Names = new string?[,,] { { { "a", null } } }, Items = new[,] { { "x" } } };
                    var same = new Data<object> { Numbers = new[,] { { 1, 2 }, { 3, 4 } }, Names = new string?[,,] { { { "a", null } } }, Items = new object[,] { { "x" } } };
                    return $"{data.Equals(same)} {data.GetHashCode() == same.GetHashCode()} {Compare(new[,] { { 1, 2 } }, new[,] { { 1, 3 } })} {Compare(new[,] { { 1, 2 } }, new[,] { { 1 }, { 2 } })} " +
                           $"{Compare(new int[0, 2], new int[0, 2])} {Compare(new int[0, 2], new int[2, 0])} {Compare(null, new int[0, 0])} {Compare(new int[0, 0], null)} {Compare(null, null)}";
                }

                private static bool Compare(int[,]? x, int[,]? y) =>
                    new Data<int> { Numbers = x }.Equals(new Data<int> { Numbers = y });
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True False False True False False False True", result);
    }

    [Fact]
    public void CollectionOfTypeParameterIsComparedAndWrittenByElements()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Sequence<T>
                where T : class, IEnumerable<int>
            {
                public T? Value { get; set; }
            }

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class DerivedList<T>
                where T : List<int>
            {
                public T? Value { get; set; }
            }

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Map<T>
                where T : IDictionary<string, int>
            {
                public T? Value { get; set; }
            }

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Set<TBase, T>
                where TBase : ISet<int>
                where T : TBase
            {
                public T? Value { get; set; }
            }

            public static class Program
            {
                public static string Run() =>
                    Compare(new Sequence<int[]> { Value = [1, 2] }, new Sequence<int[]> { Value = [1, 2] }, new Sequence<int[]> { Value = [2, 1] }) +
                    Compare(new DerivedList<List<int>> { Value = [1, 2] }, new DerivedList<List<int>> { Value = [1, 2] }, new DerivedList<List<int>> { Value = [2, 1] }) +
                    Compare(new Map<Dictionary<string, int>> { Value = new() { ["a"] = 1, ["b"] = 2 } }, new Map<Dictionary<string, int>> { Value = new() { ["b"] = 2, ["a"] = 1 } }, new Map<Dictionary<string, int>> { Value = new() { ["a"] = 2 } }) +
                    Compare(new Set<ISet<int>, HashSet<int>> { Value = [1, 2] }, new Set<ISet<int>, HashSet<int>> { Value = [2, 1] }, new Set<ISet<int>, HashSet<int>> { Value = [3] });

                private static string Compare(object value, object same, object other) =>
                    $"{value.Equals(same)} {value.GetHashCode() == same.GetHashCode()} {value.Equals(other)} {value}\n";
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True False Sequence<int[]> { Value = [1, 2] }\n" +
            "True True False DerivedList<List<int>> { Value = [1, 2] }\n" +
            "True True False Map<Dictionary<string, int>> { Value = [[a, 1], [b, 2]] }\n" +
            "True True False Set<ISet<int>, HashSet<int>> { Value = [1, 2] }\n", result);
    }

    [Fact]
    public void TypeImplementingSeveralEnumerablesIsComparedByElements()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections;
            using System.Collections.Generic;
            using System.Linq;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Token : IEnumerable<Token>
            {
                IEnumerator<Token> IEnumerable<Token>.GetEnumerator() => Enumerable.Empty<Token>().GetEnumerator();

                IEnumerator IEnumerable.GetEnumerator() => Enumerable.Empty<Token>().GetEnumerator();
            }

            public class TokenMap : Token, IReadOnlyDictionary<string, int>
            {
                private readonly Dictionary<string, int> values = [];

                public int this[string key]
                {
                    get => values[key];
                    set => values[key] = value;
                }

                public IEnumerable<string> Keys => values.Keys;

                public IEnumerable<int> Values => values.Values;

                public int Count => values.Count;

                public bool ContainsKey(string key) => values.ContainsKey(key);

                public bool TryGetValue(string key, out int value) => values.TryGetValue(key, out value);

                public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => values.GetEnumerator();
            }

            public class NullableTokenMap<TKey>(TKey key) : Token, IReadOnlyDictionary<TKey, int>
            {
                public int this[TKey x] => 0;

                public IEnumerable<TKey> Keys => [key];

                public IEnumerable<int> Values => [1];

                public int Count => 1;

                public bool ContainsKey(TKey x) => false;

                public bool TryGetValue(TKey x, out int value)
                {
                    value = 0;
                    return false;
                }

                public IEnumerator<KeyValuePair<TKey, int>> GetEnumerator() => Enumerable.Repeat(new KeyValuePair<TKey, int>(key, 1), 1).GetEnumerator();
            }

            public class TokenSet(string value) : HashSet<string>([value]), IEnumerable<int>
            {
                IEnumerator<int> IEnumerable<int>.GetEnumerator() => Enumerable.Empty<int>().GetEnumerator();
            }

            public class Both(int value) : IEnumerable<int>, IEnumerable<string>
            {
                IEnumerator<int> IEnumerable<int>.GetEnumerator() => Enumerable.Repeat(value, 1).GetEnumerator();

                IEnumerator<string> IEnumerable<string>.GetEnumerator() => Enumerable.Empty<string>().GetEnumerator();

                IEnumerator IEnumerable.GetEnumerator() => Enumerable.Repeat(value, 1).GetEnumerator();
            }

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Data<TKey, T>
                where T : IEnumerable<int>, IEnumerable<string>
            {
                public TokenMap? Map { get; set; }

                public NullableTokenMap<TKey>? NullableMap { get; set; }

                public TokenSet? Set { get; set; }

                public Both? Both { get; set; }

                public T? Value { get; set; }
            }

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class SetData<T>
                where T : IEnumerable<int>, ISet<string>
            {
                public T? Value { get; set; }
            }

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class RepeatedData<T>
                where T : IEnumerable<int>, IEnumerable<string>, IReadOnlyCollection<int>
            {
                public T? Value { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = Create(1, 1, "a", 1, 1);
                    return $"{data.Equals(Create(1, 1, "a", 1, 1))} {data.GetHashCode() == Create(1, 1, "a", 1, 1).GetHashCode()} {data.Equals(Create(2, 1, "a", 1, 1))} {data.Equals(Create(1, 2, "a", 1, 1))} " +
                           $"{data.Equals(Create(1, 1, "b", 1, 1))} {data.Equals(Create(1, 1, "a", 2, 1))} {data.Equals(Create(1, 1, "a", 1, 2))} {data} " +
                       $"{new SetData<TokenSet> { Value = new("a") }.Equals(new SetData<TokenSet> { Value = new("a") })} {new SetData<TokenSet> { Value = new("a") }.Equals(new SetData<TokenSet> { Value = new("b") })}";
                }

                private static Data<int, Both> Create(int map, int nullableMap, string set, int both, int value) =>
                    new() { Map = new() { ["k"] = map }, NullableMap = new(nullableMap), Set = new(set), Both = new(both), Value = new(value) };
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True False False False False False Data<int, Both> { Map = [[k, 1]], NullableMap = [[1, 1]], Set = [a], Both = Test.Both, Value = Test.Both } True False", result);
    }

    [Fact]
    public void EqualityOverridesVirtualEqualsOfBaseType()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Shape : IEquatable<Shape>
            {
                public string? Color { get; set; }

                public override bool Equals(object? obj) => Equals(obj as Shape);

                public virtual bool Equals(Shape? other) =>
                    (other is not null) && (GetType() == other.GetType()) && (Color == other.Color);

                public override int GetHashCode() => HashCode.Combine(Color);
            }

            [GenerateEquality]
            public partial class Circle : Shape
            {
                public double Radius { get; set; }
            }

            public class NamedCircle : Circle
            {
                public string? Name { get; set; }
            }

            [GenerateEquality]
            public sealed partial class Ring : NamedCircle
            {
                public double Inner { get; set; }
            }

            public abstract class Node
            {
                public abstract bool Equals(Node? other);
            }

            [GenerateEquality]
            public partial class Leaf : Node
            {
                public int Id { get; set; }
            }

            public class Entity<TSelf>
            {
                public virtual bool Equals(TSelf? other) => false;
            }

            public class User : Entity<User>
            {
                public override bool Equals(User? other) => true;
            }

            [GenerateEquality]
            public partial class Member : User
            {
                public int Id { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    Shape circle = new Circle { Radius = 1 };
                    Shape ring = new Ring { Inner = 1 };
                    Node leaf = new Leaf { Id = 1 };
                    User member = new Member { Id = 1 };
                    return String.Join(
                        ", ",
                        $"{circle.Equals(new Circle { Radius = 1 })} {circle.Equals(new Circle { Radius = 2 })} {circle.Equals(null)}",
                        $"{ring.Equals(new Ring { Inner = 1 })} {ring.Equals(new Ring { Inner = 2 })} {ring.Equals(circle)}",
                        $"{EqualityComparer<Shape>.Default.Equals(ring, new Ring { Inner = 2 })} {(Circle)ring == new Ring { Inner = 2 }}",
                        $"{leaf.Equals(new Leaf { Id = 1 })} {leaf.Equals(new Leaf { Id = 2 })}",
                        $"{member.Equals(new Member { Id = 1 })} {member.Equals(new Member { Id = 2 })}");
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True False False, True False False, False False, True False, True False", result);
    }

    [Fact]
    public void EqualityOverridesEqualsOfGenericBaseType()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public partial class Outer<TKey>
            {
                [GenerateEquality]
                public abstract partial class Node<T>
                {
                    public TKey? Key { get; set; }

                    public T? Value { get; set; }
                }

                [GenerateEquality]
                public partial class Text : Node<string?>
                {
                    public int Length { get; set; }
                }

                [GenerateEquality]
                public partial class Pair<T> : Node<List<T?>>
                    where T : class
                {
                    public int Count { get; set; }
                }
            }

            [GenerateEquality]
            public sealed partial class Leaf : Outer<int>.Text
            {
                public int Depth { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    Outer<int>.Node<string?> text = new Outer<int>.Text { Key = 1, Length = 1 };
                    Outer<int>.Node<string?> leaf = new Leaf { Key = 1, Depth = 1 };
                    Outer<int>.Node<List<string?>> pair = new Outer<int>.Pair<string> { Key = 1, Count = 1 };
                    return $"{text == new Outer<int>.Text { Key = 1, Length = 1 }} {text == new Outer<int>.Text { Key = 1, Length = 2 }}, " +
                           $"{leaf == new Leaf { Key = 1, Depth = 1 }} {leaf == new Leaf { Key = 1, Depth = 2 }}, " +
                           $"{pair == new Outer<int>.Pair<string> { Key = 1, Count = 1 }} {pair == new Outer<int>.Pair<string> { Key = 1, Count = 2 }}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True False, True False, True False", result);
    }

    [Fact]
    public void EqualityOverridesEqualsOfBaseTypeTakingTypeItself()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public abstract class Entity<TSelf>
                where TSelf : Entity<TSelf>
            {
                public int Id { get; set; }

                public abstract bool Equals(TSelf? other);
            }

            [GenerateEquality]
            public partial class User : Entity<User>
            {
                public string? Name { get; set; }
            }

            [GenerateEquality]
            public sealed partial class Admin : User
            {
                public int Level { get; set; }
            }

            [GenerateEquality]
            public sealed partial class Box<T> : Entity<Box<T>>
            {
                public T? Value { get; set; }
            }

            public class Item<TSelf>
            {
                public int Id { get; set; }

                public virtual bool Equals(TSelf? other) => false;
            }

            [GenerateEquality]
            public abstract partial class Part<TSelf> : Item<TSelf>
            {
                public int Size { get; set; }
            }

            [GenerateEquality]
            public partial class Bolt : Part<Bolt>
            {
                public int Length { get; set; }
            }

            public abstract record Row<TSelf>
                where TSelf : Row<TSelf>
            {
                public abstract bool Equals(TSelf? other);
            }

            [GenerateEquality]
            public partial record Line : Row<Line>
            {
                public int Number { get; set; }
            }

            public static class Program
            {
                private static string Compare(Entity<User> value) =>
                    $"{value.Equals(new User { Id = 1 })} {value.Equals(new User { Id = 2 })} {value.Equals(new Admin { Id = 1 })} {value.Equals(new Admin { Id = 1, Level = 1 })} {value.Equals(null)}";

                public static string Run()
                {
                    Entity<Box<string>> box = new Box<string> { Value = "a" };
                    Item<Bolt> bolt = new Bolt { Length = 1 };
                    Row<Line> line = new Line { Number = 1 };
                    return $"{Compare(new User { Id = 1 })}, {Compare(new Admin { Id = 1, Level = 1 })}, " +
                           $"{EqualityComparer<User>.Default.Equals(new Admin { Level = 1 }, new Admin { Level = 2 })}, " +
                           $"{box.Equals(new Box<string> { Value = "a" })} {box.Equals(new Box<string> { Value = "b" })}, " +
                           $"{bolt.Equals(new Bolt { Length = 1 })} {bolt.Equals(new Bolt { Length = 2 })}, " +
                           $"{line.Equals(new Line { Number = 1 })} {line.Equals(new Line { Number = 2 })}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True False False False False, False False False True False, False, True False, True False, True False", result);
    }

    [Fact]
    public void EqualityHidesEqualsOfBaseTypeThatCannotBeOverridden()
    {
        // Arrange
        const string source =
            """
            #pragma warning disable BTCC0204
            using BunnyTail.CommonCode;

            namespace Test;

            public class Entity<TSelf>
            {
                public bool Equals(TSelf? other) => false;
            }

            [GenerateEquality]
            public partial class User : Entity<User>
            {
                public int Id { get; set; }
            }

            [GenerateEquality]
            public sealed partial class Admin : User
            {
                public int Level { get; set; }
            }

            public class Item<TSelf>
            {
                public virtual bool Equals(TSelf? other) => false;
            }

            public class ClosedItem<TSelf> : Item<TSelf>
            {
                public sealed override bool Equals(TSelf? other) => false;
            }

            [GenerateEquality]
            public sealed partial class Bolt : ClosedItem<Bolt>
            {
                public int Length { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    User admin = new Admin { Level = 1 };
                    return $"{new User { Id = 1 }.Equals(new User { Id = 1 })} {((Entity<User>)new User { Id = 1 }).Equals(new User { Id = 1 })} " +
                           $"{admin.Equals(new Admin { Level = 1 })} {admin.Equals(new Admin { Level = 2 })} {new Bolt { Length = 1 }.Equals(new Bolt { Length = 1 })}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True False True False True", result);
    }

    [Fact]
    public void EqualityOverridesEqualsOfBaseTypeInReferencedAssembly()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class RankedAccount : EqualityMemberAccount
            {
                public int Rank { get; init; }
            }

            public static class Program
            {
                public static string Run()
                {
                    EqualityBaseAccount account = new RankedAccount { Rank = 1 };
                    EqualityMemberAccount memberAccount = new RankedAccount { Rank = 1 };
                    return $"{account == new RankedAccount { Rank = 1 }} {account == new RankedAccount { Rank = 2 }}, " +
                           $"{memberAccount == new RankedAccount { Rank = 1 }} {memberAccount == new RankedAccount { Rank = 2 }}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True False, True False", result);
    }

    [Fact]
    public void EqualityOfDerivedRecordCompares()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial record Shape(string? Color);

            [GenerateEquality]
            public partial record Circle(string? Color, double Radius) : Shape(Color);

            public static class Program
            {
                public static string Run()
                {
                    Shape circle = new Circle("red", 1);
                    return $"{circle == new Circle("red", 1)} {circle == new Circle("red", 2)} {circle == new Shape("red")}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True False False", result);
    }

    [Fact]
    public void EqualityWithUnresolvedBaseTypeIsGenerated()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class Circle : Shape
            {
                public double Radius { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<EqualityGenerator>(source);

        // Assert
        Assert.Equal(["CS0246"], result.Problems.Select(static x => x.Id));
        Assert.Single(result.GeneratedSources);
    }

    [Fact]
    public void EqualityKeepsEqualsWrittenByHand()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class Shape
            {
                public string? Color { get; set; }
            }

            public class Circle : Shape
            {
                public double Radius { get; set; }

                public override bool Equals(Shape? other) =>
                    (other is Circle circle) && base.Equals(circle) && (Radius == circle.Radius);
            }

            [GenerateEquality]
            public partial class Square : Shape
            {
                public double Side { get; set; }

                public override bool Equals(Shape? other) => (other is Square square) && (Side == square.Side);
            }

            public class Polygon : Shape
            {
                public sealed override bool Equals(Shape? other) => Equals((object?)other);
            }

            [GenerateEquality]
            public partial class Triangle : Polygon
            {
                public double Height { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    Shape circle = new Circle { Radius = 1 };
                    Shape square = new Square { Color = "red", Side = 1 };
                    Shape triangle = new Triangle { Height = 1 };
                    return $"{circle == new Circle { Radius = 1 }} {circle == new Circle { Radius = 2 }} {circle.Equals((object)new Circle { Radius = 2 })}, " +
                           $"{square == new Square { Color = "blue", Side = 1 }} {square == new Square { Color = "red", Side = 2 }}, " +
                           $"{triangle == new Triangle { Height = 1 }} {triangle == new Triangle { Height = 2 }}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True False False, True False, True False", result);
    }

    [Fact]
    public void EqualityIgnoresOtherEqualsOfBaseType()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class StaticBase
            {
                public static bool Equals(StaticBase? other) => other is null;
            }

            public class GenericBase
            {
                public virtual bool Equals<T>(GenericBase? other) => other is null;
            }

            public class ProtectedBase
            {
                protected virtual bool Equals(ProtectedBase? other) => other is null;
            }

            public class ReferenceBase
            {
                public virtual bool Equals(in ReferenceBase? other) => other is null;
            }

            public class PairBase
            {
                public virtual bool Equals(PairBase? other, bool strict) => strict;
            }

            [GenerateEquality]
            public partial class StaticData : StaticBase
            {
                public int Id { get; set; }
            }

            [GenerateEquality]
            public partial class GenericData : GenericBase
            {
                public int Id { get; set; }
            }

            [GenerateEquality]
            public partial class ProtectedData : ProtectedBase
            {
                public int Id { get; set; }
            }

            [GenerateEquality]
            public partial class ReferenceData : ReferenceBase
            {
                public int Id { get; set; }
            }

            [GenerateEquality]
            public partial class PairData : PairBase
            {
                public int Id { get; set; }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Empty(problems);
    }

    [Fact]
    public void DeepCollectionEqualityOfValueTypeCollectionCompares()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections;
            using System.Collections.Generic;
            using System.Collections.Immutable;

            using BunnyTail.CommonCode;

            namespace Test;

            public readonly struct Map : IReadOnlyDictionary<string, int>
            {
                private readonly Dictionary<string, int> values;

                public Map(Dictionary<string, int> values) => this.values = values;

                public int Count => values.Count;

                public IEnumerable<string> Keys => values.Keys;

                public IEnumerable<int> Values => values.Values;

                public int this[string key] => values[key];

                public bool ContainsKey(string key) => values.ContainsKey(key);

                public bool TryGetValue(string key, out int value) => values.TryGetValue(key, out value);

                public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => values.GetEnumerator();

                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            }

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Data
            {
                public ImmutableArray<int> Items { get; set; }

                public ArraySegment<string> Segment { get; set; }

                public Map Map { get; set; }
            }

            public static class Program
            {
                private static Data Create(int item, string text, int value) => new()
                {
                    Items = [1, item],
                    Segment = new(["a", text]),
                    Map = new(new() { ["x"] = 1, ["y"] = value })
                };

                public static string Run()
                {
                    var data = Create(2, "b", 3);
                    var same = Create(2, "b", 3);
                    return $"{data.Equals(same)} {data.GetHashCode() == same.GetHashCode()} {data.Equals(Create(0, "b", 3))} {data.Equals(Create(2, "c", 3))} {data.Equals(Create(2, "b", 0))} {data}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True False False False Data { Items = [1, 2], Segment = [a, b], Map = [[x, 1], [y, 3]] }", result);
    }

    [Fact]
    public void UnassignedValueTypeCollectionIsTreatedAsNull()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Immutable;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Items
            {
                public ImmutableArray<int> Values { get; set; }
            }

            [GenerateToString]
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Segment
            {
                public ArraySegment<string?> Values { get; set; }
            }

            public static class Program
            {
                private static string Compare<T>(T data, T same, T empty)
                    where T : IEquatable<T> =>
                    $"{data.Equals(same)} {data.GetHashCode() == same.GetHashCode()} {data.Equals(empty)} {empty.Equals(data)} {data} {empty}";

                public static string Run() =>
                    Compare(new Items(), new Items(), new Items { Values = [] }) + " / " +
                    Compare(new Segment(), new Segment(), new Segment { Values = new([]) });
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True False False Items { Values = null } Items { Values = [] } / True True False False Segment { Values = null } Segment { Values = [] }", result);
    }

    [Theory]
    [InlineData("Literal", "Data { Items = null, Segment = null }")]
    [InlineData("Empty", "Data { Items = , Segment =  }")]
    public void UnassignedValueTypeCollectionIsWrittenAsNull(string option, string expected)
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Immutable;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                public ImmutableArray<int> Items { get; set; }

                public ArraySegment<int> Segment { get; set; }
            }

            public static class Program
            {
                public static string Run() => new Data().ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOption("CommonCodeGeneratorToStringNull", option, source);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void SegmentOfCovariantArrayCompares()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Data
            {
                public ArraySegment<object> Segment { get; set; }
            }

            public static class Program
            {
                private static Data Create(params string[] values) => new() { Segment = new(values, 1, 2) };

                public static string Run()
                {
                    var data = Create("a", "b", "c", "d");
                    var same = Create("x", "b", "c");
                    return $"{data.Equals(same)} {data.GetHashCode() == same.GetHashCode()} {data.Equals(Create("a", "b", "x"))}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True False", result);
    }

    [Fact]
    public void MapKeyThatCanBeNullCompilesWithoutWarning()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections;
            using System.Collections.Generic;
            using System.Linq;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Base;

            public sealed class Pairs<TKey, TValue>(params KeyValuePair<TKey, TValue>[] items) : IReadOnlyDictionary<TKey, TValue>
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

            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Data
            {
                public IReadOnlyDictionary<string?, int>? Text { get; set; }

                public IReadOnlyDictionary<int?, string?>? Number { get; set; }
            }

            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Keys<TAny, TNotNull, TStruct, TClass, TNullableClass, TBase, TNullableBase, TInterface, TOther>
                where TNotNull : notnull
                where TStruct : struct
                where TClass : class
                where TNullableClass : class?
                where TBase : Base
                where TNullableBase : Base?
                where TInterface : IComparable
                where TOther : TClass
            {
                public IReadOnlyDictionary<TAny, int>? Any { get; set; }

                public Dictionary<TNotNull, TNotNull?>? NotNull { get; set; }

                public Dictionary<TStruct, TStruct?>? Struct { get; set; }

                public Dictionary<TClass, TClass?>? Class { get; set; }

                public IReadOnlyDictionary<TNullableClass, int>? NullableClass { get; set; }

                public Dictionary<TBase, TBase?>? Base { get; set; }

                public IReadOnlyDictionary<TNullableBase, int>? NullableBase { get; set; }

                public Dictionary<TInterface, TInterface?>? Interface { get; set; }

                public Dictionary<TOther, TOther?>? Other { get; set; }
            }

            #nullable disable
            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Oblivious<TAny, TClass>
                where TClass : class
            {
                public Dictionary<string, string> Text { get; set; }

                public IDictionary<TAny, TAny> Any { get; set; }

                public IDictionary<TClass, TClass> Class { get; set; }
            }
            #nullable restore

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Text = new Pairs<string?, int>(new(null, 1), new("a", 2)), Number = new Pairs<int?, string?>(new(null, "x"), new(1, null)) };
                    var same = new Data { Text = new Pairs<string?, int>(new("a", 2), new(null, 1)), Number = new Pairs<int?, string?>(new(1, null), new(null, "x")) };
                    var text = new Data { Text = new Pairs<string?, int>(new("a", 2), new("", 1)), Number = same.Number };
                    var number = new Data { Text = same.Text, Number = new Pairs<int?, string?>(new(1, null), new(0, "x")) };
                    return $"{data.Equals(same)} {data.GetHashCode() == same.GetHashCode()} {data.Equals(text)} {data.Equals(number)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True False False", result);
    }

    [Fact]
    public void MapKeyOfCircularConstraintIsLeftToCompiler()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Data<TFirst, TSecond>
                where TFirst : TSecond
                where TSecond : TFirst
            {
                public IDictionary<TFirst, int>? Map { get; set; }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Contains("CS0454", problems);
        Assert.DoesNotContain("CS8785", problems);
    }

    [Fact]
    public void CompareToOnRefStructCompares()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateCompareTo]
            public ref partial struct Version
            {
                [CompareKey(Order = 1)]
                public int Major { get; set; }

                [CompareKey(Order = 2)]
                public int Minor { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var a = new Version { Major = 1, Minor = 2 };
                    var b = new Version { Major = 1, Minor = 3 };
                    return $"{a.CompareTo(b)} {a < b} {a >= b}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("-1 True False", result);
    }

    // ------------------------------------------------------------
    // Pointer
    // ------------------------------------------------------------

    [Fact]
    public void DeepCloneCopiesPointers()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base<T>
            {
                private T? hidden;

                public T? Hidden => hidden;

                public T? Inherited { get; set; }

                public void Fill(T value) => hidden = value;
            }

            [GenerateDeepClone]
            public unsafe partial class Data : Base<int*[]>, IDeepCloneable<Data>
            {
                private readonly int*[] values;

                public readonly delegate* unmanaged[Cdecl, SuppressGCTransition]<int, int> Function;

                public int* Field;

                public int*[]? ArrayField;

                public int Count;

                public Data()
                    : this(null, null)
                {
                }

                public Data(int* value, delegate* unmanaged[Cdecl, SuppressGCTransition]<int, int> function)
                {
                    values = new int*[] { value };
                    Function = function;
                    ReadOnly = value;
                    Restricted = value;
                }

                public int*[] Values => values;

                public int* ReadOnly { get; }

                public int* Restricted { get; private set; }

                public required int* Needed { get; init; }

                public delegate*<void> Settable { get; set; }

                public List<int*[]>? List { get; set; }

                public List<int*[]> Items { get; } = [];

                [ShallowClone]
                public int*[]? Shared { get; set; }

                [IgnoreClone]
                public int* Skipped { get; set; }
            }

            public static unsafe class Program
            {
                public static string Run()
                {
                    var data = new Data((int*)1, (delegate* unmanaged[Cdecl, SuppressGCTransition]<int, int>)2)
                    {
                        Field = (int*)3,
                        ArrayField = new int*[] { (int*)4 },
                        Needed = (int*)5,
                        Settable = (delegate*<void>)6,
                        List = [new int*[] { (int*)7 }],
                        Shared = new int*[] { (int*)8 },
                        Skipped = (int*)9,
                        Inherited = new int*[] { (int*)10 },
                        Count = 13
                    };
                    data.Items.Add(new int*[] { (int*)11 });
                    data.Fill(new int*[] { (int*)12 });

                    var clone = data.DeepClone();
                    data.Values[0] = null;
                    data.ArrayField[0] = null;
                    data.Inherited[0] = null;
                    data.Hidden![0] = null;
                    data.List.Clear();
                    data.Items.Clear();
                    return $"{(nint)clone.Values[0]} {(nint)clone.ReadOnly} {(nint)clone.Restricted} {(nint)clone.Function} {(nint)clone.Field} {(nint)clone.ArrayField![0]} " +
                           $"{(nint)clone.Needed} {(nint)clone.Settable} {(nint)clone.List![0][0]} {ReferenceEquals(clone.Shared, data.Shared)} {(nint)clone.Skipped} " +
                           $"{(nint)clone.Inherited![0]} {(nint)clone.Items[0][0]} {(nint)clone.Hidden![0]} {clone.Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithUnsafe(source);

        // Assert
        Assert.Equal("1 1 1 2 3 4 5 6 7 True 0 10 11 12 13", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DeepCloneClonesClassImplementingIDeepCloneableExplicitly(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            #nullable enable
            using BunnyTail.CommonCode;

            namespace Library;

            public class Part : IDeepCloneable<Part>
            {
                public int Count { get; set; }

                Part IDeepCloneable<Part>.DeepClone() => new() { Count = Count + 1 };
            }
            """;
        const string source =
            """
            #nullable enable
            using BunnyTail.CommonCode;

            using Library;

            namespace Test;

            public class Bag : IDeepCloneable<Bag>
            {
                public int Count { get; set; }

                Bag IDeepCloneable<Bag>.DeepClone() => new() { Count = Count + 1 };
            }

            public class SmallBag : Bag, IDeepCloneable<SmallBag>
            {
                SmallBag IDeepCloneable<SmallBag>.DeepClone() => new() { Count = Count + 2 };
            }

            public class OpenBag : IDeepCloneable<OpenBag>
            {
                public int Count { get; set; }

                public OpenBag DeepClone() => new() { Count = Count + 1 };

                OpenBag IDeepCloneable<OpenBag>.DeepClone() => new() { Count = Count + 2 };
            }

            [GenerateDeepClone]
            public partial class NewData<T> : IDeepCloneable<NewData<T>>
                where T : Bag, IDeepCloneable<T>
            {
                private Bag? stored;

                public Bag? Stored => stored;

                public required Bag Required { get; init; }

                public Bag Fixed { get; } = new();

                public Bag? Missing { get; set; }

                public SmallBag? Small { get; set; }

                public OpenBag? Open { get; set; }

                public Part? Part { get; set; }

                public T? Value { get; set; }

                [ShallowClone]
                public Bag? Shared { get; set; }

                public void Store(Bag value) => stored = value;
            }

            [GenerateDeepClone]
            public partial class CopiedData(Bag value) : IDeepCloneable<CopiedData>
            {
                public Bag Value => value;
            }

            [GenerateDeepClone]
            public partial record RecordData(Bag Value) : IDeepCloneable<RecordData>;

            [GenerateDeepClone]
            public partial struct StructData : IDeepCloneable<StructData>
            {
                public Bag? Value { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new NewData<SmallBag> { Required = new Bag(), Small = new SmallBag(), Open = new OpenBag(), Part = new Part(), Value = new SmallBag(), Shared = new Bag() };
                    data.Store(new Bag());
                    var x = data.DeepClone();
                    return $"{x.Stored!.Count} {x.Required.Count} {x.Fixed.Count} {x.Missing is null} {x.Small!.Count} {x.Open!.Count} {x.Part!.Count} {x.Value!.Count} {x.Shared!.Count} " +
                           $"{new CopiedData(new Bag()).DeepClone().Value.Count} {new RecordData(new Bag()).DeepClone().Value.Count} {new StructData { Value = new Bag() }.DeepClone().Value!.Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("1 1 1 True 2 2 1 2 0 1 1 1", result);
    }

    [Fact]
    public void DeepCloneClonesStructImplementingIDeepCloneable()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial struct Bag : IDeepCloneable<Bag>
            {
                public List<int>? Items { get; set; }
            }

            public struct ExplicitBag : IDeepCloneable<ExplicitBag>
            {
                public List<int>? Items;

                ExplicitBag IDeepCloneable<ExplicitBag>.DeepClone() => new() { Items = Items is null ? null : [.. Items] };
            }

            [GenerateDeepClone]
            public partial class NewData<T> : IDeepCloneable<NewData<T>>
                where T : struct, IDeepCloneable<T>
            {
                public required T Required { get; init; }

                public T Initial { get; init; }

                public T Value { get; set; }

                public T? Optional { get; set; }

                public T? Missing { get; set; }

                [ShallowClone]
                public T Shared { get; set; }

                [IgnoreClone]
                public T Ignored { get; set; }
            }

            [GenerateDeepClone]
            public partial class CopiedData(Bag captured, ExplicitBag? explicitValue) : IDeepCloneable<CopiedData>
            {
                private readonly Bag value = captured;

                public Bag Captured => captured;

                public Bag Value => value;

                public ExplicitBag Explicit { get; set; } = explicitValue!.Value;

                public ExplicitBag? Optional => explicitValue;
            }

            [GenerateDeepClone]
            public partial record RecordData(Bag Value, Bag? Optional) : IDeepCloneable<RecordData>;

            [GenerateDeepClone]
            public readonly partial struct StructData(Bag value) : IDeepCloneable<StructData>
            {
                private readonly Bag stored = value;

                public Bag Initial { get; init; }

                public Bag Value => stored;
            }

            public static class Program
            {
                public static string Run()
                {
                    List<int> items = [1];
                    var bag = new Bag { Items = items };
                    var explicitBag = new ExplicitBag { Items = items };
                    string Format(params List<int>?[] values) =>
                        String.Join(",", Array.ConvertAll(values, x => x is null ? "null" : ReferenceEquals(x, items) ? "shared" : x.Count.ToString()));

                    var x = new NewData<Bag> { Required = bag, Initial = bag, Value = bag, Optional = bag, Shared = bag, Ignored = bag }.DeepClone();
                    var y = new CopiedData(bag, explicitBag).DeepClone();
                    var z = new RecordData(bag, bag).DeepClone();
                    var w = new StructData(bag) { Initial = bag }.DeepClone();
                    return Format(x.Required.Items, x.Initial.Items, x.Value.Items, x.Optional!.Value.Items, x.Missing?.Items, x.Shared.Items, x.Ignored.Items) + " " +
                           Format(y.Captured.Items, y.Value.Items, y.Explicit.Items, y.Optional!.Value.Items) + " " +
                           Format(z.Value.Items, z.Optional!.Value.Items) + " " +
                           Format(w.Value.Items, w.Initial.Items);
                }
            }
            """;

        // Act & Assert
        Assert.Equal("1,1,1,1,null,shared,null 1,1,1,1 1,1 1,1", GeneratorTestHelper.Execute(source));
    }

    [Fact]
    public void DeepCloneClonesStructWithoutRunningSetters()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial struct Bag : IDeepCloneable<Bag>
            {
                public List<int>? Items { get; set; }
            }

            [GenerateDeepClone]
            public partial struct Money : IDeepCloneable<Money>
            {
                public int Amount { get; set; }

                [IgnoreClone]
                public int Cache { get; set; }

                public static explicit operator Money(int value) => new() { Amount = value };

                public static explicit operator int(Money value) => value.Amount;
            }

            [GenerateDeepClone]
            public partial struct Link : IDeepCloneable<Link>
            {
                public NewData? Target { get; set; }
            }

            [GenerateDeepClone]
            public partial class NewData : IDeepCloneable<NewData>
            {
                private Bag bag;

                private Bag? optional;

                private Money price;

                private int fee;

                private Money discount;

                private List<int>? items;

                public static int Hits { get; set; }

                public required Money Fee
                {
                    get => (Money)fee;
                    set
                    {
                        fee = value.Amount;
                        Hits++;
                    }
                }

                public Money Charge
                {
                    get => (Money)fee;
                    set
                    {
                        fee = value.Amount;
                        Hits++;
                    }
                }

                public int Discount
                {
                    get => (int)discount;
                    set
                    {
                        discount = new Money { Amount = value, Cache = 1 };
                        Hits++;
                    }
                }

                public int DiscountCache => discount.Cache;

                #pragma warning disable BTCC0304
                internal Link Link
                {
                    get;
                    set
                    {
                        field = value;
                        Hits++;
                    }
                }
                #pragma warning restore BTCC0304

                public Bag Bag
                {
                    get => bag;
                    set
                    {
                        bag = value;
                        Hits++;
                    }
                }

                public Bag Optional
                {
                    get => optional ?? default;
                    set
                    {
                        optional = value;
                        Hits++;
                    }
                }

                public Money Price => price;

                public Money Tax { get; set; }

                public List<int>? Items
                {
                    get => items;
                    set
                    {
                        items = value;
                        price = new Money { Amount = 1 };
                        Tax = default;
                    }
                }

                public void SetPrice(int value) => price = new Money { Amount = value };
            }

            [GenerateDeepClone]
            public partial record RecordData : IDeepCloneable<RecordData>
            {
                private Bag bag;

                private Money price;

                private List<int>? items;

                public static int Hits { get; set; }

                public Money Price
                {
                    get => price;
                    set
                    {
                        price = value;
                        Hits++;
                    }
                }

                public Bag Bag
                {
                    get => bag;
                    set
                    {
                        bag = value;
                        Hits++;
                    }
                }

                public Money Tax { get; set; }

                public List<int>? Items
                {
                    get => items;
                    set
                    {
                        items = value;
                        price = default;
                        Tax = default;
                    }
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var bag = new Bag { Items = [1] };
                    var x = new NewData { Bag = bag, Optional = bag, Items = [1], Fee = default, Charge = (Money)4, Discount = 3, Tax = new Money { Amount = 6 } };
                    x.SetPrice(5);
                    x.Link = new Link { Target = x };
                    var y = new RecordData { Bag = bag, Items = [1], Price = new Money { Amount = 8, Cache = 1 }, Tax = new Money { Amount = 7 } };
                    NewData.Hits = 0;
                    RecordData.Hits = 0;
                    var a = x.DeepClone();
                    var b = y.DeepClone();
                    bag.Items!.Add(2);
                    return $"{NewData.Hits} {a.Bag.Items!.Count} {a.Optional.Items!.Count} {a.Price.Amount} {a.Tax.Amount} {a.Charge.Amount} {a.Discount} {a.DiscountCache} {ReferenceEquals(a.Link.Target, x)} " +
                           $"{RecordData.Hits} {b.Bag.Items!.Count} {b.Price.Amount} {b.Price.Cache} {b.Tax.Amount}";
                }
            }
            """;

        // Act & Assert
        Assert.Equal("1 1 1 5 6 4 3 0 True 0 1 8 0 7", GeneratorTestHelper.Execute(source));
    }

    [Fact]
    public void DeepCloneCopiesElementsOfBaseType()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;
            using System.ComponentModel;
            using System.Linq;

            using BunnyTail.CommonCode;

            namespace Test;

            public abstract class NamedList<T> : List<T>
            {
                public string? Name { get; set; }
            }

            [GenerateDeepClone]
            public partial class ListData : NamedList<string?>, IDeepCloneable<ListData>
            {
                public ListData()
                {
                    AddRange(new string?[9]);
                }

                public new void Clear() => throw new InvalidOperationException();
            }

            [GenerateDeepClone]
            public partial class DerivedData : ListData, IDeepCloneable<DerivedData>
            {
                public int Id { get; set; }
            }

            [GenerateDeepClone]
            public partial class SetterData : List<int>, IDeepCloneable<SetterData>
            {
                private List<int>? source;

                public List<int>? Source
                {
                    get => source;
                    set
                    {
                        source = value;
                        AddRange(value!);
                    }
                }
            }

            [GenerateDeepClone]
            public partial class DictionaryData<TValue> : Dictionary<string, TValue?>, IDeepCloneable<DictionaryData<TValue>>
                where TValue : class;

            [GenerateDeepClone]
            public partial class SetData : HashSet<string>, IDeepCloneable<SetData>
            {
                public SetData()
                    : base(StringComparer.OrdinalIgnoreCase)
                {
                }
            }

            [GenerateDeepClone]
            public partial class LinkedData : LinkedList<int>, IDeepCloneable<LinkedData>;

            [GenerateDeepClone]
            public partial class KeyedData : KeyedCollection<string, string>, IDeepCloneable<KeyedData>
            {
                protected override string GetKeyForItem(string item) => item[..1];
            }

            [GenerateDeepClone]
            public partial class BindingData : BindingList<int>, IDeepCloneable<BindingData>
            {
                public int Total { get; set; }

                protected override void InsertItem(int index, int item)
                {
                    base.InsertItem(index, item);
                    Total += item;
                }
            }

            public static class Program
            {
                private static string Format(IEnumerable values) =>
                    "[" + String.Join(",", values.Cast<object?>().Select(static x => x ?? "null")) + "]";

                public static string Run()
                {
                    var list = new ListData { Name = "a" };
                    list.RemoveRange(0, list.Count);
                    list.AddRange(["x", null]);
                    list.TrimExcess();
                    var listClone = list.DeepClone();
                    listClone[0] = "y";
                    ListData derived = new DerivedData { Id = 1 };
                    var binding = new BindingData { 1, 2 };
                    binding.Total = 5;
                    return $"{listClone.Name} {Format(list)} {Format(listClone)} {derived.DeepClone().Count} {((DerivedData)derived.DeepClone()).Id} {Format(new SetterData { Source = [1] }.DeepClone())} " +
                           $"{Format(new DictionaryData<string> { ["a"] = null, ["b"] = "c" }.DeepClone())} {new SetData { "a" }.DeepClone().Contains("A")} {Format(new LinkedData().DeepClone())} " +
                           $"{new KeyedData { "abc" }.DeepClone()["a"]} {Format(binding.DeepClone())} {binding.DeepClone().Total}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("a [x,null] [y,null] 9 1 [1] [[a, ],[b, c]] True [] abc [1,2] 5", result);
    }

    [Fact]
    public void DeepCloneCopiesElementsOfCollectionWithoutRunningOverrides()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Item
            {
                public object? Owner { get; set; }
            }

            [GenerateDeepClone]
            public partial class OwnerData : Collection<Item>, IDeepCloneable<OwnerData>
            {
                protected override void InsertItem(int index, Item item)
                {
                    item.Owner = this;
                    base.InsertItem(index, item);
                }
            }

            [GenerateDeepClone]
            public partial class ObservableData : ObservableCollection<int>, IDeepCloneable<ObservableData>
            {
                public static int Changes { get; set; }

                public ObservableData()
                {
                    Add(0);
                    CollectionChanged += static (_, _) => Changes++;
                }
            }

            [GenerateDeepClone]
            public partial class HidingData : Collection<int>, IDeepCloneable<HidingData>
            {
                public new List<string> Items { get; set; } = [];
            }

            [GenerateDeepClone]
            public partial class SharingData : Collection<int>, IDeepCloneable<SharingData>
            {
                private static readonly List<int> Shared = [7];

                public SharingData()
                    : base(Shared)
                {
                }
            }

            [GenerateDeepClone]
            public partial class FixedData : Collection<int>, IDeepCloneable<FixedData>
            {
                public FixedData()
                    : base(new int[2])
                {
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    var owner = new OwnerData { new Item() };
                    var ownerClone = owner.DeepClone();
                    var observable = new ObservableData { 1 };
                    ObservableData.Changes = 0;
                    var observableClone = observable.DeepClone();
                    var hiding = new HidingData { 1, 2 };
                    hiding.Items.Add("a");
                    var hidingClone = hiding.DeepClone();
                    var sharing = new SharingData();
                    var sharingClone = sharing.DeepClone();
                    return $"{ReferenceEquals(owner[0], ownerClone[0])} {ReferenceEquals(owner[0].Owner, owner)} {String.Join(",", observableClone)} {ObservableData.Changes} " +
                           $"{String.Join(",", hidingClone)} {hidingClone.Items.Count} {String.Join(",", sharing)} {String.Join(",", sharingClone)} {new FixedData().DeepClone().Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("True True 0,1 0 1,2 1 7 7 2", result);
    }

    [Fact]
    public void DeepCloneCopiesElementsOfBaseTypeWithTypeOfOtherGenerator()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Bases
            {
                using Other;

                public class HandleSet : HashSet<Handle>;
            }

            namespace Test
            {
                [GenerateDeepClone]
                public partial class Data : Bases.HandleSet, IDeepCloneable<Data>;

                public static class Program
                {
                    public static string Run() => $"{new Data { new Other.Handle() }.DeepClone().Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator("namespace Other; public struct Handle;", source);

        // Assert
        Assert.Equal("1", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.OtherFrameworkProject)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void DeepCloneCopiesElementsOnceWhenBaseTypeOfLibraryDoesNotHoldThem(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            using System.Collections;
            using System.Collections.Generic;

            namespace Library;

            public abstract class CollectionBase<T> : ICollection<T>
            {
                public abstract int Count { get; }

                public bool IsReadOnly => false;

                public abstract void Add(T item);

                public abstract void Clear();

                public bool Contains(T item) => false;

                public void CopyTo(T[] array, int arrayIndex)
                {
                }

                public bool Remove(T item) => false;

                public abstract IEnumerator<T> GetEnumerator();

                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            }
            """;
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : Library.CollectionBase<int>, IDeepCloneable<Data>
            {
                public static int Changes { get; set; }

                public List<int> List { get; } = [];

                public override int Count => List.Count;

                public override void Add(int item)
                {
                    List.Add(item);
                    Changes++;
                }

                public override void Clear() => List.Clear();

                public override IEnumerator<int> GetEnumerator() => List.GetEnumerator();
            }

            public static class Program
            {
                public static string Run()
                {
                    var clone = new Data { 1, 2 }.DeepClone();
                    return $"{clone.Count} {Data.Changes}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form);

        // Assert
        Assert.Equal("2 2", result);
    }

    [Fact]
    public void DeepCloneCopiesPointersOfBaseType()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public unsafe partial class Data : List<int*[]>, IDeepCloneable<Data>;

            public static class Program
            {
                public static unsafe string Run() => $"{new Data { new int*[1] }.DeepClone().Count}";
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithUnsafe(source);

        // Assert
        Assert.Equal("1", result);
    }

    [Fact]
    public void DeepCloneCopiesNonPublicPointersOfGenericBase()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public unsafe class Buffer<T>
            {
                private int* pointer;

                private int*[]? array;

                public int* Pointer => pointer;

                public int*[]? Array => array;

                public void Fill()
                {
                    pointer = (int*)1;
                    array = new int*[] { (int*)2 };
                }
            }

            public class Counter<T>
            {
                private int count;

                public int Count => count;

                public void Fill() => count = 3;
            }

            [GenerateDeepClone]
            public partial class BufferData : Buffer<string>, IDeepCloneable<BufferData>
            {
                public int Id { get; set; }
            }

            [GenerateDeepClone]
            public unsafe partial class CounterData : Counter<int*[]>, IDeepCloneable<CounterData>
            {
            }

            public static unsafe class Program
            {
                public static string Run()
                {
                    var buffer = new BufferData { Id = 4 };
                    buffer.Fill();
                    var bufferClone = buffer.DeepClone();
                    buffer.Array![0] = null;

                    var counter = new CounterData();
                    counter.Fill();
                    return $"{(nint)bufferClone.Pointer} {(nint)bufferClone.Array![0]} {bufferClone.Id} {counter.DeepClone().Count}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithUnsafe(source);

        // Assert
        Assert.Equal("1 2 4 3", result);
    }

    [Fact]
    public void DeepCloneOfStructAndRecordResetsIgnoredPointersAndHandlers()
    {
        // Arrange
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public unsafe partial struct DataStruct : IDeepCloneable<DataStruct>
            {
                [IgnoreClone]
                public int* Ignored;

                public int* Pointer;

                public int*[]? Array { get; set; }

                public event Action<int*[]>? Changed;

                public readonly bool HasHandler => Changed is not null;
            }

            [GenerateDeepClone]
            public unsafe partial record DataRecord : IDeepCloneable<DataRecord>
            {
                public int*[]? Array { get; set; }

                public event Action<int*[]>? Changed;

                public bool HasHandler => Changed is not null;
            }

            public static unsafe class Program
            {
                public static string Run()
                {
                    var value = new DataStruct { Ignored = (int*)1, Pointer = (int*)2, Array = new int*[] { (int*)3 } };
                    value.Changed += static _ => { };
                    var valueClone = value.DeepClone();
                    value.Array[0] = null;

                    var record = new DataRecord { Array = new int*[] { (int*)4 } };
                    record.Changed += static _ => { };
                    var recordClone = record.DeepClone();
                    record.Array[0] = null;
                    return $"{(nint)valueClone.Ignored} {(nint)valueClone.Pointer} {(nint)valueClone.Array![0]} {value.HasHandler} {valueClone.HasHandler} " +
                           $"{(nint)recordClone.Array![0]} {record.HasHandler} {recordClone.HasHandler}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithUnsafe(source);

        // Assert
        Assert.Equal("0 2 3 True False 4 True False", result);
    }

    [Fact]
    public void EqualityComparesTypesContainingPointers()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class Base<T>
            {
                public T? Value { get; set; }
            }

            [GenerateEquality]
            public unsafe partial class Data : Base<int*[]>
            {
                public int*[]? Array { get; set; }

                [IgnoreEquality]
                public int* Ignored { get; set; }

                public int Id { get; set; }
            }

            [GenerateEquality(DeepCollectionEquality = true)]
            public unsafe partial class DeepData
            {
                public List<int*[]>? List { get; set; }

                public Dictionary<int, int*[]>? Map { get; set; }

                public int*[][]? Arrays { get; set; }
            }

            public static unsafe class Program
            {
                public static string Run()
                {
                    var first = new int*[] { (int*)1 };
                    var second = new int*[] { (int*)1 };
                    Base<int*[]> data = new Data { Value = first, Array = first, Ignored = (int*)1, Id = 1 };
                    var deep = new DeepData { List = [first], Map = new() { [1] = first }, Arrays = new[] { first } };
                    return $"{data.Equals(new Data { Value = first, Array = first, Id = 1 })} {data.Equals(new Data { Value = first, Array = second, Id = 1 })} " +
                           $"{data.Equals(new Data { Value = first, Array = first })} {data.GetHashCode() == new Data { Value = first, Array = first, Id = 1 }.GetHashCode()} " +
                           $"{deep.Equals(new DeepData { List = [first], Map = new() { [1] = first }, Arrays = new[] { first } })} " +
                           $"{deep.Equals(new DeepData { List = [first], Map = new() { [1] = first }, Arrays = new[] { second } })}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithUnsafe(source);

        // Assert
        Assert.Equal("True False False True True False", result);
    }

    [Fact]
    public void ToStringWritesTypeNameOfPointerArray()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public unsafe partial class Data
            {
                public int*[]? Array { get; set; }

                public List<int*[]>? List { get; set; }

                public int*[][]? Arrays { get; set; }

                public int*[]? Empty { get; set; }

                [IgnoreToString]
                public int* Ignored { get; set; }
            }

            public static unsafe class Program
            {
                public static string Run() => new Data { Array = new int*[1], List = [new int*[2]], Arrays = new[] { new int*[3] } }.ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithUnsafe(source);

        // Assert
        Assert.Equal("Data { Array = System.Int32*[], List = [System.Int32*[]], Arrays = [System.Int32*[]], Empty = null }", result);
    }

    [Theory]
    [InlineData("Expand", "List = [1, null, a], Array = [b, 2], Immutable = [3], Short = [4]")]
    [InlineData("Raw", "List = System.Collections.Generic.List`1[System.Object], Array = System.Object[], Immutable = System.Collections.Immutable.ImmutableArray`1[System.Object], Short = System")]
    public void ToStringWritesDynamicValue(string collection, string expected)
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;
            using System.Collections.Immutable;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                public dynamic? Value { get; set; }

                public dynamic Required { get; set; } = 1;

                [ToStringFormat("N2")]
                public dynamic? Formatted { get; set; }

                [ToStringFormat(MaxLength = 3)]
                public dynamic? Short { get; set; }

                [ToStringFormat("N1", MaxLength = 5)]
                public dynamic? FormattedShort { get; set; }

                [ToStringFormat(MaskChar = '*')]
                public dynamic? Masked { get; set; }

                [ToStringFormat(MaskPattern = "#**")]
                public dynamic? PatternMasked { get; set; }
            }

            [GenerateToString]
            public partial class Elements
            {
                public List<dynamic?>? List { get; set; }

                public dynamic[]? Array { get; set; }

                public ImmutableArray<dynamic> Immutable { get; set; }

                [ToStringFormat(MaxLength = 6)]
                public ImmutableArray<dynamic> Short { get; set; }
            }

            [GenerateToString]
            public partial record struct RecordData(dynamic Value);

            public static class Program
            {
                public static string Run() =>
                    $"{new Data { Value = 1.5, Formatted = 1.5, Short = "abcd", FormattedShort = 1234.5, Masked = 123, PatternMasked = "xyz" }}\n" +
                    $"{new Data { Formatted = "text", Short = 12 }}\n" +
                    $"{new RecordData("a")} {default(RecordData)}\n" +
                    $"{new Elements { List = [1, null, "a"], Array = ["b", 2], Immutable = [3], Short = [4] }}";
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOption("CommonCodeGeneratorToStringCollection", collection, source);

        // Assert
        Assert.Equal(
            "Data { Value = 1.5, Required = 1, Formatted = 1.50, Short = abc, FormattedShort = 1,234, Masked = ***, PatternMasked = x** }\n" +
            "Data { Value = null, Required = 1, Formatted = text, Short = 12, FormattedShort = null, Masked = null, PatternMasked = null }\n" +
            "RecordData { Value = a } RecordData { Value = null }\n" +
            $"Elements {{ {expected} }}",
            result);
    }

    [Fact]
    public void MembersUsingTypeParameterAllowingRefStructAreWritten()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public class Sequence<T> : IEnumerable<T>
                where T : allows ref struct
            {
                public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();

                IEnumerator IEnumerable.GetEnumerator() => throw new NotSupportedException();
            }

            [GenerateToString]
            public ref partial struct Data<T>
                where T : allows ref struct
            {
                [ToStringFormat(MaskPattern = "**")]
                public T Masked { get; set; }

                [IgnoreToString]
                public T Ignored { get; set; }

                public IEnumerable<T>? Items { get; set; }

                public Sequence<T>? Sequence { get; set; }

                public int Count { get; set; }
            }

            public static class Program
            {
                public static string Run() =>
                    new Data<Span<int>> { Items = new Sequence<Span<int>>(), Sequence = new Sequence<Span<int>>(), Count = 1 }.ToString() + " " + new Data<int>().ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal(
            "Data<Span<int>> { Masked = **, Items = Test.Sequence`1[System.Span`1[System.Int32]], Sequence = Test.Sequence`1[System.Span`1[System.Int32]], Count = 1 } " +
            "Data<int> { Masked = **, Items = null, Sequence = null, Count = 0 }",
            result);
    }

    [Fact]
    public void ToStringWritesFixedMaskOfAnyType()
    {
        // Arrange
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public unsafe ref partial struct Data
            {
                [ToStringFormat(MaskPattern = "***")]
                public int* Pointer { get; set; }

                [ToStringFormat(MaskPattern = "(function)", MaxLength = 5)]
                public delegate*<void> Function { get; set; }

                [ToStringFormat(MaskPattern = "[a#b]")]
                public Span<int> Values { get; set; }
            }

            public static class Program
            {
                public static string Run() => default(Data).ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithUnsafe(source);

        // Assert
        Assert.Equal("Data { Pointer = ***, Function = (func, Values = [a#b] }", result);
    }

    [Fact]
    public void CompareToComparesKeyContainingPointers()
    {
        // Arrange
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            public sealed class Key<T> : IComparable<Key<T>>
            {
                public int Order { get; init; }

                public int CompareTo(Key<T>? other) => Order.CompareTo(other?.Order);
            }

            [GenerateCompareTo]
            public unsafe partial class Data
            {
                [CompareKey]
                public Key<int*[]>? Key { get; set; }

                [CompareKey(Order = 1)]
                public int Id { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Key = new() { Order = 1 } };
                    return $"{data.CompareTo(new Data { Key = new() { Order = 2 } })} {data.CompareTo(new Data { Key = new() { Order = 1 } })} " +
                           $"{data.CompareTo(new Data { Key = new() { Order = 1 }, Id = 1 })} {data.CompareTo(new Data())}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithUnsafe(source);

        // Assert
        Assert.Equal("-1 0 -1 1", result);
    }

    [Fact]
    public void DelegateToForwardsPointers()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public unsafe interface IBuffer
            {
                event Action<int*[]>? Changed;

                int* Current { get; set; }

                ref int* First { get; }

                int this[int* index] { get; }

                int Count { get; }

                int* Next(int* value, int*[]? values = null);

                void Swap(ref int* value, out int*[] values);

                ref int* GetReference();

                int Sum<T>(T values)
                    where T : IEnumerable<int*[]>;
            }

            public interface ISource<T>
            {
                int Size { get; }

                T Get();
            }

            public interface ICounter
            {
                long Size { get; }
            }

            public sealed unsafe class Buffer : IBuffer, ISource<int>
            {
                private int*[] items = new int*[] { (int*)1, (int*)2 };

                public event Action<int*[]>? Changed;

                public int* Current { get => items[0]; set => items[0] = value; }

                public ref int* First => ref items[0];

                public int this[int* index] => (int)index + items.Length;

                public int Count => items.Length;

                public int Size => 3;

                public int* Next(int* value, int*[]? values = null) => value + (values?.Length ?? 0);

                public void Swap(ref int* value, out int*[] values)
                {
                    var current = items[1];
                    items[1] = value;
                    value = current;
                    values = items;
                    Changed?.Invoke(items);
                }

                public ref int* GetReference() => ref items[1];

                public int Sum<TItem>(TItem values)
                    where TItem : IEnumerable<int*[]>
                {
                    var sum = 0;
                    foreach (var value in values)
                    {
                        sum += value.Length;
                    }

                    return sum;
                }

                public int Get() => 4;
            }

            public sealed unsafe class PointerSource : ISource<int*[]>
            {
                int ISource<int*[]>.Size => 5;

                int*[] ISource<int*[]>.Get() => new int*[] { (int*)6 };
            }

            public sealed class Counter<T> : ICounter
            {
                public long Size => 7;
            }

            [GenerateDelegateTo]
            public unsafe partial class Facade : IBuffer, ISource<int>, ISource<int*[]>
            {
                [DelegateTo]
                private readonly Buffer buffer = new();

                [DelegateTo]
                private readonly PointerSource source = new();
            }

            [GenerateDelegateTo]
            public unsafe partial class SourceFacade : ISource<int*[]>
            {
                [DelegateTo]
                private readonly PointerSource source = new();
            }

            [GenerateDelegateTo]
            public unsafe partial class CounterFacade : ICounter, ISource<int*[]>
            {
                [DelegateTo]
                private readonly Counter<int*[]> counter = new();

                [DelegateTo]
                private readonly PointerSource source = new();
            }

            public static unsafe class Program
            {
                public static string Run()
                {
                    var facade = new Facade();
                    var raised = 0;
                    Action<int*[]> handler = x => raised += x.Length;
                    facade.Changed += handler;
                    facade.First = (int*)11;
                    var first = (nint)facade.Current;
                    facade.Current = (int*)8;
                    var value = (int*)9;
                    facade.Swap(ref value, out var values);
                    facade.Changed -= handler;
                    var swapped = (nint)value;
                    facade.Swap(ref value, out _);
                    facade.GetReference() = (int*)10;
                    ISource<int*[]> source = facade;
                    var sourceFacade = new SourceFacade();
                    var counterFacade = new CounterFacade();
                    ISource<int*[]> counterSource = counterFacade;
                    return $"{first} {(nint)facade.First} {facade[(int*)7]} {facade.Count} {(nint)facade.Next((int*)4, new int*[1])} " +
                           $"{(nint)facade.Next((int*)4)} {swapped} {(nint)values[1]} {raised} {facade.Sum(new List<int*[]> { new int*[3] })} " +
                           $"{facade.Size} {facade.Get()} {(nint)source.Get()[0]} {sourceFacade.Size} {(nint)sourceFacade.Get()[0]} {counterFacade.Size} {counterSource.Size}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithUnsafe(source);

        // Assert
        Assert.Equal("11 8 9 2 8 4 2 10 2 3 3 4 6 5 6 7 5", result);
    }

    [Fact]
    public void DelegateToWritesUnsafeInDeclarationAndBody()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public unsafe interface IBuffer
            {
                int* Get();
            }

            public interface ISource<T>
            {
                int Size { get; }
            }

            [GenerateDelegateTo]
            public unsafe partial class Facade : IBuffer, ISource<int*[]>
            {
                [DelegateTo]
                private readonly IBuffer buffer;

                [DelegateTo]
                private readonly ISource<int*[]> source;

                public Facade(IBuffer buffer, ISource<int*[]> source)
                {
                    this.buffer = buffer;
                    this.source = source;
                }
            }
            """;

        // Act
        var generated = GeneratorTestHelper.GetAllGeneratedSourceWithUnsafe(source);

        // Assert
        Assert.Contains("public unsafe int* Get()", generated, StringComparison.Ordinal);
        Assert.Contains("unsafe { return this.buffer.Get(); }", generated, StringComparison.Ordinal);
        Assert.Contains("public int Size", generated, StringComparison.Ordinal);
        Assert.Contains("get { unsafe { return this.source.Size; } }", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void TypeWithoutWrittenPointersIsGeneratedWithoutUnsafe()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base<T>
            {
                public int Count { get; set; }
            }

            public interface ICounter
            {
                int Total { get; }
            }

            [GenerateToString]
            [GenerateEquality]
            [GenerateCompareTo]
            public unsafe partial class Data
            {
                public int*[]? Field;

                [CompareKey]
                public int Id { get; set; }

                [IgnoreToString]
                [IgnoreEquality]
                public int* Pointer { get; set; }
            }

            [GenerateDeepClone]
            public unsafe partial class CloneData : Base<int*[]>, IDeepCloneable<CloneData>
            {
                public int Id { get; }

                [IgnoreClone]
                public int* Pointer { get; set; }
            }

            [GenerateDelegateTo]
            public partial class Facade : ICounter
            {
                [DelegateTo]
                private readonly ICounter counter;

                public Facade(ICounter counter) => this.counter = counter;
            }
            """;

        // Act
        var generated = GeneratorTestHelper.GetAllGeneratedSourceWithUnsafe(source);

        // Assert
        Assert.DoesNotContain("unsafe", generated, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------
    // Union
    // ------------------------------------------------------------

    [Fact]
    public void UnionIsGeneratedAsStruct()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using System.Linq;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface IShape
            {
                string Name { get; }
            }

            public sealed record Circle(int Radius) : IShape
            {
                public string Name => "circle";
            }

            public sealed record Square(int Side) : IShape
            {
                public string Name => "square";
            }

            [GenerateToString]
            [GenerateEquality]
            [GenerateCompareTo]
            [GenerateDelegateTo]
            public partial union Shape(Circle, Square) : IShape
            {
                [DelegateTo]
                private IShape Inner => (IShape)Value!;

                [CompareKey]
                public int Size => Value switch { Circle x => x.Radius * 2, Square x => x.Side, _ => 0 };

                [IgnoreToString]
                public Circle AsCircle => (Circle)Value!;
            }

            public static class Program
            {
                public static string Run()
                {
                    Shape circle = new Circle(1);
                    Shape square = new Square(1);
                    var names = string.Join(',', new[] { circle, square }.Order().Select(static x => x.Name));
                    var set = new HashSet<Shape> { circle, square, new Circle(1) };
                    return $"{circle} {square} {circle == new Circle(1)} {circle == square} {set.Count} {names}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLanguageVersion(LanguageVersion.CSharp15, source);

        // Assert
        Assert.Equal(
            "Shape { Value = Circle { Radius = 1, Name = circle }, Size = 2 } Shape { Value = Square { Side = 1, Name = square }, Size = 1 } True False 2 square,circle",
            result);
    }

    [Fact]
    public void EqualityOfUnionComparesOnlyValue()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial union Data(int, string)
            {
                public int Number => (int)Value!;
            }

            public partial union Split(int, string)
            {
                public int Number => (int)Value!;
            }

            [GenerateEquality]
            public partial union Split;

            public static class Program
            {
                public static string Run()
                {
                    Data text = "a";
                    Split split = "a";
                    return $"{text == "a"} {text == "b"} {text == 1} {text.GetHashCode() == ((Data)"a").GetHashCode()} {split == "a"} {split == 1}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLanguageVersion(LanguageVersion.CSharp15, source);

        // Assert
        Assert.Equal("True False False True True False", result);
    }

    [Fact]
    public void UnionWrittenByHandUsesAllProperties()
    {
        // Arrange
        const string source =
            """
            using System.Runtime.CompilerServices;

            using BunnyTail.CommonCode;

            namespace Test;

            [Union]
            [GenerateToString]
            [GenerateEquality]
            [GenerateDeepClone]
            public readonly partial struct Data : IDeepCloneable<Data>
            {
                [ShallowClone]
                public object? Value { get; }

                public int Tag { get; }

                public Data(int value)
                {
                    Value = value;
                }

                public Data(string value)
                {
                    Value = value;
                }

                public Data(Data source, int tag)
                {
                    Value = source.Value;
                    Tag = tag;
                }
            }

            public static class Program
            {
                public static string Run()
                {
                    Data source = "a";
                    var tagged = new Data(source, 1);
                    return $"{tagged.DeepClone()} {tagged == tagged.DeepClone()} {tagged == source}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLanguageVersion(LanguageVersion.CSharp15, source);

        // Assert
        Assert.Equal("Data { Value = a, Tag = 1 } True False", result);
    }

    // ------------------------------------------------------------
    // Obsolete and generated names
    // ------------------------------------------------------------

    [Fact]
    public void ObsoleteMembersCompileWithoutWarning()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            [GenerateEquality]
            [GenerateDeepClone]
            [GenerateCompareTo]
            public partial class Data : IDeepCloneable<Data>
            {
                [CompareKey]
                public int Id { get; set; }

                [Obsolete("old")]
                [CompareKey]
                public string? Old { get; set; }

                [Obsolete("aging", false)]
                [CompareKey]
                public string? Aging { get; set; }

                [Obsolete("removed", true)]
                public string? Removed { get; set; }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);
        var generated = GeneratorTestHelper.GetAllGeneratedSource(source);

        // Assert
        Assert.Empty(problems);
        Assert.Contains("this.Old", generated, StringComparison.Ordinal);
        Assert.Contains("this.Aging", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(".Removed", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void MembersWithGetterObsoleteAsErrorAreNotUsed()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            using S = System;

            namespace Test;

            public class Base
            {
                [ObsoleteAttribute("removed", true)]
                public virtual int Marked { get; set; }

                [Obsolete(error: true, message: "removed")]
                public virtual int MarkedReadOnly { get; set; }

                public virtual int MarkedGetter { [System.Obsolete("removed", true)] get; set; }

                public virtual int MarkedSetter { get; [Obsolete("removed", true)] set; }

                public virtual int Overridden { get; set; }
            }

            [GenerateToString]
            [GenerateEquality]
            [GenerateCompareTo]
            public partial class Data : Base
            {
                private static int last;

                [CompareKey]
                public override int Marked { get; set; }

                [CompareKey]
                public override int MarkedReadOnly { get => 0; }

                [CompareKey]
                public override int MarkedGetter { get; set; }

                [CompareKey]
                public override int MarkedSetter { get => base.MarkedSetter; }

                [CompareKey]
                public override int Overridden { [Obsolete("removed", true)] get; set; }

                [CompareKey]
                public int Getter { [S::Obsolete("removed", true)] get; set; }

                [CompareKey]
                public int Setter { get; [Obsolete("removed", true)] set; } = ++last;
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data();
                    var other = new Data();
                    return $"{data} {data.Equals(data)} {data.Equals(other)} {data.CompareTo(other)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Data { MarkedSetter = 0, Overridden = 0, Setter = 1 } True False -1", result);
    }

    [Fact]
    public void PartialMembersWithGetterObsoleteAsErrorAreNotUsed()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            public partial class Base<T>
            {
                private T? getter;

                private T? setter;

                private T? marked;

                public partial T? Getter { get; set; }

                public partial T? Getter
                {
                    [Obsolete("removed", true)]
                    get => getter;
                    set => getter = value;
                }

                public partial T? Setter { get; set; }

                public partial T? Setter
                {
                    get => setter;
                    [Obsolete("removed", true)]
                    set => setter = value;
                }

                public virtual partial T? Marked { get; set; }

                [Obsolete("removed", true)]
                public virtual partial T? Marked
                {
                    get => marked;
                    set => marked = value;
                }

                public void Fill(T? value)
                {
                    getter = value;
                    setter = value;
                    marked = value;
                }

                public string GetState() => $"{getter}{setter}{marked}";
            }

            [GenerateToString]
            [GenerateEquality]
            [GenerateCompareTo]
            [GenerateDeepClone]
            public partial class Data : Base<int>, IDeepCloneable<Data>
            {
                private int own;

                [CompareKey]
                public partial int Own { get; set; }

                public partial int Own
                {
                    [Obsolete("removed", true)]
                    get => own;
                    set => own = value;
                }

                [CompareKey]
                public override int Marked { get => 0; }

                [CompareKey]
                public int Id { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Own = 1, Id = 2 };
                    data.Fill(3);
                    var other = new Data { Own = 4, Id = 5 };
                    other.Fill(3);
                    var clone = data.DeepClone();
                    other.Id = 2;
                    return $"{clone} {clone.GetState()} {data.Equals(clone)} {data.Equals(other)} {data.CompareTo(other)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Data { Setter = 3, Id = 2 } 333 True True 0", result);
    }

    [Fact]
    public void MembersObsoleteAsErrorAreUsedInObsoleteType()
    {
        // Arrange
        const string librarySource =
            """
            using System;

            namespace Library;

            public class Root
            {
                [Obsolete("removed", true)]
                public virtual int Marked { get; set; }

                public virtual int MarkedGetter { [Obsolete("removed", true)] get; set; }

                public virtual int MarkedSetter { get; [Obsolete("removed", true)] set; }
            }

            [Obsolete("aging")]
            public class Base : Root
            {
                public override int Marked { get; set; }
            }
            """;
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            using Library;

            namespace Test;

            [Obsolete("old")]
            [GenerateToString]
            [GenerateEquality]
            [GenerateCompareTo]
            [GenerateDeepClone]
            public partial class Data : Base, IDeepCloneable<Data>
            {
                [Obsolete("removed", true)]
                public Data()
                {
                    Created++;
                }

                public static int Created { get; private set; }

                [CompareKey]
                public int Id { [Obsolete("removed", true)] get; set; }

                [Obsolete("removed", true)]
                public int Removed { get; set; }
            }

            [Obsolete("old")]
            public static class Program
            {
                public static string Run()
                {
                    var data = new Data { Marked = 1, MarkedGetter = 2, MarkedSetter = 3, Id = 4, Removed = 5 };
                    var other = new Data { Marked = 1, MarkedGetter = 2, MarkedSetter = 3, Id = 6, Removed = 5 };
                    var clone = data.DeepClone();
                    return $"{clone} {clone.Removed} {Data.Created} {data.Equals(clone)} {data.Equals(other)} {data.CompareTo(other)}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, LibraryForm.ReferenceAssembly);

        // Assert
        Assert.Equal("Data { MarkedGetter = 2, MarkedSetter = 3, Marked = 1, Id = 4 } 5 3 True False -1", result);
    }

    [Fact]
    public void TypesDifferingOnlyInCaseAndNestingAreAllGenerated()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test.data
            {
                [GenerateToString]
                [GenerateEquality]
                [GenerateDeepClone]
                [GenerateCompareTo]
                [GenerateDelegateTo]
                public partial class Item : IDeepCloneable<Item>, IDisposable
                {
                    [CompareKey]
                    public int Id { get; set; }

                    [DelegateTo]
                    [IgnoreClone]
                    private readonly IDisposable inner = new System.IO.MemoryStream();
                }
            }

            namespace Test
            {
                public partial class Data
                {
                    [GenerateToString]
                    [GenerateEquality]
                    [GenerateDeepClone]
                    [GenerateCompareTo]
                    [GenerateDelegateTo]
                    public partial class Item : IDeepCloneable<Item>, IDisposable
                    {
                        [CompareKey]
                        public string? Name { get; set; }

                        [DelegateTo]
                        [IgnoreClone]
                        private readonly IDisposable inner = new System.IO.MemoryStream();
                    }
                }

                public static class Program
                {
                    public static string Run()
                    {
                        var a = new data.Item { Id = 1 };
                        var b = new Data.Item { Name = "x" };
                        return $"{a} {a == a.DeepClone()} {a.CompareTo(null)} {b} {b == b.DeepClone()} {b.CompareTo(null)}";
                    }
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Execute(source);

        // Assert
        Assert.Equal("Item { Id = 1 } True 1 Item { Name = x } True 1", result);
    }

    [Fact]
    public void GenericTypeWithDeepCollectionEqualityCompilesWithoutWarning()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Data<T>
            {
                public List<T> Items { get; set; } = [];

                public HashSet<T> Set { get; set; } = [];
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Empty(problems);
    }

    [Fact]
    public void SkipLocalsInitIsWrittenWithUnsafeCode()
    {
        var result = GeneratorTestHelper.RunWithUnsafe<ToStringGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Empty(result.Problems);
        Assert.Contains("[global::System.Runtime.CompilerServices.SkipLocalsInit]", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void SkipLocalsInitIsNotWrittenWithoutUnsafeCode()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                public int Id { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<ToStringGenerator>(source);

        // Assert
        Assert.Empty(result.Problems);
        Assert.DoesNotContain("SkipLocalsInit", result.AllGeneratedText, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------
    // Type of other generator
    // ------------------------------------------------------------

    private static string GetOtherGeneratorSource(string kind) =>
        $$"""
        #nullable enable
        namespace Other
        {
            public enum Color
            {
                None,
                Red,
                Blue
            }

            public interface IMark
            {
            }

            public partial {{kind}} Handle : IMark, System.IEquatable<Handle>, System.IComparable<Handle>
            {
                public int Value { get; set; }

                public Handle()
                {
                    Value = 0;
                }

                public Handle(int value)
                {
                    Value = value;
                }

                public bool Equals(Handle{{(kind == "class" ? "?" : string.Empty)}} other) => Value == ((object?)other is null ? -1 : other.Value);

                public override bool Equals(object? obj) => obj is Handle other && Equals(other);

                public override int GetHashCode() => Value;

                public int CompareTo(Handle{{(kind == "class" ? "?" : string.Empty)}} other) => Value.CompareTo((object?)other is null ? -1 : other.Value);

                public override string ToString() => "handle" + Value;
            }

            public static class Container
            {
                public {{kind}} Item
                {
                }
            }
        }
        """;

    [Theory]
    [InlineData("struct")]
    [InlineData("class")]
    public void ToStringWritesValueOfTypeOfOtherGenerator(string kind)
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            using Other;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                public Handle Value { get; set; } = new(1);

                public List<Handle> Items { get; set; } = [new(2)];

                public Handle[] Values { get; set; } = [new(3)];

                [ToStringFormat("D4")]
                public Handle Format { get; set; } = new(4);

                [ToStringFormat(MaxLength = 3)]
                public Handle Short { get; set; } = new(5);

                [ToStringFormat("D4", MaxLength = 4)]
                public Handle ShortFormat { get; set; } = new(6);

                [ToStringFormat(MaskPattern = "**")]
                public Handle Fixed { get; set; } = new(7);

                [ToStringFormat(MaskPattern = "##**")]
                public Handle Masked { get; set; } = new(8);

                [ToStringFormat(MaxLength = 3)]
                public Handle? None { get; set; }

                public List<Handle?> Nones { get; set; } = [null];
            }

            public static class Program
            {
                public static string Run() => new Data().ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(GetOtherGeneratorSource(kind), source);

        // Assert
        Assert.Equal("Data { Value = handle1, Items = [handle2], Values = [handle3], Format = handle4, Short = han, ShortFormat = hand, Fixed = **, Masked = ha**, None = null, Nones = [null] }", result);
    }

    [Fact]
    public void ToStringWritesNullOfTypeOfOtherGenerator()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using BunnyTail.CommonCode;

            using Other;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                public Handle Value { get; set; } = default!;

                public Handle[] Values { get; set; } = [default!];

                [ToStringFormat(MaxLength = 3)]
                public Handle Short { get; set; } = default!;

                [ToStringFormat(MaskPattern = "**")]
                public Handle Fixed { get; set; } = default!;
            }

            public static class Program
            {
                public static string Run() => new Data().ToString();
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(GetOtherGeneratorSource("class"), source);

        // Assert
        Assert.Equal("Data { Value = null, Values = [null], Short = null, Fixed = null }", result);
    }

    [Theory]
    [InlineData("struct")]
    [InlineData("class")]
    public void EqualityUsesTypeOfOtherGenerator(string kind)
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using BunnyTail.CommonCode;

            namespace Bases
            {
                using Other;

                public class ValueBase
                {
                    public Handle Value { get; set; } = new();
                }

                public class GenericBase<T>
                    where T : new()
                {
                    public T Value { get; set; } = new();
                }

                public class MiddleBase : GenericBase<Handle>
                {
                }
            }

            namespace Generated
            {
                [GenerateEquality]
                public partial class GeneratedBase<T>
                {
                    public int Id { get; set; }
                }
            }

            namespace Test
            {
                using System.Collections.Generic;

                using Other;

                [GenerateEquality(DeepCollectionEquality = true)]
                public partial class Data
                {
                    public Handle Value { get; set; } = new();

                    public Handle[] Values { get; set; } = [new(1)];

                    public Dictionary<string, Handle> Table { get; set; } = new() { ["a"] = new(2) };
                }

                [GenerateEquality]
                public partial class GeneratedData : Generated.GeneratedBase<Handle>
                {
                    public int Count { get; set; }
                }
            }

            namespace Test.Nested
            {
                using static Other.Container;

                [GenerateEquality]
                public partial class NestedData
                {
                    public Item? Value { get; set; }
                }
            }

            namespace Test
            {
                [GenerateEquality]
                public partial class ValueData : Bases.ValueBase
                {
                }

                [GenerateEquality]
                public partial class MiddleData : Bases.MiddleBase
                {
                }

                public static class Program
                {
                    public static string Run() =>
                        $"{new Data().Equals(new Data())} {new Data().Equals(new Data { Value = new(1) })} {new Data().Equals(new Data { Values = [new(2)] })} " +
                        $"{new GeneratedData().Equals(new GeneratedData())} {new GeneratedData().Equals(new GeneratedData { Count = 1 })} " +
                        $"{new Nested.NestedData().Equals(new Nested.NestedData())} " +
                        $"{new ValueData().Equals(new ValueData())} {new ValueData().Equals(new ValueData { Value = new(1) })} " +
                        $"{new MiddleData().Equals(new MiddleData())} {new MiddleData().Equals(new MiddleData { Value = new(1) })}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(GetOtherGeneratorSource(kind), source);

        // Assert
        Assert.Equal("True False False True False True True False True False", result);
    }

    [Theory]
    [InlineData("struct")]
    [InlineData("class")]
    public void CompareToUsesTypeOfOtherGenerator(string kind)
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using BunnyTail.CommonCode;

            using Other;

            namespace Test;

            [GenerateCompareTo]
            public partial record Data([property: CompareKey] Handle Value);

            public static class Program
            {
                public static string Run() => $"{new Data(new(1)).CompareTo(new Data(new(2)))} {new Data(new(2)).CompareTo(new Data(new(2)))}";
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(GetOtherGeneratorSource(kind), source);

        // Assert
        Assert.Equal("-1 0", result);
    }

    [Theory]
    [InlineData("struct")]
    [InlineData("class")]
    public void DeepCloneCopiesTypeOfOtherGenerator(string kind)
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Bases
            {
                using Other;

                public class ValueBase
                {
                    public Handle[] Values { get; set; } = [];

                    public Handle[] Codes { get; private set; } = [];

                    public void Fill() => Codes = [new(1), new(2)];
                }

                public class GenericBase<T>
                {
                    public int Id { get; private set; }

                    public void Fill() => Id = 3;
                }

                public class MarkBase<T>
                    where T : IMark
                {
                    public int Id { get; private set; }

                    public void Fill() => Id = 4;
                }
            }

            namespace Test
            {
                using Other;

                [GenerateDeepClone]
                public partial class Data : IDeepCloneable<Data>
                {
                    public List<Handle> Items { get; set; } = [];

                    public Handle[] Values { get; } = [];

                    [ShallowClone]
                    public Handle Value { get; } = new();

                    public Data()
                    {
                    }

                    public Data(Handle[] values, Handle value)
                    {
                        Values = values;
                        Value = value;
                    }
                }

                [GenerateDeepClone]
                public partial record RecordData(List<Handle> Items) : IDeepCloneable<RecordData>;

                [GenerateDeepClone]
                public partial class GenericData : Bases.GenericBase<Handle>, IDeepCloneable<GenericData>;
            }

            namespace Test
            {
                [GenerateDeepClone]
                public partial class ValueData : Bases.ValueBase, IDeepCloneable<ValueData>;

                [GenerateDeepClone]
                public partial class MarkData : Bases.MarkBase<Mark>, IDeepCloneable<MarkData>;

                public class Mark : Other.IMark;

                public static class Program
                {
                    public static string Run()
                    {
                        var data = new Data([new(5)], new(6)) { Items = [new(7)] };
                        var clone = data.DeepClone();
                        data.Items.Clear();
                        var record = new RecordData([new(8)]);
                        var recordClone = record.DeepClone();
                        record.Items.Clear();
                        var generic = new GenericData();
                        generic.Fill();
                        var value = new ValueData { Values = [new(9)] };
                        value.Fill();
                        var valueClone = value.DeepClone();
                        var mark = new MarkData();
                        mark.Fill();
                        return $"{clone.Items[0]} {clone.Values[0]} {ReferenceEquals(clone.Values, data.Values)} {clone.Value} {recordClone.Items[0]} {generic.DeepClone().Id} {valueClone.Values[0]} {valueClone.Codes.Length} {mark.DeepClone().Id}";
                    }
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(GetOtherGeneratorSource(kind), source);

        // Assert
        Assert.Equal("handle7 handle5 False handle6 handle8 3 handle9 2 4", result);
    }

    [Fact]
    public void DeepCloneClonesListOfPartialPropertyOfOtherGenerator()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class ClassData : IDeepCloneable<ClassData>
            {
                public partial List<int> Items { get; set; }

                [ShallowClone]
                public Uri? Link { get; set; }
            }

            [GenerateDeepClone]
            public partial struct StructData : IDeepCloneable<StructData>
            {
                public partial List<int> Items { get; set; }

                [ShallowClone]
                public Uri? Link { get; set; }
            }

            [GenerateDeepClone]
            public partial record RecordData : IDeepCloneable<RecordData>
            {
                public partial List<int> Items { get; set; }

                [ShallowClone]
                public Uri? Link { get; set; }
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new ClassData { Items = [1] };
                    var value = new StructData { Items = [1] };
                    var record = new RecordData { Items = [1] };
                    return $"{ReferenceEquals(data.Items, data.DeepClone().Items)} {ReferenceEquals(value.Items, value.DeepClone().Items)} {ReferenceEquals(record.Items, record.DeepClone().Items)}";
                }
            }
            """;
        const string otherSource =
            """
            using System.Collections.Generic;

            namespace Test;

            partial class ClassData
            {
                private List<int> itemValues = [];

                public partial List<int> Items
                {
                    get => itemValues;
                    set => itemValues = value;
                }
            }

            partial struct StructData
            {
                private List<int> itemValues;

                public partial List<int> Items
                {
                    get => itemValues;
                    set => itemValues = value;
                }
            }

            partial record RecordData
            {
                private List<int> itemValues = [];

                public partial List<int> Items
                {
                    get => itemValues;
                    set => itemValues = value;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(otherSource, source);

        // Assert
        Assert.Equal("False False False", result);
    }

    [Theory]
    [InlineData("struct")]
    [InlineData("class")]
    public void DelegateToUsesTypeOfOtherGenerator(string kind)
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;

            using BunnyTail.CommonCode;

            namespace Stores
            {
                using System.Collections.Generic;

                using Other;

                public interface IMethodStore
                {
                    Handle Find();

                    string Describe(Handle value);

                    string Mark<T>(T value)
                        where T : IMark;
                }

                public interface IPropertyStore
                {
                    Handle Last { get; }
                }

                public interface IIndexerStore
                {
                    string this[Handle value] { get; }
                }

                public interface IEventStore
                {
                    event Action<Handle> Changed;
                }

                public interface IDefaultStore
                {
                    string Paint(Color color = Color.Blue, Color? other = Color.Red | Color.Blue, Handle? handle = null, List<Handle>? items = default);
                }

                public interface IGenericStore<T>
                {
                    T Echo(T value, T other = default(T)!);
                }

                public interface ICountStore<T>
                {
                    int Count { get; }
                }

                public interface IHandleStore : IGenericStore<Handle>
                {
                }

                public class Store : IMethodStore, IPropertyStore, IIndexerStore, IEventStore, IDefaultStore, IHandleStore
                {
                    public event Action<Handle>? Changed;

                    public Handle Last => new(2);

                    public string this[Handle value] => "item" + value.Value;

                    public Handle Find() => new(1);

                    public string Describe(Handle value)
                    {
                        Changed?.Invoke(value);
                        return "describe" + value.Value;
                    }

                    public string Mark<T>(T value)
                        where T : IMark => "mark";

                    public string Paint(Color color = Color.Blue, Color? other = Color.Red | Color.Blue, Handle? handle = null, List<Handle>? items = default) => $"{color}{(int?)other}";

                    public Handle Echo(Handle value, Handle other = default!) => value;
                }
            }

            namespace Test
            {
                [GenerateDelegateTo]
                public partial class MethodFacade : Stores.IMethodStore
                {
                    [DelegateTo(InterfaceType = typeof(Stores.IMethodStore))]
                    private readonly Stores.Store store = new();
                }

                [GenerateDelegateTo]
                public partial class PropertyFacade : Stores.IPropertyStore
                {
                    [DelegateTo(InterfaceType = typeof(Stores.IPropertyStore))]
                    private readonly Stores.Store store = new();
                }

                [GenerateDelegateTo]
                public partial class IndexerFacade : Stores.IIndexerStore
                {
                    [DelegateTo(InterfaceType = typeof(Stores.IIndexerStore))]
                    private readonly Stores.Store store = new();
                }

                [GenerateDelegateTo]
                public partial class EventFacade : Stores.IEventStore
                {
                    [DelegateTo(InterfaceType = typeof(Stores.IEventStore))]
                    private readonly Stores.Store store = new();

                    public void Raise() => store.Describe(new(4));
                }

                [GenerateDelegateTo]
                public partial class DefaultFacade : Stores.IDefaultStore
                {
                    [DelegateTo(InterfaceType = typeof(Stores.IDefaultStore))]
                    private readonly Stores.Store store = new();
                }

                [GenerateDelegateTo]
                public partial class HandleFacade : Stores.IHandleStore
                {
                    [DelegateTo(InterfaceType = typeof(Stores.IHandleStore))]
                    private readonly Stores.Store store = new();
                }
            }

            namespace Test
            {
                using Other;

                public class Counter : Stores.ICountStore<Handle>
                {
                    int Stores.ICountStore<Handle>.Count => 5;
                }

                [GenerateDelegateTo]
                public partial class CountFacade : Stores.ICountStore<Handle>
                {
                    [DelegateTo]
                    private readonly Counter counter = new();
                }

                public static class Program
                {
                    public static string Run()
                    {
                        var method = new MethodFacade();
                        var events = new EventFacade();
                        var raised = string.Empty;
                        events.Changed += x => raised += x;
                        events.Raise();
                        return $"{method.Find()} {method.Describe(new(3))} {method.Mark(new Handle())} {new PropertyFacade().Last} {new IndexerFacade()[new(6)]} {raised} {new DefaultFacade().Paint()} {new HandleFacade().Echo(new(7))} {new CountFacade().Count}";
                    }
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(GetOtherGeneratorSource(kind), source);

        // Assert
        Assert.Equal("handle1 describe3 mark handle2 item6 handle4 Blue3 handle7 5", result);
    }

    [Theory]
    [InlineData(LibraryForm.Project)]
    [InlineData(LibraryForm.OtherFrameworkProject)]
    [InlineData(LibraryForm.ReferenceAssembly)]
    public void TypeOfOtherGeneratorCanBePassedToTypeOfLibrary(LibraryForm form)
    {
        // Arrange
        const string librarySource =
            """
            #nullable enable
            namespace Library;

            public class ValueBase<T>
                where T : new()
            {
                public T Value { get; set; } = new();
            }

            public interface IStore<T>
            {
                T Echo(T value);
            }
            """;
        const string source =
            """
            #nullable enable
            using BunnyTail.CommonCode;

            using Library;

            using Other;

            namespace Test;

            [GenerateEquality]
            [GenerateToString]
            public partial class Data : ValueBase<Handle>
            {
            }

            [GenerateDeepClone]
            public partial class ListData : ValueBase<System.Collections.Generic.List<Handle>>, IDeepCloneable<ListData>
            {
            }

            public class Store : IStore<Handle>
            {
                public Handle Echo(Handle value) => value;
            }

            [GenerateDelegateTo]
            public partial class Facade : IStore<Handle>
            {
                [DelegateTo]
                private readonly Store store = new();
            }

            public static class Program
            {
                public static string Run()
                {
                    var data = new ListData { Value = [new(3)] };
                    var clone = data.DeepClone();
                    data.Value.Clear();
                    return $"{new Data { Value = new(1) }} {new Data().Equals(new Data())} {clone.Value.Count} {new Facade().Echo(new(2))}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithLibrary(librarySource, source, form, GetOtherGeneratorSource("struct"));

        // Assert
        Assert.Equal("Data { Value = handle1 } True 1 handle2", result);
    }

    [Theory]
    [InlineData("struct")]
    [InlineData("class")]
    public void DelegateToFindsUsingOfTypeOfOtherGenerator(string kind)
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using BunnyTail.CommonCode;

            namespace Stores
            {
                public interface IStore<T>
                {
                    T Echo(T value);
                }
            }

            namespace Middle
            {
                using Other;

                public interface IMiddleStore : Stores.IStore<Handle>
                {
                }

                public abstract class StoreBase : Stores.IStore<Handle>
                {
                    public Handle Echo(Handle value) => value;
                }

                public class MiddleStore : StoreBase, IMiddleStore
                {
                }

                public interface IFactory
                {
                    Handle Create();
                }

                public interface IMarker
                {
                    string Mark<T>()
                        where T : System.IComparable<T>, IMark;
                }

                public class Factory : IFactory, IMarker
                {
                    public Handle Create() => new(3);

                    public string Mark<T>()
                        where T : System.IComparable<T>, IMark => "mark";
                }
            }

            namespace Another
            {
                public struct Handle
                {
                }
            }

            namespace Unrelated
            {
                using Another;

                public interface IUnrelated
                {
                }
            }

            namespace Declared
            {
                using Other;

                [GenerateDelegateTo]
                public partial class Facade : Stores.IStore<Handle>
                {
                    [DelegateTo]
                    private readonly Stores.IStore<Handle> store = new Middle.MiddleStore();
                }
            }

            namespace Test
            {
                public class Store : Middle.StoreBase
                {
                }

                [GenerateDelegateTo]
                public partial class BaseFacade
                {
                    [DelegateTo]
                    private readonly Store store = new();
                }

                [GenerateDelegateTo]
                public partial class MiddleFacade : Middle.IMiddleStore
                {
                    [DelegateTo]
                    private readonly Middle.IMiddleStore store = new Middle.MiddleStore();
                }

                [GenerateDelegateTo]
                public partial class FactoryFacade : Middle.IFactory
                {
                    [DelegateTo(InterfaceType = typeof(Middle.IFactory))]
                    private readonly Middle.IFactory factory = new Middle.Factory();
                }

                [GenerateDelegateTo]
                public partial class MarkerFacade : Middle.IMarker
                {
                    [DelegateTo]
                    private readonly Middle.IMarker marker = new Middle.Factory();
                }

                public class FullNameStore : Middle.IMiddleStore, Middle.IFactory, Unrelated.IUnrelated
                {
                    public Other.Handle Echo(Other.Handle value) => value;

                    public Other.Handle Create() => new(6);
                }

                [GenerateDelegateTo]
                public partial class FullNameMiddleFacade : Middle.IMiddleStore
                {
                    [DelegateTo(InterfaceType = typeof(Middle.IMiddleStore))]
                    private readonly FullNameStore store = new();
                }

                [GenerateDelegateTo]
                public partial class FullNameFactoryFacade : Middle.IFactory
                {
                    [DelegateTo(InterfaceType = typeof(Middle.IFactory))]
                    private readonly FullNameStore store = new();
                }

                public static class Program
                {
                    public static string Run() =>
                        $"{new Declared.Facade().Echo(new(1))} {new BaseFacade().Echo(new(2))} {new MiddleFacade().Echo(new(4))} {new FactoryFacade().Create()} {new MarkerFacade().Mark<Other.Handle>()} {new FullNameMiddleFacade().Echo(new(5))} {new FullNameFactoryFacade().Create()}";
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.ExecuteWithOtherGenerator(GetOtherGeneratorSource(kind), source);

        // Assert
        Assert.Equal("handle1 handle2 handle4 handle3 mark handle5 handle6", result);
    }

    [Theory]
    [InlineData("using Other;", "")]
    [InlineData("", "using Other;")]
    public void UsingOfTypeOfOtherGeneratorIsCopiedOnce(string fileUsing, string namespaceUsing)
    {
        // Arrange
        var source =
            $$"""
            #nullable enable
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            {{fileUsing}}

            namespace Test
            {
                {{namespaceUsing}}

                public interface IStore
                {
                    Handle First();

                    Handle Second();
                }

                [GenerateCompareTo]
                [GenerateDeepClone]
                [GenerateDelegateTo]
                [GenerateEquality]
                [GenerateToString]
                public partial class Data : IStore, IDeepCloneable<Data>
                {
                    [DelegateTo]
                    [ShallowClone]
                    private readonly IStore store = default!;

                    [CompareKey]
                    [ShallowClone]
                    public Handle FirstKey { get; set; } = default!;

                    [CompareKey]
                    [ShallowClone]
                    public Handle SecondKey { get; set; } = default!;

                    public List<Handle> Items { get; set; } = [];

                    public List<Handle> Others { get; set; } = [];
                }

                [GenerateDeepClone]
                public partial class DirectData : IDeepCloneable<DirectData>
                {
                    [ShallowClone]
                    public Handle Value { get; set; } = default!;
                }
            }
            """;

        // Act
        var generated = GeneratorTestHelper.GetAllGeneratedSourceWithOtherGenerator(GetOtherGeneratorSource("class"), source);

        // Assert
        Assert.Equal(4, generated.Split("using Other;").Length - 1);
    }

    [Fact]
    public void UsingsAreCopiedOnlyForTypeOfOtherGenerator()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public interface IStore
            {
                List<int> Values { get; }
            }

            [GenerateCompareTo]
            [GenerateDeepClone]
            [GenerateDelegateTo]
            [GenerateEquality]
            [GenerateToString]
            public partial class Data : IStore, IDeepCloneable<Data>
            {
                [DelegateTo]
                private readonly IStore store;

                [CompareKey]
                public int Id { get; set; }

                public List<string> Items { get; set; }
            }
            """;

        // Act
        var generated = GeneratorTestHelper.GetAllGeneratedSource(source);

        // Assert
        Assert.DoesNotContain("using ", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("(object?)", generated, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------
    // Output
    // ------------------------------------------------------------

    [Fact]
    public void UserCodeCompilesWithoutImplementationOutput()
    {
        // Arrange
        const string source =
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateCompareTo]
            [GenerateEquality]
            [GenerateToString]
            public partial class Data
            {
                [CompareKey]
                public int Id { get; set; }
            }

            [GenerateDeepClone]
            public partial class Settings : IDeepCloneable<Settings>
            {
                public int Value { get; set; }
            }

            public interface IWork
            {
                int Execute(int value);
            }

            [GenerateDelegateTo]
            public partial class Proxy : IWork
            {
                [DelegateTo]
                private readonly IWork target;

                public Proxy(IWork target)
                {
                    this.target = target;
                }
            }

            public static class Program
            {
                public static string Run(Data x, Data y)
                {
                    IComparable<Data> comparable = x;
                    IEquatable<Data> equatable = x;
                    string text = x.ToString();
                    return text + comparable.CompareTo(y) + equatable.Equals(y);
                }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIdsWithoutImplementationOutput(source);

        // Assert
        Assert.Empty(problems);
    }
}
