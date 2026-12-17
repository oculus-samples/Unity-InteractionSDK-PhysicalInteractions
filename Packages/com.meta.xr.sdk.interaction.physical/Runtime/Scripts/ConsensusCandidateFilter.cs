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
using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;
using UnityEngine.Pool;

namespace Meta.XR.Interaction
{
    public class ConsensusCandidateFilter : MonoBehaviour,
        ICandidateProvider, ITimeConsumer
    {
        private readonly struct CandidateSnapshot
        {
            public readonly Interactable Interactable;
            public readonly Pose OriginPoseWorld;
            public readonly Vector3 HitPointWorld;
            public readonly Vector3 HitNormalWorld;

            public CandidateSnapshot(CandidateData candidate)
            {
                Interactable = candidate.Interactable;
                OriginPoseWorld = candidate.OriginPoseWorld;
                HitPointWorld = candidate.HitPointWorld;
                HitNormalWorld = candidate.HitNormalWorld;
            }
        }

        [SerializeField, Interface(typeof(ICandidateProvider))]
        private UnityEngine.Object _candidateProvider;
        private ICandidateProvider CandidateProvider { get; set; }

        [SerializeField, Min(0f)]
        private float _dwellTimespanSeconds = 0.2f;

        private readonly ObjectPool<CandidateData> _candidatePool =
            new(() => new(), null, candidate => candidate.Interactable = null, null);
        private ConsensusFilter<CandidateSnapshot> _consensusFilter;
        private Func<float> _timeProvider;
        private float? _lastSampleTime;

        public float DwellTimespanSeconds
        {
            get => _dwellTimespanSeconds;
            set => _dwellTimespanSeconds = Mathf.Max(0f, value);
        }

        void ITimeConsumer.SetTimeProvider(Func<float> timeProvider) =>
            _timeProvider = timeProvider ?? (() => Time.time);

        protected virtual void Awake()
        {
            CandidateProvider ??= _candidateProvider as ICandidateProvider;
            _timeProvider ??= () => Time.time;
        }

        protected virtual void Start()
        {
            _consensusFilter = new ConsensusFilter<CandidateSnapshot>(
                () => DwellTimespanSeconds);
        }

        public void GetCandidates(Func<CandidateData> factory,
            Predicate<Interactable> filter, IList<CandidateData> candidates)
        {
            UpdateHistory();
            if (!_consensusFilter.TryGetConsensus(
                snapshot => filter == null || filter(snapshot.Interactable),
                out CandidateSnapshot snapshot))
            {
                return;
            }

            CandidateData candidate = factory();
            CopySnapshot(snapshot, candidate);
            candidates.Add(candidate);
        }

        private static void CopySnapshot(CandidateSnapshot snapshot,
            CandidateData candidate)
        {
            candidate.Interactable = snapshot.Interactable;
            candidate.OriginPoseWorld = snapshot.OriginPoseWorld;
            candidate.HitPointWorld = snapshot.HitPointWorld;
            candidate.HitNormalWorld = snapshot.HitNormalWorld;
        }

        private void UpdateHistory()
        {
            float sampleTime = _timeProvider();
            if (_lastSampleTime == sampleTime)
            {
                return;
            }

            _lastSampleTime = sampleTime;
            ListPool<CandidateData>.Get(out var candidates);
            ListPool<(ulong Target, CandidateSnapshot Data)>.Get(out var orderedSample);
            try
            {
                CandidateProvider.GetCandidates(_candidatePool.Get, null, candidates);
                foreach (CandidateData candidate in candidates)
                {
                    CandidateSnapshot snapshot = new(candidate);
                    orderedSample.Add((snapshot.Interactable.Id, snapshot));
                }

                _consensusFilter.AddResult(orderedSample, sampleTime);
            }
            finally
            {
                foreach (CandidateData candidate in candidates)
                {
                    _candidatePool.Release(candidate);
                }
                ListPool<CandidateData>.Release(candidates);
                ListPool<(ulong Target, CandidateSnapshot Data)>.Release(orderedSample);
            }
        }

        protected virtual void OnDisable()
        {
            _consensusFilter?.Clear();
            _lastSampleTime = null;
        }

        #region Inject

        public void InjectCandidateProvider(ICandidateProvider candidateProvider)
        {
            _candidateProvider = candidateProvider as UnityEngine.Object;
            CandidateProvider = candidateProvider;
        }

        public void InjectDwellTimespanSeconds(float dwellTimespanSeconds)
        {
            DwellTimespanSeconds = dwellTimespanSeconds;
        }

        #endregion

        internal class ConsensusFilter<TData>
            where TData : struct
        {
            private readonly struct BallotEntry
            {
                public readonly ulong Target;
                public readonly TData Data;

                public BallotEntry(ulong target, TData data)
                {
                    Target = target;
                    Data = data;
                }
            }

            private readonly struct Ballot
            {
                public readonly float Timestamp;
                public readonly long Sequence;
                public readonly List<BallotEntry> Entries;

                public Ballot(float timestamp, long sequence, List<BallotEntry> entries)
                {
                    Timestamp = timestamp;
                    Sequence = sequence;
                    Entries = entries;
                }
            }

            private struct Vote
            {
                public int Count;
                public long LatestBallotSequence;
                public TData LatestData;
            }

            private readonly Func<float> _getDwellTimespan;
            private readonly List<Ballot> _activeBallots;
            private readonly Dictionary<ulong, Vote> _votes;

            private float _mostRecentTimestamp = -1f;
            private long _sampleSequence;

            /// <summary>
            /// Creates a consensus filter with pre-allocated voting storage.
            /// </summary>
            /// <param name="getDwellTimespan">Returns the width of the sliding ballot window.</param>
            /// <param name="preWarmTargetCount">Expected maximum candidate count.</param>
            public ConsensusFilter(Func<float> getDwellTimespan, int preWarmTargetCount = 16)
            {
                _getDwellTimespan = getDwellTimespan;
                _activeBallots = new List<Ballot>();
                _votes = new Dictionary<ulong, Vote>(preWarmTargetCount);
            }

            /// <summary>
            /// Adds one complete best-to-worst candidate ballot.
            /// </summary>
            public void AddResult(IReadOnlyList<(ulong Target, TData Data)> results, float timestamp)
            {
                Ballot ballot = CreateBallot(results, timestamp, ++_sampleSequence);
                _activeBallots.Add(ballot);
                _mostRecentTimestamp = timestamp;
            }

            /// <summary>
            /// Tries to select the single consensus winner for the current predicate.
            /// </summary>
            public bool TryGetConsensus(Predicate<TData> predicate, out TData consensus)
            {
                float dwellTimespan = Mathf.Max(0f, _getDwellTimespan());
                ExpireBallots(_mostRecentTimestamp - dwellTimespan);
                _votes.Clear();

                int blankVoteCount = 0;
                foreach (Ballot ballot in _activeBallots)
                {
                    if (!TryGetPromotedEntry(ballot, predicate, out BallotEntry promotedEntry))
                    {
                        ++blankVoteCount;
                        continue;
                    }

                    _votes.TryGetValue(promotedEntry.Target, out Vote vote);
                    ++vote.Count;
                    vote.LatestBallotSequence = ballot.Sequence;
                    vote.LatestData = promotedEntry.Data;
                    _votes[promotedEntry.Target] = vote;
                }

                consensus = default;
                int greatestCount = 0;
                long latestBallotSequence = -1;
                foreach (Vote vote in _votes.Values)
                {
                    if (vote.Count > greatestCount ||
                        vote.Count == greatestCount &&
                        vote.LatestBallotSequence > latestBallotSequence)
                    {
                        consensus = vote.LatestData;
                        greatestCount = vote.Count;
                        latestBallotSequence = vote.LatestBallotSequence;
                    }
                }
                return greatestCount > 0 && greatestCount >= blankVoteCount;
            }

            public void Clear()
            {
                foreach (Ballot ballot in _activeBallots)
                {
                    ReleaseBallot(ballot);
                }
                _activeBallots.Clear();
                _votes.Clear();
                _mostRecentTimestamp = -1f;
                _sampleSequence = 0;
            }

            private static Ballot CreateBallot(
                IReadOnlyList<(ulong Target, TData Data)> results,
                float timestamp, long sequence)
            {
                if (results.Count == 0)
                {
                    return new Ballot(timestamp, sequence, null);
                }

                ListPool<BallotEntry>.Get(out var entries);
                foreach ((ulong target, TData data) in results)
                {
                    entries.Add(new BallotEntry(target, data));
                }
                return new Ballot(timestamp, sequence, entries);
            }

            private static bool TryGetPromotedEntry(Ballot ballot, Predicate<TData> predicate,
                out BallotEntry promotedEntry)
            {
                if (ballot.Entries != null)
                {
                    foreach (BallotEntry entry in ballot.Entries)
                    {
                        if (predicate == null || predicate(entry.Data))
                        {
                            promotedEntry = entry;
                            return true;
                        }
                    }
                }

                promotedEntry = default;
                return false;
            }

            private void ExpireBallots(float timestamp)
            {
                int expiredCount = 0;
                while (expiredCount < _activeBallots.Count &&
                    _activeBallots[expiredCount].Timestamp < timestamp)
                {
                    ReleaseBallot(_activeBallots[expiredCount]);
                    ++expiredCount;
                }

                if (expiredCount > 0)
                {
                    _activeBallots.RemoveRange(0, expiredCount);
                }
            }

            private static void ReleaseBallot(Ballot ballot)
            {
                if (ballot.Entries != null)
                {
                    ListPool<BallotEntry>.Release(ballot.Entries);
                }
            }
        }
    }
}
