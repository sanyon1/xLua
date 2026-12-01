/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

namespace XLua
{
    // Finds the Lua code of a module for require. xLua has no loader for files, Unity Resources,
    // Addressables or any other storage of its own: the host adds the loaders it needs with
    // LuaEnv.AddLoader. require asks them in the order they were added and takes the first one
    // that has the module. Only the modules xLua ships itself (xlua.*) are found without a loader.
    public interface ILuaLoader
    {
        // moduleName: the name given to require, such as "game.ui.main". How it maps to a file, an
        // asset or an address is up to the loader.
        // chunk: the Lua code, UTF-8 source or precompiled bytecode.
        // chunkName: the name Lua shows for this code in error messages and stack traces, and that
        // a debugger uses to find the source: the path of the file, the path of the asset in the
        // project, or the address it was loaded from. null means the module name. Do not start it
        // with '@'; xLua adds that. A loader that wraps another one passes on the name it got.
        // Returns false when this loader does not have the module; require then asks the next
        // loader.
        bool TryLoad(string moduleName, out byte[] chunk, out string chunkName);
    }
}
