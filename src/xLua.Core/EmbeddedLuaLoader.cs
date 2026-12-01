/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using System.IO;

namespace XLua
{
    // The Lua modules xLua ships (xlua.util and the like). They are .lua files under Lua/ in this
    // project, embedded in this assembly as resources named by their path, such as
    // "xlua/util.lua". Every LuaEnv asks this loader first, so they need no loader of the host.
    // Only module names starting with "xlua." are looked up here.
    internal sealed class EmbeddedLuaLoader : ILuaLoader
    {
        internal static readonly EmbeddedLuaLoader Instance = new EmbeddedLuaLoader();

        const string Prefix = "xlua.";

        public bool TryLoad(string moduleName, out byte[] chunk, out string chunkName)
        {
            chunk = null;
            chunkName = null;
            if (moduleName == null || !moduleName.StartsWith(Prefix, System.StringComparison.Ordinal))
            {
                return false;
            }
            string path = moduleName.Replace('.', '/') + ".lua";
            using (var stream = typeof(EmbeddedLuaLoader).Assembly.GetManifestResourceStream(path))
            {
                if (stream == null)
                {
                    return false;
                }
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    chunk = memory.ToArray();
                }
            }
            chunkName = path;
            return true;
        }
    }
}
