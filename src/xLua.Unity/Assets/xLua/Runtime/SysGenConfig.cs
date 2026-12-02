/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

using XLua;

// How the generated code of every assembly that references XLua.Unity handles some engine types.
// XLua.SourceGenerator reads these from the assemblies an assembly references, so they apply to
// all of them; what to generate is still up to each assembly's own configuration.

// value types passed between C# and Lua without allocating
[assembly: GCOptimize(
    typeof(UnityEngine.Vector2),
    typeof(UnityEngine.Vector3),
    typeof(UnityEngine.Vector4),
    typeof(UnityEngine.Color),
    typeof(UnityEngine.Quaternion),
    typeof(UnityEngine.Ray),
    typeof(UnityEngine.Bounds),
    typeof(UnityEngine.Ray2D))]

// their properties packed along with the fields
[assembly: AdditionalProperties(typeof(UnityEngine.Ray), "origin", "direction")]
[assembly: AdditionalProperties(typeof(UnityEngine.Ray2D), "origin", "direction")]
[assembly: AdditionalProperties(typeof(UnityEngine.Bounds), "center", "extents")]

// members of engine and system types that some platforms or editor versions do not have; by name,
// since a type may be missing as well
[assembly: BlackList("System.Xml.XmlNodeList", "ItemOf")]
[assembly: BlackList("UnityEngine.WWW", "movie")]
[assembly: BlackList("UnityEngine.WWW", "threadPriority")]
[assembly: BlackList("UnityEngine.WWW", "MovieTexture")]
[assembly: BlackList("UnityEngine.WWW", "GetMovieTexture")]
[assembly: BlackList("UnityEngine.Texture2D", "alphaIsTransparency")]
[assembly: BlackList("UnityEngine.Security", "GetChainOfTrustValue")]
[assembly: BlackList("UnityEngine.CanvasRenderer", "onRequestRebuild")]
[assembly: BlackList("UnityEngine.Light", "areaSize")]
[assembly: BlackList("UnityEngine.Light", "lightmapBakeType")]
[assembly: BlackList("UnityEngine.Light", "SetLightDirty")]
[assembly: BlackList("UnityEngine.Light", "shadowRadius")]
[assembly: BlackList("UnityEngine.Light", "shadowAngle")]
[assembly: BlackList("UnityEngine.AnimatorOverrideController", "PerformOverrideClipListCleanup")]
[assembly: BlackList("UnityEngine.Application", "ExternalEval")]
[assembly: BlackList("UnityEngine.GameObject", "networkView")]
[assembly: BlackList("UnityEngine.Component", "networkView")]
[assembly: BlackList("UnityEngine.MonoBehaviour", "runInEditMode")]
[assembly: BlackList("System.IO.FileInfo", "GetAccessControl", "System.Security.AccessControl.AccessControlSections")]
[assembly: BlackList("System.IO.FileInfo", "SetAccessControl", "System.Security.AccessControl.FileSecurity")]
[assembly: BlackList("System.IO.DirectoryInfo", "GetAccessControl", "System.Security.AccessControl.AccessControlSections")]
[assembly: BlackList("System.IO.DirectoryInfo", "SetAccessControl", "System.Security.AccessControl.DirectorySecurity")]
[assembly: BlackList("System.IO.DirectoryInfo", "CreateSubdirectory", "System.String", "System.Security.AccessControl.DirectorySecurity")]
[assembly: BlackList("System.IO.DirectoryInfo", "Create", "System.Security.AccessControl.DirectorySecurity")]
