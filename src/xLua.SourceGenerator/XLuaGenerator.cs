using System;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace XLua.SourceGenerator
{
    // Runs for every compilation; generates code only into assemblies that reference XLua.Core and
    // configure something to generate (see GenConfig).
    [Generator]
    public sealed class XLuaGenerator : ISourceGenerator
    {
        static readonly DiagnosticDescriptor GenerationFailed = new DiagnosticDescriptor(
            "XLUAGEN001", "xLua code generation failed",
            "xLua code generation failed for {0}: {1}", "XLua", DiagnosticSeverity.Error, true);

        public void Initialize(GeneratorInitializationContext context)
        {
        }

        public void Execute(GeneratorExecutionContext context)
        {
            var compilation = context.Compilation;
            if (compilation.AssemblyName == "XLua.Core" || !ReferencesXLua(compilation))
            {
                return;
            }
            try
            {
                var config = GenConfig.Read(compilation);
                if (!config.HasWork)
                {
                    return;
                }
                foreach (var source in new Gen(compilation, config).Run())
                {
                    context.CancellationToken.ThrowIfCancellationRequested();
                    context.AddSource(source.Key, SourceText.From(source.Value, Encoding.UTF8));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                context.ReportDiagnostic(Diagnostic.Create(GenerationFailed, Location.None, compilation.AssemblyName, e.ToString().Replace("\r", " ").Replace("\n", " ")));
            }
        }

        static bool ReferencesXLua(Compilation compilation)
        {
            foreach (var name in compilation.ReferencedAssemblyNames)
            {
                if (name.Name == "XLua.Core") return true;
            }
            return false;
        }
    }
}
