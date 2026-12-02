# XLua configuration

xLua generates its code while your code compiles: XLua.SourceGenerator runs inside the C# compiler, in Unity (a Roslyn analyzer of the package) and in .NET builds (part of the XLua.Core NuGet package). There is no menu to run and no generated file to keep: the code is part of every compile, in every assembly that has xLua configuration.

The configuration is read from the source and the metadata of the assembly being compiled, never by running code. So it takes two forms only:

**On a type of the assembly**

~~~csharp
[LuaCallCSharp]
public class Shop
{
}
~~~

**On the assembly, naming types of any assembly**

For a system API, a library without source code or a constructed generic type, which you cannot mark, name the types on the assembly. Any file of the assembly will do:

~~~csharp
[assembly: LuaCallCSharp(typeof(GameObject), typeof(Dictionary<string, int>))]
[assembly: CSharpCallLua(typeof(Action<string>))]
~~~

Attribute arguments can only be `typeof(...)`, constants and strings, so the compiler itself makes sure every configuration can be read. Lists computed by code (reflection, LINQ) and filter functions (`Func<MemberInfo, bool>`) are not supported.

**Each assembly generates its own code.** The code for the types an assembly names goes into that assembly and registers itself before the first `LuaEnv` is created (Unity: on load; .NET: when a `LuaEnv` is created, for every assembly of the program). Configure a type in the assembly that uses it; a configuration in an `Editor` folder applies to the editor assembly only.

### XLua.LuaCallCSharp

xLua generates the adapter code for these types: constructing instances, and accessing their fields, properties, methods, operators, indexers and events. Other types are reached by reflection, which is slower.

Marking a static class of extension methods also generates their adapter code and adds them to the methods of the extended types.

xLua only generates code for the types listed, not for their base types. When a member of a base type is called on an object, the base type's code is used if the base type is configured, reflection otherwise.

Reflection is not only slower, it can also fail under IL2CPP when the member was stripped. [ReflectionUse] keeps a type from being stripped.

### XLua.ReflectionUse

Types Lua reaches by reflection. In a Unity build, xLua keeps them (and the [LuaCallCSharp] types) from managed code stripping. Extension methods need [LuaCallCSharp] or [ReflectionUse] on their class to be found by Lua.

~~~csharp
[assembly: ReflectionUse(typeof(System.Linq.Enumerable))]
~~~

### XLua.DoNotGen

Members of a type that get no generated code and are reached by reflection when first used, while the rest of the type has generated code:

~~~csharp
[assembly: DoNotGen(typeof(UnityEngine.Animator), "GetBehaviours", "StartRecording")]
~~~

Compared with ReflectionUse, which covers a whole type, DoNotGen is lazier: only the named members are reflected, and only when first used. Compared with BlackList, the members stay usable from Lua.

### XLua.CSharpCallLua

Delegates a Lua function is turned into (callbacks, events, `LuaTable.Get` of a function) and interfaces a Lua table is turned into need this configuration:

~~~csharp
[CSharpCallLua]
public delegate int Calc(int a, int b);

[assembly: CSharpCallLua(typeof(Action<string>), typeof(System.Collections.IEnumerator))]
~~~

### XLua.GCOptimize

A struct of value types only (it can contain other such structs) or an enum with this configuration is passed between Lua and C# without allocating, arrays of it included. See the 05_NoGc example.

~~~csharp
[GCOptimize]
public struct Pos { public float x, y; }

[assembly: GCOptimize(typeof(UnityEngine.Vector3))]
[assembly: GCOptimize(OptimizeFlag.PackAsTable, typeof(Pos2))]
~~~

Other types (classes with a parameterless constructor, structs with reference fields) get code that converts a Lua table into them without reflection.

GCOptimize also applies in the assemblies that reference the one configuring it: every assembly that passes the type carries its own packing code. The package configures the common UnityEngine value types (Vector2/3/4, Color, Quaternion, Ray, Ray2D, Bounds).

### XLua.AdditionalProperties

GCOptimize packs the public fields of a struct. Properties to pack along with them, for a struct whose fields are private:

~~~csharp
[assembly: AdditionalProperties(typeof(UnityEngine.Ray), "origin", "direction")]
~~~

or [AdditionalProperties] on the property itself.

### XLua.BlackList

A member that gets no generated code: [BlackList] on the member, or on the assembly naming the type, the member and, for one overload of a method, the full names of its parameter types:

~~~csharp
[assembly: BlackList("UnityEngine.GameObject", "networkView")]
[assembly: BlackList(typeof(System.IO.FileInfo), "GetAccessControl", "System.Security.AccessControl.AccessControlSections")]
~~~

The type can be given by name, for a type that does not exist everywhere the code compiles. Blacklists apply in the assemblies that reference the one declaring them; the package blacklists engine members some platforms do not have. Members that generated code cannot handle (pointers, `Span` and other ref structs, ref returns) are left out without configuration.

### XLua.Hotfix

Types whose methods Lua can replace at run time, see [Hotfix](Hotfix_EN.md). On the assembly it names types of that assembly only: each assembly is woven on its own, and naming a type of another assembly gets a build warning.

~~~csharp
[Hotfix]
public class Calc { }

[assembly: Hotfix(typeof(CalcByConfig), typeof(Generic<>))]
[assembly: Hotfix(HotfixFlag.IgnoreProperty, typeof(Inventory))]
~~~
