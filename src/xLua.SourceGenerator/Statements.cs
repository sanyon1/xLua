using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using static XLua.SourceGenerator.Symbols;

namespace XLua.SourceGenerator
{
    // The C# statements that move values between the Lua stack and C#: the helpers the templates
    // of the old generator shared (TemplateCommon.lua). A type is never by-ref here: callers pass
    // the type of a ref or out parameter itself.
    sealed class Statements
    {
        static readonly Dictionary<string, string> fixChecker = new Dictionary<string, string>
        {
            { "System.Boolean", "LuaTypes.LUA_TBOOLEAN == LuaAPI.lua_type" },
            { "System.Byte", "LuaTypes.LUA_TNUMBER == LuaAPI.lua_type" },
            { "System.Char", "LuaTypes.LUA_TNUMBER == LuaAPI.lua_type" },
            { "System.Double", "LuaTypes.LUA_TNUMBER == LuaAPI.lua_type" },
            { "System.Int16", "LuaTypes.LUA_TNUMBER == LuaAPI.lua_type" },
            { "System.Int32", "LuaTypes.LUA_TNUMBER == LuaAPI.lua_type" },
            { "System.SByte", "LuaTypes.LUA_TNUMBER == LuaAPI.lua_type" },
            { "System.Single", "LuaTypes.LUA_TNUMBER == LuaAPI.lua_type" },
            { "System.UInt16", "LuaTypes.LUA_TNUMBER == LuaAPI.lua_type" },
            { "System.UInt32", "LuaTypes.LUA_TNUMBER == LuaAPI.lua_type" },
            { "System.IntPtr", "LuaTypes.LUA_TLIGHTUSERDATA == LuaAPI.lua_type" },
        };

        static readonly Dictionary<string, string> typedCaster = new Dictionary<string, string>
        {
            { "System.Byte", "LuaAPI.xlua_tointeger" },
            { "System.Char", "LuaAPI.xlua_tointeger" },
            { "System.Int16", "LuaAPI.xlua_tointeger" },
            { "System.SByte", "LuaAPI.xlua_tointeger" },
            { "System.Single", "LuaAPI.lua_tonumber" },
            { "System.UInt16", "LuaAPI.xlua_tointeger" },
        };

        static readonly Dictionary<string, string> fixCaster = new Dictionary<string, string>
        {
            { "System.Double", "LuaAPI.lua_tonumber" },
            { "System.String", "LuaAPI.lua_tostring" },
            { "System.Boolean", "LuaAPI.lua_toboolean" },
            { "System.Byte[]", "LuaAPI.lua_tobytes" },
            { "System.IntPtr", "LuaAPI.lua_touserdata" },
            { "System.UInt32", "LuaAPI.xlua_touint" },
            { "System.UInt64", "LuaAPI.lua_touint64" },
            { "System.Int32", "LuaAPI.xlua_tointeger" },
            { "System.Int64", "LuaAPI.lua_toint64" },
        };

        static readonly Dictionary<string, string> fixPush = new Dictionary<string, string>
        {
            { "System.Byte", "LuaAPI.xlua_pushinteger" },
            { "System.Char", "LuaAPI.xlua_pushinteger" },
            { "System.Int16", "LuaAPI.xlua_pushinteger" },
            { "System.Int32", "LuaAPI.xlua_pushinteger" },
            { "System.Int64", "LuaAPI.lua_pushint64" },
            { "System.SByte", "LuaAPI.xlua_pushinteger" },
            { "System.Single", "LuaAPI.lua_pushnumber" },
            { "System.UInt16", "LuaAPI.xlua_pushinteger" },
            { "System.UInt32", "LuaAPI.xlua_pushuint" },
            { "System.UInt64", "LuaAPI.lua_pushuint64" },
            { "System.Double", "LuaAPI.lua_pushnumber" },
            { "System.String", "LuaAPI.lua_pushstring" },
            { "System.Byte[]", "LuaAPI.lua_pushstring" },
            { "System.Boolean", "LuaAPI.lua_pushboolean" },
            { "System.IntPtr", "LuaAPI.lua_pushlightuserdata" },
            { "System.Decimal", "translator.PushDecimal" },
            { "System.Object", "translator.PushAny" },
        };

        static readonly HashSet<string> notranslator = new HashSet<string>
        {
            "System.Byte", "System.Char", "System.Int16", "System.Int32", "System.Int64", "System.SByte",
            "System.Single", "System.UInt16", "System.UInt32", "System.UInt64", "System.Double",
            "System.String", "System.Boolean", "System.Void", "System.IntPtr", "System.Byte[]",
        };

        // the value types with typed push/get/update code (translator.PushXxx): [GCOptimize] structs and enums
        readonly HashSet<ITypeSymbol> genPushAndUpdateTypes;

        public Statements(IEnumerable<ITypeSymbol> genPushAndUpdateTypes)
        {
            this.genPushAndUpdateTypes = new HashSet<ITypeSymbol>(genPushAndUpdateTypes, SymbolEqualityComparer.Default);
        }

        public bool HasTypedPush(ITypeSymbol t) => genPushAndUpdateTypes.Contains(t);

        public static bool JustLuaType(ITypeSymbol t) => t.SpecialType == SpecialType.System_Void || notranslator.Contains(TestName(t));

        public string Check(ITypeSymbol t, string idx, bool isVParams = false)
        {
            string condStart = isVParams ? "(LuaTypes.LUA_TNONE == LuaAPI.lua_type(L, " + idx + ") || " : "";
            string condEnd = isVParams ? ")" : "";
            string testname = TestName(t);
            switch (testname)
            {
                case "System.String":
                case "System.Byte[]":
                    return condStart + "(LuaAPI.lua_isnil(L, " + idx + ") || LuaAPI.lua_type(L, " + idx + ") == LuaTypes.LUA_TSTRING)" + condEnd;
                case "System.Int64":
                    return condStart + "(LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, " + idx + ") || LuaAPI.lua_isint64(L, " + idx + "))" + condEnd;
                case "System.UInt64":
                    return condStart + "(LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, " + idx + ") || LuaAPI.lua_isuint64(L, " + idx + "))" + condEnd;
                case "System.Decimal":
                    return condStart + "(LuaTypes.LUA_TNUMBER == LuaAPI.lua_type(L, " + idx + ") || translator.IsDecimal(L, " + idx + "))" + condEnd;
                case "XLua.LuaTable":
                    return condStart + "(LuaAPI.lua_isnil(L, " + idx + ") || LuaAPI.lua_type(L, " + idx + ") == LuaTypes.LUA_TTABLE)" + condEnd;
                case "XLua.LuaFunction":
                    return condStart + "(LuaAPI.lua_isnil(L, " + idx + ") || LuaAPI.lua_type(L, " + idx + ") == LuaTypes.LUA_TFUNCTION)" + condEnd;
            }
            string check;
            if (!fixChecker.TryGetValue(testname, out check))
            {
                check = "translator.Assignable<" + CsFullTypeName(t) + ">";
            }
            return condStart + check + "(L, " + idx + ")" + condEnd;
        }

        public string Check(ITypeSymbol t, int idx, bool isVParams = false) => Check(t, idx.ToString(), isVParams);

        // Reads the value at idx into var_name, declaring it when needDeclare.
        public string Caster(ITypeSymbol t, string idx, string varName, bool needDeclare, bool isVParams = false)
        {
            string testname = TestName(t);
            string statement = "";
            bool isStruct = IsStruct(t);
            if (needDeclare)
            {
                statement = CsFullTypeName(t) + " " + varName;
                if (isStruct && !typedCaster.ContainsKey(testname) && !fixCaster.ContainsKey(testname))
                {
                    statement += ";";
                }
                else
                {
                    statement += " = ";
                }
            }
            else if (!isStruct)
            {
                statement = varName + " = ";
            }

            if (isVParams)
            {
                return statement + "translator.GetParams<" + CsFullTypeName(((IArrayTypeSymbol)t).ElementType) + ">(L, " + idx + ")";
            }
            string caster;
            if (typedCaster.TryGetValue(testname, out caster))
            {
                return statement + "(" + CsFullTypeName(t) + ")" + caster + "(L, " + idx + ")";
            }
            if (IsDelegate(t))
            {
                return statement + "translator.GetDelegate<" + CsFullTypeName(t) + ">(L, " + idx + ")";
            }
            if (fixCaster.TryGetValue(testname, out caster))
            {
                return statement + caster + "(L, " + idx + ")";
            }
            if (testname == "System.Object")
            {
                return statement + "translator.GetObject(L, " + idx + ", typeof(" + CsFullTypeName(t) + "))";
            }
            if (isStruct)
            {
                return statement + "translator.Get(L, " + idx + ", out " + varName + ")";
            }
            return statement + "(" + CsFullTypeName(t) + ")translator.GetObject(L, " + idx + ", typeof(" + CsFullTypeName(t) + "))";
        }

        public string Caster(ITypeSymbol t, int idx, string varName, bool needDeclare, bool isVParams = false) =>
            Caster(t, idx.ToString(), varName, needDeclare, isVParams);

        public string Push(ITypeSymbol t, string variable, bool isVParams = false)
        {
            if (isVParams)
            {
                string itemPush = Push(((IArrayTypeSymbol)t).ElementType, variable + "[__gen_i]");
                return "if (" + variable + " != null)  { for (int __gen_i = 0; __gen_i < " + variable + ".Length; ++__gen_i) " + itemPush + "; }";
            }
            string testname = TestName(t);
            string push;
            if (fixPush.TryGetValue(testname, out push))
            {
                return push + "(L, " + variable + ")";
            }
            if (genPushAndUpdateTypes.Contains(t))
            {
                return "translator.Push" + CSVariableName(t) + "(L, " + variable + ")";
            }
            if (IsInterface(t) || IsNullable(t))
            {
                return "translator.PushAny(L, " + variable + ")";
            }
            return "translator.Push(L, " + variable + ")";
        }

        public string Update(ITypeSymbol t, string idx, string variable)
        {
            if (genPushAndUpdateTypes.Contains(t))
            {
                return "translator.Update" + CSVariableName(t) + "(L, " + idx + ", " + variable + ")";
            }
            return "translator.Update(L, " + idx + ", " + variable + ")";
        }

        public string Update(ITypeSymbol t, int idx, string variable) => Update(t, idx.ToString(), variable);

        public static string Self(ITypeSymbol t)
        {
            string name = CsFullTypeName(t);
            if (IsStruct(t))
            {
                return name + " gen_to_be_invoked;translator.Get(L, 1, out gen_to_be_invoked)";
            }
            if (t.SpecialType == SpecialType.System_Object)
            {
                return "object gen_to_be_invoked = translator.FastGetCSObj(L, 1)";
            }
            return name + " gen_to_be_invoked = (" + name + ")translator.FastGetCSObj(L, 1)";
        }

        // Whether a call needs the translator: anything but numbers, strings and the like.
        public static bool CallNeedTranslator(bool isStatic, ITypeSymbol returnType, IEnumerable<IParameterSymbol> parameters, bool isDelegate)
        {
            if (!isStatic && !isDelegate) return true;
            if (!JustLuaType(returnType)) return true;
            return parameters.Any(p => p.IsParams || !JustLuaType(p.Type));
        }
    }
}
