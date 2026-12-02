/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Unity.CompilationPipeline.Common.Diagnostics;
using Unity.CompilationPipeline.Common.ILPostProcessing;

namespace XLua.CodeGen
{
    // Weaves hotfix support into every assembly Unity compiles, for the editor and for players
    // alike, when HOTFIX_ENABLE is defined. Unity only runs IL post processors from assemblies named
    // Unity.*.CodeGen. UnityEngine cannot be used here: this runs outside the editor process.
    class XLuaHotfixILPP : ILPostProcessor
    {
        const string XLuaAssemblyName = "XLua.Core";

        public override ILPostProcessor GetInstance() => this;

        public override bool WillProcess(ICompiledAssembly compiledAssembly)
        {
            return compiledAssembly.Defines.Contains("HOTFIX_ENABLE")
                && compiledAssembly.References.Any(r => Path.GetFileNameWithoutExtension(r) == XLuaAssemblyName);
        }

        public override ILPostProcessResult Process(ICompiledAssembly compiledAssembly)
        {
            if (!WillProcess(compiledAssembly))
            {
                return null;
            }
            var messages = new List<DiagnosticMessage>();
            using (var resolver = new Resolver(compiledAssembly))
            {
                var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(compiledAssembly.InMemoryAssembly.PeData), new ReaderParameters
                {
                    AssemblyResolver = resolver,
                    ReadSymbols = true,
                    SymbolStream = new MemoryStream(compiledAssembly.InMemoryAssembly.PdbData),
                    SymbolReaderProvider = new PortablePdbReaderProvider(),
                    ReadingMode = ReadingMode.Immediate,
                });
                resolver.Self = assembly;

                var config = HotfixConfigReader.Read(assembly.MainModule,
                    warning => messages.Add(Message(DiagnosticType.Warning, compiledAssembly.Name + ": " + warning)));
                bool hasHotfixTypes = assembly.MainModule.GetTypes().Any(t => t.CustomAttributes.Any(ca => ca.AttributeType.FullName == "XLua.HotfixAttribute"));
                if (!hasHotfixTypes && config.Count == 0)
                {
                    return messages.Count == 0 ? null : new ILPostProcessResult(compiledAssembly.InMemoryAssembly, messages);
                }

                var xluaAssembly = resolver.Resolve(new AssemblyNameReference(XLuaAssemblyName, null));
                var genAssemblies = new[] { assembly }
                    .Concat(compiledAssembly.References.Where(MayHoldGeneratedCode).Select(r => resolver.ResolveFile(r)))
                    .Where(a => a.MainModule.Types.Any(t => t.FullName == "XLua.DelegateBridge_Wrap"))
                    .ToList();
                if (genAssemblies.Count == 0)
                {
                    messages.Add(Message(DiagnosticType.Warning, compiledAssembly.Name + " has hotfix types but no generated code to inject with: XLua.SourceGenerator did not run for it."));
                    return new ILPostProcessResult(compiledAssembly.InMemoryAssembly, messages);
                }

                Hotfix.InfoSink = info => { };
                Hotfix.WarningSink = warning => messages.Add(Message(DiagnosticType.Warning, compiledAssembly.Name + ": " + warning));
                Hotfix.ErrorSink = error => messages.Add(Message(DiagnosticType.Error, compiledAssembly.Name + ": " + error));
                try
                {
                    if (!Hotfix.Weave(assembly, xluaAssembly, genAssemblies, config))
                    {
                        return new ILPostProcessResult(compiledAssembly.InMemoryAssembly, messages);
                    }
                }
                finally
                {
                    Hotfix.InfoSink = null;
                    Hotfix.WarningSink = null;
                    Hotfix.ErrorSink = null;
                }

                var pe = new MemoryStream();
                var pdb = new MemoryStream();
                assembly.Write(pe, new WriterParameters
                {
                    WriteSymbols = true,
                    SymbolStream = pdb,
                    SymbolWriterProvider = new PortablePdbWriterProvider(),
                });
                return new ILPostProcessResult(new InMemoryAssembly(pe.ToArray(), pdb.ToArray()), messages);
            }
        }

        // Engine, framework and xLua's own assemblies never hold generated code.
        static readonly string[] NoGeneratedCodePrefixes = { "UnityEngine", "UnityEditor", "Unity.", "System", "Microsoft.", "mscorlib", "netstandard", "Mono.", "XLua." };

        static bool MayHoldGeneratedCode(string referencePath)
        {
            var name = Path.GetFileNameWithoutExtension(referencePath);
            return !NoGeneratedCodePrefixes.Any(prefix => name.StartsWith(prefix));
        }

        static DiagnosticMessage Message(DiagnosticType type, string text)
        {
            return new DiagnosticMessage { DiagnosticType = type, MessageData = text };
        }

        // Finds references among the files the compiler was given and reads them into memory, so
        // no file stays open.
        class Resolver : IAssemblyResolver
        {
            readonly ICompiledAssembly compiledAssembly;
            readonly Dictionary<string, AssemblyDefinition> cache = new Dictionary<string, AssemblyDefinition>();
            public AssemblyDefinition Self;

            public Resolver(ICompiledAssembly compiledAssembly)
            {
                this.compiledAssembly = compiledAssembly;
            }

            public AssemblyDefinition Resolve(AssemblyNameReference name)
            {
                return Resolve(name, new ReaderParameters(ReadingMode.Deferred));
            }

            public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
            {
                if (name.Name == compiledAssembly.Name)
                {
                    return Self;
                }
                var path = compiledAssembly.References.FirstOrDefault(r => Path.GetFileNameWithoutExtension(r) == name.Name);
                return path == null ? null : ResolveFile(path);
            }

            public AssemblyDefinition ResolveFile(string path)
            {
                lock (cache)
                {
                    AssemblyDefinition assembly;
                    if (!cache.TryGetValue(path, out assembly))
                    {
                        assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(path)),
                            new ReaderParameters(ReadingMode.Deferred) { AssemblyResolver = this });
                        cache.Add(path, assembly);
                    }
                    return assembly;
                }
            }

            public void Dispose()
            {
                foreach (var assembly in cache.Values)
                {
                    assembly.Dispose();
                }
            }
        }
    }
}
