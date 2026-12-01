/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using System.IO;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace XLua
{
    // Imports .lua files as TextAssets, so Lua scripts keep their own extension in a project and can
    // be loaded like any text asset (Resources, Addressables, asset bundles, a field of a component).
    //
    // A .lua file has to be UTF-8 text: a TextAsset made by an importer holds a string. Binary Lua
    // (precompiled bytecode, files signed for SignatureLoader) goes in .bytes files, which Unity
    // imports as TextAssets that keep every byte.
    [ScriptedImporter(1, "lua")]
    public class LuaImporter : ScriptedImporter
    {
        static readonly Encoding strictUtf8 = new UTF8Encoding(false, true);

        public override void OnImportAsset(AssetImportContext ctx)
        {
            byte[] bytes = File.ReadAllBytes(ctx.assetPath);
            string text;
            try
            {
                if (bytes.Length > 0 && bytes[0] == 0x1b)
                {
                    throw new DecoderFallbackException();
                }
                text = strictUtf8.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                ctx.LogImportError(ctx.assetPath + " is not UTF-8 text. Binary Lua (bytecode, signed files) has to be a .bytes file.");
                return;
            }
            if (text.Length > 0 && text[0] == '﻿')
            {
                text = text.Substring(1);
            }
            var script = new TextAsset(text);
            ctx.AddObjectToAsset("main", script);
            ctx.SetMainObject(script);
        }
    }
}
