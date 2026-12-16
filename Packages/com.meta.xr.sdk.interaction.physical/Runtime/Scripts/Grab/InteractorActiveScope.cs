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

using System;
using Oculus.Interaction;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Ties a pair of register/unregister actions to an <see cref="Interactor"/>'s
    /// non-<see cref="InteractorState.Disabled"/> lifetime.
    ///
    /// On construction, subscribes to <see cref="Interactor.WhenStateChanged"/> and
    /// invokes <c>register</c> immediately if the interactor is not currently disabled.
    /// While the interactor is alive, <c>register</c> runs whenever the state leaves
    /// <c>Disabled</c> and <c>unregister</c> runs whenever the state enters <c>Disabled</c>.
    /// On <see cref="Dispose"/>, calls <c>unregister</c> and removes the
    /// <c>WhenStateChanged</c> subscription.
    ///
    /// The actions are expected to be idempotent (e.g. simple <c>+=</c>/<c>-=</c> pairs
    /// against interactor events), which lets <see cref="Dispose"/> call <c>unregister</c>
    /// unconditionally without bookkeeping flags.
    /// </summary>
    public sealed class InteractorActiveScope : IDisposable
    {
        private readonly Interactor _interactor;
        private readonly Action _register;
        private readonly Action _unregister;

        public InteractorActiveScope(Interactor interactor, Action register, Action unregister)
        {
            _interactor = interactor;
            _register = register;
            _unregister = unregister;

            _interactor.WhenStateChanged += HandleStateChanged;
            if (_interactor.State != InteractorState.Disabled)
            {
                _register();
            }
        }

        private void HandleStateChanged(InteractorStateChangeArgs stateChange)
        {
            if (stateChange.PreviousState == InteractorState.Disabled)
            {
                _register();
            }
            else if (stateChange.NewState == InteractorState.Disabled)
            {
                _unregister();
            }
        }

        public void Dispose()
        {
            _unregister();
            _interactor.WhenStateChanged -= HandleStateChanged;
        }
    }
}
