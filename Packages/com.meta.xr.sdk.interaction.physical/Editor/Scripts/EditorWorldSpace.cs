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

using UnityEditor;
using UnityEngine;

namespace Meta.XR.Interaction.Editor
{
    /// <summary>
    /// Hidden identity transform that editors can pass to APIs expecting a reference
    /// <see cref="Transform"/> when data is authored in world space.
    /// </summary>
    internal static class EditorWorldSpace
    {
        private static Transform _transform;

        public static Transform Transform
        {
            get
            {
                if (_transform == null)
                {
                    _transform = EditorUtility.CreateGameObjectWithHideFlags(
                        nameof(EditorWorldSpace), HideFlags.HideAndDontSave).transform;
                }

                return _transform;
            }
        }

        public static Transform Resolve(Transform relativeTo)
        {
            return relativeTo != null ? relativeTo : Transform;
        }
    }
}
