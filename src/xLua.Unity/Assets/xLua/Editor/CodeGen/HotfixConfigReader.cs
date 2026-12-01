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
using Mono.Cecil.Cil;

namespace XLua
{
    // Reads the hotfix configuration of an assembly without loading it: besides [Hotfix] on a type,
    // which the weaver reads itself, a static class can list types in a [Hotfix] static field or
    // property of type IEnumerable<Type>:
    //
    //     [Hotfix] public static List<Type> hotfix = new List<Type>() { typeof(A), typeof(B) };
    //     [Hotfix] static IEnumerable<Type> more { get { return new List<Type>() { typeof(C) }; } }
    //
    // The types are the typeof(...) in the field initializer or the getter. A list computed some
    // other way (reflection, a loop) cannot be read without running the code.
    public static class HotfixConfigReader
    {
        // Each assembly is woven on its own, so a list only applies to the types of its own assembly.
        // warning is told about every listed type of another assembly, which is not injected: a list
        // in an Editor folder naming runtime types, for one.
        public static Dictionary<string, int> Read(ModuleDefinition module, System.Action<string> warning)
        {
            var config = new Dictionary<string, int>();
            foreach (var type in module.GetTypes().Where(t => t.IsAbstract && t.IsSealed && !t.HasGenericParameters))
            {
                foreach (var field in type.Fields.Where(f => f.IsStatic))
                {
                    int flag;
                    if (TryGetHotfixFlag(field, out flag))
                    {
                        Add(module, config, type.FullName + "." + field.Name, TypesInFieldInitializer(type, field), flag, warning);
                    }
                }
                foreach (var property in type.Properties.Where(p => p.GetMethod != null && p.GetMethod.IsStatic))
                {
                    int flag;
                    if (TryGetHotfixFlag(property, out flag))
                    {
                        Add(module, config, type.FullName + "." + property.Name, TypeTokens(property.GetMethod.Body.Instructions), flag, warning);
                    }
                }
            }
            return config;
        }

        static bool TryGetHotfixFlag(ICustomAttributeProvider member, out int flag)
        {
            var attribute = member.CustomAttributes.FirstOrDefault(ca => ca.AttributeType.FullName == "XLua.HotfixAttribute");
            flag = attribute != null && attribute.HasConstructorArguments ? (int)attribute.ConstructorArguments[0].Value : 0;
            return attribute != null;
        }

        // The instructions of the static constructor that build the value stored into field: those
        // after the previous static field store.
        static IEnumerable<TypeReference> TypesInFieldInitializer(TypeDefinition type, FieldDefinition field)
        {
            var cctor = type.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic);
            if (cctor == null || !cctor.HasBody)
            {
                return Enumerable.Empty<TypeReference>();
            }
            var segment = new List<Instruction>();
            foreach (var instruction in cctor.Body.Instructions)
            {
                if (instruction.OpCode == OpCodes.Stsfld)
                {
                    if (((FieldReference)instruction.Operand).Resolve() == field)
                    {
                        return TypeTokens(segment);
                    }
                    segment.Clear();
                }
                else
                {
                    segment.Add(instruction);
                }
            }
            return Enumerable.Empty<TypeReference>();
        }

        static IEnumerable<TypeReference> TypeTokens(IEnumerable<Instruction> instructions)
        {
            return instructions.Where(i => i.OpCode == OpCodes.Ldtoken).Select(i => i.Operand).OfType<TypeReference>();
        }

        // The same filter as the reflection based configuration of the editor.
        static void Add(ModuleDefinition module, Dictionary<string, int> config, string member, IEnumerable<TypeReference> types, int flag, System.Action<string> warning)
        {
            foreach (var reference in types)
            {
                if (reference.IsGenericInstance)
                {
                    continue;
                }
                var type = reference.Resolve();
                if (type != null && (type.IsEnum || IsDelegate(type)
                    || type.CustomAttributes.Any(ca => ca.AttributeType.FullName == "System.ObsoleteAttribute")
                    || type.Namespace == "XLua" || type.Namespace.StartsWith("XLua.")))
                {
                    continue;
                }
                if (reference.Scope.MetadataScopeType == MetadataScopeType.AssemblyNameReference)
                {
                    warning(member + " lists " + reference.FullName + " of assembly " + reference.Scope.Name
                        + ", which is not injected: a [Hotfix] list only applies to the types of its own assembly. Mark "
                        + reference.Name + " with [Hotfix], or move the list into " + reference.Scope.Name + ".");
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
