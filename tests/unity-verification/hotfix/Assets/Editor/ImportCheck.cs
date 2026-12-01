using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// The package's .lua importer: UTF-8 text (with or without a BOM) becomes a TextAsset, binary Lua is
// refused. The files are made here and deleted again, so no asset of the suite fails to import.
public static class ImportCheck
{
    const string Folder = "Assets/ImportCheck";

    public static void Run()
    {
        var log = new SmokeLog("IMPORTTEST");
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Folder + "/text.lua", "return 'text'", new UTF8Encoding(false));
            File.WriteAllText(Folder + "/bom.lua", "return 'bom'", new UTF8Encoding(true));
            File.WriteAllBytes(Folder + "/binary.lua", new byte[] { 0x1b, (byte)'L', (byte)'u', (byte)'a', 0x53, 0x00 });
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + "/text.lua");
            log.Check("text.lua is a TextAsset", text != null ? text.text : "null", "return 'text'");
            var bom = AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + "/bom.lua");
            log.Check("bom.lua loses its BOM", bom != null ? bom.text : "null", "return 'bom'");
            log.Check("binary.lua is refused", AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + "/binary.lua") == null, true);
        }
        finally
        {
            AssetDatabase.DeleteAsset(Folder);
            log.Finish();
        }
    }
}
