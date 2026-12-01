## xLua for .NET

`XLua.Core` (`src/xLua.Core`) is the xLua runtime without any Unity dependency. The Unity package uses the same assembly and only adds print redirection to the Console window and the Unity-specific script loaders. For the feature list, see [here](../Doc/features.md).

## How to Use

Reference `XLua.Core` (the project, or the `XLua.Core` NuGet package) and put the xLua native library for your platform in a path accessible via P/Invoke (e.g., the application execution directory). The native library is not part of the package.

## Code Generation

Without generated code, xLua reaches C# through reflection. `XLua.Core` does not emit code at run time, so it also works under AOT compilation, but this means a type marked `CSharpCallLua` (a delegate a Lua function is turned into, or an interface a Lua table is turned into) **needs generated code**.

1.  Configure the types to generate according to the [XLua Configuration Guide](../Doc/configure.md).
2.  Build the project, then run `XLuaGenerate` (`src/xLua.Tools.Generate`) on its output: `XLuaGenerate xxx.exe/xxx.dll [output_path] [search_path ...]`. The generated code goes into `./Gen/` unless `output_path` says otherwise. `search_path`s are where the assemblies it references are looked up.
3.  Add the generated code to the project and build it again.
4.  Call `XLua.XLuaGenRegister.Register()` before creating the first `LuaEnv`. Outside Unity nothing calls it for you.

## Hotfix

Reference the `XLua.Hotfix` package next to `XLua.Core`. It is a build-only package: every build of the project (`dotnet build`, Visual Studio, Rider, CI) weaves hotfix support into the methods of `[Hotfix]` types right after compiling, so what you debug and what you publish run the same code. Nothing is added to the project's output. Generated code (see above) has to be part of the project, since the injected code calls its delegate bridges.

```xml
<PackageReference Include="XLua.Core" Version="2.1.16" />
<PackageReference Include="XLua.Hotfix" Version="2.1.16" PrivateAssets="all" />
```

Set the `XLuaHotfix` property to `false` to turn weaving off. Types can also be listed in a `[Hotfix]` static field or property of a static class, as `typeof(...)` in its initializer or getter, in the same assembly as the types. `HotfixFlag.IntKey` is not supported: such types are injected in the default mode. For detailed usage, see the [Hotfix Operation Guide](../Doc/hotfix.md).

The packages are not published. `tests/run-dotnet.sh` packs them into `artifacts/nuget`; add that folder as a package source to use them.

## Memory Leak Checker

`src/xLua.MemoryLeakChecker` is optional source to add to your project: `LuaMemoryLeakChecker.cs` reports Lua tables that keep growing, and `LuaMemoryLeakCheckerTest.cs` shows its use in Unity. The LuaJIT builds of the native library do not support it.

## Building and Testing

`xLua.sln` holds `XLua.Core`, the tools and the test programs. `tests/run-dotnet.sh` builds all of it, generates code for the test programs, packs `XLua.Core` and `XLua.Hotfix`, builds the test programs with the generated code and the packed `XLua.Hotfix` (`tests/xLua.Gen.Tests/xLua.Gen.Tests.sln`) and runs them. It needs the .NET SDK and runs on Windows x64.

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
