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

using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;
using UnityEngine.Animations;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// Sets the weight of each source on an <see cref="IConstraint"/> to 1 while the
    /// <see cref="IActiveState"/> at the same index is active, and 0 otherwise.
    /// </summary>
    /// <remarks>
    /// Weights are written in Update, ahead of the constraint's evaluation in the animation
    /// update. Sources and active states beyond the shorter of the two lists are left untouched.
    /// </remarks>
    public class ActiveStateConstraintWeights : MonoBehaviour
    {
        [SerializeField, Interface(typeof(IConstraint))]
        [Tooltip("The constraint whose source weights are driven.")]
        private UnityEngine.Object _constraint;
        private IConstraint Constraint;

        [SerializeField, Interface(typeof(IActiveState))]
        [Tooltip("Each active state drives the weight of the constraint source at the same index.")]
        private List<UnityEngine.Object> _activeStates;
        private List<IActiveState> ActiveStates;

        protected bool _started = false;

        protected virtual void Awake()
        {
            if (Constraint == null)
            {
                Constraint = _constraint as IConstraint;
            }
            if (ActiveStates == null)
            {
                ActiveStates = _activeStates.ConvertAll(mono => mono as IActiveState);
            }
        }

        protected virtual void Start()
        {
            this.BeginStart(ref _started);
            this.AssertField(Constraint, nameof(_constraint));
            this.AssertCollectionItems(ActiveStates, nameof(_activeStates));
            this.EndStart(ref _started);
        }

        protected virtual void Update()
        {
            int count = Mathf.Min(ActiveStates.Count, Constraint.sourceCount);
            for (int i = 0; i < count; i++)
            {
                float weight = ActiveStates[i].Active ? 1f : 0f;
                ConstraintSource source = Constraint.GetSource(i);
                if (source.weight != weight)
                {
                    source.weight = weight;
                    Constraint.SetSource(i, source);
                }
            }
        }

        #region Inject

        public void InjectAllActiveStateConstraintWeights(IConstraint constraint,
            List<IActiveState> activeStates)
        {
            InjectConstraint(constraint);
            InjectActiveStates(activeStates);
        }

        public void InjectConstraint(IConstraint constraint)
        {
            _constraint = constraint as UnityEngine.Object;
            Constraint = constraint;
        }

        public void InjectActiveStates(List<IActiveState> activeStates)
        {
            ActiveStates = activeStates;
            _activeStates = activeStates.ConvertAll(activeState => activeState as UnityEngine.Object);
        }

        #endregion
    }
}
