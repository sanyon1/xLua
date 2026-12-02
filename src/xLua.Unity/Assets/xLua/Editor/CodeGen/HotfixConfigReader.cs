/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

namespace XLua
{
    // Reads the hotfix configuration of an assembly without loading it: besides [Hotfix] on a type,
    // which the weaver reads itself, the assembly can name its types:
    //
    //     [assembly: Hotfix(typeof(A), typeof(B))]
    //     [assembly: Hotfix(HotfixFlag.IgnoreProperty, typeof(C))]
    public static class HotfixConfigReader
    {
        // Each assembly is woven on its own, so [assembly: Hotfix(...)] only applies to the types of
        // its own assembly. warning is told about every type of another assembly it names, which is
        // not injected: an Editor assembly naming runtime types, for one.
        public static Dictionary<string, int> Read(ModuleDefinition module, System.Action<string> warning)
        {
            var config = new Dictionary<string, int>();
            foreach (var attribute in module.Assembly.CustomAttributes.Where(ca => ca.AttributeType.FullName == "XLua.HotfixAttribute"))
            {
                Add(config, module.Assembly.Name.Name, TypesOf(attribute), FlagOf(attribute), warning);
            }
            return config;
        }

        // The HotfixFlag of a [Hotfix], whichever constructor it was made with.
        public static int FlagOf(CustomAttribute attribute)
        {
            foreach (var argument in attribute.ConstructorArguments)
            {
                if (argument.Type.FullName == "XLua.HotfixFlag")
                {
                    return (int)argument.Value;
                }
            }
            return 0;
        }

        static IEnumerable<TypeReference> TypesOf(CustomAttribute attribute)
        {
            foreach (var argument in attribute.ConstructorArguments)
            {
                var values = argument.Value as CustomAttributeArgument[];
                if (values == null)
                {
                    continue;
                }
                foreach (var value in values)
                {
                    var type = value.Value as TypeReference;
                    if (type != null)
                    {
                        yield return type;
                    }
                }
            }
        }

        // The same filter as XLua.SourceGenerator applies to the configuration.
        static void Add(Dictionary<string, int> config, string assemblyName, IEnumerable<TypeReference> types, int flag, System.Action<string> warning)
        {
            foreach (var reference in types)
            {
                var type = reference.Resolve();
                if (type != null && (type.IsEnum || IsDelegate(type) || type.IsInterface
                    || type.CustomAttributes.Any(ca => ca.AttributeType.FullName == "System.ObsoleteAttribute")
                    || type.Namespace == "XLua" || type.Namespace.StartsWith("XLua.")))
                {
                    continue;
                }
                var scope = reference.IsGenericInstance ? ((GenericInstanceType)reference).ElementType.Scope : reference.Scope;
                if (scope.MetadataScopeType == MetadataScopeType.AssemblyNameReference)
                {
                    warning("[assembly: Hotfix] of " + assemblyName + " names " + reference.FullName + " of assembly " + scope.Name
                        + ", which is not injected: [assembly: Hotfix] only applies to the types of its own assembly. Mark "
                        + reference.Name + " with [Hotfix], or name it in " + scope.Name + ".");
                    continue;
                }
                if (type == null)
                {
                    continue;
                }
                if (!config.ContainsKey(type.FullName))
                {
                    config.Add(type.FullName, flag);
                }
            }
        }

        static bool IsDelegate(TypeDefinition type)
        {
            return type.BaseType != null && type.BaseType.FullName == "System.MulticastDelegate";
        }
    }
}
