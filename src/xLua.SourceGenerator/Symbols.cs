using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace XLua.SourceGenerator
{
    // What the generator asks of types and members, in the terms of Roslyn symbols. Mirrors what
    // the reflection based generator asked of System.Type, so the generated code is the same.
    static class Symbols
    {
        public static bool IsPrimitive(ITypeSymbol t)
        {
            switch (t.SpecialType)
            {
                case SpecialType.System_Boolean:
                case SpecialType.System_Byte:
                case SpecialType.System_SByte:
                case SpecialType.System_Int16:
                case SpecialType.System_UInt16:
                case SpecialType.System_Int32:
                case SpecialType.System_UInt32:
                case SpecialType.System_Int64:
                case SpecialType.System_UInt64:
                case SpecialType.System_IntPtr:
                case SpecialType.System_UIntPtr:
                case SpecialType.System_Char:
                case SpecialType.System_Double:
                case SpecialType.System_Single:
                    return true;
            }
            return false;
        }

        public static bool IsEnum(ITypeSymbol t) => t.TypeKind == TypeKind.Enum;

        public static bool IsInterface(ITypeSymbol t) => t.TypeKind == TypeKind.Interface;

        public static bool IsDelegate(ITypeSymbol t) =>
            t.TypeKind == TypeKind.Delegate
            || t.SpecialType == SpecialType.System_Delegate
            || t.SpecialType == SpecialType.System_MulticastDelegate;

        // a value type that is not primitive (enums and decimal included)
        public static bool IsStruct(ITypeSymbol t) => t.IsValueType && !IsPrimitive(t);

        // what CopyByValue.IsStruct says at run time
        public static bool IsPlainStruct(ITypeSymbol t) => t.IsValueType && !IsEnum(t) && !IsPrimitive(t);

        public static bool NeedUpdate(ITypeSymbol t) =>
            t.IsValueType && !IsPrimitive(t) && !IsEnum(t) && t.SpecialType != SpecialType.System_Decimal;

        public static bool IsNullable(ITypeSymbol t) => t.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

        public static bool IsByteArray(ITypeSymbol t) =>
            t is IArrayTypeSymbol a && a.Rank == 1 && a.ElementType.SpecialType == SpecialType.System_Byte;

        // The name the fixed tables of the generator use: System.Int32, System.Byte[], XLua.LuaTable.
        public static string TestName(ITypeSymbol t)
        {
            if (t == null) return "";
            if (t is ITypeParameterSymbol tp) return TestName(EffectiveType(tp));
            if (IsByteArray(t)) return "System.Byte[]";
            if (t is INamedTypeSymbol n && !n.IsGenericType)
            {
                return n.ToDisplayString(MetadataFormat);
            }
            return "";
        }

        static readonly SymbolDisplayFormat MetadataFormat = new SymbolDisplayFormat(
            globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

        static readonly SymbolDisplayFormat FullFormat = SymbolDisplayFormat.FullyQualifiedFormat
            .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers | SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

        // The type a generic parameter of a method stands for in generated code: its class constraint.
        public static ITypeSymbol EffectiveType(ITypeParameterSymbol tp)
        {
            ITypeSymbol best = null;
            foreach (var c in tp.ConstraintTypes)
            {
                if (c.TypeKind == TypeKind.Class && (best == null || IsAssignableTo(c, best)))
                {
                    best = c;
                }
            }
            return best;
        }

        public static string CsFullTypeName(ITypeSymbol t)
        {
            if (t is ITypeParameterSymbol tp)
            {
                var eff = EffectiveType(tp);
                return eff == null ? tp.Name : CsFullTypeName(eff);
            }
            return t.ToDisplayString(FullFormat);
        }

        // Reflection's Type.ToString(): System.Collections.Generic.List`1[System.Int32], A+B.
        public static string ReflectionName(ITypeSymbol t)
        {
            if (t is IArrayTypeSymbol a)
            {
                return ReflectionName(a.ElementType) + "[" + new string(',', a.Rank - 1) + "]";
            }
            if (t is ITypeParameterSymbol) return t.Name;
            var n = (INamedTypeSymbol)t;
            var sb = new StringBuilder();
            if (n.ContainingType != null)
            {
                sb.Append(ReflectionName(n.ContainingType.IsGenericType ? n.ContainingType.ConstructedFrom : n.ContainingType)).Append('+');
            }
            else if (n.ContainingNamespace != null && !n.ContainingNamespace.IsGlobalNamespace)
            {
                sb.Append(n.ContainingNamespace.ToDisplayString()).Append('.');
            }
            sb.Append(n.MetadataName);
            var args = AllTypeArguments(n);
            if (args.Count > 0 && !n.IsUnboundGenericType && !(n.IsDefinition && n.IsGenericType))
            {
                sb.Append('[').Append(string.Join(",", args.Select(ReflectionName))).Append(']');
            }
            return sb.ToString();
        }

        static List<ITypeSymbol> AllTypeArguments(INamedTypeSymbol n)
        {
            var list = new List<ITypeSymbol>();
            if (n.ContainingType != null) list.AddRange(AllTypeArguments(n.ContainingType));
            list.AddRange(n.TypeArguments);
            return list;
        }

        // A name usable in identifiers, unique per type: SystemCollectionsGenericList_1_SystemInt32_.
        public static string CSVariableName(ITypeSymbol t)
        {
            if (t is IArrayTypeSymbol a)
            {
                return CSVariableName(a.ElementType) + "_" + a.Rank + "_";
            }
            return ReflectionName(t).Replace("&", "").Replace("+", "").Replace("`", "_").Replace(".", "")
                .Replace("[", "_").Replace("]", "_").Replace(",", "");
        }

        public static string UnK(string name)
        {
            return SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;
        }

        public static bool HasAttribute(ISymbol symbol, string fullName)
        {
            foreach (var a in symbol.GetAttributes())
            {
                if (a.AttributeClass != null && a.AttributeClass.ToDisplayString(MetadataFormat) == fullName) return true;
            }
            return false;
        }

        public static AttributeData GetAttribute(ISymbol symbol, string fullName)
        {
            foreach (var a in symbol.GetAttributes())
            {
                if (a.AttributeClass != null && a.AttributeClass.ToDisplayString(MetadataFormat) == fullName) return a;
            }
            return null;
        }

        public static string FullName(INamedTypeSymbol t) => t.ToDisplayString(MetadataFormat);

        public static bool IsObsolete(ISymbol s)
        {
            if (s == null) return false;
            if (HasAttribute(s, "System.ObsoleteAttribute")) return true;
            if (s is ITypeSymbol && s.ContainingType != null) return IsObsolete(s.ContainingType);
            return false;
        }

        // Whether code outside the assembly can name the type.
        public static bool IsPublic(ITypeSymbol t)
        {
            switch (t)
            {
                case IArrayTypeSymbol a: return IsPublic(a.ElementType);
                case IPointerTypeSymbol _: return false;
                case ITypeParameterSymbol _: return true;
                case INamedTypeSymbol n:
                    for (var c = n; c != null; c = c.ContainingType)
                    {
                        if (c.DeclaredAccessibility != Accessibility.Public) return false;
                    }
                    foreach (var arg in n.TypeArguments)
                    {
                        if (!IsPublic(arg)) return false;
                    }
                    return true;
            }
            return false;
        }

        public static bool HasGenericParameter(ITypeSymbol t)
        {
            switch (t)
            {
                case ITypeParameterSymbol _: return true;
                case IArrayTypeSymbol a: return HasGenericParameter(a.ElementType);
                case INamedTypeSymbol n: return n.TypeArguments.Any(HasGenericParameter) || (n.ContainingType != null && HasGenericParameter(n.ContainingType));
            }
            return false;
        }

        // Types generated code cannot handle: pointers, ref structs (Span) and the like.
        public static bool IsUnsupported(ITypeSymbol t)
        {
            switch (t)
            {
                case IPointerTypeSymbol _: return true;
                case IFunctionPointerTypeSymbol _: return true;
                case IArrayTypeSymbol a: return IsUnsupported(a.ElementType);
                case INamedTypeSymbol n:
                    if (n.IsRefLikeType) return true;
                    if (n.TypeKind == TypeKind.Error) return true;
                    return n.TypeArguments.Any(IsUnsupported);
            }
            return t.TypeKind == TypeKind.Error || t.TypeKind == TypeKind.Dynamic;
        }

        public static bool IsAssignableTo(ITypeSymbol from, ITypeSymbol to)
        {
            if (SymbolEqualityComparer.Default.Equals(from, to)) return true;
            if (to.SpecialType == SpecialType.System_Object) return true;
            for (var b = from.BaseType; b != null; b = b.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(b, to)) return true;
            }
            foreach (var i in from.AllInterfaces)
            {
                if (SymbolEqualityComparer.Default.Equals(i, to)) return true;
            }
            return false;
        }

        // reflection's paramType.IsAssignableFrom(typeof(string))
        public static bool StringAssignableTo(ITypeSymbol t, Compilation compilation)
        {
            return IsAssignableTo(compilation.GetSpecialType(SpecialType.System_String), t);
        }

        public static bool IsPublicMember(ISymbol s) => s.DeclaredAccessibility == Accessibility.Public;

        public static bool IsParams(IParameterSymbol p) => p.IsParams;

        public static bool IsOut(IParameterSymbol p) => p.RefKind == RefKind.Out;

        public static bool IsByRef(IParameterSymbol p) => p.RefKind != RefKind.None;

        // "out " / "ref " / "in " before an argument or parameter
        public static string RefPrefix(IParameterSymbol p)
        {
            switch (p.RefKind)
            {
                case RefKind.Out: return "out ";
                case RefKind.Ref: return "ref ";
                case RefKind.In: return "in ";
            }
            return "";
        }

        // the modifier when passing an argument: an in parameter takes the plain value
        public static string ArgPrefix(IParameterSymbol p)
        {
            switch (p.RefKind)
            {
                case RefKind.Out: return "out ";
                case RefKind.Ref: return "ref ";
            }
            return "";
        }

        public static bool SignatureSupported(IMethodSymbol m)
        {
            if (m.ReturnsByRef || m.ReturnsByRefReadonly) return false;
            if (!m.ReturnsVoid && IsUnsupported(m.ReturnType)) return false;
            foreach (var p in m.Parameters)
            {
                if (IsUnsupported(p.Type)) return false;
            }
            return true;
        }

        public static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
        {
            foreach (var t in ns.GetTypeMembers())
            {
                foreach (var n in WithNested(t)) yield return n;
            }
            foreach (var child in ns.GetNamespaceMembers())
            {
                foreach (var t in AllTypes(child)) yield return t;
            }
        }

        static IEnumerable<INamedTypeSymbol> WithNested(INamedTypeSymbol t)
        {
            yield return t;
            foreach (var n in t.GetTypeMembers())
            {
                foreach (var m in WithNested(n)) yield return m;
            }
        }
    }
}
