## xLua for .NET

`XLua.Core` (`src/xLua.Core`) is the xLua runtime without any Unity dependency. The Unity package uses the same assembly and only adds print redirection to the Console window and the Unity-specific script loaders. For the feature list, see [here](../Doc/features.md).

## How to Use

Reference `XLua.Core` (the project, or the `XLua.Core` NuGet package) and put the xLua native library for your platform in a path accessible via P/Invoke (e.g., the application execution directory). The native library is not part of the package.

## Code Generation

Without generated code, xLua reaches C# through reflection. `XLua.Core` does not emit code at run time, so it also works under AOT compilation, but this means a type marked `CSharpCallLua` (a delegate a Lua function is turned into, or an interface a Lua table is turned into) **needs generated code**.

The code is generated while your project compiles: the `XLua.Core` package carries `XLua.SourceGenerator` (`src/xLua.SourceGenerator`), which the C# compiler runs for every project that references the package. Configure the types to generate according to the [XLua Configuration Guide](../Doc/Configure_EN.md), on the types or on the assembly:

```csharp
[assembly: LuaCallCSharp(typeof(System.Version))]
[assembly: CSharpCallLua(typeof(Func<double, double, double>))]
```

Each assembly gets the code for its own configuration, and registers it itself: when a `LuaEnv` is created, xLua looks for the generated code in the assemblies of the program (the loaded ones and the ones the entry assembly references). Nothing has to be called before the first `LuaEnv`.

## Hotfix

Reference the `XLua.Hotfix` package next to `XLua.Core`. It is a build-only package: every build of the project (`dotnet build`, Visual Studio, Rider, CI) weaves hotfix support into the methods of `[Hotfix]` types right after compiling, so what you debug and what you publish run the same code. Nothing is added to the project's output. The injected code calls the delegate bridges generated into the same assembly (see above), so every assembly with `[Hotfix]` types can be patched, libraries included.

```xml
<PackageReference Include="XLua.Core" Version="2.1.16" />
<PackageReference Include="XLua.Hotfix" Version="2.1.16" PrivateAssets="all" />
```

Set the `XLuaHotfix` property to `false` to turn weaving off. Types can also be named on the assembly, `[assembly: Hotfix(typeof(...))]`, in the same assembly as the types. `HotfixFlag.IntKey` is not supported: such types are injected in the default mode. For detailed usage, see the [Hotfix Operation Guide](../Doc/hotfix.md).

The packages are not published. `tests/run-dotnet.sh` packs them into `artifacts/nuget`; add that folder as a package source to use them.

## Memory Leak Checker

`src/xLua.MemoryLeakChecker` is optional source to add to your project: `LuaMemoryLeakChecker.cs` reports Lua tables that keep growing, and `LuaMemoryLeakCheckerTest.cs` shows its use in Unity. The LuaJIT builds of the native library do not support it.

## Building and Testing

`xLua.sln` holds `XLua.Core`, `XLua.SourceGenerator`, the `XLua.Hotfix` weaver and the tools. `tests/run-dotnet.sh` builds it, packs `XLua.Core` (with the generator) and `XLua.Hotfix`, builds the test programs, which get their code generated and their hotfix types woven while they compile, and runs them. It needs the .NET SDK and runs on Windows x64.

## Quick Start

~~~csharp
using XLua;

public class XLuaTest
{
    public static void Main()
    {
        LuaEnv luaenv = new LuaEnv();
        luaenv.DoString("CS.System.Console.WriteLine('hello world')");
        luaenv.Dispose();
    }
}
~~~
