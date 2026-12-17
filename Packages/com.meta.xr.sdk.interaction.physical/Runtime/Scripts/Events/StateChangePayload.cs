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

namespace Meta.XR.Interaction.Events
{
    /// <summary>
    /// Payload announcing an interactor state transition. Mirrors the v1
    /// <c>InteractorStateChangeArgs</c>: it carries both the state prior to the change
    /// (<see cref="PreviousState"/>) and the state after it (<see cref="NewState"/>), so consumers
    /// can react to the specific transition without tracking prior state themselves.
    /// </summary>
    /// <remarks>
    /// Current grab relationship events use <see cref="InteractorState.Normal"/>,
    /// <see cref="InteractorState.Hover"/>, and <see cref="InteractorState.Select"/>.
    /// <see cref="InteractorState.Disabled"/> is an interactor lifecycle state and is not emitted
    /// by the current grab producer.
    /// </remarks>
    public class StateChangePayload : Payload<StateChangePayload>
    {
        /// <summary>The interactor state prior to this change.</summary>
        public InteractorState PreviousState;

        /// <summary>The interactor state after this change.</summary>
        public InteractorState NewState;

        /// <inheritdoc/>
        protected override void CopyTo(StateChangePayload target)
        {
            target.PreviousState = PreviousState;
            target.NewState = NewState;
        }

        /// <inheritdoc/>
        internal override void Release()
        {
            PreviousState = InteractorState.Normal;
            NewState = InteractorState.Normal;
            base.Release();
        }
    }
}
