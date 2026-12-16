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
/// The stronger version of this, if it is ever wanted, is a worker assembly of its own so the API process never loads
/// PdfPig at all. That is a deployment decision for the owner, not a diagram to draw: evidence/SP-005-import.md records
/// it in plain words.
/// </summary>
public sealed class PdfWorkerBoundaryTests
{
    private static string AssemblyPath(string name)
    {
        var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == name);
        if (loaded is not null)
        {
            return loaded.Location;
        }

        return Path.Combine(AppContext.BaseDirectory, name + ".dll");
    }

    [Fact]
    public void TheAssemblyARequestPathRunsInDoesNotLinkThePdfParser()
    {
        using var infrastructure = ModuleDefinition.ReadModule(AssemblyPath("SanfBox.Infrastructure"));

        var linked = infrastructure.AssemblyReferences
            .Select(reference => reference.Name)
            .Where(name => name.Contains("PdfPig", StringComparison.OrdinalIgnoreCase) || name.Contains("UglyToad", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.True(linked.Count == 0, $"SanfBox.Infrastructure links the PDF parser: {string.Join(", ", linked)}");
    }

    [Fact]
    public void TheReadersOnlyTextSourceIsTheOneThatStartsAChildProcess()
    {
        var implementations = new List<(string Assembly, string Type)>();
        var calls = new List<string>();

        foreach (var name in new[] { "SanfBox.Infrastructure", "SanfBox.Api" })
        {
            // The module stays open while the bodies are read: Cecil reads lazily, so a disposed module has no bodies.
            using var module = ModuleDefinition.ReadModule(AssemblyPath(name));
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

        var only = Assert.Single(implementations);
        Assert.Equal("PdfWorkerTextSource", only.Type);

        // And that implementation is a process launch, not a parse in place.
        Assert.Contains(calls, call => call.Contains("System.Diagnostics.Process", StringComparison.Ordinal));
        Assert.DoesNotContain(calls, call => call.Contains("PdfDocument", StringComparison.Ordinal));
    }

    [Fact]
    public void TheParsersEntryPointHasExactlyOneCallerAndItIsTheStartupDispatch()
    {
        using var module = ModuleDefinition.ReadModule(AssemblyPath("SanfBox.Api"));

        var callers = module.GetTypes()
            .SelectMany(type => type.Methods)
            .Where(method => method.HasBody)
            .Where(method => method.Body.Instructions.Any(instruction =>
                instruction.OpCode == OpCodes.Call
                && instruction.Operand is MethodReference reference
                && reference.Name == "Run"
                && reference.DeclaringType.Name == "PdfWorker"))
            .Select(method => method.DeclaringType.Name + "::" + method.Name)
            .ToList();

        var only = Assert.Single(callers);
        Assert.Contains("<Main>$", only, StringComparison.Ordinal);
    }
}
