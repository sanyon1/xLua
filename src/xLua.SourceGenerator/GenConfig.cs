using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using static XLua.SourceGenerator.Symbols;

namespace XLua.SourceGenerator
{
    // The configuration of one compilation, read from attributes only (GenAttributes.cs of XLua.Core):
    // on the types of the assembly, and on the assembly naming types of any assembly.
    //
    // What to generate (LuaCallCSharp, CSharpCallLua, ReflectionUse, Hotfix) comes from the assembly
    // being compiled. How a type is handled (GCOptimize, BlackList, AdditionalProperties, DoNotGen,
    // the enums with typed push code) also comes from the assemblies it references, the way a
    // referenced assembly's types are seen: every assembly that passes a [GCOptimize] struct carries
    // its own packing code for it.
    sealed class GenConfig
    {
        const string NS = "XLua.";

        public readonly List<INamedTypeSymbol> LuaCallCSharp = new List<INamedTypeSymbol>();
        public readonly List<INamedTypeSymbol> CSharpCallLua = new List<INamedTypeSymbol>();
        public readonly List<INamedTypeSymbol> ReflectionUse = new List<INamedTypeSymbol>();
        public readonly List<INamedTypeSymbol> GCOptimize = new List<INamedTypeSymbol>();
        public readonly Dictionary<ITypeSymbol, int> OptimizeFlags = new Dictionary<ITypeSymbol, int>(SymbolEqualityComparer.Default);
        // the enums some assembly has wrapped, which get typed push code wherever they are seen
        public readonly List<INamedTypeSymbol> PushEnums = new List<INamedTypeSymbol>();
        public readonly List<KeyValuePair<INamedTypeSymbol, int>> Hotfix = new List<KeyValuePair<INamedTypeSymbol, int>>();
        public readonly List<string[]> BlackList = new List<string[]>();
        public readonly Dictionary<ITypeSymbol, HashSet<string>> AdditionalProperties = new Dictionary<ITypeSymbol, HashSet<string>>(SymbolEqualityComparer.Default);
        public readonly Dictionary<ITypeSymbol, HashSet<string>> DoNotGen = new Dictionary<ITypeSymbol, HashSet<string>>(SymbolEqualityComparer.Default);

        public bool HasWork => LuaCallCSharp.Count > 0 || CSharpCallLua.Count > 0 || ReflectionUse.Count > 0 || Hotfix.Count > 0;

        readonly IAssemblySymbol assembly;

        GenConfig(IAssemblySymbol assembly)
        {
            this.assembly = assembly;
        }

        public static GenConfig Read(Compilation compilation)
        {
            var cfg = new GenConfig(compilation.Assembly);
            var lcs = new List<INamedTypeSymbol>();
            var csl = new List<INamedTypeSymbol>();
            var ru = new List<INamedTypeSymbol>();
            var gc = new List<KeyValuePair<INamedTypeSymbol, int>>();
            var enums = new List<INamedTypeSymbol>();
            var hotfix = new List<KeyValuePair<INamedTypeSymbol, int>>();

            // this assembly: everything
            cfg.ReadAssembly(compilation.Assembly, true, lcs, csl, ru, gc, enums, hotfix);
            // the assemblies it references that use xLua: how their types are handled
            foreach (var reference in compilation.SourceModule.ReferencedAssemblySymbols)
            {
                if (UsesXLua(reference))
                {
                    cfg.ReadAssembly(reference, false, null, null, null, gc, enums, null);
                }
            }

            foreach (var t in Distinct(lcs))
            {
                if (IsPublic(t) && !IsObsolete(t) && !IsGenericDefinition(t) && !IsDelegate(t) && !t.Name.Contains("<"))
                {
                    cfg.LuaCallCSharp.Add(t);
                }
            }
            foreach (var t in Distinct(csl))
            {
                if (IsPublic(t) && !IsObsolete(t) && !IsGenericDefinition(t)
                    && t.SpecialType != SpecialType.System_Delegate && t.SpecialType != SpecialType.System_MulticastDelegate
                    && (IsDelegate(t) || IsInterface(t)))
                {
                    cfg.CSharpCallLua.Add(t);
                }
            }
            foreach (var t in Distinct(ru))
            {
                if (!IsObsolete(t) && !IsGenericDefinition(t))
                {
                    cfg.ReflectionUse.Add(t);
                }
            }
            foreach (var kv in gc)
            {
                var t = kv.Key;
                if (!IsPublic(t) || IsObsolete(t) || IsGenericDefinition(t) || cfg.OptimizeFlags.ContainsKey(t)) continue;
                cfg.GCOptimize.Add(t);
                cfg.OptimizeFlags.Add(t, kv.Value);
            }
            foreach (var t in Distinct(enums))
            {
                if (IsEnum(t) && IsPublic(t) && !IsObsolete(t))
                {
                    cfg.PushEnums.Add(t);
                }
            }
            var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
            foreach (var kv in hotfix)
            {
                var t = kv.Key.IsGenericType ? kv.Key.OriginalDefinition : kv.Key;
                if (!SymbolEqualityComparer.Default.Equals(t.ContainingAssembly, compilation.Assembly)) continue;
                if (IsObsolete(t) || IsEnum(t) || IsDelegate(t) || IsInterface(t)) continue;
                var ns = t.ContainingNamespace == null || t.ContainingNamespace.IsGlobalNamespace ? null : t.ContainingNamespace.ToDisplayString();
                if (ns == "XLua" || (ns != null && ns.StartsWith("XLua."))) continue;
                if (seen.Add(t))
                {
                    cfg.Hotfix.Add(new KeyValuePair<INamedTypeSymbol, int>(t, kv.Value));
                }
            }
            return cfg;
        }

        public static bool UsesXLua(IAssemblySymbol assembly)
        {
            foreach (var module in assembly.Modules)
            {
                foreach (var r in module.ReferencedAssemblies)
                {
                    if (r.Name == "XLua.Core") return true;
                }
            }
            return false;
        }

        static bool IsGenericDefinition(INamedTypeSymbol t) => t.IsUnboundGenericType || (t.IsGenericType && SymbolEqualityComparer.Default.Equals(t, t.OriginalDefinition));

        static IEnumerable<INamedTypeSymbol> Distinct(IEnumerable<INamedTypeSymbol> types)
        {
            var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
            foreach (var t in types)
            {
                if (seen.Add(t)) yield return t;
            }
        }

        void ReadAssembly(IAssemblySymbol asm, bool own,
            List<INamedTypeSymbol> lcs, List<INamedTypeSymbol> csl, List<INamedTypeSymbol> ru,
            List<KeyValuePair<INamedTypeSymbol, int>> gc, List<INamedTypeSymbol> enums, List<KeyValuePair<INamedTypeSymbol, int>> hotfix)
        {
            foreach (var a in asm.GetAttributes())
            {
                string name = a.AttributeClass == null ? null : FullName(a.AttributeClass);
                switch (name)
                {
                    case NS + "LuaCallCSharpAttribute":
                        foreach (var t in TypesOf(a))
                        {
                            if (own) lcs.Add(t);
                            if (IsEnum(t)) enums.Add(t);
                        }
                        break;
                    case NS + "CSharpCallLuaAttribute":
                        if (own) csl.AddRange(TypesOf(a));
                        break;
                    case NS + "ReflectionUseAttribute":
                        if (own) ru.AddRange(TypesOf(a));
                        break;
                    case NS + "GCOptimizeAttribute":
                        foreach (var t in TypesOf(a)) gc.Add(new KeyValuePair<INamedTypeSymbol, int>(t, FlagOf(a)));
                        break;
                    case NS + "HotfixAttribute":
                        if (own)
                        {
                            foreach (var t in TypesOf(a)) hotfix.Add(new KeyValuePair<INamedTypeSymbol, int>(t, FlagOf(a)));
                        }
                        break;
                    case NS + "BlackListAttribute":
                        {
                            var entry = BlackListEntry(a);
                            if (entry != null) BlackList.Add(entry);
                        }
                        break;
                    case NS + "AdditionalPropertiesAttribute":
                        AddNames(AdditionalProperties, a);
                        break;
                    case NS + "DoNotGenAttribute":
                        AddNames(DoNotGen, a);
                        break;
                }
            }

            foreach (var t in AllTypes(asm.GlobalNamespace))
            {
                foreach (var a in t.GetAttributes())
                {
                    string name = a.AttributeClass == null ? null : FullName(a.AttributeClass);
                    switch (name)
                    {
                        case NS + "LuaCallCSharpAttribute":
                            if (own) lcs.Add(t);
                            if (IsEnum(t)) enums.Add(t);
#pragma warning disable 0618
                            if (FlagOf(a) == 1) gc.Add(new KeyValuePair<INamedTypeSymbol, int>(t, 0));
#pragma warning restore 0618
                            break;
                        case NS + "CSharpCallLuaAttribute":
                            if (own) csl.Add(t);
                            break;
                        case NS + "ReflectionUseAttribute":
                            if (own) ru.Add(t);
                            break;
                        case NS + "GCOptimizeAttribute":
                            gc.Add(new KeyValuePair<INamedTypeSymbol, int>(t, FlagOf(a)));
                            break;
                        case NS + "HotfixAttribute":
                            if (own) hotfix.Add(new KeyValuePair<INamedTypeSymbol, int>(t, FlagOf(a)));
                            break;
                    }
                }
            }
        }

        // the types an attribute names, or the type it is on when it names none
        static IEnumerable<INamedTypeSymbol> TypesOf(AttributeData a)
        {
            foreach (var arg in a.ConstructorArguments)
            {
                if (arg.Kind == TypedConstantKind.Array)
                {
                    foreach (var v in arg.Values)
                    {
                        if (v.Kind == TypedConstantKind.Type && v.Value is INamedTypeSymbol t) yield return t;
                    }
                }
                else if (arg.Kind == TypedConstantKind.Type && arg.Value is INamedTypeSymbol t)
                {
                    yield return t;
                }
            }
        }

        static int FlagOf(AttributeData a)
        {
            foreach (var arg in a.ConstructorArguments)
            {
                if (arg.Kind == TypedConstantKind.Enum && arg.Value != null) return System.Convert.ToInt32(arg.Value);
            }
            return 0;
        }

        static string[] Strings(TypedConstant arg)
        {
            if (arg.Kind == TypedConstantKind.Array) return arg.Values.Select(v => v.Value as string).ToArray();
            return new[] { arg.Value as string };
        }

        // { type full name, member name, parameter type names... }
        static string[] BlackListEntry(AttributeData a)
        {
            var args = a.ConstructorArguments;
            if (args.Length < 2) return null;
            string typeName = args[0].Kind == TypedConstantKind.Type
                ? (args[0].Value is INamedTypeSymbol t ? ReflectionName(t) : null)
                : args[0].Value as string;
            string member = args[1].Value as string;
            if (typeName == null || member == null) return null;
            var entry = new List<string> { typeName, member };
            if (args.Length > 2) entry.AddRange(Strings(args[2]));
            return entry.ToArray();
        }

        static void AddNames(Dictionary<ITypeSymbol, HashSet<string>> map, AttributeData a)
        {
            var args = a.ConstructorArguments;
            if (args.Length < 1 || !(args[0].Value is INamedTypeSymbol t)) return;
            HashSet<string> set;
            if (!map.TryGetValue(t, out set))
            {
                set = new HashSet<string>();
                map.Add(t, set);
            }
            if (args.Length > 1)
            {
                foreach (var n in Strings(args[1]))
                {
                    if (n != null) set.Add(n);
                }
            }
        }

        public bool IsDoNotGen(ITypeSymbol type, string name) => DoNotGen.TryGetValue(type, out var set) && set.Contains(name);

        public bool IsAdditionalProperty(ITypeSymbol type, IPropertySymbol prop) =>
            (AdditionalProperties.TryGetValue(type, out var set) && set.Contains(prop.Name)) || HasAttribute(prop, NS + "AdditionalPropertiesAttribute");

        static bool HasBlackListAttribute(ISymbol s) => HasAttribute(s, NS + "BlackListAttribute");

        public bool IsMemberInBlackList(ISymbol member)
        {
            if (HasBlackListAttribute(member)) return true;
            if (member is IFieldSymbol f && (IsUnsupported(f.Type) || f.IsFixedSizeBuffer)) return true;
            if (member is IPropertySymbol p && (IsUnsupported(p.Type) || p.ReturnsByRef || p.ReturnsByRefReadonly)) return true;
            if (member is IEventSymbol e && IsUnsupported(e.Type)) return true;
            string typeName = ReflectionName(member.ContainingType);
            string name = MetadataName(member);
            foreach (var exclude in BlackList)
            {
                if (typeName == exclude[0] && name == exclude[1]) return true;
            }
            return false;
        }

        public bool IsMethodInBlackList(IMethodSymbol method)
        {
            if (HasBlackListAttribute(method)) return true;
            if (!SignatureSupported(method)) return true;
            string typeName = ReflectionName(method.ContainingType);
            string name = method.MethodKind == MethodKind.Constructor ? ".ctor" : method.Name;
            foreach (var exclude in BlackList)
            {
                if (typeName == exclude[0] && name == exclude[1])
                {
                    if (method.Parameters.Length != exclude.Length - 2) continue;
                    bool match = true;
                    for (int i = 0; i < method.Parameters.Length; i++)
                    {
                        var p = method.Parameters[i];
                        string pname = ReflectionName(p.Type) + (p.RefKind != RefKind.None ? "&" : "");
                        if (pname != exclude[i + 2])
                        {
                            match = false;
                            break;
                        }
                    }
                    if (match) return true;
                }
            }
            return false;
        }

        static string MetadataName(ISymbol member) => member is IPropertySymbol p && p.IsIndexer ? "Item" : member.Name;
    }
}
