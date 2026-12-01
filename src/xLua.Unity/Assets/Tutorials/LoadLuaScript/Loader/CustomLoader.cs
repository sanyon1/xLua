/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using UnityEngine;
using System.Collections;
using XLua;

namespace Tutorial
{
    public class CustomLoader : MonoBehaviour
    {
        LuaEnv luaenv = null;
        // Use this for initialization
        void Start()
        {
            luaenv = new LuaEnv();
            luaenv.AddLoader(new InMemoryLoader());
            luaenv.DoString("print('InMemory.ccc=', require('InMemory').ccc)");
        }

        // A loader is any class implementing ILuaLoader: it gets the module name require was
        // called with and gives back the Lua code, or false when it does not have that module.
        class InMemoryLoader : ILuaLoader
        {
            public bool TryLoad(string moduleName, out byte[] chunk, out string chunkName)
            {
                chunk = null;
                chunkName = null;
                if (moduleName != "InMemory")
                {
                    return false;
                }
                chunk = System.Text.Encoding.UTF8.GetBytes("return {ccc = 9999}");
                chunkName = "InMemory";
                return true;
            }
        }

        // Update is called once per frame
        void Update()
        {
            if (luaenv != null)
            {
                luaenv.Tick();
            }
        }

        void OnDestroy()
        {
            luaenv.Dispose();
        }
    }
}
