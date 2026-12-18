using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// The PDF boundary, written down as the properties that are actually true. PdfPig is compiled into the API assembly
/// with the worker, so "the serving assembly does not link the parser" would be a false claim; what is true, and what
/// these tests hold, is that nothing on a request path reaches the parser in this process. The reader that a request
/// uses is in an assembly that does not link the parser at all, its only text source is the one that starts a child,
/// and the parser's entry point has exactly one caller: the dispatch at startup, before the web host exists.
///
/// Every production assembly beside this one is read, not a list written here. The interface the reader depends on is
/// declared in Application, so a scan of Infrastructure and the API would have missed an implementation added in the
/// assembly that owns the interface - which is where somebody would put one.
///
/// The stronger version of this, if it is ever wanted, is a worker assembly of its own so the API process never loads
/// PdfPig at all. That is a deployment decision for the owner, not a diagram to draw: evidence/SP-005-import.md records
/// it in plain words.
/// </summary>
public sealed class PdfWorkerBoundaryTests
{
    /// <summary>Every assembly that ships, found beside this one, with the test assemblies left out.</summary>
    private static List<(string Name, string Path)> ProductionAssemblies()
    {
        var assemblies = Directory
            .EnumerateFiles(AppContext.BaseDirectory, "SanfBox.*.dll")
            .Select(path => (Name: Path.GetFileNameWithoutExtension(path), Path: path))
            .Where(assembly => !assembly.Name.StartsWith("SanfBox.Tests.", StringComparison.Ordinal))
            .OrderBy(assembly => assembly.Name, StringComparer.Ordinal)
            .ToList();

        foreach (var expected in new[] { "SanfBox.Api", "SanfBox.Application", "SanfBox.Cli", "SanfBox.Domain", "SanfBox.Infrastructure" })
        {
            Assert.True(
                assemblies.Any(assembly => assembly.Name == expected),
                expected + " is not beside this assembly, so these checks would read less than they claim");
        }

        return assemblies;
    }

    private static bool NamesTheParser(string name) =>
        name.Contains("PdfPig", StringComparison.OrdinalIgnoreCase) || name.Contains("UglyToad", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void NoAssemblyButTheApiLinksThePdfParser()
    {
        var linked = new List<string>();

        foreach (var (name, path) in ProductionAssemblies())
        {
            if (name == "SanfBox.Api")
            {
                continue;
            }

            using var module = ModuleDefinition.ReadModule(path);
            linked.AddRange(module.AssemblyReferences
                .Select(reference => reference.Name)
                .Where(NamesTheParser)
                .Select(parser => name + " links " + parser));
        }

        Assert.True(linked.Count == 0, $"an assembly outside the API links the PDF parser: {string.Join(", ", linked)}");

        // And the parser is where this says it is: without this the check above would pass just as quietly on a scan
        // that could not see an assembly reference at all.
        using var api = ModuleDefinition.ReadModule(Path.Combine(AppContext.BaseDirectory, "SanfBox.Api.dll"));
        Assert.Contains(api.AssemblyReferences, reference => NamesTheParser(reference.Name));
    }

    [Fact]
    public void TheReadersOnlyTextSourceIsTheOneThatStartsAChildProcess()
    {
        var declarations = new List<string>();
        var implementations = new List<(string Assembly, string Type)>();
        var calls = new List<string>();

        foreach (var (name, path) in ProductionAssemblies())
        {
            // The module stays open while the bodies are read: Cecil reads lazily, so a disposed module has no bodies.
            using var module = ModuleDefinition.ReadModule(path);

            declarations.AddRange(module.GetTypes()
                .Where(type => type.IsInterface && type.Name == "IPdfTextSource")
                .Select(type => name + "::" + type.FullName));

            foreach (var type in module.GetTypes().Where(type => type.Interfaces.Any(entry => entry.InterfaceType.Name == "IPdfTextSource")))
            {
                implementations.Add((name, type.Name));

                // Every method of the implementation, because the launch happens one call down from ReadAsync.
                foreach (var method in type.Methods.Where(method => method.HasBody))
                {
                    calls.AddRange(method.Body.Instructions
                        .Where(instruction => instruction.Operand is MethodReference)
                        .Select(instruction => (MethodReference)instruction.Operand)
                        .Select(reference => reference.DeclaringType.FullName + "::" + reference.Name));
                }
            }
        }

        // One interface, so the implementations counted below are implementations of the same thing.
        Assert.Single(declarations);

        var only = Assert.Single(implementations);
        Assert.Equal("PdfWorkerTextSource", only.Type);
        Assert.Equal("SanfBox.Infrastructure", only.Assembly);

        // And that implementation is a process launch, not a parse in place.
        Assert.Contains(calls, call => call.Contains("System.Diagnostics.Process", StringComparison.Ordinal));
        Assert.DoesNotContain(calls, call => call.Contains("PdfDocument", StringComparison.Ordinal));
    }

    [Fact]
    public void TheParsersEntryPointHasExactlyOneCallerAndItIsTheStartupDispatch()
    {
        var callers = new List<string>();

        foreach (var (name, path) in ProductionAssemblies())
        {
            using var module = ModuleDefinition.ReadModule(path);

            foreach (var type in module.GetTypes())
            {
                foreach (var method in type.Methods.Where(method => method.HasBody))
                {
                    callers.AddRange(method.Body.Instructions
                        .Where(instruction => instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt)
                        .Select(instruction => instruction.Operand)
                        .OfType<MethodReference>()
                        // Every entry point the worker offers, not only the one it has today.
                        .Where(reference => reference.DeclaringType.Name == "PdfWorker" && reference.Name.StartsWith("Run", StringComparison.Ordinal))
                        .Select(reference => name + "::" + type.Name + "::" + method.Name + " calls " + reference.Name));
                }
            }
        }

        var only = Assert.Single(callers);
        Assert.Contains("<Main>$", only, StringComparison.Ordinal);
    }
}
