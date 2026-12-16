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
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace Meta.XR.Interaction.Grab
{
    /// <summary>
    /// Combines finger drivers into a gated OR-select / AND-unselect selector.
    /// Hover candidates are ranked by finger strength, preserving provider order
    /// within the winning driver. Selection uses the active driver's strength and pose.
    /// </summary>
    public class FingerDriverGroup : ISelector, IDisposable
    {
        /// <summary>A finger driver and its ordered, filtered hit provider.</summary>
        public readonly struct DriverEntry
        {
            public readonly IFingerGrabDriver Driver;
            public readonly ICandidateProvider CandidateProvider;

            public DriverEntry(IFingerGrabDriver driver, ICandidateProvider candidateProvider)
            {
                Driver = driver;
                CandidateProvider = candidateProvider;
            }
        }

        private readonly Interactor _interactor;
        private readonly DriverEntry[] _entries;
        private readonly Predicate<Interactable> _filter;
        private readonly Action[] _onDriverSelectedHandlers;
        private readonly Action[] _onDriverUnselectedHandlers;
        private readonly bool[] _isSelecting;
        private readonly List<CandidateData>[] _entryCandidates;
        private readonly ObjectPool<CandidateData> _candidatePool = new(
            createFunc: () => new CandidateData(),
            actionOnRelease: candidate => candidate.Interactable = null);
        private readonly Func<CandidateData> _candidateFactory;
        private readonly InteractorActiveScope _activeScope;

        private int _selectingCount;
        private int _bestDriverIndex = -1;

        /// <summary>Raised when the first driver selects, before interactor selection callbacks.</summary>
        public event Action WhenSelected = delegate { };
        /// <summary>Raised when the last driver releases.</summary>
        public event Action WhenUnselected = delegate { };

        public FingerDriverGroup(Interactor interactor, DriverEntry[] entries,
            Predicate<Interactable> filter = null)
        {
            _interactor = interactor;
            _entries = entries;
            _filter = filter;
            _onDriverSelectedHandlers = new Action[_entries.Length];
            _onDriverUnselectedHandlers = new Action[_entries.Length];
            _isSelecting = new bool[_entries.Length];
            _entryCandidates = new List<CandidateData>[_entries.Length];
            _candidateFactory = _candidatePool.Get;

            for (int i = 0; i < _entries.Length; i++)
            {
                int index = i;
                _onDriverSelectedHandlers[i] = () => HandleDriverSelected(index);
                _onDriverUnselectedHandlers[i] = () => HandleDriverUnselected(index);
                _entryCandidates[i] = new List<CandidateData>();
            }
            _activeScope = new InteractorActiveScope(_interactor, Register, Unregister);
        }

        private void Register()
        {
            _interactor.WhenPreprocessed += ReleaseCycleCandidates;
            for (int i = 0; i < _entries.Length; i++)
            {
                _entries[i].Driver.WhenSelected += _onDriverSelectedHandlers[i];
                _entries[i].Driver.WhenUnselected += _onDriverUnselectedHandlers[i];
            }
        }

        private void Unregister()
        {
            _interactor.WhenPreprocessed -= ReleaseCycleCandidates;
            for (int i = 0; i < _entries.Length; i++)
            {
                _entries[i].Driver.WhenSelected -= _onDriverSelectedHandlers[i];
                _entries[i].Driver.WhenUnselected -= _onDriverUnselectedHandlers[i];
                _isSelecting[i] = false;
            }
            _selectingCount = 0;
            _bestDriverIndex = -1;
            ReleaseCycleCandidates();
        }

        public void Dispose()
        {
            _activeScope.Dispose();
            _candidatePool.Dispose();
        }

        private void ReleaseCycleCandidates()
        {
            foreach (var candidates in _entryCandidates)
            {
                foreach (CandidateData candidate in candidates)
                {
                    _candidatePool.Release(candidate);
                }
                candidates.Clear();
            }
        }

        /// <summary>
        /// Returns the strongest candidates from one driver in provider order.
        /// All entry hits remain available for selection gates, even if not returned.
        /// The caller owns only its list. Records are borrowed through the current
        /// interaction cycle, until the next refresh, disable, or disposal.
        /// </summary>
        public bool TryComputeBestCandidates(List<CandidateData> outCandidates)
        {
            outCandidates.Clear();
            ReleaseCycleCandidates();
            FingerGrabStrengthResult bestResult = default;
            int winnerIndex = -1;

            for (int i = 0; i < _entries.Length; i++)
            {
                DriverEntry entry = _entries[i];
                List<CandidateData> candidates = _entryCandidates[i];
                entry.CandidateProvider?.GetCandidates(_candidateFactory, _filter, candidates);

                foreach (CandidateData candidate in candidates)
                {
                    if (!entry.Driver.TryComputeInteractable(candidate.Interactable,
                        out FingerGrabStrengthResult result, out _))
                    {
                        continue;
                    }

                    int comparison = result.CompareTo(bestResult);
                    if (winnerIndex == -1 || comparison < 0)
                    {
                        outCandidates.Clear();
                        outCandidates.Add(candidate);
                        bestResult = result;
                        winnerIndex = i;
                    }
                    else if (winnerIndex == i && comparison == 0)
                    {
                        outCandidates.Add(candidate);
                    }
                }
            }

            if (_selectingCount == 0)
            {
                _bestDriverIndex = winnerIndex;
            }
            return outCandidates.Count > 0;
        }

        /// <summary>
        /// Returns the first matching current-cycle hit from the hover winner or active
        /// selecting driver, or null. Records are borrowed until refresh or cycle cleanup.
        /// Copy values retained beyond that lifetime.
        /// </summary>
        public CandidateData GetWinningCandidate(Interactable interactable)
        {
            if (_bestDriverIndex < 0 || interactable == null)
            {
                return null;
            }
            return GetCandidate(_bestDriverIndex, interactable);
        }

        private CandidateData GetCandidate(int index, Interactable interactable)
        {
            foreach (CandidateData candidate in _entryCandidates[index])
            {
                if (candidate.Interactable == interactable)
                {
                    return candidate;
                }
            }
            return null;
        }

        /// <summary>
        /// Uses only the active selected driver's strength for the selected target;
        /// other queries return the best strength across all drivers.
        /// </summary>
        public bool TryComputeInteractable(Interactable interactable, out FingerGrabStrengthResult result, out Pose pose)
        {
            if (_selectingCount > 0
                && _bestDriverIndex >= 0
                && _interactor.HasSelectedInteractable
                && interactable == _interactor.Interactable)
            {
                return _entries[_bestDriverIndex].Driver.TryComputeInteractable(interactable, out result, out pose);
            }

            result = default;
            pose = Pose.identity;
            bool any = false;
            for (int i = 0; i < _entries.Length; i++)
            {
                if (!_entries[i].Driver.TryComputeInteractable(interactable, out FingerGrabStrengthResult s, out Pose p))
                {
                    continue;
                }
                if (!any || s.CompareTo(result) < 0)
                {
                    any = true;
                    result = s;
                    pose = p;
                }
            }
            return any;
        }

        /// <summary>
        /// Live pose of the active selecting driver or hover winner, falling back
        /// to the first driver if no winner has been observed.
        /// </summary>
        public Pose GetPose()
        {
            return _entries[_bestDriverIndex >= 0 ? _bestDriverIndex : 0].Driver.GetPose();
        }

        private void HandleDriverSelected(int index)
        {
            if (_isSelecting[index])
            {
                return;
            }
            Interactable interactable = _interactor.Interactable;
            CandidateData candidate = interactable != null ? GetCandidate(index, interactable) : null;
            if (_interactor.State != InteractorState.Select
                && (candidate == null || (_filter != null && !_filter(interactable))))
            {
                return;
            }

            _isSelecting[index] = true;
            if (_selectingCount++ > 0)
            {
                return;
            }
            _bestDriverIndex = index;
            WhenSelected();
        }

        private void HandleDriverUnselected(int index)
        {
            if (!_isSelecting[index])
            {
                return;
            }
            _isSelecting[index] = false;
            if (--_selectingCount == 0)
            {
                _bestDriverIndex = -1;
                WhenUnselected();
            }
            else if (index == _bestDriverIndex)
            {
                for (int i = 0; i < _isSelecting.Length; i++)
                {
                    if (_isSelecting[i])
                    {
                        _bestDriverIndex = i;
                        break;
                    }
                }
            }
        }
    }
}
