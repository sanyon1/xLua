/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using System;
using System.Collections.Generic;

// The configuration of code generation (XLua.SourceGenerator) and hotfix. It is read from the
// source and the metadata of the assembly being compiled, never by running code, so it takes two
// forms only:
//
//   - on a type of the assembly:   [LuaCallCSharp] public class Shop { ... }
//   - on the assembly, naming types of any assembly:
//                                  [assembly: LuaCallCSharp(typeof(Vector3), typeof(Time))]
//
// Code is generated into the assembly that holds the configuration.
namespace XLua
{
    public enum GenFlag
    {
        No = 0,
        [Obsolete("use GCOptimizeAttribute instead")]
        GCOptimize = 1
    }

    // Lua calls C# through generated code for these types.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Enum | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public class LuaCallCSharpAttribute : Attribute
    {
        GenFlag flag;
        public GenFlag Flag {
            get
            {
                return flag;
            }
        }

        Type[] types;
        public Type[] Types { get { return types; } }

        public LuaCallCSharpAttribute(GenFlag flag = GenFlag.No)
        {
            this.flag = flag;
            this.types = new Type[0];
        }

        public LuaCallCSharpAttribute(params Type[] types)
        {
            this.types = types ?? new Type[0];
        }
    }

    // C# calls Lua through these delegates and interfaces.
    [AttributeUsage(AttributeTargets.Delegate | AttributeTargets.Interface | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public class CSharpCallLuaAttribute : Attribute
    {
        Type[] types;
        public Type[] Types { get { return types; } }

        public CSharpCallLuaAttribute()
        {
            types = new Type[0];
        }

        public CSharpCallLuaAttribute(params Type[] types)
        {
            this.types = types ?? new Type[0];
        }
    }

    // A member to leave out of the generated code: on the member itself, or on the assembly naming
    // the type, the member and, for a method, the full names of its parameter types:
    //
    //   [assembly: BlackList("UnityEngine.Light", "areaSize")]
    //   [assembly: BlackList(typeof(UnityEngine.Security), "GetChainOfTrustValue", "System.String")]
    //
    // The type is given by name when it may not exist everywhere the code compiles.
    [AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Event | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public class BlackListAttribute : Attribute
    {
        public string TypeName { get; private set; }
        public string MemberName { get; private set; }
        public string[] ParameterTypes { get; private set; }

        public BlackListAttribute()
        {
        }

        public BlackListAttribute(string typeName, string memberName, params string[] parameterTypes)
        {
            TypeName = typeName;
            MemberName = memberName;
            ParameterTypes = parameterTypes;
        }

        public BlackListAttribute(Type type, string memberName, params string[] parameterTypes)
            : this(type == null ? null : type.FullName, memberName, parameterTypes)
        {
        }
    }

    [Flags]
    public enum OptimizeFlag
    {
        Default = 0,
        PackAsTable = 1
    }

    // Value types passed between C# and Lua without allocating.
    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public class GCOptimizeAttribute : Attribute
    {
        OptimizeFlag flag;
        public OptimizeFlag Flag
        {
            get
            {
                return flag;
            }
        }

        Type[] types;
        public Type[] Types { get { return types; } }

        public GCOptimizeAttribute(OptimizeFlag flag = OptimizeFlag.Default)
        {
            this.flag = flag;
            this.types = new Type[0];
        }

        public GCOptimizeAttribute(params Type[] types)
        {
            this.types = types ?? new Type[0];
        }

        public GCOptimizeAttribute(OptimizeFlag flag, params Type[] types)
        {
            this.flag = flag;
            this.types = types ?? new Type[0];
        }
    }

    // Types Lua reaches by reflection: kept by the managed code stripping of Unity builds, and
    // their extension methods are made known to Lua.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Enum | AttributeTargets.Delegate | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public class ReflectionUseAttribute : Attribute
    {
        Type[] types;
        public Type[] Types { get { return types; } }

        public ReflectionUseAttribute()
        {
            types = new Type[0];
        }

        public ReflectionUseAttribute(params Type[] types)
        {
            this.types = types ?? new Type[0];
        }
    }

    // Members of a type that Lua reaches by reflection when first used instead of through generated
    // code: [assembly: DoNotGen(typeof(T), "Member", ...)].
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public class DoNotGenAttribute : Attribute
    {
        public Type Type { get; private set; }
        public string[] Members { get; private set; }

        public DoNotGenAttribute(Type type, params string[] members)
        {
            Type = type;
            Members = members;
        }
    }

    // Properties of a [GCOptimize] struct that are passed along with its fields: on the property,
    // or [assembly: AdditionalProperties(typeof(T), "Property", ...)].
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public class AdditionalPropertiesAttribute : Attribute
    {
        public Type Type { get; private set; }
        public string[] Properties { get; private set; }

        public AdditionalPropertiesAttribute()
        {
        }

        public AdditionalPropertiesAttribute(Type type, params string[] properties)
        {
            Type = type;
            Properties = properties;
        }
    }

    [Flags]
    public enum HotfixFlag
    {
        Stateless = 0,
        [Obsolete("use xlua.util.state instead!", true)]
        Stateful = 1,
        ValueTypeBoxing = 2,
        IgnoreProperty = 4,
        IgnoreNotPublic = 8,
        Inline = 16,
        [Obsolete("Not supported any more: an IntKey type is injected in the default mode and patched with xlua.hotfix as usual.")]
        IntKey = 32,
        AdaptByDelegate = 64,
        IgnoreCompilerGenerated = 128,
        NoBaseProxy = 256,
    }

    // Types whose methods Lua can replace at run time. On the assembly it names types of that
    // assembly only: each assembly is woven on its own.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public class HotfixAttribute : Attribute
    {
        HotfixFlag flag;
        public HotfixFlag Flag
        {
            get
            {
                return flag;
            }
        }

        Type[] types;
        public Type[] Types { get { return types; } }

        public HotfixAttribute(HotfixFlag e = HotfixFlag.Stateless)
        {
            flag = e;
            types = new Type[0];
        }

        public HotfixAttribute(params Type[] types)
        {
            this.types = types ?? new Type[0];
        }

        public HotfixAttribute(HotfixFlag e, params Type[] types)
        {
            flag = e;
            this.types = types ?? new Type[0];
        }
    }

    [AttributeUsage(AttributeTargets.Delegate)]
    internal class HotfixDelegateAttribute : Attribute
    {
    }

}
