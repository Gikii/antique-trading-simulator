using AntiqueTradingSimulator.Economy;
using AntiqueTradingSimulator.Seasons;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AntiqueTradingSimulator.Events
{
    public class EventManager : MonoBehaviour
    {
        [SerializeField] private EconomyManager economyManager;
        [SerializeField] private Core.TimeManager timeManager;
        [SerializeField] private Agents.PlayerTrader playerTrader;
        [SerializeField] private Logistics.TransportManager transportManager;
        [SerializeField] private Dependency.DependencyManager dependencyManager;
        [SerializeField] private Contracts.ContractManager contractManager;
        [SerializeField] private PlayerEventSettings playerEventSettings;
        [SerializeField] private News.NewsManager newsManager;

        private readonly List<ActiveEvent> _activeEvents = new List<ActiveEvent>();
        public IReadOnlyList<ActiveEvent> ActiveEvents => _activeEvents;
        private readonly List<ScheduledEvent> _scheduledEvents = new List<ScheduledEvent>();
        public IReadOnlyList<ScheduledEvent> ScheduledEvents => _scheduledEvents;

        /// <summary>History of events that already finished (e.g. for the calendar).</summary>
        private readonly List<ActiveEvent> _endedEvents = new List<ActiveEvent>();
        public IReadOnlyList<ActiveEvent> EndedEvents => _endedEvents;

        [SerializeField] private int maxScheduleAttempts = 20;

        /// <summary>Null-safe accessor — effects that need it (e.g. GrantAntiquesEffect) check for null themselves.</summary>
        private Economy.TraderInventory PlayerInventory => playerTrader != null ? playerTrader.Inventory : null;

        private EventContext BuildContext(int week) => new EventContext(economyManager.Market, week, PlayerInventory, transportManager, dependencyManager, contractManager);


        public event Action<ActiveEvent> OnEventTriggered;
        public event Action<ActiveEvent> OnEventEnded;
        public event Action<EventDefinition, int> OnEventScheduled;
        /// <summary>Fired when a Player event rolls its FailureChance and fails — its effects never apply.</summary>
        public event Action<EventDefinition, int> OnEventFailed;

        public event Action OnEventsRestored;

        void Awake()
        {
            if (economyManager == null) economyManager = FindFirstObjectByType<EconomyManager>();
            if (timeManager == null) timeManager = FindFirstObjectByType<Core.TimeManager>();
            if (playerTrader == null) playerTrader = FindFirstObjectByType<Agents.PlayerTrader>();
            if (transportManager == null) transportManager = FindFirstObjectByType<Logistics.TransportManager>();
            if (dependencyManager == null) dependencyManager = FindFirstObjectByType<Dependency.DependencyManager>();
            if (contractManager == null) contractManager = FindFirstObjectByType<Contracts.ContractManager>();
            if (newsManager == null) newsManager = FindFirstObjectByType<News.NewsManager>();

            PlayerEventSettings.SetActive(playerEventSettings);
        }

        void OnEnable()
        {
            if (timeManager != null)
            {
                timeManager.OnWeekChanged += HandleWeekChanged;
                ScheduleAnnualEvents(timeManager.CurrentWeek);
                ScheduleNextMinorEvent(timeManager.CurrentWeek);
            }

        }

        void OnDisable()
        {
            if (timeManager != null)
                timeManager.OnWeekChanged -= HandleWeekChanged;

        }
        private void HandleWeekChanged(int newWeek)
        {
            ExpireFinishedEvents(newWeek);
            TriggerScheduledEvent(newWeek);
            ScheduleAnnualEvents(newWeek);
            ScheduleNextMinorEvent(newWeek);
        }

        private void ExpireFinishedEvents(int week)
        {
            for (int i = _activeEvents.Count - 1; i >= 0; i--)
            {
                var active = _activeEvents[i];
                if (!active.HasExpired(week)) continue;

                active.End(BuildContext(week));
                _activeEvents.RemoveAt(i);
                _endedEvents.Add(active);

                Debug.Log($"EventManager: event ended — {active}");
                OnEventEnded?.Invoke(active);
            }
        }

        private void TriggerScheduledEvent(int week)
        {
            for (int i = _scheduledEvents.Count - 1; i >= 0; i--)
            {
                var scheduled = _scheduledEvents[i];
                if (scheduled.TriggerWeek != week) continue;

                _scheduledEvents.RemoveAt(i);

                var definition = scheduled.Definition;
                if (definition == null)
                {
                    Debug.Log($"EventManager: Failed to scheduled trigger event for week {week}. No EventDefinition with Id {scheduled.EventDefinitionId}");
                    continue;
                }

                if (definition.EventType == EventType.Player && UnityEngine.Random.value < definition.FailureChance)
                {
                    Debug.Log($"EventManager: player event failed — {definition.DisplayName} did not occur (Week {week}).");
                    OnEventFailed?.Invoke(definition, week);
                    continue;
                }

                var active = new ActiveEvent(definition, week);
                active.Begin(BuildContext(week));

                _activeEvents.Add(active);

                Debug.Log($"EventManager: event triggered — {active.Definition.name}");
                OnEventTriggered?.Invoke(active);
            }
        }


        // ---------------------------------------------------------------- player events: price and create

        /// <summary>The current week, 0 until a TimeManager is found.</summary>
        private int CurrentWeek => timeManager != null ? timeManager.CurrentWeek : 0;

        /// <summary>The player's cash, for showing a price against it.</summary>
        public float PlayerCash => PlayerInventory != null ? PlayerInventory.Cash : 0f;

        /// <summary>The settings in force: the asset on this component, or the one from Resources.</summary>
        public PlayerEventSettings PlayerEventCosts =>
            playerEventSettings != null ? playerEventSettings : PlayerEventSettings.Active;

        /// <summary>
        /// Prices creating this Player event now; Blocker says why it cannot be created. The caller
        /// checks the campaign end, since it knows the week being aimed at.
        /// </summary>
        public PlayerEventQuote QuotePlayerEvent(EventDefinition definition)
        {
            Market.Market market = economyManager != null ? economyManager.Market : null;
            return PlayerEventPricing.Quote(definition, market, PlayerInventory,
                                            CountOnSameValue(definition), PlayerEventCosts);
        }

        /// <summary>Charges for the event and schedules it, rolling the week inside its lead range.</summary>
        public bool TryCreatePlayerEvent(EventDefinition definition, out int triggerWeek, out string error)
        {
            triggerWeek = -1;

            if (definition == null)
            {
                error = "No event selected.";
                return false;
            }

            int minLead = Mathf.Max(1, definition.MinLeadWeeks);
            int maxLead = Mathf.Max(minLead, definition.MaxLeadWeeks);
            int week = CurrentWeek + UnityEngine.Random.Range(minLead, maxLead + 1);

            if (!TryCreatePlayerEventAt(definition, week, out error)) return false;

            triggerWeek = week;
            return true;
        }

        /// <summary>Charges for the event and schedules it in the given week.</summary>
        public bool TryCreatePlayerEventAt(EventDefinition definition, int triggerWeek, out string error)
        {
            PlayerEventQuote quote = QuotePlayerEvent(definition);
            if (!quote.CanCreate)
            {
                error = quote.Blocker;
                return false;
            }

            if (!ScheduleEvent(definition, triggerWeek))
            {
                error = "The event could not be scheduled.";
                return false;
            }

            var purse = PlayerInventory;
            if (purse != null)
                purse.RemoveCash(quote.Cost, LedgerCategory.PlayerEvent, $"Arranged: {definition.DisplayName}");

            if (newsManager != null)
                newsManager.PublishArranged(definition, CurrentWeek, triggerWeek,
                                            triggerWeek + Mathf.Max(1, definition.DurationWeeks));

            Debug.Log($"EventManager: player event created — {definition.name} for " +
                      $"{Core.Money.Format(quote.Cost)} (Week {triggerWeek}).");

            error = null;
            return true;
        }

        /// <summary>Player events already scheduled or running that move one of the same values.</summary>
        private int CountOnSameValue(EventDefinition definition)
        {
            var facets = PlayerEventPricing.TargetFacets(definition);
            if (facets.Count == 0) return 0;

            int count = 0;

            foreach (var scheduled in _scheduledEvents)
                if (SharesValue(scheduled.Definition, facets)) count++;

            foreach (var active in _activeEvents)
                if (SharesValue(active.Definition, facets)) count++;

            return count;
        }

        /// <summary>True when this Player event moves any of the given values.</summary>
        private static bool SharesValue(EventDefinition other, List<Dependency.MarketFacet> facets)
        {
            if (other == null || other.EventType != EventType.Player) return false;

            foreach (var facet in PlayerEventPricing.TargetFacets(other))
                if (facets.Contains(facet)) return true;

            return false;
        }

        public bool ScheduleEvent(EventDefinition definition, int triggerWeek)
        {
            if (definition == null)
            {
                Debug.LogWarning("EventManager: tried to schedule a null EventDefinition.");
                return false;
            }

            if (definition.EventType != EventType.Player && !definition.Annual &&
                _scheduledEvents.Any(s => s.EventType == definition.EventType && s.TriggerWeek == triggerWeek))
            {
                Debug.LogWarning($"EventManager: week {triggerWeek} already has a {definition.EventType} event scheduled. '{definition.name}' was not scheduled.");
                return false;
            }

            _scheduledEvents.Add(new ScheduledEvent(triggerWeek, definition));

            Debug.Log($"EventManager: event scheduled — {definition.name} (Week {triggerWeek})");
            OnEventScheduled?.Invoke(definition, triggerWeek);
            return true;
        }

        /// <summary>
        /// Puts every annual event on the calendar once its date is within its Max Lead weeks — every year,
        /// whatever else is scheduled that week. Safe to call every week: an occurrence that is already
        /// scheduled, running or over is never added twice.
        /// </summary>
        private void ScheduleAnnualEvents(int currentWeek)
        {
            if (timeManager == null) return;

            foreach (var definition in EventDatabase.GetAll())
            {
                if (definition == null || !definition.Annual) continue;

                int lead = Mathf.Max(1, definition.MaxLeadWeeks);
                int year = timeManager.WeekToDate(currentWeek).Year;

                // This year's date, or next year's if this one is already behind us.
                for (int y = year; y <= year + 1; y++)
                {
                    int week = timeManager.DateToWeek(AnnualDate(definition, y));
                    if (week <= currentWeek) continue;          // already happened (or happening) — handled
                    if (week - currentWeek > lead) break;       // too early to announce
                    if (IsOnCalendar(definition, week)) break;

                    ScheduleEvent(definition, week);
                    break;
                }
            }
        }

        private static DateTime AnnualDate(EventDefinition definition, int year)
        {
            int month = Mathf.Clamp(definition.AnnualMonth, 1, 12);
            int dayOfMonth = Mathf.Clamp(definition.AnnualDay, 1, DateTime.DaysInMonth(year, month));
            return new DateTime(year, month, dayOfMonth);
        }

        private bool IsOnCalendar(EventDefinition definition, int week) =>
            _scheduledEvents.Any(s => s.EventDefinitionId == definition.Id && s.TriggerWeek == week) ||
            _activeEvents.Any(a => a.EventDefinitionID == definition.Id && a.StartWeek == week) ||
            _endedEvents.Any(a => a.EventDefinitionID == definition.Id && a.StartWeek == week);

        private void ScheduleNextMinorEvent(int afterWeek)
        {
            List<EventDefinition> pool = EventDatabase.GetAllByType(EventType.Minor).Where(d => !d.Annual).ToList();
            if (pool.Count == 0) return;

            for (int attempt = 0; attempt < maxScheduleAttempts; attempt++)
            {
                EventDefinition definition = pool[UnityEngine.Random.Range(0, pool.Count)];

                int minLead = Mathf.Max(0, definition.MinLeadWeeks);
                int maxLead = Mathf.Max(minLead, definition.MaxLeadWeeks);
                int candidateWeek = afterWeek + UnityEngine.Random.Range(minLead, maxLead + 1);

                // Seasonal events (winter storms, the summer exhibition…) only fall in their own seasons.
                if (timeManager != null && !definition.AllowedSeasons.Contains(timeManager.SeasonOf(candidateWeek))) continue;

                if (_scheduledEvents.Any(s => s.EventType == EventType.Minor && s.TriggerWeek == candidateWeek)) continue;

                ScheduleEvent(definition, candidateWeek);
                return;
            }

            Debug.LogWarning("EventManager: could not find a free week to schedule the next random event.");
        }


        public bool CancelScheduledEvent(int triggerWeek)
        {
            int index = _scheduledEvents.FindIndex(s => s.TriggerWeek == triggerWeek);
            if (index < 0) return false;

            _scheduledEvents.RemoveAt(index);
            return true;

        }

        // ---------------------------------------------------------------- save / load

        public EventsState CaptureState()
        {
            var state = new EventsState { ScheduledEvents = new List<ScheduledEvent>(_scheduledEvents) };

            foreach (var active in _activeEvents)
            {
                if (active == null) continue;
                state.ActiveEvents.Add(ActiveEventState.Capture(active));
            }

            foreach (var ended in _endedEvents)
            {
                if (ended == null) continue;
                state.EndedEvents.Add(ActiveEventState.Capture(ended));
            }

            return state;
        }

        public void RestoreState(EventsState state)
        {
            _scheduledEvents.Clear();
            _activeEvents.Clear();
            _endedEvents.Clear();

            if (state == null)
            {
                OnEventsRestored?.Invoke();
                return;
            }

            if (state.ScheduledEvents != null)
            {
                foreach (var scheduled in state.ScheduledEvents)
                {
                    if (scheduled == null) continue;

                    if (scheduled.Definition == null)
                    {
                        Debug.LogWarning($"EventManager: scheduled event referenced EventDefinition '{scheduled.EventDefinitionId}', which no longer exists — dropped from the calendar.");
                        continue;
                    }

                    _scheduledEvents.Add(scheduled);
                }
            }

            RestoreInto(_activeEvents, state.ActiveEvents);
            RestoreInto(_endedEvents, state.EndedEvents);

            OnEventsRestored?.Invoke();
        }

        private static void RestoreInto(List<ActiveEvent> target, List<ActiveEventState> saved)
        {
            if (saved == null) return;

            foreach (var activeState in saved)
            {
                var active = activeState?.Restore();
                if (active != null) target.Add(active);
            }
        }
    }
}