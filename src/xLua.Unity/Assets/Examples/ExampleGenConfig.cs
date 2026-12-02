/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using System;
using UnityEngine;
using XLua;

// The configuration of the examples: types of other assemblies (the C# library, the Unity API) are
// named on the assembly; types of this assembly can carry the attribute themselves. See
// Doc/configure.md.

// C# types Lua calls through generated code
[assembly: LuaCallCSharp(
    typeof(System.Object),
    typeof(UnityEngine.Object),
    typeof(Vector2),
    typeof(Vector3),
    typeof(Vector4),
    typeof(Quaternion),
    typeof(Color),
    typeof(Ray),
    typeof(Bounds),
    typeof(Ray2D),
    typeof(Time),
    typeof(GameObject),
    typeof(Component),
    typeof(Behaviour),
    typeof(Transform),
    typeof(Resources),
    typeof(TextAsset),
    typeof(Keyframe),
    typeof(AnimationCurve),
    typeof(AnimationClip),
    typeof(MonoBehaviour),
    typeof(ParticleSystem),
    typeof(SkinnedMeshRenderer),
    typeof(Renderer),
    typeof(Light),
    typeof(Mathf),
    typeof(System.Collections.Generic.List<int>),
    typeof(UnityEngine.Debug))]

// delegates and interfaces C# calls Lua through (event types included)
[assembly: CSharpCallLua(
    typeof(Action),
    typeof(Func<double, double, double>),
    typeof(Action<string>),
    typeof(Action<double>),
    typeof(UnityEngine.Events.UnityAction),
    typeof(System.Collections.IEnumerator))]
