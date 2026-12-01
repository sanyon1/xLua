/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using UnityEngine;
using XLua;

namespace XLuaTest
{
    // An example of a loader: finds the .lua files of a module in the Resources folders, so
    // require "game.ui.main" reads Resources/game/ui/main.lua. xLua comes without loaders of its
    // own; a game adds the ones that fit where it keeps its scripts (Resources, Addressables,
    // asset bundles, downloaded files):
    //
    //     luaenv.AddLoader(new ResourcesLuaLoader());
    public class ResourcesLuaLoader : ILuaLoader
    {
        public bool TryLoad(string moduleName, out byte[] chunk, out string chunkName)
        {
            string path = moduleName.Replace('.', '/');
            var script = Resources.Load<TextAsset>(path);
            if (script == null)
            {
                chunk = null;
                chunkName = null;
                return false;
            }
            chunk = script.bytes;
            chunkName = "Resources/" + path + ".lua";
            return true;
        }
    }
}
