namespace BunnyTail.CommonCode;

using System.Globalization;
using System.Reflection;
using System.Text;

using BunnyTail.CommonCode.Generator;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

public class DiagnosticTests
{
    // ------------------------------------------------------------
    // Common (00xx)
    // ------------------------------------------------------------

    [Fact]
    public void Btcc0001TypeNamesDifferingOnlyInCaseEmitDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class DataItem
            {
                public int Id { get; set; }
            }

            [GenerateToString]
            public partial class Dataitem
            {
                public int Id { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<ToStringGenerator>(source);

        // Assert
        var diagnostic = Assert.Single(result.Problems);
        Assert.Equal("BTCC0001", diagnostic.Id);
        Assert.Contains("[GenerateToString]", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("type=[Test.Dataitem], other=[Test.DataItem]", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Single(result.GeneratedSources);
    }

    [Fact]
    public void AttributeOnSeveralPartialDeclarationsGeneratesOnce()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class Data
            {
                public int Id { get; set; }
            }

            [GenerateEquality]
            public partial class Data
            {
                public string? Name { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<EqualityGenerator>(source);

        // Assert
        Assert.DoesNotContain(result.Problems, static x => x.Id == "CS8785");
        Assert.Single(result.GeneratedSources);
    }

    [Fact]
    public void NonPartialUnionEmitsDiagnostic()
    {
        var problems = GeneratorTestHelper.GetProblemIdsWithLanguageVersion(
            LanguageVersion.CSharp15,
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            [GenerateEquality]
            [GenerateDelegateTo]
            [GenerateCompareTo]
            public union Data(int, string);
            """);

        Assert.Equal(["BTCC0101", "BTCC0201", "BTCC0401", "BTCC0501"], problems.Order(StringComparer.Ordinal));
    }

    // ------------------------------------------------------------
    // ToString (01xx)
    // ------------------------------------------------------------

    [Fact]
    public void Btcc0101NonPartialToStringEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<ToStringGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0101");
    }

    [Fact]
    public void Btcc0101TypeInNonPartialTypeEmitsDiagnostic()
    {
        var problems = GeneratorTestHelper.GetProblemIds(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Outer
            {
                [GenerateToString]
                public partial class Data
                {
                    public int Id { get; set; }
                }
            }
            """);

        Assert.Equal(["BTCC0101"], problems);
    }

    [Fact]
    public void Btcc0101FileLocalTypeEmitsDiagnostic()
    {
        var problems = GeneratorTestHelper.GetProblemIds(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            file partial class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Equal(["BTCC0101"], problems);
    }

    [Fact]
    public void Btcc0102SealedBaseToStringEmitsDiagnostic()
    {
        var problems = GeneratorTestHelper.GetProblemIds(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base
            {
                public sealed override string ToString() => "base";
            }

            public class Middle : Base
            {
            }

            [GenerateToString]
            public partial class Data : Middle
            {
                public int Id { get; set; }
            }
            """);

        Assert.Equal(["BTCC0102"], problems);
    }

    [Fact]
    public void Btcc0102SealedBaseRecordToStringEmitsDiagnostic()
    {
        var problems = GeneratorTestHelper.GetProblemIds(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public record BaseRecord
            {
                public sealed override string ToString() => "base";
            }

            [GenerateToString]
            public partial record DataRecord : BaseRecord
            {
                public int Id { get; init; }
            }
            """);

        Assert.Equal(["BTCC0102"], problems);
    }

    [Fact]
    public void Btcc0103FormatOnIgnoredEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<ToStringGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                [IgnoreToString]
                [ToStringFormat("X")]
                public int Id { get; set; }
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0103");
    }

    [Theory]
    [InlineData("CommonCodeGeneratorToStringTypeName", "Short")]
    [InlineData("CommonCodeGeneratorToStringTypeName", "5")]
    [InlineData("CommonCodeGeneratorToStringCollectionLimit", "many")]
    [InlineData("CommonCodeGeneratorToStringSkipLocalsInit", "yes")]
    public void Btcc0104InvalidOptionValueEmitsDiagnostic(string name, string value)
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
        var result = GeneratorTestHelper.RunWithOption<ToStringGenerator>(name, value, source);

        // Assert
        var diagnostic = Assert.Single(result.Problems);
        Assert.Equal("BTCC0104", diagnostic.Id);
        Assert.Contains($"property=[{name}], value=[{value}]", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("\"Data { Id = \"", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyOptionValueIsNotReported()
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
        var result = GeneratorTestHelper.RunWithOption<ToStringGenerator>("CommonCodeGeneratorToStringTypeName", string.Empty, source);

        // Assert
        Assert.Empty(result.Problems);
    }

    [Theory]
    [InlineData("#;%41", "#;%41")]
    [InlineData("\r|\u0085", "\\r|\\u0085")]
    [InlineData("\u2028|\u2029", "\\u2028|\\u2029")]
    [InlineData("\" | \"", " | ")]
    [InlineData("\"|", "\\\"|")]
    [InlineData("|\"", "|\\\"")]
    [InlineData("\"", "\\\"")]
    [InlineData("\"\"", ", ")]
    [InlineData(" | ", "|")]
    [InlineData("\t\u3000|\u00A0", "|")]
    [InlineData(" \n ", "\\n")]
    [InlineData(" ", ", ")]
    public void EncodedStringOptionIsDecoded(string value, string expected)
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

                public string Name { get; set; } = string.Empty;
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithOption<ToStringGenerator>("_CommonCodeGeneratorToStringSeparator", Convert.ToBase64String(Encoding.UTF8.GetBytes(value)), source);

        // Assert
        Assert.Empty(result.Problems);
        Assert.Contains($"\"{expected}Name = \"", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void Btcc0105MaskCharAndMaskPatternEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                [ToStringFormat(MaskChar = '*', MaskPattern = "###")]
                public string? Name { get; set; }
            }
            """;

        // Act
        var diagnostics = GeneratorTestHelper.GetDiagnostics<ToStringGenerator>(source);

        // Assert
        Assert.Contains(diagnostics, static x => x.Id == "BTCC0105");
    }

    [Fact]
    public void Btcc0106NoEffectiveSettingEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                [ToStringFormat]
                public string? Name { get; set; }
            }
            """;

        // Act
        var diagnostics = GeneratorTestHelper.GetDiagnostics<ToStringGenerator>(source);

        // Assert
        Assert.Contains(diagnostics, static x => x.Id == "BTCC0106");
    }

    [Fact]
    public void Btcc0107RefStructMemberEmitsDiagnostic()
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
                [ToStringFormat("X2")]
                public Span<int> Values { get; set; }

                public ReadOnlySpan<char> Name { get; set; }

                public int Id { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<ToStringGenerator>(source);

        // Assert
        var diagnostic = Assert.Single(result.Problems);
        Assert.Equal("BTCC0107", diagnostic.Id);
        Assert.Contains("member=[Values]", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.DoesNotContain("this.Values", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void Btcc0107PointerMemberEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public unsafe partial class Data
            {
                public int* Pointer { get; set; }

                public void* Address { get; set; }

                public delegate*<void> Function { get; set; }

                [ToStringFormat(MaskPattern = "***##")]
                public int* Masked { get; set; }

                [ToStringFormat(MaskPattern = "#***")]
                public int* MaskedTail { get; set; }

                [ToStringFormat(MaskChar = '*')]
                public int* Hidden { get; set; }

                public int*[]? Array { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafe<ToStringGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0107 8 Member of a ref struct or pointer type cannot be written, exclude it with [IgnoreToString]. member=[Pointer], type=[int*]",
                "BTCC0107 10 Member of a ref struct or pointer type cannot be written, exclude it with [IgnoreToString]. member=[Address], type=[void*]",
                "BTCC0107 12 Member of a ref struct or pointer type cannot be written, exclude it with [IgnoreToString]. member=[Function], type=[delegate*<void>]",
                "BTCC0107 15 Member of a ref struct or pointer type cannot be written, exclude it with [IgnoreToString]. member=[Masked], type=[int*]",
                "BTCC0107 18 Member of a ref struct or pointer type cannot be written, exclude it with [IgnoreToString]. member=[MaskedTail], type=[int*]",
                "BTCC0107 21 Member of a ref struct or pointer type cannot be written, exclude it with [IgnoreToString]. member=[Hidden], type=[int*]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void RefStructFieldIsReportedOnlyWhenFieldsAreWritten()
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
                public Span<int> Values;

                public int Id { get; set; }
            }
            """;

        // Act
        var propertyOnly = GeneratorTestHelper.Run<ToStringGenerator>(source);
        var withField = GeneratorTestHelper.RunWithOption<ToStringGenerator>("CommonCodeGeneratorToStringMembers", "PropertyAndField", source);

        // Assert
        Assert.Empty(propertyOnly.Problems);
        Assert.Equal(["BTCC0107"], withField.Problems.Select(static x => x.Id));
    }

    [Theory]
    [InlineData("string")]
    [InlineData("bool")]
    [InlineData("bool?")]
    [InlineData("(int, int)")]
    [InlineData("System.Action")]
    [InlineData("System.ReadOnlySpan<char>")]
    [InlineData("Test.SealedType")]
    [InlineData("Test.ValueType")]
    [InlineData("Test.ValueType?")]
    public void Btcc0108FormatOfTypeNotFormattableEmitsDiagnostic(string type)
    {
        // Arrange
        var source =
            $$"""
            using BunnyTail.CommonCode;

            namespace Test;

            public sealed class SealedType;

            public struct ValueType;

            [GenerateToString]
            public ref partial struct Data
            {
                [ToStringFormat("X2")]
                public {{type}} Value { get; set; }

                [ToStringFormat("X2", MaskChar = '*', MaskPattern = "***#")]
                public {{type}} Masked { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<ToStringGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                $"BTCC0108 13 Member type does not implement IFormattable, and the format has no effect. member=[Value], type=[{type}]",
                "BTCC0105 16 MaskChar is overridden by MaskPattern. member=[Masked]",
                $"BTCC0108 16 Member type does not implement IFormattable, and the format has no effect. member=[Masked], type=[{type}]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)));
        Assert.DoesNotContain("X2", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("int", "this")]
    [InlineData("int?", "this")]
    [InlineData("System.DayOfWeek", "this")]
    [InlineData("object", "this")]
    [InlineData("System.IDisposable", "this")]
    [InlineData("OpenType", "this")]
    [InlineData("FormattableValue", "this")]
    [InlineData("T", "this")]
    [InlineData("T?", "this")]
    [InlineData("ExtendedValue", "(object?)this")]
    [InlineData("ExtendedValue?", "(object?)this")]
    [InlineData("DerivedType", "(object?)this")]
    [InlineData("Missing", "(object?)this")]
    public void FormatOfTypeThatCanBeFormattableEmitsNoDiagnostic(string type, string receiver)
    {
        // Arrange
        var source =
            $$"""
            using BunnyTail.CommonCode;

            namespace Test;

            public class OpenType;

            public struct FormattableValue : System.IFormattable
            {
                public string ToString(string? format, System.IFormatProvider? provider) => string.Empty;
            }

            public partial struct ExtendedValue;

            public partial class ExtendedType;

            public sealed class DerivedType : ExtendedType;

            [GenerateToString]
            public ref partial struct Data<T>
                where T : struct
            {
                [ToStringFormat("X2")]
                public {{type}} Value { get; set; }

                [ToStringFormat("X2", MaxLength = 1)]
                public {{type}} Short { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<ToStringGenerator>(source);

        // Assert
        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Contains("handler.AppendFormatted(this.Value, \"X2\");", result.AllGeneratedText, StringComparison.Ordinal);
        Assert.Contains($"var value = {receiver}.Short is global::System.IFormattable formattable ? formattable.ToString(\"X2\", null)", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void Btcc0108IsReportedByDeclaredTypeOfGenericBase()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base<T>
            {
                [ToStringFormat("X2")]
                public T Value { get; set; } = default!;

                [ToStringFormat("X2")]
                public (T, int) Pair { get; set; }
            }

            [GenerateToString]
            public partial class Data : Base<string>;
            """;

        // Act
        var result = GeneratorTestHelper.Run<ToStringGenerator>(source);

        // Assert
        Assert.Equal(
            ["BTCC0108 11 Member type does not implement IFormattable, and the format has no effect. member=[Pair], type=[(T, int)]"],
            result.Problems.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0108PartialTypeOfOtherProjectEmitsDiagnostic()
    {
        // Arrange
        const string librarySource =
            """
            namespace Library;

            public partial struct Value;
            """;
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                [ToStringFormat("X2", MaxLength = 1)]
                public Library.Value Value { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafeLibrary<ToStringGenerator>(librarySource, source);

        // Assert
        Assert.Equal(["BTCC0108"], result.Problems.Select(static x => x.Id));
    }

    [Theory]
    [InlineData("string[]")]
    [InlineData("System.Collections.Generic.List<string>")]
    [InlineData("System.Collections.Immutable.ImmutableArray<string>")]
    public void FormatOfCollectionEmitsNoDiagnostic(string type)
    {
        // Arrange
        var source =
            $$"""
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public ref partial struct Data
            {
                [ToStringFormat("X2")]
                public {{type}} Value { get; set; }

                [ToStringFormat("X2", MaskChar = '*')]
                public {{type}} Masked { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<ToStringGenerator>(source);

        // Assert
        Assert.Empty(result.Problems);
    }

    [Fact]
    public void FormatOfOverriddenPropertyIsReportedAtItsDeclaration()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Base
            {
                [ToStringFormat("N2")]
                public virtual int Secret { get; set; }

                [IgnoreToString]
                public virtual int Hidden { get; set; }

                [ToStringFormat(MaskChar = '*', MaskPattern = "###")]
                public virtual string? Both { get; set; }

                [ToStringFormat]
                public virtual int None { get; set; }

                [ToStringFormat("N2")]
                public virtual string? Text { get; set; }

                [ToStringFormat("N2")]
                public virtual object? Covariant => null;
            }

            [GenerateToString]
            public partial class Data : Base
            {
                [IgnoreToString]
                public override int Secret { get; set; }

                [ToStringFormat("N2")]
                public override int Hidden { get; set; }

                public override string? Both { get; set; }

                public override int None { get; set; }

                public override string? Text { get; set; }

                public override string? Covariant => null;
            }
            """;

        // Act
        var diagnostics = GeneratorTestHelper.GetDiagnostics<ToStringGenerator>(source);

        // Assert
        Assert.Equal(
            [
                "BTCC0103 33 Member is excluded by [IgnoreToString]. member=[Hidden]",
                "BTCC0105 14 MaskChar is overridden by MaskPattern. member=[Both]",
                "BTCC0106 17 [ToStringFormat] has no effective setting. member=[None]",
                "BTCC0108 20 Member type does not implement IFormattable, and the format has no effect. member=[Text], type=[string?]"
            ],
            diagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void ValidToStringEmitsNoDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<ToStringGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public partial class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Abcd1234MaskPatternEmitsDiagnostic()
    {
        // Arrange
        var masked = new ToStringMaskPatternData
        {
            Password = "secret",
            Secret = "topsecret",
            Token = "abcd1234",
            Card = "4111111111111111"
        };
        var shortValue = new ToStringMaskPatternData
        {
            Password = "x",
            Secret = "y",
            Token = "ab",
            Card = "41111111"
        };
        var nullValue = new ToStringMaskPatternData();

        // Act
        var maskedText = masked.ToString();
        var shortText = shortValue.ToString();
        var nullText = nullValue.ToString();

        // Assert
        // A leading or trailing run of # keeps that many original characters visible
        Assert.Equal("ToStringMaskPatternData { Password = ***, Secret = [REDACTED], Token = ***34, Card = 4111****1111 }", maskedText);
        // A value not longer than the kept length is written as the mask text only
        Assert.Equal("ToStringMaskPatternData { Password = ***, Secret = [REDACTED], Token = ***, Card = **** }", shortText);
        // null is not masked and follows the null setting
        Assert.Equal("ToStringMaskPatternData { Password = null, Secret = null, Token = null, Card = null }", nullText);
    }

    // ------------------------------------------------------------
    // Equality (02xx)
    // ------------------------------------------------------------

    [Fact]
    public void Btcc0201NonPartialEqualityEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<EqualityGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0201");
    }

    [Fact]
    public void Btcc0202RefStructPropertyEmitsDiagnostic()
    {
        var problems = GeneratorTestHelper.GetProblemIds(
            """
            using System;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public ref partial struct Data
            {
                public int Id { get; set; }

                public ReadOnlySpan<char> Name { get; set; }
            }
            """);

        Assert.Equal(["BTCC0202"], problems);
    }

    [Fact]
    public void Btcc0202PointerPropertyEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public unsafe partial class Data
            {
                public int* Pointer { get; set; }

                public delegate*<void> Function { get; set; }

                public int*[]? Array { get; set; }
            }

            [GenerateEquality(DeepCollectionEquality = true)]
            public unsafe partial class DeepData
            {
                public int*[]? Array { get; set; }

                public List<int*[]>? List { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafe<EqualityGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0202 9 Property of a ref struct or pointer type cannot be compared, exclude it with [IgnoreEquality]. property=[Pointer], type=[int*]",
                "BTCC0202 11 Property of a ref struct or pointer type cannot be compared, exclude it with [IgnoreEquality]. property=[Function], type=[delegate*<void>]",
                "BTCC0202 19 Property of a ref struct or pointer type cannot be compared, exclude it with [IgnoreEquality]. property=[Array], type=[int*[]?]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0203NoPropertyEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<EqualityGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class Data
            {
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0203");
    }

    [Fact]
    public void Btcc0204NotOverridableBaseEqualsEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Shape
            {
                public string? Color { get; set; }

                public bool Equals(Shape? other) => (other is not null) && (Color == other.Color);
            }

            [GenerateEquality]
            public partial class Circle : Shape
            {
                public double Radius { get; set; }
            }

            [GenerateEquality]
            public partial class Ring : Circle
            {
                public double Inner { get; set; }
            }

            public class Polygon : Shape
            {
                public bool Equals(Polygon? other) => other is not null;
            }

            [GenerateEquality]
            public partial class Square : Polygon
            {
                public double Side { get; set; }
            }

            public class Entity<TSelf>
            {
                public virtual bool Equals(TSelf? other) => other is null;
            }

            public class User : Entity<User>
            {
                public sealed override bool Equals(User? other) => other is null;
            }

            [GenerateEquality]
            public partial class Member : User
            {
                public int Id { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<EqualityGenerator>(source);

        // Assert
        Assert.All(result.Problems, static x => Assert.Equal("BTCC0204", x.Id));
        Assert.All(result.Problems, static x => Assert.Equal(DiagnosticSeverity.Warning, x.Severity));
        Assert.Equal(
            [
                "Equals of a base type cannot be overridden. type=[Circle], base=[Shape]",
                "Equals of a base type cannot be overridden. type=[Member], base=[User]",
                "Equals of a base type cannot be overridden. type=[Square], base=[Polygon]"
            ],
            result.Problems.Select(static x => x.GetMessage(CultureInfo.InvariantCulture)).Order(StringComparer.Ordinal));
        Assert.Equal(4, result.GeneratedSources.Count);
    }

    [Fact]
    public void Btcc0204NotOverridableEqualsOfAttributedBaseEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<EqualityGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class Shape
            {
                public string? Color { get; set; }

                public bool Equals(Shape? other) => (other is not null) && (Color == other.Color);
            }

            [GenerateEquality]
            public partial class Circle : Shape
            {
                public double Radius { get; set; }
            }
            """);

        Assert.Equal(["BTCC0204"], diagnostics.Select(static x => x.Id));
    }

    [Fact]
    public void Btcc0204NotOverridableEqualsTakingTypeItselfEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public class Entity<TSelf>
            {
                public bool Equals(TSelf? other) => other is null;

                public bool Equals(Entity<TSelf>? other) => other is null;
            }

            [GenerateEquality]
            public partial class User : Entity<User>
            {
                public int Id { get; set; }
            }

            public class Item<TSelf>
            {
                public virtual bool Equals(TSelf? other) => other is null;
            }

            public class ClosedItem<TSelf> : Item<TSelf>
            {
                public sealed override bool Equals(TSelf? other) => other is null;
            }

            [GenerateEquality]
            public partial class Bolt : ClosedItem<Bolt>
            {
                public int Length { get; set; }
            }

            [GenerateEquality]
            public partial class Nut : Item<Nut>
            {
                public int Length { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<EqualityGenerator>(source);

        // Assert
        Assert.Equal(
            [
                "Equals of a base type cannot be overridden. type=[Bolt], base=[ClosedItem]",
                "Equals of a base type cannot be overridden. type=[User], base=[Entity]"
            ],
            result.Problems.Select(static x => x.GetMessage(CultureInfo.InvariantCulture)).Order(StringComparer.Ordinal));
        Assert.Equal(3, result.GeneratedSources.Count);
    }

    [Fact]
    public void ValidEqualityEmitsNoDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<EqualityGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void ValidEqualityProducesNoCompilationError()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnosticsAll<EqualityGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateEquality]
            public partial class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.DoesNotContain(diagnostics, static x => x.Severity == DiagnosticSeverity.Error);
    }

    // ------------------------------------------------------------
    // DeepClone (03xx)
    // ------------------------------------------------------------

    [Fact]
    public void Btcc0302NonPartialDeepCloneEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DeepCloneGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0302");
    }

    [Fact]
    public void Btcc0303RefStructEmitsDiagnostic()
    {
        var problems = GeneratorTestHelper.GetProblemIds(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public ref partial struct Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Equal(["BTCC0303"], problems);
    }

    [Fact]
    public void Btcc0304NotImplementIDeepCloneableEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data
            {
                public string Name { get; set; } = default!;
            }
            """;

        // Act
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DeepCloneGenerator>(source);

        // Assert
        Assert.Contains(diagnostics, static x => x.Id == "BTCC0304");
    }

    [Fact]
    public void Btcc0305PropertyMissingDeepCloneEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DeepCloneGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public sealed class Inner
            {
            }

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                public Inner Value { get; set; } = default!;
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0305");
    }

    [Fact]
    public void Btcc0305GetOnlyPropertyEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public class BaseData
            {
                public Dictionary<int, int> BaseMap { get; } = [];

                public Dictionary<int, int> SettableMap { get; set; } = [];
            }

            [GenerateDeepClone]
            public partial class Data : BaseData, IDeepCloneable<Data>
            {
                public Dictionary<int, int> Map { get; } = [];

                public Dictionary<int, int> SameMap => Map;

                [IgnoreClone]
                public Dictionary<int, int> IgnoredMap { get; } = [];
            }

            [GenerateDeepClone]
            public partial class DerivedData : Data, IDeepCloneable<DerivedData>
            {
            }

            [GenerateDeepClone]
            public partial class ReferencedData : DeepCloneReferencedData<object>, IDeepCloneable<ReferencedData>
            {
            }
            """;

        // Act
        var diagnostics = GeneratorTestHelper.Run<DeepCloneGenerator>(source).GeneratorDiagnostics;

        // Assert
        Assert.Equal(
            [
                "BTCC0305 8 Member is not deep cloned, and its value is shared. member=[BaseMap], type=[System.Collections.Generic.Dictionary<int, int>]",
                "BTCC0305 16 Member is not deep cloned, and its value is shared. member=[Map], type=[System.Collections.Generic.Dictionary<int, int>]",
                "BTCC0305 30 Member is not deep cloned, and its value is shared. member=[Value], type=[object?]"
            ],
            diagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0306NotWritablePropertyEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public class Outer<T>
            {
                public class Base<T>
                {
                    public int Id { get; } = 1;

                    public List<int> Items { get; } = [];
                }
            }

            [GenerateDeepClone]
            public partial class SameNameData : Outer<int>.Base<string>, IDeepCloneable<SameNameData>
            {
            }

            public partial class Container
            {
                private class Hidden<T>
                {
                    public T? Value { get; private set; }
                }

                [GenerateDeepClone]
                private partial class HiddenData : Hidden<int>, IDeepCloneable<HiddenData>
                {
                }

                [GenerateDeepClone]
                private partial class OwnData<T> : IDeepCloneable<OwnData<T>>
                {
                    public int Value { get; }
                }
            }

            [GenerateDeepClone]
            public partial class ReferencedData : DeepCloneUnknownData, IDeepCloneable<ReferencedData>
            {
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0306 10 Member value is not cloned. member=[Id], type=[Test.Outer<int>.Base<string>]",
                "BTCC0306 25 Member value is not cloned. member=[Value], type=[Test.Container.Hidden<int>]",
                "BTCC0306 41 Member value is not cloned. member=[Value], type=[BunnyTail.CommonCode.DeepCloneUnknownData]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0306ReferenceAssemblyOfOldCompilerEmitsDiagnostic()
    {
        // Arrange
        const string librarySource =
            """
            using System.Collections.Generic;

            namespace Library;

            public class Entity
            {
                public int Id { get; }

                public virtual List<int> Items { get; } = [];

                public virtual object? Tag { get; set; }

                public int Twice => Id * 2;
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
                public override List<int> Items => base.Items;

                public override object? Tag
                {
                    get => base.Tag;
                    set => base.Tag = value;
                }
            }
            """;

        // Act
        var diagnostics = GeneratorTestHelper.GetDiagnosticsWithOldReferenceAssembly<DeepCloneGenerator>(librarySource, source);

        // Assert
        Assert.Equal(
            [
                "BTCC0305 12 Member is not deep cloned, and its value is shared. member=[Tag], type=[object?]",
                "BTCC0306 8 Member value is not cloned. member=[Id], type=[Library.Entity]"
            ],
            diagnostics.Select(static x => Format(x)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Btcc0305TypeOfOtherGeneratorEmitsDiagnostic()
    {
        // Arrange
        const string otherSource =
            """
            namespace Other;

            public struct Handle
            {
            }

            public interface IEntity
            {
            }
            """;
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;
            using Other;

            namespace Test;

            public class Base<T>
            {
                public int Id { get; private set; }
            }

            public class EntityBase<T>
                where T : IEntity
            {
                public int Id { get; private set; }
            }

            public class Entity : IEntity
            {
            }

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                public Handle Value { get; }

                public Handle[]? Values { get; }

                public (int Id, Handle? Value) Pair { get; }

                public List<Handle> Items { get; } = [];
            }

            [GenerateDeepClone]
            public partial class DerivedData : Base<List<Handle>>, IDeepCloneable<DerivedData>
            {
            }

            [GenerateDeepClone]
            public partial class EntityData : EntityBase<Entity>, IDeepCloneable<EntityData>
            {
            }

            [GenerateDeepClone]
            public partial struct StructData : IDeepCloneable<StructData>
            {
                public Handle Value { get; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithOtherGenerator<DeepCloneGenerator>(otherSource, source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0305 25 Member is not deep cloned, and its value is shared. member=[Value], type=[Handle]",
                "BTCC0305 47 Member is not deep cloned, and its value is shared. member=[Value], type=[Handle]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0306ObsoleteTypeEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [Obsolete("removed", true)]
            public struct OldValue
            {
            }

            [Obsolete("aging")]
            public struct AgingValue
            {
            }

            [Obsolete("removed", true)]
            public class OldBase<T>
            {
                private T? last;
            }

            [Obsolete("aging")]
            public class AgingBase<T> : OldBase<T>
            {
                private OldValue first;
            }

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                [Obsolete("aging")]
                public AgingValue Aging { get; }

                [Obsolete("removed", true)]
                public OldValue Value { get; set; }

                [Obsolete("removed", true)]
                public List<OldValue>? Values { get; set; }

                [Obsolete("removed", true)]
                private OldValue current;

                [Obsolete("removed", true)]
                private OldValues.Nested nested;
            }

            [Obsolete("old")]
            [GenerateDeepClone]
            public partial class OldData : AgingBase<int>, IDeepCloneable<OldData>
            {
                public OldValue Value { get; }

                private readonly OldValue current;
            }

            [Obsolete("removed", true)]
            public static class OldValues
            {
                public struct Nested
                {
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0306 37 Member value is not cloned. member=[Value], type=[Test.Data]",
                "BTCC0306 40 Member value is not cloned. member=[Values], type=[Test.Data]",
                "BTCC0306 43 Member value is not cloned. member=[current], type=[Test.Data]",
                "BTCC0306 46 Member value is not cloned. member=[nested], type=[Test.Data]",
                "BTCC0306 21 Member value is not cloned. member=[last], type=[Test.OldBase<int>]",
                "BTCC0306 27 Member value is not cloned. member=[first], type=[Test.AgingBase<int>]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0306PointerWithoutUnsafeCodeEmitsDiagnostic()
    {
        // Arrange
        const string librarySource =
            """
            using System.Collections.Generic;

            namespace Library;

            public unsafe class Buffer
            {
                public int* Pointer;

                public List<int*[]>? List;

                public int* ReadOnly { get; }

                public int Count;
            }
            """;
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data : Library.Buffer, IDeepCloneable<Data>
            {
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafeLibrary<DeepCloneGenerator>(librarySource, source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0306 6 Member value is not cloned. member=[List], type=[Library.Buffer]",
                "BTCC0306 6 Member value is not cloned. member=[Pointer], type=[Library.Buffer]",
                "BTCC0306 6 Member value is not cloned. member=[ReadOnly], type=[Library.Buffer]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)).Order(StringComparer.Ordinal));
        Assert.Contains("clone.Count = this.Count;", result.AllGeneratedText, StringComparison.Ordinal);
    }

    [Fact]
    public void Btcc0306IgnoredFixedBufferEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public unsafe partial struct Data : IDeepCloneable<Data>
            {
                public fixed int Values[4];

                [IgnoreClone]
                public fixed int Ignored[4];
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafe<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(["BTCC0306 11 Member value is not cloned. member=[Ignored], type=[Test.Data]"], result.GeneratorDiagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0306ConstraintContainingPointerEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public unsafe class Base<T>
                where T : IEnumerable<int*[]>
            {
                private int count;

                public int Count => count;

                public void Fill() => count = 1;
            }

            [GenerateDeepClone]
            public unsafe partial class Data : Base<List<int*[]>>, IDeepCloneable<Data>
            {
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafe<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(["BTCC0306 9 Member value is not cloned. member=[count], type=[Test.Base<System.Collections.Generic.List<int*[]>>]"], result.GeneratorDiagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void PointerMembersWithoutUnsafeCodeAreNotDropped()
    {
        // Arrange
        const string librarySource =
            """
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Library;

            public unsafe class Buffer
            {
                public int* Pointer { get; set; }
            }

            public unsafe class Holder
            {
                [CompareKey]
                public List<int*[]>? List { get; set; }
            }

            public unsafe interface IBuffer
            {
                int* Get();
            }
            """;
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class CloneData : Library.Buffer, IDeepCloneable<CloneData>
            {
            }

            [GenerateToString]
            [GenerateEquality]
            [GenerateCompareTo]
            public partial class Data : Library.Holder
            {
            }

            [GenerateDelegateTo]
            public partial class Facade
            {
                [DelegateTo]
                private readonly Library.IBuffer buffer;

                public Facade(Library.IBuffer buffer) => this.buffer = buffer;
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemsWithUnsafeLibrary(librarySource, source);

        // Assert
        Assert.All(problems, static x => Assert.Equal("CS0214", x.Id));
        Assert.Equal(5, problems.Select(static x => x.Location.SourceTree?.FilePath).Distinct().Count());
    }

    [Fact]
    public void Btcc0305ReferenceOfCopiedInstanceEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Collections.Generic;
            using System.Runtime.InteropServices;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IService
            {
                void Run();
            }

            public readonly record struct ResourceGCHandle(int Id);

            [GenerateDeepClone]
            public unsafe partial class Data(IService service) : IDeepCloneable<Data>
            {
                private readonly Dictionary<int, int> map = [];

                private readonly nint handle = 1;

                private readonly nuint address = 1;

                private readonly int* pointer = null;

                private readonly delegate*<void> function = null;

                private readonly OSPlatform platform = OSPlatform.Windows;

                private readonly ResourceGCHandle resource;

                [ShallowClone]
                private readonly Dictionary<int, int> shared = [];

                [IgnoreClone]
                private readonly object gate = new();

                private Data? parent;

                public List<int> Items { get; } = [];

                public int Total => map.Count + shared.Count + (int)handle + (parent is null ? 0 : 1) + gate.GetHashCode() + (int)address + (int)pointer + (function == null ? 0 : 1) + platform.GetHashCode() + resource.Id;

                public void Run() => service.Run();

                public void Attach(Data value) => parent = value;
            }

            [GenerateDeepClone]
            public partial record DataRecord(int Id) : IDeepCloneable<DataRecord>
            {
                private readonly Dictionary<int, int> map = [];

                public int Count => map.Count;
            }

            [GenerateDeepClone]
            public unsafe partial struct DataStruct : IDeepCloneable<DataStruct>
            {
                private fixed int values[4];

                private Dictionary<int, int>? map;

                public int this[int index]
                {
                    get => map is null ? 0 : values[index];
                    set => map = new Dictionary<int, int> { [value] = value };
                }
            }

            [GenerateDeepClone]
            internal partial class RequiredData : IDeepCloneable<RequiredData>
            {
                internal required IService Service { get; init; }

                internal required RequiredData? Parent;
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafe<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0305 15 Member is not deep cloned, and its value is shared. member=[service], type=[Test.IService]",
                "BTCC0305 17 Member is not deep cloned, and its value is shared. member=[map], type=[System.Collections.Generic.Dictionary<int, int>]",
                "BTCC0305 19 Member is not deep cloned, and its value is shared. member=[handle], type=[nint]",
                "BTCC0305 21 Member is not deep cloned, and its value is shared. member=[address], type=[nuint]",
                "BTCC0305 23 Member is not deep cloned, and its value is shared. member=[pointer], type=[int*]",
                "BTCC0305 25 Member is not deep cloned, and its value is shared. member=[function], type=[delegate*<void>]",
                "BTCC0305 37 Member is not deep cloned, and its value is shared. member=[parent], type=[Test.Data?]",
                "BTCC0305 51 Member is not deep cloned, and its value is shared. member=[map], type=[System.Collections.Generic.Dictionary<int, int>]",
                "BTCC0305 61 Member is not deep cloned, and its value is shared. member=[map], type=[System.Collections.Generic.Dictionary<int, int>?]",
                "BTCC0305 73 Member is not deep cloned, and its value is shared. member=[Service], type=[Test.IService]",
                "BTCC0305 75 Member is not deep cloned, and its value is shared. member=[Parent], type=[Test.RequiredData?]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Btcc0305RecordSetterWritingIntoSharedMemberEmitsDiagnostic()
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
                public List<int>? Items;

                public List<int>? Others;
            }

            [GenerateDeepClone]
            public partial record Data : IDeepCloneable<Data>
            {
                [ShallowClone]
                private readonly Store store = new();

                private readonly object?[] values = new object?[1];

                public List<int>? Items
                {
                    get => store.Items;
                    set => store.Items = value;
                }

                [ShallowClone]
                public List<int>? SharedItems
                {
                    get => store.Items;
                    set => store.Items = value;
                }

                [IgnoreClone]
                public List<int>? IgnoredItems
                {
                    get => store.Items;
                    set => store.Items = value;
                }

                public int Count
                {
                    get => store.Items!.Count;
                    set => store.Items = new List<int>(value);
                }

                public List<int>? HelperItems
                {
                    get => store.Others;
                    set => SetOthers(value);
                }

                public List<int>? ArrayItems
                {
                    get => (List<int>?)values[0];
                    set => values[0] = value;
                }

                private void SetOthers(List<int>? value) => store.Others = value;
            }

            [GenerateDeepClone]
            public partial class ClassData : IDeepCloneable<ClassData>
            {
                [ShallowClone]
                private readonly Store store = new();

                public List<int>? Items
                {
                    get => store.Items;
                    set => store.Items = value;
                }

                public int Count
                {
                    get => store.Items!.Count;
                    set => store.Items = new List<int>(value);
                }

                private Store? linked;

                public Store? Linked
                {
                    get => linked;
                    set
                    {
                        linked = value;
                        store.Items = value!.Items;
                    }
                }
            }

            public class DataBase
            {
                [ShallowClone]
                private readonly Store store = new();

                private Store? linked;

                public Store? Linked
                {
                    get => linked;
                    set
                    {
                        linked = value;
                        store.Items = value!.Items;
                    }
                }
            }

            [GenerateDeepClone]
            public partial class DerivedData : DataBase, IDeepCloneable<DerivedData>;
            """;

        // Act
        var result = GeneratorTestHelper.Run<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0305 23 Member is not deep cloned, and its value is shared. member=[Items], type=[System.Collections.Generic.List<int>?]",
                "BTCC0305 49 Member is not deep cloned, and its value is shared. member=[HelperItems], type=[System.Collections.Generic.List<int>?]",
                "BTCC0305 70 Member is not deep cloned, and its value is shared. member=[Items], type=[System.Collections.Generic.List<int>?]",
                "BTCC0305 84 Member is not deep cloned, and its value is shared. member=[Linked], type=[Test.Store?]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Btcc0305GetOnlyListOfReferencedProjectEmitsNoDiagnostic()
    {
        // Arrange
        const string librarySource =
            """
            using System.Collections.Generic;

            namespace Library;

            public class DataBase(int id)
            {
                public int Id => id;

                public List<int> Items { get; } = [1];
            }

            public record RecordBase
            {
                public List<int> Items { get; } = [1];
            }
            """;
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class Data(int id) : Library.DataBase(id), IDeepCloneable<Data>
            {
                public Uri? Link { get; set; }
            }

            [GenerateDeepClone]
            public partial record RecordData : Library.RecordBase, IDeepCloneable<RecordData>
            {
                public Uri? Link { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafeLibrary<DeepCloneGenerator>(librarySource, source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0305 15 Member is not deep cloned, and its value is shared. member=[Link], type=[System.Uri?]",
                "BTCC0305 9 Member is not deep cloned, and its value is shared. member=[Link], type=[System.Uri?]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Btcc0305StructHoldingClonedMembersEmitsDiagnostic()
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

            public struct Raw
            {
                public static List<int>? Common;

                public List<int>? Items;

                public int[]? Codes;
            }

            public record struct Outer(Raw? Raw, string Name);

            [GenerateDeepClone]
            public partial class NewData : IDeepCloneable<NewData>
            {
                public Raw Raw { get; set; }

                public Outer? Outer { get; set; }

                public (Bag Bag, int Count) Pair { get; set; }

                [ShallowClone]
                public Raw Shared { get; set; }

                [IgnoreClone]
                public Raw Ignored { get; set; }
            }

            [GenerateDeepClone]
            public partial class PartlyExposedData : IDeepCloneable<PartlyExposedData>
            {
                private Raw raw;

                public List<int>? Items
                {
                    get => raw.Items;
                    set => raw.Items = value;
                }
            }

            [GenerateDeepClone]
            public partial class HiddenData : IDeepCloneable<HiddenData>
            {
                private Raw raw;

                private Raw hidden;

                private Raw replaced;

                private List<int>? others;

                public List<int>? Items
                {
                    get => raw.Items;
                    set => raw.Items = value;
                }

                public int[]? Codes
                {
                    get => raw.Codes;
                    set => raw.Codes = value;
                }

                public Raw Hidden => hidden;

                public List<int>? ReplacedItems
                {
                    get => replaced.Items;
                    set => replaced.Items = value;
                }

                public int CodeCount
                {
                    get => replaced.Codes!.Length;
                    set => replaced.Codes = new int[value];
                }

                public List<int>? Others
                {
                    get => others;
                    set
                    {
                        others = value;
                        replaced.Codes = null;
                    }
                }
            }

            [GenerateDeepClone]
            public partial class SharedData : IDeepCloneable<SharedData>
            {
                [ShallowClone]
                private readonly List<int>[] store = new List<int>[1];

                private (List<int>? Items, int Count) pair;

                public List<int>? Items
                {
                    get => pair.Items;
                    set
                    {
                        pair.Items = value;
                        store[0] = value!;
                    }
                }
            }

            [GenerateDeepClone]
            public partial class CopiedData(int id) : IDeepCloneable<CopiedData>
            {
                private Raw raw;

                public int Id => id;

                public List<int>? Items
                {
                    get => raw.Items;
                    set => raw.Items = value;
                }

                public int[]? Codes
                {
                    get => raw.Codes;
                    set => raw.Codes = value;
                }
            }

            [GenerateDeepClone]
            public partial struct Link : IDeepCloneable<Link>
            {
                public LinkedData? Target { get; set; }
            }

            [GenerateDeepClone]
            public partial class LinkedData : IDeepCloneable<LinkedData>
            {
                private Link? link;

                public Link? Link => link;

                public void SetLink(Link value) => link = value;
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0305 108 Member is not deep cloned, and its value is shared. member=[pair], type=[(System.Collections.Generic.List<int>? Items, int Count)]",
                "BTCC0305 110 Member is not deep cloned, and its value is shared. member=[Items], type=[System.Collections.Generic.List<int>?]",
                "BTCC0305 124 Member is not deep cloned, and its value is shared. member=[raw], type=[Test.Raw]",
                "BTCC0305 150 Member is not deep cloned, and its value is shared. member=[link], type=[Test.Link?]",
                "BTCC0305 29 Member is not deep cloned, and its value is shared. member=[Raw], type=[Test.Raw]",
                "BTCC0305 31 Member is not deep cloned, and its value is shared. member=[Outer], type=[Test.Outer?]",
                "BTCC0305 33 Member is not deep cloned, and its value is shared. member=[Pair], type=[(Test.Bag Bag, int Count)]",
                "BTCC0305 45 Member is not deep cloned, and its value is shared. member=[raw], type=[Test.Raw]",
                "BTCC0305 59 Member is not deep cloned, and its value is shared. member=[hidden], type=[Test.Raw]",
                "BTCC0305 61 Member is not deep cloned, and its value is shared. member=[replaced], type=[Test.Raw]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Btcc0305StructWithoutClonedMembersEmitsNoDiagnostic()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public struct Raw
            {
                public List<int>? Items;

                public int[]? Codes;
            }

            public readonly record struct Name(string Value, int Length, Guid? Id);

            public struct Shared
            {
                public static List<int> Items { get; } = [];
            }

            [GenerateDeepClone]
            public partial class ValueData : IDeepCloneable<ValueData>
            {
                public Name Name { get; set; }

                public Shared Shared { get; set; }

                public (string Name, int Count) Pair { get; set; }

                public KeyValuePair<string, int> Entry { get; set; }

                public ArraySegment<int> Segment { get; set; }

                public DateTime? Time { get; set; }
            }

            [GenerateDeepClone]
            public partial record ExposedData : IDeepCloneable<ExposedData>
            {
                private Raw raw;

                private (List<int>? Items, int Count) pair;

                public List<int>? PairItems
                {
                    get => pair.Items;
                    set => pair.Items = value;
                }

                public List<int>? Items
                {
                    get => raw.Items;
                    set => raw.Items = value;
                }

                public int[]? Codes
                {
                    get => raw.Codes;
                    set => raw.Codes = value;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Empty(result.GeneratorDiagnostics);
    }

    [Fact]
    public void Btcc0305StructContainingItselfEmitsNoDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public struct Node
            {
                public Node? Next;
            }

            public struct Nest<T>
            {
                public Nest<Nest<T>>? Next;
            }

            [GenerateDeepClone]
            public partial class Data : IDeepCloneable<Data>
            {
                public Node Node { get; set; }

                public Nest<int> Nest { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<DeepCloneGenerator>(source);

        // Assert
        Assert.All(result.CompilationErrors, static x => Assert.Equal("CS0523", x.Id));
        Assert.Empty(result.GeneratorDiagnostics);
    }

    [Fact]
    public void Btcc0306NonPublicReferenceEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;
            using System.Runtime.InteropServices;
            using BunnyTail.CommonCode;

            namespace Test;

            public abstract class Base
            {
                private readonly Dictionary<int, int> baseMap = [];

                private readonly List<Item> baseItems = [];

                private readonly List<Item.Part> baseParts = [];

                public Dictionary<int, int> PublicMap = [];

                public Dictionary<int, int> SettableMap { get; set; } = [];

                protected Uri? BaseTag { get; set; }

                public int BaseTotal => baseMap.Count + baseItems.Count + baseParts.Count;

                private sealed class Item
                {
                    public sealed class Part;
                }
            }

            [GenerateDeepClone]
            public abstract unsafe partial class Middle : Base, IDeepCloneable<Middle>
            {
                [IgnoreClone]
                private readonly int* ignoredPointer = null;

                private readonly object gate = new();

                public int Hash => gate.GetHashCode() + (int)ignoredPointer;
            }

            [GenerateDeepClone]
            public unsafe partial class Data : Middle, IDeepCloneable<Data>
            {
                private nint handle;

                private GCHandle? pin;

                private int* pointer;

                private Data? parent;

                private IDeepCloneable<Base>? child;

                private readonly Uri link = new("http://localhost/");

                [ShallowClone]
                private readonly Uri shared = new("http://localhost/");

                [IgnoreClone]
                private readonly Uri ignored = new("http://localhost/");

                private readonly Uri shown = new("http://localhost/");

                public Uri Shown => shown;

                public Data? Next;

                public int* PublicPointer;

                public delegate*<void> PublicFunction;

                internal Uri? Internal { get; set; }

                public string State => $"{handle}{pin}{(nint)pointer}{parent}{child}{link}{shared}{ignored}";

                public void Fill()
                {
                    handle = 1;
                    pin = default(GCHandle);
                    pointer = (int*)1;
                    parent = this;
                    child = null;
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafe<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0305 16 Member is not deep cloned, and its value is shared. member=[PublicMap], type=[System.Collections.Generic.Dictionary<int, int>]",
                "BTCC0305 62 Member is not deep cloned, and its value is shared. member=[shown], type=[System.Uri]",
                "BTCC0306 10 Member value is not cloned. member=[baseMap], type=[Test.Base]",
                "BTCC0306 12 Member value is not cloned. member=[baseItems], type=[Test.Base]",
                "BTCC0306 14 Member value is not cloned. member=[baseParts], type=[Test.Base]",
                "BTCC0306 20 Member value is not cloned. member=[BaseTag], type=[Test.Base]",
                "BTCC0306 36 Member value is not cloned. member=[gate], type=[Test.Middle]",
                "BTCC0306 44 Member value is not cloned. member=[handle], type=[Test.Data]",
                "BTCC0306 46 Member value is not cloned. member=[pin], type=[Test.Data]",
                "BTCC0306 48 Member value is not cloned. member=[pointer], type=[Test.Data]",
                "BTCC0306 50 Member value is not cloned. member=[parent], type=[Test.Data]",
                "BTCC0306 52 Member value is not cloned. member=[child], type=[Test.Data]",
                "BTCC0306 54 Member value is not cloned. member=[link], type=[Test.Data]",
                "BTCC0306 66 Member value is not cloned. member=[Next], type=[Test.Data]",
                "BTCC0306 72 Member value is not cloned. member=[Internal], type=[Test.Data]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Btcc0306ReferenceToRelatedTypeEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface INode : IDeepCloneable<INode>;

            [GenerateDeepClone]
            public partial class Element : IDeepCloneable<Element>;

            [GenerateDeepClone]
            public partial class Data : Element, INode, IDeepCloneable<Data>
            {
                private Element? owner;

                private Leaf? leaf;

                private INode? next;

                private Other? other;

                public string State => $"{owner}{leaf}{next}{other}";

                public void Fill()
                {
                    owner = null;
                    leaf = null;
                    next = null;
                    other = null;
                }

                INode IDeepCloneable<INode>.DeepClone() => DeepClone();
            }

            public class Leaf : Data, IDeepCloneable<Leaf>
            {
                Leaf IDeepCloneable<Leaf>.DeepClone() => this;
            }

            [GenerateDeepClone]
            public partial class Other : IDeepCloneable<Other>;

            [GenerateDeepClone]
            public partial class Shape : IDeepCloneable<Shape>
            {
                private Circle? circle;

                public bool IsEmpty => circle is null;

                public void Fill() => circle = null;
            }

            [GenerateDeepClone]
            public partial class Circle : Shape, IDeepCloneable<Circle>;

            [GenerateDeepClone]
            public partial class Holder<T> : IDeepCloneable<Holder<T>>
                where T : Holder<T>, IDeepCloneable<T>
            {
                private T? item;

                public bool IsEmpty => item is null;

                public void Fill() => item = null;
            }
            """;

        // Act
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DeepCloneGenerator>(source);

        // Assert
        Assert.Equal(
            [
                "BTCC0306 13 Member value is not cloned. member=[owner], type=[Test.Data]",
                "BTCC0306 15 Member value is not cloned. member=[leaf], type=[Test.Data]",
                "BTCC0306 17 Member value is not cloned. member=[next], type=[Test.Data]",
                "BTCC0306 45 Member value is not cloned. member=[circle], type=[Test.Shape]",
                "BTCC0306 59 Member value is not cloned. member=[item], type=[Test.Holder<T>]"
            ],
            diagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0301UnionEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial union Data(int, string) : IDeepCloneable<Data>;

            [GenerateDeepClone]
            public union NonPartial(int, string);
            """;

        // Act
        var diagnostics = GeneratorTestHelper.GetDiagnosticsWithLanguageVersion<DeepCloneGenerator>(LanguageVersion.CSharp15, source);

        // Assert
        Assert.Equal(
            [
                "BTCC0301 6 [GenerateDeepClone] cannot be used on a union. type=[Data]",
                "BTCC0301 9 [GenerateDeepClone] cannot be used on a union. type=[NonPartial]"
            ],
            diagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0307ElementsOfBaseTypeEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Collections;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class StackData : Stack<int>, IDeepCloneable<StackData>;

            [GenerateDeepClone]
            public partial class ArrayListData : ArrayList, IDeepCloneable<ArrayListData>;

            [GenerateDeepClone]
            public partial class ReadOnlyData() : ReadOnlyCollection<int>([1]), IDeepCloneable<ReadOnlyData>;

            [GenerateDeepClone]
            public partial class ReadOnlyDictionaryData() : ReadOnlyDictionary<int, int>(new Dictionary<int, int>()), IDeepCloneable<ReadOnlyDictionaryData>;

            [GenerateDeepClone]
            public partial class ReadOnlySetData() : ReadOnlySet<int>(new HashSet<int>()), IDeepCloneable<ReadOnlySetData>;

            public class ListBase : List<int>;

            [GenerateDeepClone]
            public partial class ListData(int capacity) : ListBase, IDeepCloneable<ListData>
            {
                public int Initial => capacity;
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(
            [
                "BTCC0307 10 Elements held by the base type are not cloned. type=[Test.StackData], base=[System.Collections.Generic.Stack<int>]",
                "BTCC0307 13 Elements held by the base type are not cloned. type=[Test.ArrayListData], base=[System.Collections.ArrayList]",
                "BTCC0307 16 Elements held by the base type are not cloned. type=[Test.ReadOnlyData], base=[System.Collections.ObjectModel.ReadOnlyCollection<int>]",
                "BTCC0307 19 Elements held by the base type are not cloned. type=[Test.ReadOnlyDictionaryData], base=[System.Collections.ObjectModel.ReadOnlyDictionary<int, int>]",
                "BTCC0307 22 Elements held by the base type are not cloned. type=[Test.ReadOnlySetData], base=[System.Collections.ObjectModel.ReadOnlySet<int>]",
                "BTCC0307 27 Elements held by the base type are not cloned. type=[Test.ListData], base=[System.Collections.Generic.List<int>]"
            ],
            result.GeneratorDiagnostics.Select(static x => Format(x)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Btcc0307CollectionStoringElementsInOwnMembersEmitsNoDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDeepClone]
            public partial class SourceData : IReadOnlyCollection<int>, ICollection, IDeepCloneable<SourceData>
            {
                public List<int> List { get; } = [];

                public int Count => List.Count;

                public bool IsSynchronized => false;

                public object SyncRoot => typeof(SourceData);

                public void CopyTo(Array array, int index)
                {
                }

                public IEnumerator<int> GetEnumerator() => List.GetEnumerator();

                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            }

            [GenerateDeepClone]
            public partial class ExceptionData(int code) : Exception, IDeepCloneable<ExceptionData>
            {
                public int Code => code;
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<DeepCloneGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Empty(result.GeneratorDiagnostics);
    }

    private static string Format(Diagnostic diagnostic) =>
        $"{diagnostic.Id} {diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1} {diagnostic.GetMessage(CultureInfo.InvariantCulture)}";

    // ------------------------------------------------------------
    // DelegateTo (04xx)
    // ------------------------------------------------------------

    [Fact]
    public void Btcc0401NonPartialDelegateToEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DelegateToGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IContract
            {
                void Run();
            }

            [GenerateDelegateTo]
            public class Data
            {
                [DelegateTo]
                private readonly IContract inner = default!;
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0401");
    }

    [Fact]
    public void Btcc0402InvalidInterfaceTypeEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DelegateToGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IContract
            {
                void Run();
            }

            public sealed class NotAnImplementation
            {
            }

            [GenerateDelegateTo]
            public partial class Data
            {
                [DelegateTo(InterfaceType = typeof(IContract))]
                private readonly NotAnImplementation inner = default!;
            }
            """);

        var diagnostic = Assert.Single(diagnostics, static x => x.Id == "BTCC0402");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    }

    [Fact]
    public void Btcc0403NoDelegateFieldEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DelegateToGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateDelegateTo]
            public partial class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0403");
    }

    [Fact]
    public void Btcc0404SharedInterfaceEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DelegateToGenerator>(
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface INamed
            {
                string Name { get; }
            }

            public interface IReader : IList<int>, INamed
            {
            }

            public interface IWriter : IList<int>, INamed
            {
            }

            [GenerateDelegateTo]
            public partial class Channel : IReader, IWriter
            {
                [DelegateTo]
                private readonly IReader reader = default!;

                [DelegateTo]
                private IWriter Writer { get; } = default!;
            }
            """);

        Assert.Collection(
            diagnostics.OrderBy(static x => x.GetMessage(CultureInfo.InvariantCulture), StringComparer.Ordinal),
            static x => Assert.Equal("Interface is delegated only to the first member. type=[Channel], interface=[System.Collections.Generic.IList<int>], member=[Writer]", x.GetMessage(CultureInfo.InvariantCulture)),
            static x => Assert.Equal("Interface is delegated only to the first member. type=[Channel], interface=[Test.INamed], member=[Writer]", x.GetMessage(CultureInfo.InvariantCulture)));
        Assert.All(diagnostics, static x =>
        {
            Assert.Equal("BTCC0404", x.Id);
            Assert.Equal(DiagnosticSeverity.Warning, x.Severity);
            Assert.Equal(26, x.Location.GetLineSpan().StartLinePosition.Line);
        });
    }

    [Fact]
    public void Btcc0404SharedInterfaceWithSameMemberEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DelegateToGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IFirst
            {
                void Close();
            }

            public interface ISecond
            {
                void Close();
            }

            public sealed class Part : IFirst, ISecond
            {
                public void Close()
                {
                }
            }

            [GenerateDelegateTo]
            public partial class Data : IFirst, ISecond
            {
                [DelegateTo]
                private readonly Part part = new();

                [DelegateTo]
                private readonly ISecond second = new Part();
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Interface is delegated only to the first member. type=[Data], interface=[Test.ISecond], member=[second]", diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void DelegateToMembersWithoutSharedInterfaceEmitsNoDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<DelegateToGenerator>(
            """
            using System;
            using System.Collections.Generic;
            using BunnyTail.CommonCode;

            namespace Test;

            public interface IMarker
            {
            }

            public interface IReader : IDisposable, IMarker
            {
                void Close();
            }

            public interface IWriter : IDisposable, IMarker
            {
                void Close();
            }

            [GenerateDelegateTo]
            public partial class Channel : IReader, IWriter
            {
                [DelegateTo]
                private readonly IReader reader = default!;

                [DelegateTo]
                private readonly IWriter writer = default!;

                public void Dispose()
                {
                    reader.Dispose();
                    writer.Dispose();
                }
            }

            [GenerateDelegateTo]
            public partial class Items : IList<int>, IReadOnlyList<int>
            {
                [DelegateTo]
                private readonly List<int> items = [];
            }

            [GenerateDelegateTo]
            public partial class Data<T> : IReader, IWriter
                where T : IReader, IWriter
            {
                [DelegateTo]
                private readonly T part = default!;
            }
            """);

        Assert.Empty(diagnostics);
    }

    // ------------------------------------------------------------
    // CompareTo (05xx)
    // ------------------------------------------------------------

    [Fact]
    public void Btcc0501NonPartialCompareToEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<CompareToGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateCompareTo]
            public class Data
            {
                [CompareKey]
                public int Id { get; set; }
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0501");
    }

    [Fact]
    public void Btcc0502KeyNotComparableEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            public struct Plain
            {
                public int Value { get; set; }
            }

            public sealed class SealedPlain
            {
            }

            public class OpenPlain
            {
            }

            public class Animal : IComparable<Animal>
            {
                public int CompareTo(Animal? other) => 0;
            }

            public sealed class Dog : Animal
            {
            }

            [GenerateCompareTo]
            public unsafe partial class Data
            {
                [CompareKey(Order = 1)]
                public Plain Struct { get; set; }

                [CompareKey(Order = 2)]
                public SealedPlain? Sealed { get; set; }

                [CompareKey(Order = 3)]
                public int[]? Array { get; set; }

                [CompareKey(Order = 4)]
                public KeyValuePair<int, int> Pair { get; set; }

                [CompareKey(Order = 5)]
                public OpenPlain? Open { get; set; }

                [CompareKey(Order = 6)]
                public int? Nullable { get; set; }

                [CompareKey(Order = 7)]
                public string? Text { get; set; }

                [CompareKey(Order = 8)]
                public DayOfWeek Day { get; set; }

                [CompareKey(Order = 9)]
                public Dog? Pet { get; set; }

                [CompareKey(Order = 10)]
                public (int, string) Tuple { get; set; }

                [CompareKey(Order = 11)]
                public int* Pointer { get; set; }

                [CompareKey(Order = 12)]
                public delegate*<void> Function { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunWithUnsafe<CompareToGenerator>(source);

        // Assert
        Assert.Equal(6, result.Problems.Count);
        Assert.All(result.Problems, static x => Assert.Equal("BTCC0502", x.Id));
        foreach (var name in new[] { "Struct", "Sealed", "Array", "Pair", "Pointer", "Function" })
        {
            Assert.Contains(result.Problems, x => x.GetMessage(CultureInfo.InvariantCulture).Contains($"member=[{name}]", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TypeParameterAllowingRefStructEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Collections.Generic;

            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            [GenerateEquality]
            [GenerateCompareTo]
            public ref partial struct Data<T, TOther>
                where T : allows ref struct
            {
                public T Value { get; set; }

                [CompareKey(Order = 1)]
                [IgnoreToString]
                [IgnoreEquality]
                public T Key { get; set; }

                [CompareKey(Order = 2)]
                public TOther Other { get; set; }

                public Func<T>? Factory { get; set; }
            }

            [GenerateEquality(DeepCollectionEquality = true)]
            public partial class Elements<T, TOther>
                where T : allows ref struct
            {
                public IEnumerable<T>? Items { get; set; }

                public IEnumerable<TOther>? Others { get; set; }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblems(source);

        // Assert
        Assert.Equal(
            [
                "BTCC0107: Member of a ref struct or pointer type cannot be written, exclude it with [IgnoreToString]. member=[Value], type=[T]",
                "BTCC0202: Property of a ref struct or pointer type cannot be compared, exclude it with [IgnoreEquality]. property=[Items], type=[System.Collections.Generic.IEnumerable<T>?]",
                "BTCC0202: Property of a ref struct or pointer type cannot be compared, exclude it with [IgnoreEquality]. property=[Value], type=[T]",
                "BTCC0502: Key type implements neither IComparable<T> nor IComparable, or is a ref struct, and cannot be compared. member=[Key], type=[T]"
            ],
            problems.Select(static x => $"{x.Id}: {x.GetMessage(CultureInfo.InvariantCulture)}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Btcc0502RefStructKeyEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System;
            using BunnyTail.CommonCode;

            namespace Test;

            public readonly ref struct Key : IComparable<Key>
            {
                public int CompareTo(Key other) => 0;
            }

            [GenerateCompareTo]
            public ref partial struct Data
            {
                [CompareKey]
                public Key Key { get; set; }

                [CompareKey]
                public int Id { get; set; }
            }
            """;

        // Act
        var result = GeneratorTestHelper.Run<CompareToGenerator>(source);

        // Assert
        Assert.Empty(result.CompilationErrors);
        Assert.Equal(["BTCC0502 15 Key type implements neither IComparable<T> nor IComparable, or is a ref struct, and cannot be compared. member=[Key], type=[Test.Key]"], result.GeneratorDiagnostics.Select(static x => Format(x)));
    }

    [Fact]
    public void Btcc0503NoCompareKeyEmitsDiagnostic()
    {
        var diagnostics = GeneratorTestHelper.GetDiagnostics<CompareToGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateCompareTo]
            public partial class Data
            {
                public int Id { get; set; }
            }
            """);

        Assert.Contains(diagnostics, static x => x.Id == "BTCC0503");
    }

    [Fact]
    public void ValidCompareToGeneratesSource()
    {
        var generated = GeneratorTestHelper.GetGeneratedSource<CompareToGenerator>(
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateCompareTo]
            public partial class Data
            {
                [CompareKey]
                public int Id { get; set; }
            }
            """);

        Assert.Contains("CompareTo", generated, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------
    // Reporting
    // ------------------------------------------------------------

    [Fact]
    public void DiagnosticIsReportedInSource()
    {
        // Arrange
        const string source =
            """
            using BunnyTail.CommonCode;

            namespace Test;

            [GenerateToString]
            public class Data
            {
                public int Id { get; set; }
            }
            """;

        // Act
        var diagnostics = GeneratorTestHelper.GetDiagnostics<ToStringGenerator>(source);

        // Assert
        var diagnostic = Assert.Single(diagnostics, static x => x.Id == "BTCC0101");
        Assert.True(diagnostic.Location.IsInSource);
    }

    [Fact]
    public void ErrorsCannotBeSuppressed()
    {
        // Arrange
        var descriptors = typeof(ToStringGenerator).Assembly.GetType("BunnyTail.CommonCode.Generator.Diagnostics", throwOnError: true)!
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(static x => x.PropertyType == typeof(DiagnosticDescriptor))
            .Select(static x => (DiagnosticDescriptor)x.GetValue(null)!)
            .ToList();

        // Assert
        Assert.All(
            descriptors.Where(static x => x.DefaultSeverity == DiagnosticSeverity.Error),
            static x => Assert.Equal([WellKnownDiagnosticTags.NotConfigurable, WellKnownDiagnosticTags.Compiler], x.CustomTags));
    }
}
