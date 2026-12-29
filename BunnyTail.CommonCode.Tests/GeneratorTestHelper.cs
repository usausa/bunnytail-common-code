namespace BunnyTail.CommonCode;

using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Loader;

using BunnyTail.CommonCode.Generator;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

using SourceGenerateHelper.Testing;

public enum LibraryForm
{
    Project,
    OtherFrameworkProject,
    ReferenceAssembly
}

internal static class GeneratorTestHelper
{
    private static GeneratorTestRunner Runner<TGenerator>()
        where TGenerator : IIncrementalGenerator, new()
        => GeneratorTestRunner
            .For<TGenerator>()
            .WithReference(typeof(GenerateEqualityAttribute).Assembly)
            .WithDiagnosticPrefix("BTCC");

    public static IReadOnlyList<Diagnostic> GetDiagnostics<TGenerator>(string source)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().GetDiagnostics(source);

    public static IReadOnlyList<Diagnostic> GetDiagnosticsWithLanguageVersion<TGenerator>(LanguageVersion version, string source)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().WithLanguageVersion(version).GetDiagnostics(source);

    public static IReadOnlyList<Diagnostic> GetDiagnosticsAll<TGenerator>(string source)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().GetDiagnosticsAll(source);

    public static string GetGeneratedSource<TGenerator>(string source)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().GetGeneratedSource(source);

    public static GeneratorTestResult Run<TGenerator>(string source)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().Run(source);

    public static GeneratorTestResult RunWithUnsafe<TGenerator>(string source)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().WithAllowUnsafe().Run(source);

    public static GeneratorTestResult RunWithUnsafeLibrary<TGenerator>(string librarySource, string source)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().WithReference(CreateUnsafeLibrary(librarySource)).Run(source);

    public static GeneratorTestResult RunWithOtherGenerator<TGenerator>(string otherSource, string source)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().WithGeneratedSource(otherSource).Run(source);

    public static GeneratorTestResult RunWithOption<TGenerator>(string name, string value, string source)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().WithGlobalOption($"build_property.{name}", value).Run(source);

    private static IIncrementalGenerator[] AllGenerators =>
    [
        new ToStringGenerator(),
        new EqualityGenerator(),
        new DeepCloneGenerator(),
        new DelegateToGenerator(),
        new CompareToGenerator()
    ];

    private static GeneratorTestRunner AllRunner() =>
        new GeneratorTestRunner(AllGenerators)
            .WithReference(typeof(GenerateEqualityAttribute).Assembly);

    public static IReadOnlyList<Diagnostic> GetProblems(string source) =>
        AllRunner().GetProblems(source);

    public static IReadOnlyList<string> GetProblemIds(string source) =>
        [.. AllRunner().GetProblems(source).Select(static x => x.Id)];

    public static IReadOnlyList<string> GetProblemIdsWithLanguageVersion(LanguageVersion version, string source) =>
        [.. AllRunner().WithLanguageVersion(version).GetProblems(source).Select(static x => x.Id)];

    public static IReadOnlyList<Diagnostic> GetProblemsWithUnsafeLibrary(string librarySource, string source) =>
        AllRunner().WithReference(CreateUnsafeLibrary(librarySource)).GetProblems(source);

    private static CompilationReference CreateUnsafeLibrary(string source)
    {
        var (_, library) = AllRunner().WithAssemblyName("Library").WithAllowUnsafe().CreateDriver(source);
        return library.ToMetadataReference();
    }

    public static string GetAllGeneratedSource(string source) =>
        AllRunner().Run(source).AllGeneratedText;

    public static string GetAllGeneratedSourceWithUnsafe(string source) =>
        AllRunner().WithAllowUnsafe().VerifyCompiles().Run(source).AllGeneratedText;

    public static string GetAllGeneratedSourceWithOtherGenerator(string otherSource, string source) =>
        AllRunner().WithGeneratedSource(otherSource).VerifyCompiles().Run(source).AllGeneratedText;

    // Compiles the source with all generators and returns the result of Test.Program.Run()
    public static string Execute(string source) =>
        Invoke(AllRunner().Run(source).LoadAssembly());

    public static string ExecuteWithOption(string name, string value, string source) =>
        Invoke(AllRunner().WithGlobalOption($"build_property.{name}", value).Run(source).LoadAssembly());

    public static string ExecuteWithUnsafe(string source) =>
        Invoke(AllRunner().WithAllowUnsafe().Run(source).LoadAssembly());

    public static string ExecuteWithLanguageVersion(LanguageVersion version, string source) =>
        Invoke(AllRunner().WithLanguageVersion(version).Run(source).LoadAssembly());

    public static string ExecuteWithOtherGenerator(string otherSource, string source) =>
        Invoke(AllRunner().WithGeneratedSource(otherSource).Run(source).LoadAssembly());

    public static string ExecuteWithLibrary(string librarySource, string source, LibraryForm form, string? otherSource = null)
    {
        var (_, library) = AllRunner().WithAssemblyName("Library").CreateDriver(librarySource);
        var context = new AssemblyLoadContext(null, isCollectible: true);
        Load(context, library);

        MetadataReference reference = form switch
        {
            LibraryForm.Project => library.ToMetadataReference(),
            LibraryForm.OtherFrameworkProject => WithOwnReference(library).ToMetadataReference(),
            _ => CreateReferenceAssembly(library)
        };
        var runner = AllRunner().WithReference(reference);
        return Invoke((otherSource is null ? runner : runner.WithGeneratedSource(otherSource)).Run(source).LoadAssembly(context));
    }

    private static Compilation WithOwnReference(Compilation library)
    {
        var path = typeof(GenerateEqualityAttribute).Assembly.Location;
        var reference = library.References.Single(x => x.Display == path);
        return library.ReplaceReference(reference, MetadataReference.CreateFromFile(path));
    }

    public static IReadOnlyList<Diagnostic> GetDiagnosticsWithOldReferenceAssembly<TGenerator>(string librarySource, string source)
        where TGenerator : IIncrementalGenerator, new()
    {
        var (_, library) = Runner<TGenerator>().WithAssemblyName("Library").CreateDriver(librarySource);
        var tree = library.SyntaxTrees.Single();
        var options = ((CSharpParseOptions)tree.Options).WithFeatures([KeyValuePair.Create("noRefSafetyRulesAttribute", "true")]);
        library = library.ReplaceSyntaxTree(tree, tree.WithRootAndOptions(tree.GetRoot(), options));

        var (driver, compilation) = Runner<TGenerator>().CreateDriver(source);
        driver.RunGeneratorsAndUpdateCompilation(compilation.AddReferences(CreateReferenceAssembly(library)), out _, out var diagnostics);
        return diagnostics;
    }

    private static PortableExecutableReference CreateReferenceAssembly(Compilation compilation)
    {
        using var stream = new MemoryStream();
        var emitResult = compilation.Emit(stream, options: new EmitOptions(metadataOnly: true, includePrivateMembers: false));
        Assert.True(emitResult.Success, String.Join(Environment.NewLine, emitResult.Diagnostics));

        return MetadataReference.CreateFromImage(stream.ToArray());
    }

    private static void Load(AssemblyLoadContext context, Compilation compilation)
    {
        using var stream = new MemoryStream();
        var emitResult = compilation.Emit(stream);
        Assert.True(emitResult.Success, String.Join(Environment.NewLine, emitResult.Diagnostics));

        stream.Position = 0;
        context.LoadFromStream(stream);
    }

    private static string Invoke(Assembly assembly) =>
        (string)assembly.GetType("Test.Program", throwOnError: true)!.GetMethod("Run")!.Invoke(null, null)!;

    public static IReadOnlyList<string> GetProblemIdsWithoutImplementationOutput(string source) =>
        [.. AllRunner().WithDisabledOutputs(IncrementalGeneratorOutputKind.Implementation).GetProblems(source).Select(static x => x.Id)];

    public static IncrementalRunResult RunIncremental<TGenerator>(string source, string addedSource)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().WithTracking().RunIncremental(source, addedSource);

    public static IncrementalRunResult RunIncrementalEdit<TGenerator>(string source, string editedSource)
        where TGenerator : IIncrementalGenerator, new()
        => Runner<TGenerator>().WithTracking().RunIncrementalEdit(source, editedSource);
}
