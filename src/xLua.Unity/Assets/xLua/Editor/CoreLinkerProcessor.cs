/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

#if UNITY_2019_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;

namespace XLua
{
    // Tells managed code stripping what Lua reaches by name, in a link.xml made for each build (a
    // link.xml inside a package is not picked up):
    //
    //   - XLua.Core, of which much is only ever reached from Lua, and XLua.Unity, which only the
    //     engine calls (UnityPlatform.Install), so stripping would drop it as a whole;
    //   - the types the player's assemblies configure with [LuaCallCSharp] or [ReflectionUse], on
    //     the type or on the assembly: Lua may reach their members by reflection as well.
    class CoreLinkerProcessor : IUnityLinkerProcessor
    {
        public int callbackOrder { get { return 0; } }

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            var xml = new StringBuilder();
            xml.Append("<linker>\n");
            xml.Append("    <assembly fullname=\"XLua.Core\" preserve=\"all\"/>\n");
            xml.Append("    <assembly fullname=\"XLua.Unity\" preserve=\"all\"/>\n");
            foreach (var group in ConfiguredTypes(PlayerAssemblyNames(data)).GroupBy(t => t.Assembly.GetName().Name).OrderBy(g => g.Key))
            {
                xml.Append("    <assembly fullname=\"").Append(group.Key).Append("\">\n");
                foreach (var name in group.Select(t => t.FullName.Replace('+', '/')).Distinct().OrderBy(n => n))
                {
                    xml.Append("        <type fullname=\"").Append(name).Append("\" preserve=\"all\"/>\n");
                }
                xml.Append("    </assembly>\n");
            }
            xml.Append("</linker>\n");

            string path = Path.GetFullPath("Temp/XLuaCoreLink.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, xml.ToString());
            return path;
        }

        // the assemblies going into the player
        static HashSet<string> PlayerAssemblyNames(UnityLinkerBuildPipelineData data)
        {
            var names = new HashSet<string>();
            if (data != null && !string.IsNullOrEmpty(data.inputDirectory) && Directory.Exists(data.inputDirectory))
            {
                foreach (var file in Directory.GetFiles(data.inputDirectory, "*.dll"))
                {
                    names.Add(Path.GetFileNameWithoutExtension(file));
                }
            }
            return names;
        }

        // The editor has the same assemblies loaded, so the configuration is read from them.
        static IEnumerable<Type> ConfiguredTypes(HashSet<string> playerAssemblies)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic || !playerAssemblies.Contains(assembly.GetName().Name)
                    || !assembly.GetReferencedAssemblies().Any(r => r.Name == "XLua.Core"))
                {
                    continue;
                }
                foreach (var type in TypesOf(assembly.GetCustomAttributes(typeof(LuaCallCSharpAttribute), false).Cast<LuaCallCSharpAttribute>().SelectMany(a => a.Types))
                    .Concat(TypesOf(assembly.GetCustomAttributes(typeof(ReflectionUseAttribute), false).Cast<ReflectionUseAttribute>().SelectMany(a => a.Types))))
                {
                    yield return type;
                }
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(t => t != null).ToArray();
                }
                foreach (var type in types)
                {
                    if (type.IsDefined(typeof(LuaCallCSharpAttribute), false) || type.IsDefined(typeof(ReflectionUseAttribute), false))
                    {
                        yield return type;
                    }
                }
            }
        }

        static IEnumerable<Type> TypesOf(IEnumerable<Type> types)
        {
            return types.Where(t => t != null).Select(t => t.IsGenericType ? t.GetGenericTypeDefinition() : t);
        }

        // Still part of the interface in some editor versions.
        public void OnBeforeRun(BuildReport report, UnityLinkerBuildPipelineData data)
        {
        }

        public void OnAfterRun(BuildReport report, UnityLinkerBuildPipelineData data)
        {
        }
    }
}
#endif
