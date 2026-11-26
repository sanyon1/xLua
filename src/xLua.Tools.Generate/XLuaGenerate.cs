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

            if (args.Length > assemblyPathList.Count + 1)
            {
                List<string> search_paths = args.Skip(assemblyPathList.Count + 1).ToList();
                AppDomain.CurrentDomain.AssemblyResolve += new ResolveEventHandler((object sender, ResolveEventArgs rea) =>
                {
                    foreach (var search_path in search_paths)
                    {
                        string assemblyPath = Path.Combine(search_path, new AssemblyName(rea.Name).Name + ".dll");
                        if (File.Exists(assemblyPath))
                        {
                            return Assembly.Load(File.ReadAllBytes(assemblyPath));
                        }
                    }
                    return null;
                });
            }

            var allTypes = assemblyPathList.Select(path => Assembly.Load(File.ReadAllBytes(Path.GetFullPath(path))))
                .SelectMany(assembly => assembly.GetTypes());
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
                TemplateCommon = LoadTemplate("TemplateCommon", "TemplateCommon.lua.txt"),
            }, allTypes);
        }
    }
}
