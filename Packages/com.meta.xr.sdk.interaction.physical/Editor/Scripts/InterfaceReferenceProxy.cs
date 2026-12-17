/*
 * Copyright (c) Meta Platforms, Inc. and affiliates.
 * All rights reserved.
 *
 * Licensed under the Oculus SDK License Agreement (the "License");
 * you may not use the Oculus SDK except in compliance with the License,
 * which is provided at the time of installation or download, or which
 * otherwise accompanies this software in either electronic or hard copy form.
 *
 * You may obtain a copy of the License at
 *
 * https://developer.oculus.com/licenses/oculussdk/
 *
 * Unless required by applicable law or agreed to in writing, the Oculus SDK
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Meta.XR.Interaction.Editor
{
    /// <summary>
    /// Holds one serialized field per supported interface so <see cref="InterfaceReferenceFields"/> can draw
    /// it with the <see cref="InterfaceAttribute"/> drawer.
    /// </summary>
    internal sealed class InterfaceReferenceProxy : ScriptableObject
    {
        [SerializeField, Interface(typeof(ISurface))]
        private Object _surface;

        [SerializeField, Interface(typeof(ISurfacePatch))]
        private Object _surfacePatch;

        internal static string PropertyFor(Type interfaceType) =>
            interfaceType == typeof(ISurface) ? nameof(_surface) :
            interfaceType == typeof(ISurfacePatch) ? nameof(_surfacePatch) :
            throw new ArgumentException($"Add a {interfaceType.Name} field to {nameof(InterfaceReferenceProxy)}.",
                nameof(interfaceType));

        internal Object Get(string property) => property == nameof(_surfacePatch) ? _surfacePatch : _surface;
    }
}
