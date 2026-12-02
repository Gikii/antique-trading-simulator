using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AntiqueTradingSimulator.Company
{
    /// <summary>One recorded change of reputation points.</summary>
    public readonly struct ReputationChange
    {
        public readonly int Week;
        public readonly int Delta;
        public readonly string Reason;

        [JsonConstructor]
        public ReputationChange(int week, int delta, string reason)
        {
            Week = week;
            Delta = delta;
            Reason = reason ?? "";
        }
    }

    /// <summary>
    /// A trader's reputation (prestige points, never below 0) with a history of changes and
    /// tier lookups. Holds no game logic about WHEN the value changes — TraderRecord and the
    /// systems around it decide that and call AddReputation.
    /// </summary>
    public class CompanyReputation
    {
        private readonly ReputationSettings _settings;
        private readonly List<ReputationChange> _history = new List<ReputationChange>();

        public int Reputation { get; private set; }

        /// <summary>Oldest first.</summary>
        public IReadOnlyList<ReputationChange> History => _history;

        [JsonIgnore]
        public ReputationSettings Settings => _settings;

        public event Action<ReputationChange> OnChanged;

        public CompanyReputation(ReputationSettings settings)
        {
            _settings = settings;
            Reputation = Mathf.Max(0, settings.StartingReputation);
        }

        public void AddReputation(int delta, string reason, int week)
        {
            int before = Reputation;
            Reputation = Mathf.Max(0, Reputation + delta);
            Record(new ReputationChange(week, Reputation - before, reason));
        }

        private void Record(ReputationChange change)
        {
            if (change.Delta == 0) return;

            _history.Add(change);
            if (_history.Count > _settings.MaxHistoryEntries)
                _history.RemoveAt(0);

            OnChanged?.Invoke(change);
        }

        /// <summary>Newest first, at most <paramref name="count"/> changes.</summary>
        public List<ReputationChange> LatestChanges(int count)
        {
            var result = new List<ReputationChange>();
            for (int i = _history.Count - 1; i >= 0 && result.Count < count; i--)
                result.Add(_history[i]);
            return result;
        }

        // ---------------------------------------------------------------- tiers

        public IReadOnlyList<ReputationTier> Tiers => _settings.ReputationTiers;

        /// <summary>Index of the tier the current reputation falls in (0 if there are no tiers).</summary>
        public int TierIndex => TierIndexFor(Reputation);

        public int TierIndexFor(float value)
        {
            var tiers = Tiers;
            int index = 0;
            for (int i = 0; i < tiers.Count; i++)
                if (value >= tiers[i].MinValue)
                    index = i;
            return index;
        }

        public ReputationTier CurrentTier
        {
            get
            {
                var tiers = Tiers;
                return tiers.Count > 0 ? tiers[TierIndex] : null;
            }
        }

        /// <summary>The next tier up, or null at the top.</summary>
        public ReputationTier NextTier
        {
            get
            {
                var tiers = Tiers;
                int next = TierIndex + 1;
                return next < tiers.Count ? tiers[next] : null;
            }
        }

        /// <summary>0..1 progress from the current tier's minimum to the next tier's (1 at the top).</summary>
        public float ProgressToNextTier
        {
            get
            {
                var current = CurrentTier;
                var next = NextTier;
                if (current == null || next == null) return 1f;

                float span = next.MinValue - current.MinValue;
                return span > 0f ? Mathf.Clamp01((Reputation - current.MinValue) / span) : 1f;
            }
        }

        /// <summary>Company title — the name of the current reputation tier.</summary>
        public string Title => CurrentTier?.Name ?? "";

        // ---------------------------------------------------------------- save / load

        public ReputationState CaptureState() => new ReputationState
        {
            Reputation = Reputation,
            History = new List<ReputationChange>(_history)
        };

        public void RestoreState(ReputationState state)
        {
            if (state == null) return;

            Reputation = Mathf.Max(0, state.Reputation);

            _history.Clear();
            if (state.History != null)
                _history.AddRange(state.History);
        }

    }
}
