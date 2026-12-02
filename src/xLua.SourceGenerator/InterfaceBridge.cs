using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using static XLua.SourceGenerator.Symbols;

namespace XLua.SourceGenerator
{
    // A class implementing a [CSharpCallLua] interface by calling the functions of a Lua table
    // (LuaInterfaceBridge.tpl.txt of the old generator).
    sealed class InterfaceBridge
    {
        readonly Gen gen;
        readonly INamedTypeSymbol type;
        readonly Statements st;

        public InterfaceBridge(Gen gen, INamedTypeSymbol type)
        {
            this.gen = gen;
            this.type = type;
            this.st = gen.Statements;
        }

        IEnumerable<INamedTypeSymbol> Interfaces => new[] { type }.Concat(type.AllInterfaces);

        static bool NeedTranslator(IMethodSymbol m) =>
            !Statements.JustLuaType(m.ReturnType) || m.Parameters.Any(p => p.IsParams || !Statements.JustLuaType(p.Type));

        public string Emit()
        {
            string bridge = CSVariableName(type) + "Bridge";
            var w = new StringBuilder(Gen.FileHeader);
            w.AppendLine("using XLua;");
            w.AppendLine("using System;");
            w.AppendLine("namespace XLua.CSObjectWrap");
            w.AppendLine("{");
            w.AppendLine("    internal class " + bridge + " : LuaBase, " + CsFullTypeName(type));
            w.AppendLine("    {");
            w.AppendLine("        RealStatePtr rawL;");
            w.AppendLine("        public static LuaBase __Create(int reference, LuaEnv luaenv)");
            w.AppendLine("        {");
            w.AppendLine("            return new " + bridge + "(reference, luaenv);");
            w.AppendLine("        }");
            w.AppendLine("        public " + bridge + "(int reference, LuaEnv luaenv) : base(reference, luaenv)");
            w.AppendLine("        {");
            w.AppendLine("            rawL = luaenv.L;");
            w.AppendLine("        }");

            var methods = Interfaces.SelectMany(i => i.GetMembers().OfType<IMethodSymbol>())
                .Where(m => m.MethodKind == MethodKind.Ordinary && !m.IsStatic && !m.IsGenericMethod
                    && !m.Name.StartsWith("op_") && !m.Name.StartsWith("add_") && !m.Name.StartsWith("remove_"));
            foreach (var m in methods)
            {
                EmitMethod(w, m);
            }
            foreach (var p in Interfaces.SelectMany(i => i.GetMembers().OfType<IPropertySymbol>()).Where(p => !p.IsIndexer && !p.IsStatic))
            {
                EmitProperty(w, p);
            }
            foreach (var e in Interfaces.SelectMany(i => i.GetMembers().OfType<IEventSymbol>()).Where(e => !e.IsStatic))
            {
                EmitEvent(w, e);
            }
            foreach (var p in Interfaces.SelectMany(i => i.GetMembers().OfType<IPropertySymbol>()).Where(p => p.IsIndexer && !p.IsStatic))
            {
                EmitIndexer(w, p);
            }
            w.AppendLine("    }");
            w.AppendLine("}");
            return w.ToString();
        }

        string ParamList(IEnumerable<IParameterSymbol> ps) =>
            string.Join(", ", ps.Select(p => RefPrefix(p) + CsFullTypeName(p.Type) + " " + UnK(p.Name)));

        // pushes the arguments, calls the Lua function on the stack and reads back what it returns
        void EmitCall(StringBuilder w, IMethodSymbol m, string luaName, string indent, IList<IParameterSymbol> parameters, ITypeSymbol returnType, bool fixedTwoArgs)
        {
            int inNum = parameters.Count(p => p.RefKind != RefKind.Out);
            int outNum = parameters.Count(p => p.RefKind == RefKind.Out || p.RefKind == RefKind.Ref);
            bool hasReturn = returnType != null;
            int outIdx = hasReturn ? 2 : 1;
            if (hasReturn) outNum++;
            w.AppendLine(indent + "lock (luaEnv.luaEnvLock)");
            w.AppendLine(indent + "{");
            w.AppendLine(indent + "    RealStatePtr L = this.rawL;");
            w.AppendLine(indent + "    int err_func = LuaAPI.load_error_func(L, luaEnv.errorFuncRef);");
            if (NeedTranslator(m)) w.AppendLine(indent + "    ObjectTranslator translator = luaEnv.translator;");
            w.AppendLine(indent + "    LuaAPI.lua_getref(L, luaReference);");
            w.AppendLine(indent + "    LuaAPI.xlua_pushasciistring(L, \"" + luaName + "\");");
            w.AppendLine(indent + "    if (0 != LuaAPI.xlua_pgettable(L, -2))");
            w.AppendLine(indent + "    {");
            w.AppendLine(indent + "        luaEnv.ThrowExceptionFromError(err_func - 1);");
            w.AppendLine(indent + "    }");
            w.AppendLine(indent + "    if(!LuaAPI.lua_isfunction(L, -1))");
            w.AppendLine(indent + "    {");
            w.AppendLine(indent + "        LuaAPI.xlua_pushasciistring(L, \"no such function " + luaName + "\");");
            w.AppendLine(indent + "        luaEnv.ThrowExceptionFromError(err_func - 1);");
            w.AppendLine(indent + "    }");
            w.AppendLine(indent + "    LuaAPI.lua_pushvalue(L, -2);");
            w.AppendLine(indent + "    LuaAPI.lua_remove(L, -3);");
            int paramCount = parameters.Count;
            bool hasVParams = paramCount > 0 && parameters[paramCount - 1].IsParams;
            for (int pi = 0; pi < paramCount; pi++)
            {
                var p = parameters[pi];
                if (p.RefKind != RefKind.Out)
                {
                    w.AppendLine(indent + "    " + st.Push(p.Type, UnK(p.Name), hasVParams && pi == paramCount - 1) + ";");
                }
            }
            string nargs;
            if (fixedTwoArgs) nargs = "2";
            else if (hasVParams)
            {
                string last = UnK(parameters[paramCount - 1].Name);
                nargs = inNum + " + (" + last + " == null ? 0 : " + last + ".Length)";
            }
            else nargs = (inNum + 1).ToString();
            w.AppendLine(indent + "    int __gen_error = LuaAPI.lua_pcall(L, " + nargs + ", " + (fixedTwoArgs ? 0 : outNum) + ", err_func);");
            w.AppendLine(indent + "    if (__gen_error != 0)");
            w.AppendLine(indent + "        luaEnv.ThrowExceptionFromError(err_func - 1);");
            if (!fixedTwoArgs)
            {
                foreach (var p in parameters)
                {
                    if (p.RefKind == RefKind.Out || p.RefKind == RefKind.Ref)
                    {
                        w.AppendLine(indent + "    " + st.Caster(p.Type, "err_func + " + outIdx, UnK(p.Name), false) + ";");
                        outIdx++;
                    }
                }
                if (hasReturn) w.AppendLine(indent + "    " + st.Caster(returnType, "err_func + 1", "__gen_ret", true) + ";");
            }
            w.AppendLine(indent + "    LuaAPI.lua_settop(L, err_func - 1);");
            if (hasReturn && !fixedTwoArgs) w.AppendLine(indent + "    return  __gen_ret;");
            w.AppendLine(indent + "}");
        }

        void EmitMethod(StringBuilder w, IMethodSymbol m)
        {
            string ret = m.ReturnsVoid ? "void" : CsFullTypeName(m.ReturnType);
            w.AppendLine("        " + ret + " " + CsFullTypeName(m.ContainingType) + "." + UnK(m.Name) + "(" + ParamList(m.Parameters) + ")");
            w.AppendLine("        {");
            EmitCall(w, m, m.Name, "            ", m.Parameters, m.ReturnsVoid ? null : m.ReturnType, false);
            w.AppendLine("        }");
        }

        void EmitProperty(StringBuilder w, IPropertySymbol property)
        {
            string ptype = CsFullTypeName(property.Type);
            w.AppendLine("        " + ptype + " " + CsFullTypeName(property.ContainingType) + "." + UnK(property.Name));
            w.AppendLine("        {");
            bool justLua = Statements.JustLuaType(property.Type);
            if (property.GetMethod != null)
            {
                w.AppendLine("            get");
                w.AppendLine("            {");
                w.AppendLine("                lock (luaEnv.luaEnvLock)");
                w.AppendLine("                {");
                w.AppendLine("                    RealStatePtr L = this.rawL;");
                w.AppendLine("                    int oldTop = LuaAPI.lua_gettop(L);");
                if (!justLua) w.AppendLine("                    ObjectTranslator translator = luaEnv.translator;");
                w.AppendLine("                    LuaAPI.lua_getref(L, luaReference);");
                w.AppendLine("                    LuaAPI.xlua_pushasciistring(L, \"" + property.Name + "\");");
                w.AppendLine("                    if (0 != LuaAPI.xlua_pgettable(L, -2))");
                w.AppendLine("                    {");
                w.AppendLine("                        luaEnv.ThrowExceptionFromError(oldTop);");
                w.AppendLine("                    }");
                w.AppendLine("                    " + st.Caster(property.Type, "-1", "__gen_ret", true) + ";");
                w.AppendLine("                    LuaAPI.lua_pop(L, 2);");
                w.AppendLine("                    return __gen_ret;");
                w.AppendLine("                }");
                w.AppendLine("            }");
            }
            if (property.SetMethod != null)
            {
                w.AppendLine("            set");
                w.AppendLine("            {");
                w.AppendLine("                lock (luaEnv.luaEnvLock)");
                w.AppendLine("                {");
                w.AppendLine("                    RealStatePtr L = this.rawL;");
                w.AppendLine("                    int oldTop = LuaAPI.lua_gettop(L);");
                if (!justLua) w.AppendLine("                    ObjectTranslator translator = luaEnv.translator;");
                w.AppendLine("                    LuaAPI.lua_getref(L, luaReference);");
                w.AppendLine("                    LuaAPI.xlua_pushasciistring(L, \"" + property.Name + "\");");
                w.AppendLine("                    " + st.Push(property.Type, "value") + ";");
                w.AppendLine("                    if (0 != LuaAPI.xlua_psettable(L, -3))");
                w.AppendLine("                    {");
                w.AppendLine("                        luaEnv.ThrowExceptionFromError(oldTop);");
                w.AppendLine("                    }");
                w.AppendLine("                    LuaAPI.lua_pop(L, 1);");
                w.AppendLine("                }");
                w.AppendLine("            }");
            }
            w.AppendLine("        }");
        }

        void EmitEvent(StringBuilder w, IEventSymbol e)
        {
            w.AppendLine("        event " + CsFullTypeName(e.Type) + " " + CsFullTypeName(e.ContainingType) + "." + UnK(e.Name));
            w.AppendLine("        {");
            foreach (var accessor in new[] { e.AddMethod, e.RemoveMethod })
            {
                if (accessor == null) continue;
                bool add = accessor == e.AddMethod;
                w.AppendLine("            " + (add ? "add" : "remove"));
                w.AppendLine("            {");
                EmitCall(w, accessor, (add ? "add_" : "remove_") + e.Name, "                ", accessor.Parameters, null, true);
                w.AppendLine("            }");
            }
            w.AppendLine("        }");
        }

        void EmitIndexer(StringBuilder w, IPropertySymbol indexer)
        {
            var any = indexer.GetMethod ?? indexer.SetMethod;
            var key = any.Parameters[0];
            w.AppendLine("        " + CsFullTypeName(indexer.Type) + " " + CsFullTypeName(indexer.ContainingType) + ".this[" + CsFullTypeName(key.Type) + " " + UnK(key.Name) + "]");
            w.AppendLine("        {");
            if (indexer.GetMethod != null)
            {
                var m = indexer.GetMethod;
                w.AppendLine("            get");
                w.AppendLine("            {");
                EmitCall(w, m, m.Name, "                ", m.Parameters, m.ReturnType, false);
                w.AppendLine("            }");
            }
            if (indexer.SetMethod != null)
            {
                var m = indexer.SetMethod;
                w.AppendLine("            set");
                w.AppendLine("            {");
                EmitCall(w, m, m.Name, "                ", m.Parameters, null, false);
                w.AppendLine("            }");
            }
            w.AppendLine("        }");
        }
    }
}
