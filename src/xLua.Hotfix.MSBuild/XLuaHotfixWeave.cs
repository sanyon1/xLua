/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using System;
using System.IO;
using System.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Mono.Cecil;

namespace XLua.MSBuild
{
    // Weaves hotfix support into Assembly, in place, after it was compiled.
    public class XLuaHotfixWeave : Task
    {
        const string XLuaAssemblyName = "XLua.Core";

        // the compiled assembly, before it is copied to the output folder
        [Required]
        public string Assembly { get; set; }

        // the assemblies it was compiled against (@(ReferencePath))
        [Required]
        public ITaskItem[] References { get; set; }

        public override bool Execute()
        {
            var referencePaths = References.Select(r => r.GetMetadata("FullPath")).ToList();
            if (!referencePaths.Any(r => Path.GetFileNameWithoutExtension(r) == XLuaAssemblyName))
            {
                return true;
            }

            using (var resolver = new DefaultAssemblyResolver())
            {
                foreach (var directory in referencePaths.Select(Path.GetDirectoryName).Distinct())
                {
                    resolver.AddSearchDirectory(directory);
                }
                using (var assembly = AssemblyDefinition.ReadAssembly(Assembly, new ReaderParameters
                {
                    AssemblyResolver = resolver,
                    ReadWrite = true,
                    ReadSymbols = File.Exists(Path.ChangeExtension(Assembly, ".pdb")),
                }))
                {
                    var config = HotfixConfigReader.Read(assembly.MainModule, warning => Log.LogWarning(Path.GetFileName(Assembly) + ": " + warning));
                    bool hasHotfixTypes = assembly.MainModule.GetTypes().Any(t => t.CustomAttributes.Any(ca => ca.AttributeType.FullName == "XLua.HotfixAttribute"));
                    if (!hasHotfixTypes && config.Count == 0)
                    {
                        return true;
                    }

                    var xluaAssembly = resolver.Resolve(new AssemblyNameReference(XLuaAssemblyName, null));
                    var genAssemblies = new[] { assembly }
                        .Concat(referencePaths.Where(MayHoldGeneratedCode).Select(p => resolver.Resolve(new AssemblyNameReference(Path.GetFileNameWithoutExtension(p), null))))
                        .Where(a => a != null && a.MainModule.Types.Any(t => t.FullName == "XLua.DelegateBridge_Wrap"))
                        .ToList();
                    if (genAssemblies.Count == 0)
                    {
                        Log.LogWarning(Path.GetFileName(Assembly) + " has hotfix types but no generated code to inject with: XLua.SourceGenerator did not run for it.");
                        return true;
                    }

                    XLua.Hotfix.InfoSink = info => Log.LogMessage(MessageImportance.Low, info);
                    XLua.Hotfix.WarningSink = warning => Log.LogWarning(warning);
                    XLua.Hotfix.ErrorSink = error => Log.LogError(error);
                    try
                    {
                        if (!XLua.Hotfix.Weave(assembly, xluaAssembly, genAssemblies, config))
                        {
                            return false;
                        }
                    }
                    finally
                    {
                        XLua.Hotfix.InfoSink = null;
                        XLua.Hotfix.WarningSink = null;
                        XLua.Hotfix.ErrorSink = null;
                    }
                    assembly.Write(new WriterParameters { WriteSymbols = assembly.MainModule.HasSymbols });
                    Log.LogMessage(MessageImportance.Normal, "xLua hotfix woven into " + Path.GetFileName(Assembly));
                }
            }
            return !Log.HasLoggedErrors;
        }

        static readonly string[] NoGeneratedCodePrefixes = { "System", "Microsoft.", "mscorlib", "netstandard", "Mono.", "XLua." };

        static bool MayHoldGeneratedCode(string referencePath)
        {
            var name = Path.GetFileNameWithoutExtension(referencePath);
            return !NoGeneratedCodePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
        }
    }
}
