using System;
using System.Linq;
using System.Reflection;
using CSObjectWrapEditor;
using System.IO;
using System.Text;
using System.Collections.Generic;

namespace XLua
{
    public class XLuaGenerate
    {
        public static void Useage()
        {
            Console.WriteLine("XLuaGenerate assmbly_path [assmbly_path ...] [output_path] [search_path ...]");
        }

        // The templates are the ones of the Unity package, embedded under their file names.
        static XLuaTemplate LoadTemplate(string name, string fileName)
        {
            using (var stream = typeof(XLuaGenerate).Assembly.GetManifestResourceStream(fileName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("template not embedded: " + fileName);
                }
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return new XLuaTemplate() { name = name, text = reader.ReadToEnd() };
                }
            }
        }

        public static void Main(string[] args)
        {
            if (args.Length == 0)
            {
                Useage();
                return;
            }

            List<string> assemblyPathList = args.TakeWhile(path => 
                path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).ToList();

            if (args.Length > assemblyPathList.Count)
            {
                GeneratorConfig.common_path = args[assemblyPathList.Count];
            }

            // An assembly loaded from bytes is not found by its name, so the resolver would load it
            // again for every reference. Each one is loaded once and handed out from here: the types
            // of a second copy are other Type objects, and the generator, comparing types, would
            // take a [GCOptimize] struct seen through one copy for an unknown type in the other.
            var loaded = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
            Func<string, Assembly> load = path =>
            {
                string name = AssemblyName.GetAssemblyName(path).Name;
                Assembly assembly;
                if (!loaded.TryGetValue(name, out assembly))
                {
                    assembly = Assembly.Load(File.ReadAllBytes(path));
                    loaded.Add(name, assembly);
                }
                return assembly;
            };
            List<string> search_paths = args.Skip(assemblyPathList.Count + 1).ToList();
            AppDomain.CurrentDomain.AssemblyResolve += new ResolveEventHandler((object sender, ResolveEventArgs rea) =>
            {
                string name = new AssemblyName(rea.Name).Name;
                Assembly assembly;
                if (loaded.TryGetValue(name, out assembly))
                {
                    return assembly;
                }
                foreach (var search_path in search_paths)
                {
                    string assemblyPath = Path.Combine(search_path, name + ".dll");
                    if (File.Exists(assemblyPath))
                    {
                        return load(assemblyPath);
                    }
                }
                return null;
            });

            // Lists, not queries: the generator goes over the types more than once, and a query
            // would load the assemblies again each time.
            var assemblies = assemblyPathList.Select(path => load(Path.GetFullPath(path))).ToList();
            var allTypes = assemblies.SelectMany(assembly => assembly.GetTypes()).ToList();
            Generator.GenAll(new XLuaTemplates()
            {
                LuaClassWrap = LoadTemplate("LuaClassWrap", "LuaClassWrap.tpl.txt"),
                LuaDelegateBridge = LoadTemplate("LuaDelegateBridge", "LuaDelegateBridge.tpl.txt"),
                LuaDelegateWrap = LoadTemplate("LuaDelegateWrap", "LuaDelegateWrap.tpl.txt"),
                LuaEnumWrap = LoadTemplate("LuaEnumWrap", "LuaEnumWrap.tpl.txt"),
                LuaInterfaceBridge = LoadTemplate("LuaInterfaceBridge", "LuaInterfaceBridge.tpl.txt"),
                LuaRegister = LoadTemplate("LuaRegister", "LuaRegister.tpl.txt"),
                LuaWrapPusher = LoadTemplate("LuaWrapPusher", "LuaWrapPusher.tpl.txt"),
                PackUnpack = LoadTemplate("PackUnpack", "PackUnpack.tpl.txt"),
                TemplateCommon = LoadTemplate("TemplateCommon", "TemplateCommon.lua"),
            }, allTypes);
        }
    }
}
