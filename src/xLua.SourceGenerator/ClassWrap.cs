using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using static XLua.SourceGenerator.Symbols;

namespace XLua.SourceGenerator
{
    // The wrap of a [LuaCallCSharp] class, struct or interface (LuaClassWrap.tpl.txt of the old
    // generator): the functions Lua calls for its constructors, methods, fields, properties,
    // indexers, operators and events.
    sealed class ClassWrap
    {
        static readonly string[] OpMethodNames = { "op_Addition", "op_Subtraction", "op_Multiply", "op_Division", "op_Equality", "op_UnaryNegation", "op_LessThan", "op_LessThanOrEqual", "op_Modulus",
            "op_BitwiseAnd", "op_BitwiseOr", "op_ExclusiveOr", "op_OnesComplement", "op_LeftShift", "op_RightShift" };

        static readonly Dictionary<string, string> OpNameMap = new Dictionary<string, string>
        {
            { "op_Addition", "__AddMeta" }, { "op_Subtraction", "__SubMeta" }, { "op_Multiply", "__MulMeta" },
            { "op_Division", "__DivMeta" }, { "op_Equality", "__EqMeta" }, { "op_UnaryNegation", "__UnmMeta" },
            { "op_LessThan", "__LTMeta" }, { "op_LessThanOrEqual", "__LEMeta" }, { "op_Modulus", "__ModMeta" },
            { "op_BitwiseAnd", "__BandMeta" }, { "op_BitwiseOr", "__BorMeta" }, { "op_ExclusiveOr", "__BxorMeta" },
            { "op_OnesComplement", "__BnotMeta" }, { "op_LeftShift", "__ShlMeta" }, { "op_RightShift", "__ShrMeta" },
        };

        static readonly Dictionary<string, string> OpCallNameMap = new Dictionary<string, string>
        {
            { "op_Addition", "+" }, { "op_Subtraction", "-" }, { "op_Multiply", "*" }, { "op_Division", "/" },
            { "op_Equality", "==" }, { "op_UnaryNegation", "-" }, { "op_LessThan", "<" }, { "op_LessThanOrEqual", "<=" },
            { "op_Modulus", "%" }, { "op_BitwiseAnd", "&" }, { "op_BitwiseOr", "|" }, { "op_ExclusiveOr", "^" },
            { "op_OnesComplement", "~" }, { "op_LeftShift", "<<" }, { "op_RightShift", ">>" },
        };

        sealed class Overload
        {
            public IMethodSymbol Method;
            public int DefaultCount;
        }

        sealed class MethodGroup
        {
            public string Name;
            public bool IsStatic;
            public List<Overload> Overloads;
        }

        sealed class Accessor
        {
            public string Name;
            public bool IsStatic;
            public bool ReadOnly;
            public ITypeSymbol Type;
        }

        sealed class Operator
        {
            public string Name;
            public List<IMethodSymbol> Overloads;
        }

        sealed class EventInfo
        {
            public string Name;
            public bool IsStatic;
            public bool CanAdd;
            public bool CanRemove;
            public ITypeSymbol Type;
        }

        sealed class LazyMember
        {
            public string Index;
            public string Name;
            public string MemberType;
            public bool IsStatic;
        }

        readonly Gen gen;
        readonly INamedTypeSymbol type;
        readonly Statements st;
        readonly Compilation compilation;

        List<Overload> constructors = new List<Overload>();
        List<MethodGroup> methods;
        List<Accessor> getters;
        List<Accessor> setters;
        List<Operator> operators;
        List<IMethodSymbol> indexers;
        List<IMethodSymbol> newindexers;
        List<EventInfo> events;
        List<LazyMember> lazymembers = new List<LazyMember>();
        // the extension methods of other wrapped classes that Lua calls on this type
        HashSet<IMethodSymbol> extensionMethods;

        public ClassWrap(Gen gen, INamedTypeSymbol type)
        {
            this.gen = gen;
            this.type = type;
            this.st = gen.Statements;
            this.compilation = gen.Compilation;
            Collect();
        }

        GenConfig Cfg => gen.Config;

        static int OverloadCosting(IMethodSymbol mi)
        {
            int costing = 0;
            if (!mi.IsStatic) costing++;
            foreach (var p in mi.Parameters)
            {
                bool primitive = p.RefKind == RefKind.None && IsPrimitive(p.Type);
                if (!primitive && (p.RefKind == RefKind.In || p.RefKind != RefKind.Out)) costing++;
            }
            return costing * 10000 + (mi.Parameters.Length + (mi.IsStatic ? 0 : 1));
        }

        static bool IsExtension(IMethodSymbol m) => m.IsExtensionMethod;

        static bool FirstParamIsInterface(IMethodSymbol m) => m.Parameters.Length > 0 && IsInterface(m.Parameters[0].Type);

        // static the way Lua sees it: an extension method of a class (not an interface) takes the object
        static bool IsLuaStatic(IMethodSymbol m) => m.IsStatic && (!IsExtension(m) || FirstParamIsInterface(m));

        static IEnumerable<IParameterSymbol> MethodParameters(IMethodSymbol m)
        {
            if (!IsExtension(m) || FirstParamIsInterface(m)) return m.Parameters;
            return m.Parameters.Skip(1);
        }

        static int DefaultCount(IMethodSymbol m, out List<int> counts)
        {
            counts = new List<int> { 0 };
            var ps = m.Parameters;
            int defCount = 0;
            for (int i = ps.Length - 1; i >= 0; i--)
            {
                if (ps[i].IsOptional || (ps[i].IsParams && i > 0 && ps[i - 1].IsOptional))
                {
                    defCount++;
                    counts.Add(defCount);
                }
                else
                {
                    break;
                }
            }
            return defCount;
        }

        IEnumerable<ISymbol> PublicMembers => type.GetMembers().Where(m => m.DeclaredAccessibility == Accessibility.Public && !m.IsImplicitlyDeclared || IsImplicitPublicCtor(m));

        bool IsImplicitPublicCtor(ISymbol m) =>
            m is IMethodSymbol ctor && ctor.MethodKind == MethodKind.Constructor && ctor.IsImplicitlyDeclared
            && ctor.DeclaredAccessibility == Accessibility.Public && !type.IsValueType;

        void Collect()
        {
            // constructors
            if (!type.IsAbstract && !type.IsStatic && type.TypeKind != TypeKind.Interface)
            {
                foreach (var con in type.InstanceConstructors)
                {
                    if (con.DeclaredAccessibility != Accessibility.Public) continue;
                    if (con.IsImplicitlyDeclared && type.IsValueType) continue;
                    if (Cfg.IsMethodInBlackList(con) || IsObsolete(con)) continue;
                    DefaultCount(con, out var counts);
                    foreach (var c in counts) constructors.Add(new Overload { Method = con, DefaultCount = c });
                }
            }

            extensionMethods = new HashSet<IMethodSymbol>(type.TypeKind == TypeKind.Interface ? Enumerable.Empty<IMethodSymbol>() : gen.ExtensionMethodsFor(type), SymbolEqualityComparer.Default);

            var ordinary = PublicMembers.OfType<IMethodSymbol>().Where(m =>
                m.MethodKind == MethodKind.Ordinary
                || ((m.MethodKind == MethodKind.PropertyGet || m.MethodKind == MethodKind.PropertySet) && IsStringIndexerAccessor(m)));

            methods = ordinary
                .Where(m => !m.IsExtensionMethod || FirstParamIsInterface(m))
                .Where(m => m.CanBeReferencedByName || m.MethodKind != MethodKind.Ordinary)
                .Concat(extensionMethods)
                .Where(m => !Cfg.IsDoNotGen(type, m.Name))
                .Where(m => !Cfg.IsMethodInBlackList(m) && (!m.IsGenericMethod || extensionMethods.Contains(m) || Gen.IsSupportedGenericMethod(m)) && !IsObsolete(m))
                .GroupBy(m => m.Name + (IsLuaStatic(m) ? "_xlua_st_" : ""))
                .Select(g =>
                {
                    var overloads = new List<Overload>();
                    foreach (var o in g.OrderBy(OverloadCosting))
                    {
                        DefaultCount(o, out var counts);
                        foreach (var c in counts) overloads.Add(new Overload { Method = o, DefaultCount = c });
                    }
                    return new MethodGroup { Name = g.Key, IsStatic = IsLuaStatic(overloads[0].Method), Overloads = overloads };
                }).ToList();

            var props = PublicMembers.OfType<IPropertySymbol>().Where(p => !p.IsIndexer).ToList();
            var fields = PublicMembers.OfType<IFieldSymbol>().Where(f => f.CanBeReferencedByName).ToList();

            getters = props
                .Where(p => p.GetMethod != null && p.GetMethod.DeclaredAccessibility == Accessibility.Public
                    && !IsObsolete(p) && !IsObsolete(p.GetMethod) && !Cfg.IsMemberInBlackList(p) && !Cfg.IsMemberInBlackList(p.GetMethod))
                .Select(p => new Accessor { Name = p.Name, IsStatic = p.IsStatic, ReadOnly = false, Type = p.Type })
                .Concat(fields.Where(f => !IsObsolete(f) && !Cfg.IsMemberInBlackList(f))
                    .Select(f => new Accessor { Name = f.Name, IsStatic = f.IsStatic, ReadOnly = f.IsReadOnly || f.IsConst, Type = f.Type }))
                .Where(a => !Cfg.IsDoNotGen(type, a.Name))
                .ToList();

            setters = props
                .Where(p => p.SetMethod != null && p.SetMethod.DeclaredAccessibility == Accessibility.Public && !p.SetMethod.IsInitOnly
                    && !IsObsolete(p) && !IsObsolete(p.SetMethod) && !Cfg.IsMemberInBlackList(p) && !Cfg.IsMemberInBlackList(p.SetMethod))
                .Select(p => new Accessor { Name = p.Name, IsStatic = p.IsStatic, Type = p.Type })
                .Concat(fields.Where(f => !IsObsolete(f) && !Cfg.IsMemberInBlackList(f) && !f.IsReadOnly && !f.IsConst)
                    .Select(f => new Accessor { Name = f.Name, IsStatic = f.IsStatic, Type = f.Type }))
                .Where(a => !Cfg.IsDoNotGen(type, a.Name))
                .ToList();

            operators = PublicMembers.OfType<IMethodSymbol>()
                .Where(m => m.MethodKind == MethodKind.UserDefinedOperator && OpMethodNames.Contains(m.Name) && SignatureSupported(m))
                .GroupBy(m => m.Name)
                .Select(g => new Operator { Name = g.Key, Overloads = g.OrderBy(m => m.Parameters.Length).ToList() })
                .ToList();

            var indexerProps = PublicMembers.OfType<IPropertySymbol>().Where(p => p.IsIndexer && !p.IsStatic && !IsUnsupported(p.Type) && !p.ReturnsByRef && !p.ReturnsByRefReadonly).ToList();
            indexers = indexerProps.Where(p => p.GetMethod != null && p.GetMethod.DeclaredAccessibility == Accessibility.Public).Select(p => p.GetMethod)
                .Where(m => m.Parameters.Length == 1 && !StringAssignableTo(m.Parameters[0].Type, compilation) && !IsUnsupported(m.Parameters[0].Type))
                .ToList();
            newindexers = indexerProps.Where(p => p.SetMethod != null && p.SetMethod.DeclaredAccessibility == Accessibility.Public && !p.SetMethod.IsInitOnly).Select(p => p.SetMethod)
                .Where(m => m.Parameters.Length == 2 && !StringAssignableTo(m.Parameters[0].Type, compilation) && !IsUnsupported(m.Parameters[0].Type))
                .ToList();

            events = PublicMembers.OfType<IEventSymbol>()
                .Where(e => !IsObsolete(e) && !Cfg.IsMemberInBlackList(e))
                .Where(e => e.AddMethod != null || e.RemoveMethod != null)
                .Where(e => !Cfg.IsDoNotGen(type, e.Name))
                .Select(e => new EventInfo { IsStatic = e.IsStatic, Name = e.Name, CanAdd = e.RemoveMethod != null, CanRemove = e.RemoveMethod != null, Type = e.Type })
                .ToList();

            // members Lua reaches by reflection when first used
            foreach (var member in PublicMembers.Where(m => Cfg.IsDoNotGen(type, m.Name)).GroupBy(m => m.Name).Select(g => g.First()))
            {
                switch (member)
                {
                    case IMethodSymbol mb when mb.MethodKind == MethodKind.Ordinary:
                        lazymembers.Add(new LazyMember { Index = mb.IsStatic ? "CLS_IDX" : "METHOD_IDX", Name = member.Name, MemberType = "LazyMemberTypes.Method", IsStatic = mb.IsStatic });
                        break;
                    case IEventSymbol ev:
                        lazymembers.Add(new LazyMember { Index = ev.IsStatic ? "CLS_IDX" : "METHOD_IDX", Name = member.Name, MemberType = "LazyMemberTypes.Event", IsStatic = ev.IsStatic });
                        break;
                    case IFieldSymbol field:
                        lazymembers.Add(new LazyMember { Index = field.IsStatic ? "CLS_GETTER_IDX" : "GETTER_IDX", Name = member.Name, MemberType = "LazyMemberTypes.FieldGet", IsStatic = field.IsStatic });
                        lazymembers.Add(new LazyMember { Index = field.IsStatic ? "CLS_SETTER_IDX" : "SETTER_IDX", Name = member.Name, MemberType = "LazyMemberTypes.FieldSet", IsStatic = field.IsStatic });
                        break;
                    case IPropertySymbol prop when !prop.IsIndexer:
                        if (prop.GetMethod != null && prop.GetMethod.DeclaredAccessibility == Accessibility.Public)
                        {
                            lazymembers.Add(new LazyMember { Index = prop.IsStatic ? "CLS_GETTER_IDX" : "GETTER_IDX", Name = member.Name, MemberType = "LazyMemberTypes.PropertyGet", IsStatic = prop.IsStatic });
                        }
                        if (prop.SetMethod != null && prop.SetMethod.DeclaredAccessibility == Accessibility.Public)
                        {
                            lazymembers.Add(new LazyMember { Index = prop.IsStatic ? "CLS_SETTER_IDX" : "SETTER_IDX", Name = member.Name, MemberType = "LazyMemberTypes.PropertySet", IsStatic = prop.IsStatic });
                        }
                        break;
                }
            }
        }

        // get_Item(string) and set_Item(string, value): called as methods, besides the indexer
        bool IsStringIndexerAccessor(IMethodSymbol m)
        {
            if (!(m.AssociatedSymbol is IPropertySymbol p) || !p.IsIndexer || m.Name != (m.MethodKind == MethodKind.PropertyGet ? "get_Item" : "set_Item")) return false;
            int expected = m.MethodKind == MethodKind.PropertyGet ? 1 : 2;
            return m.Parameters.Length == expected && StringAssignableTo(m.Parameters[0].Type, compilation);
        }

        public string Emit()
        {
            string typeName = CsFullTypeName(type);
            string wrapName = CSVariableName(type) + "Wrap";

            int objMethodCount = 0, objGetterCount = 0, objSetterCount = 0;
            int metaFuncCount = operators.Count;
            int clsFieldCount = 1, clsGetterCount = 0, clsSetterCount = 0;
            foreach (var m in methods) { if (m.IsStatic) clsFieldCount++; else objMethodCount++; }
            foreach (var e in events) { if (e.IsStatic) clsFieldCount++; else objMethodCount++; }
            foreach (var g in getters)
            {
                if (g.IsStatic) { if (g.ReadOnly) clsFieldCount++; else clsGetterCount++; }
                else objGetterCount++;
            }
            foreach (var s in setters) { if (s.IsStatic) clsSetterCount++; else objSetterCount++; }
            foreach (var l in lazymembers)
            {
                if (l.IsStatic)
                {
                    if (l.Index == "CLS_IDX") clsFieldCount++;
                    else if (l.Index == "CLS_GETTER_IDX") clsGetterCount++;
                    else if (l.Index == "CLS_SETTER_IDX") clsSetterCount++;
                }
                else
                {
                    if (l.Index == "METHOD_IDX") objMethodCount++;
                    else if (l.Index == "GETTER_IDX") objGetterCount++;
                    else if (l.Index == "SETTER_IDX") objSetterCount++;
                }
            }

            var w = new StringBuilder();
            w.Append(Gen.FileHeader);
            w.AppendLine("using XLua;");
            w.AppendLine("using System.Collections.Generic;");
            w.AppendLine("namespace XLua.CSObjectWrap");
            w.AppendLine("{");
            w.AppendLine("    using Utils = XLua.Utils;");
            w.AppendLine("    internal class " + wrapName);
            w.AppendLine("    {");
            w.AppendLine("        public static void __Register(RealStatePtr L)");
            w.AppendLine("        {");
            w.AppendLine("            ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
            w.AppendLine("            System.Type type = typeof(" + typeName + ");");
            w.AppendLine("            Utils.BeginObjectRegister(type, L, translator, " + metaFuncCount + ", " + objMethodCount + ", " + objGetterCount + ", " + objSetterCount + ");");
            foreach (var op in operators)
            {
                w.AppendLine("            Utils.RegisterFunc(L, Utils.OBJ_META_IDX, \"" + OpNameMap[op.Name].Replace("Meta", "").ToLowerInvariant() + "\", " + OpNameMap[op.Name] + ");");
            }
            foreach (var m in methods.Where(m => !m.IsStatic))
                w.AppendLine("            Utils.RegisterFunc(L, Utils.METHOD_IDX, \"" + m.Name + "\", _m_" + m.Name + ");");
            foreach (var e in events.Where(e => !e.IsStatic))
                w.AppendLine("            Utils.RegisterFunc(L, Utils.METHOD_IDX, \"" + e.Name + "\", _e_" + e.Name + ");");
            foreach (var g in getters.Where(g => !g.IsStatic))
                w.AppendLine("            Utils.RegisterFunc(L, Utils.GETTER_IDX, \"" + g.Name + "\", _g_get_" + g.Name + ");");
            foreach (var s in setters.Where(s => !s.IsStatic))
                w.AppendLine("            Utils.RegisterFunc(L, Utils.SETTER_IDX, \"" + s.Name + "\", _s_set_" + s.Name + ");");
            foreach (var l in lazymembers.Where(l => !l.IsStatic))
                w.AppendLine("            Utils.RegisterLazyFunc(L, Utils." + l.Index + ", \"" + l.Name + "\", type, " + l.MemberType + ", false);");
            w.AppendLine("            Utils.EndObjectRegister(type, L, translator, " + (indexers.Count > 0 ? "__CSIndexer" : "null") + ", " + (newindexers.Count > 0 ? "__NewIndexer" : "null") + ",");
            w.AppendLine("                null, null, null);");
            w.AppendLine();
            w.AppendLine("            Utils.BeginClassRegister(type, L, __CreateInstance, " + clsFieldCount + ", " + clsGetterCount + ", " + clsSetterCount + ");");
            foreach (var m in methods.Where(m => m.IsStatic))
                w.AppendLine("            Utils.RegisterFunc(L, Utils.CLS_IDX, \"" + m.Overloads[0].Method.Name + "\", _m_" + m.Name + ");");
            foreach (var e in events.Where(e => e.IsStatic))
                w.AppendLine("            Utils.RegisterFunc(L, Utils.CLS_IDX, \"" + e.Name + "\", _e_" + e.Name + ");");
            foreach (var g in getters.Where(g => g.IsStatic && g.ReadOnly))
                w.AppendLine("            Utils.RegisterObject(L, translator, Utils.CLS_IDX, \"" + g.Name + "\", " + typeName + "." + UnK(g.Name) + ");");
            foreach (var g in getters.Where(g => g.IsStatic && !g.ReadOnly))
                w.AppendLine("            Utils.RegisterFunc(L, Utils.CLS_GETTER_IDX, \"" + g.Name + "\", _g_get_" + g.Name + ");");
            foreach (var s in setters.Where(s => s.IsStatic))
                w.AppendLine("            Utils.RegisterFunc(L, Utils.CLS_SETTER_IDX, \"" + s.Name + "\", _s_set_" + s.Name + ");");
            foreach (var l in lazymembers.Where(l => l.IsStatic))
                w.AppendLine("            Utils.RegisterLazyFunc(L, Utils." + l.Index + ", \"" + l.Name + "\", type, " + l.MemberType + ", true);");
            w.AppendLine("            Utils.EndClassRegister(type, L, translator);");
            w.AppendLine("        }");
            w.AppendLine();

            EmitCreateInstance(w, typeName);
            if (indexers.Count > 0) EmitIndexer(w);
            if (newindexers.Count > 0) EmitNewIndexer(w);
            foreach (var op in operators) EmitOperator(w, op, typeName);
            foreach (var m in methods) EmitMethod(w, m, typeName);
            foreach (var g in getters)
            {
                if (g.IsStatic && g.ReadOnly) continue;
                EmitGetter(w, g, typeName);
            }
            foreach (var s in setters) EmitSetter(w, s, typeName);
            foreach (var e in events) EmitEvent(w, e, typeName);

            w.AppendLine("    }");
            w.AppendLine("}");
            return w.ToString();
        }

        const string Callback = "        [MonoPInvokeCallbackAttribute(typeof(LuaCSFunction))]";
        const string CatchReturn = "            } catch(System.Exception gen_e) {\n                return LuaAPI.luaL_error(L, \"c# exception:\" + gen_e);\n            }";

        void EmitCreateInstance(StringBuilder w, string typeName)
        {
            w.AppendLine(Callback);
            w.AppendLine("        static int __CreateInstance(RealStatePtr L)");
            w.AppendLine("        {");
            if (constructors.Count == 0 && !type.IsValueType)
            {
                w.AppendLine("            return LuaAPI.luaL_error(L, \"" + typeName + " does not have a constructor!\");");
                w.AppendLine("        }");
                return;
            }
            w.AppendLine("            try {");
            w.AppendLine("                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
            bool hasZeroParamsCtor = false;
            foreach (var ctor in constructors)
            {
                var parameters = ctor.Method.Parameters;
                if (parameters.Length == 0) hasZeroParamsCtor = true;
                int defCount = ctor.DefaultCount;
                int paramCount = parameters.Length;
                int inNum = parameters.Count(p => p.RefKind != RefKind.Out);
                int outNum = parameters.Count(p => p.RefKind != RefKind.None);
                int realParamCount = paramCount - defCount;
                bool hasVParams = paramCount > 0 && parameters[paramCount - 1].IsParams;
                int inPos = 0;
                var cond = new StringBuilder();
                cond.Append("if(LuaAPI.lua_gettop(L) " + (hasVParams ? ">=" : "==") + " " + (inNum + 1 - defCount - (hasVParams ? 1 : 0)));
                for (int pi = 0; pi < realParamCount; pi++)
                {
                    var p = parameters[pi];
                    var ptype = p.Type;
                    bool isV = hasVParams && pi == paramCount - 1;
                    if (p.RefKind != RefKind.Out)
                    {
                        inPos++;
                        cond.Append(" && " + st.Check(isV ? ((IArrayTypeSymbol)ptype).ElementType : ptype, inPos + 1, isV));
                    }
                }
                cond.Append(")");
                w.AppendLine("                " + cond);
                w.AppendLine("                {");
                for (int pi = 0; pi < realParamCount; pi++)
                {
                    var p = parameters[pi];
                    w.AppendLine("                    " + st.Caster(p.Type, pi + 2, LocalName(p.Name), true, hasVParams && pi == paramCount - 1) + ";");
                }
                var args = string.Join(", ", Enumerable.Range(0, realParamCount).Select(pi => ArgPrefix(parameters[pi]) + LocalName(parameters[pi].Name)));
                w.AppendLine("                    var gen_ret = new " + typeName + "(" + args + ");");
                w.AppendLine("                    " + st.Push(type, "gen_ret") + ";");
                inPos = 0;
                for (int pi = 0; pi < realParamCount; pi++)
                {
                    var p = parameters[pi];
                    if (p.RefKind != RefKind.Out) inPos++;
                    if (p.RefKind != RefKind.None)
                    {
                        w.AppendLine("                    " + st.Push(p.Type, LocalName(p.Name)) + ";");
                        if (p.RefKind != RefKind.Out && NeedUpdate(p.Type))
                        {
                            w.AppendLine("                    " + st.Update(p.Type, inPos + 1, LocalName(p.Name)) + ";");
                        }
                    }
                }
                w.AppendLine("                    return " + (outNum + 1) + ";");
                w.AppendLine("                }");
            }
            if (!hasZeroParamsCtor && type.IsValueType)
            {
                w.AppendLine("                if (LuaAPI.lua_gettop(L) == 1)");
                w.AppendLine("                {");
                w.AppendLine("                    " + st.Push(type, "default(" + typeName + ")") + ";");
                w.AppendLine("                    return 1;");
                w.AppendLine("                }");
            }
            w.AppendLine("            }");
            w.AppendLine("            catch(System.Exception gen_e) {");
            w.AppendLine("                return LuaAPI.luaL_error(L, \"c# exception:\" + gen_e);");
            w.AppendLine("            }");
            w.AppendLine("            return LuaAPI.luaL_error(L, \"invalid arguments to " + typeName + " constructor!\");");
            w.AppendLine("        }");
        }

        static string LocalName(string name) => "_" + name;

        void EmitIndexer(StringBuilder w)
        {
            w.AppendLine(Callback);
            w.AppendLine("        public static int __CSIndexer(RealStatePtr L)");
            w.AppendLine("        {");
            w.AppendLine("            try {");
            w.AppendLine("                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
            foreach (var indexer in indexers)
            {
                var keyType = indexer.Parameters[0].Type;
                w.AppendLine("                if (" + st.Check(type, 1) + " && " + st.Check(keyType, 2) + ")");
                w.AppendLine("                {");
                w.AppendLine("                    " + Statements.Self(type) + ";");
                w.AppendLine("                    " + st.Caster(keyType, 2, "index", true) + ";");
                w.AppendLine("                    LuaAPI.lua_pushboolean(L, true);");
                w.AppendLine("                    " + st.Push(indexer.ReturnType, "gen_to_be_invoked[index]") + ";");
                w.AppendLine("                    return 2;");
                w.AppendLine("                }");
            }
            w.AppendLine(CatchReturn);
            w.AppendLine("            LuaAPI.lua_pushboolean(L, false);");
            w.AppendLine("            return 1;");
            w.AppendLine("        }");
        }

        void EmitNewIndexer(StringBuilder w)
        {
            w.AppendLine(Callback);
            w.AppendLine("        public static int __NewIndexer(RealStatePtr L)");
            w.AppendLine("        {");
            w.AppendLine("            ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
            w.AppendLine("            try {");
            foreach (var newindexer in newindexers)
            {
                var keyType = newindexer.Parameters[0].Type;
                var valueType = newindexer.Parameters[1].Type;
                w.AppendLine("                if (" + st.Check(type, 1) + " && " + st.Check(keyType, 2) + " && " + st.Check(valueType, 3) + ")");
                w.AppendLine("                {");
                w.AppendLine("                    " + Statements.Self(type) + ";");
                w.AppendLine("                    " + st.Caster(keyType, 2, "key", true) + ";");
                if (IsStruct(valueType))
                {
                    w.AppendLine("                    " + st.Caster(valueType, 3, "gen_value", true) + ";");
                    w.AppendLine("                    gen_to_be_invoked[key] = gen_value;");
                }
                else
                {
                    w.AppendLine("                    " + st.Caster(valueType, 3, "gen_to_be_invoked[key]", false) + ";");
                }
                if (NeedUpdate(type))
                {
                    w.AppendLine("                    " + st.Update(type, 1, "gen_to_be_invoked") + ";");
                }
                w.AppendLine("                    LuaAPI.lua_pushboolean(L, true);");
                w.AppendLine("                    return 1;");
                w.AppendLine("                }");
            }
            w.AppendLine(CatchReturn);
            w.AppendLine("            LuaAPI.lua_pushboolean(L, false);");
            w.AppendLine("            return 1;");
            w.AppendLine("        }");
        }

        void EmitOperator(StringBuilder w, Operator op, string typeName)
        {
            w.AppendLine(Callback);
            w.AppendLine("        static int " + OpNameMap[op.Name] + "(RealStatePtr L)");
            w.AppendLine("        {");
            if (op.Name != "op_UnaryNegation" && op.Name != "op_OnesComplement")
            {
                w.AppendLine("            try {");
                w.AppendLine("                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
                foreach (var overload in op.Overloads)
                {
                    if (overload.Parameters.Length != 2) continue;
                    var left = overload.Parameters[0].Type;
                    var right = overload.Parameters[1].Type;
                    w.AppendLine("                if (" + st.Check(left, 1) + " && " + st.Check(right, 2) + ")");
                    w.AppendLine("                {");
                    w.AppendLine("                    " + st.Caster(left, 1, "leftside", true) + ";");
                    w.AppendLine("                    " + st.Caster(right, 2, "rightside", true) + ";");
                    w.AppendLine("                    " + st.Push(overload.ReturnType, "leftside " + OpCallNameMap[op.Name] + " rightside") + ";");
                    w.AppendLine("                    return 1;");
                    w.AppendLine("                }");
                }
                w.AppendLine("            }");
                w.AppendLine("            catch(System.Exception gen_e) {");
                w.AppendLine("                return LuaAPI.luaL_error(L, \"c# exception:\" + gen_e);");
                w.AppendLine("            }");
                w.AppendLine("            return LuaAPI.luaL_error(L, \"invalid arguments to right hand of " + OpCallNameMap[op.Name] + " operator, need " + typeName + "!\");");
            }
            else
            {
                w.AppendLine("            ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
                w.AppendLine("            try {");
                w.AppendLine("                " + st.Caster(type, 1, "rightside", true) + ";");
                w.AppendLine("                " + st.Push(op.Overloads[0].ReturnType, OpCallNameMap[op.Name] + " rightside") + ";");
                w.AppendLine("            } catch(System.Exception gen_e) {");
                w.AppendLine("                return LuaAPI.luaL_error(L, \"c# exception:\" + gen_e);");
                w.AppendLine("            }");
                w.AppendLine("            return 1;");
            }
            w.AppendLine("        }");
        }

        bool MethodCallNeedTranslator(MethodGroup method) =>
            method.Overloads.Any(o => Statements.CallNeedTranslator(o.Method.IsStatic, o.Method.ReturnType, o.Method.Parameters, false));

        void EmitMethod(StringBuilder w, MethodGroup method, string typeName)
        {
            w.AppendLine(Callback);
            w.AppendLine("        static int _m_" + method.Name + "(RealStatePtr L)");
            w.AppendLine("        {");
            w.AppendLine("            try {");
            if (MethodCallNeedTranslator(method) || !method.IsStatic)
            {
                w.AppendLine("                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
            }
            if (!method.IsStatic)
            {
                w.AppendLine("                " + Statements.Self(type) + ";");
            }
            if (method.Overloads.Count > 1)
            {
                w.AppendLine("                int gen_param_count = LuaAPI.lua_gettop(L);");
            }
            foreach (var o in method.Overloads)
            {
                var overload = o.Method;
                var parameters = MethodParameters(overload).ToList();
                int inNum = parameters.Count(p => p.RefKind != RefKind.Out);
                int paramOffset = method.IsStatic ? 0 : 1;
                int outNum = parameters.Count(p => p.RefKind != RefKind.None);
                bool hasReturn = !overload.ReturnsVoid;
                int defCount = o.DefaultCount;
                int paramCount = parameters.Count;
                int realParamCount = paramCount - defCount;
                bool hasVParams = paramCount > 0 && parameters[paramCount - 1].IsParams;
                if (method.Overloads.Count > 1)
                {
                    var cond = new StringBuilder("                if(gen_param_count " + (hasVParams ? ">=" : "==") + " " + (inNum + paramOffset - defCount - (hasVParams ? 1 : 0)));
                    int inPos = 0;
                    for (int pi = 0; pi < realParamCount; pi++)
                    {
                        var p = parameters[pi];
                        bool isV = hasVParams && pi == paramCount - 1;
                        if (p.RefKind != RefKind.Out)
                        {
                            inPos++;
                            cond.Append("&& " + st.Check(isV ? ((IArrayTypeSymbol)p.Type).ElementType : p.Type, inPos + paramOffset, isV));
                        }
                    }
                    cond.Append(") ");
                    w.AppendLine(cond.ToString());
                }
                w.AppendLine("                {");
                bool isIndexerGet = overload.MethodKind == MethodKind.PropertyGet;
                bool isIndexerSet = overload.MethodKind == MethodKind.PropertySet;
                if (isIndexerGet)
                {
                    var keyType = overload.Parameters[0].Type;
                    w.AppendLine("                    " + st.Caster(keyType, 2, "key", true) + ";");
                    w.AppendLine("                    " + st.Push(overload.ReturnType, "gen_to_be_invoked[key]") + ";");
                }
                else if (isIndexerSet)
                {
                    var keyType = overload.Parameters[0].Type;
                    var valueType = overload.Parameters[1].Type;
                    w.AppendLine("                    " + st.Caster(keyType, 2, "key", true) + ";");
                    w.AppendLine("                    " + st.Caster(valueType, 3, "gen_value", true) + ";");
                    w.AppendLine("                    gen_to_be_invoked[key] = gen_value;");
                }
                else
                {
                    int inPos = 0;
                    for (int pi = 0; pi < realParamCount; pi++)
                    {
                        var p = parameters[pi];
                        if (p.RefKind != RefKind.Out)
                        {
                            inPos++;
                            w.AppendLine("                    " + st.Caster(p.Type, inPos + paramOffset, LocalName(p.Name), true, hasVParams && pi == paramCount - 1) + ";");
                        }
                        else
                        {
                            w.AppendLine("                    " + CsFullTypeName(p.Type) + " " + LocalName(p.Name) + ";");
                        }
                    }
                    var args = string.Join(", ", Enumerable.Range(0, realParamCount).Select(pi => ArgPrefix(parameters[pi]) + LocalName(parameters[pi].Name)));
                    string call;
                    if (IsExtension(overload) && !FirstParamIsInterface(overload))
                    {
                        // an extension method of another class, called on the object
                        call = CsFullTypeName(overload.ContainingType) + "." + UnK(overload.Name) + "(gen_to_be_invoked" + (args.Length > 0 ? ", " + args : "") + ")";
                    }
                    else if (method.IsStatic)
                    {
                        call = CsFullTypeName(overload.ContainingType) + "." + UnK(overload.Name) + "( " + args + " )";
                    }
                    else
                    {
                        call = "gen_to_be_invoked." + UnK(overload.Name) + "( " + args + " )";
                    }
                    w.AppendLine("                    " + (hasReturn ? "var gen_ret = " : "") + call + ";");
                    if (hasReturn)
                    {
                        w.AppendLine("                    " + st.Push(overload.ReturnType, "gen_ret") + ";");
                    }
                    inPos = 0;
                    for (int pi = 0; pi < realParamCount; pi++)
                    {
                        var p = parameters[pi];
                        if (p.RefKind != RefKind.Out) inPos++;
                        if (p.RefKind != RefKind.None)
                        {
                            w.AppendLine("                    " + st.Push(p.Type, LocalName(p.Name)) + ";");
                            if (p.RefKind != RefKind.Out && NeedUpdate(p.Type))
                            {
                                w.AppendLine("                    " + st.Update(p.Type, inPos + paramOffset, LocalName(p.Name)) + ";");
                            }
                        }
                    }
                }
                if (NeedUpdate(type) && !method.IsStatic)
                {
                    w.AppendLine("                    " + st.Update(type, 1, "gen_to_be_invoked") + ";");
                }
                w.AppendLine("                    return " + (outNum + (hasReturn ? 1 : 0)) + ";");
                w.AppendLine("                }");
            }
            w.AppendLine(CatchReturn);
            if (method.Overloads.Count > 1)
            {
                w.AppendLine("            return LuaAPI.luaL_error(L, \"invalid arguments to " + typeName + "." + method.Overloads[0].Method.Name + "!\");");
            }
            w.AppendLine("        }");
        }

        void EmitGetter(StringBuilder w, Accessor getter, string typeName)
        {
            w.AppendLine(Callback);
            w.AppendLine("        static int _g_get_" + getter.Name + "(RealStatePtr L)");
            w.AppendLine("        {");
            w.AppendLine("            try {");
            if (!getter.IsStatic || !Statements.JustLuaType(getter.Type))
            {
                w.AppendLine("                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
            }
            if (!getter.IsStatic)
            {
                w.AppendLine("                " + Statements.Self(type) + ";");
                w.AppendLine("                " + st.Push(getter.Type, "gen_to_be_invoked." + UnK(getter.Name)) + ";");
            }
            else
            {
                w.AppendLine("                " + st.Push(getter.Type, typeName + "." + UnK(getter.Name)) + ";");
            }
            w.AppendLine(CatchReturn);
            w.AppendLine("            return 1;");
            w.AppendLine("        }");
        }

        void EmitSetter(StringBuilder w, Accessor setter, string typeName)
        {
            bool isStruct = IsStruct(setter.Type);
            w.AppendLine(Callback);
            w.AppendLine("        static int _s_set_" + setter.Name + "(RealStatePtr L)");
            w.AppendLine("        {");
            w.AppendLine("            try {");
            if (!setter.IsStatic || !Statements.JustLuaType(setter.Type))
            {
                w.AppendLine("                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
            }
            if (!setter.IsStatic)
            {
                w.AppendLine("                " + Statements.Self(type) + ";");
                if (isStruct)
                {
                    w.AppendLine("                " + st.Caster(setter.Type, 2, "gen_value", true) + ";");
                    w.AppendLine("                gen_to_be_invoked." + UnK(setter.Name) + " = gen_value;");
                }
                else
                {
                    w.AppendLine("                " + st.Caster(setter.Type, 2, "gen_to_be_invoked." + UnK(setter.Name), false) + ";");
                }
            }
            else
            {
                if (isStruct)
                {
                    w.AppendLine("                " + st.Caster(setter.Type, 1, "gen_value", true) + ";");
                    w.AppendLine("                " + typeName + "." + UnK(setter.Name) + " = gen_value;");
                }
                else
                {
                    w.AppendLine("                " + st.Caster(setter.Type, 1, typeName + "." + UnK(setter.Name), false) + ";");
                }
            }
            if (NeedUpdate(type) && !setter.IsStatic)
            {
                w.AppendLine("                " + st.Update(type, 1, "gen_to_be_invoked") + ";");
            }
            w.AppendLine(CatchReturn);
            w.AppendLine("            return 0;");
            w.AppendLine("        }");
        }

        void EmitEvent(StringBuilder w, EventInfo ev, string typeName)
        {
            w.AppendLine(Callback);
            w.AppendLine("        static int _e_" + ev.Name + "(RealStatePtr L)");
            w.AppendLine("        {");
            w.AppendLine("            try {");
            w.AppendLine("                ObjectTranslator translator = ObjectTranslatorPool.Instance.Find(L);");
            w.AppendLine("                int gen_param_count = LuaAPI.lua_gettop(L);");
            if (!ev.IsStatic)
            {
                w.AppendLine("                " + Statements.Self(type) + ";");
                w.AppendLine("                " + st.Caster(ev.Type, 3, "gen_delegate", true) + ";");
                w.AppendLine("                if (gen_delegate == null) {");
                w.AppendLine("                    return LuaAPI.luaL_error(L, \"#3 need " + CsFullTypeName(ev.Type) + "!\");");
                w.AppendLine("                }");
                w.AppendLine("                if (gen_param_count == 3)");
                w.AppendLine("                {");
                if (ev.CanAdd)
                {
                    w.AppendLine("                    if (LuaAPI.xlua_is_eq_str(L, 2, \"+\")) {");
                    w.AppendLine("                        gen_to_be_invoked." + UnK(ev.Name) + " += gen_delegate;");
                    w.AppendLine("                        return 0;");
                    w.AppendLine("                    }");
                }
                if (ev.CanRemove)
                {
                    w.AppendLine("                    if (LuaAPI.xlua_is_eq_str(L, 2, \"-\")) {");
                    w.AppendLine("                        gen_to_be_invoked." + UnK(ev.Name) + " -= gen_delegate;");
                    w.AppendLine("                        return 0;");
                    w.AppendLine("                    }");
                }
                w.AppendLine("                }");
                w.AppendLine(CatchReturn);
                w.AppendLine("            LuaAPI.luaL_error(L, \"invalid arguments to " + typeName + "." + ev.Name + "!\");");
                w.AppendLine("            return 0;");
            }
            else
            {
                w.AppendLine("                " + st.Caster(ev.Type, 2, "gen_delegate", true) + ";");
                w.AppendLine("                if (gen_delegate == null) {");
                w.AppendLine("                    return LuaAPI.luaL_error(L, \"#2 need " + CsFullTypeName(ev.Type) + "!\");");
                w.AppendLine("                }");
                if (ev.CanAdd)
                {
                    w.AppendLine("                if (gen_param_count == 2 && LuaAPI.xlua_is_eq_str(L, 1, \"+\")) {");
                    w.AppendLine("                    " + typeName + "." + UnK(ev.Name) + " += gen_delegate;");
                    w.AppendLine("                    return 0;");
                    w.AppendLine("                }");
                }
                if (ev.CanRemove)
                {
                    w.AppendLine("                if (gen_param_count == 2 && LuaAPI.xlua_is_eq_str(L, 1, \"-\")) {");
                    w.AppendLine("                    " + typeName + "." + UnK(ev.Name) + " -= gen_delegate;");
                    w.AppendLine("                    return 0;");
                    w.AppendLine("                }");
                }
                w.AppendLine(CatchReturn);
                w.AppendLine("            return LuaAPI.luaL_error(L, \"invalid arguments to " + typeName + "." + ev.Name + "!\");");
            }
            w.AppendLine("        }");
        }
    }
}
