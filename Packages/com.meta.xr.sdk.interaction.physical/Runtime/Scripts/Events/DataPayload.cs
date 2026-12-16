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

namespace Meta.XR.Interaction.Events
{
    /// <summary>
    /// Payload carrying arbitrary data associated with an interaction.
    /// </summary>
    public class DataPayload : Payload<DataPayload>
    {
        /// <summary>The data associated with the interaction.</summary>
        public object Data;

        /// <inheritdoc/>
        protected override void CopyTo(DataPayload target)
        {
            target.Data = Data;
        }

        /// <inheritdoc/>
        internal override void Release()
        {
            Data = null;
            base.Release();
        }
    }
}
