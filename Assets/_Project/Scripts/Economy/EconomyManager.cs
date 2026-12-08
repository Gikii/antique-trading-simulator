using AntiqueTradingSimulator.Core;
using AntiqueTradingSimulator.Logistics;
using AntiqueTradingSimulator.Market;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Serialization;

namespace AntiqueTradingSimulator.Economy
{
    /// <summary>
    /// Central coordinator of the economy simulation. Owns the Market instance,
    /// registers every known AntiqueDefinition with it, seeds some initial listings,
    /// and reacts to the passage of time by rolling new listings in. Other systems
    /// (NPC, News, UI) should go through this manager rather than creating their own Market.
    /// </summary>
    [RequireComponent(typeof(Core.TimeManager))]
    public class EconomyManager : MonoBehaviour
    {
        [Header("Initial market conditions (per antique type)")]
        [SerializeField] private float defaultInitialSupply = 5f;
        [SerializeField] private float defaultInitialDemand = 5f;

        [Header("Mean reversion")]
        [Range(0f, 1f)]
        [SerializeField] private float supplyReversionRate = 0.05f;
        [Range(0f, 1f)]
        [SerializeField] private float demandReversionRate = 0.05f;

        [Header("Long-term demand memory")]
        [Tooltip("Share of the remaining gap between Demand and its anchor (baseline + memory) the memory " +
                 "takes over each week. 0 = trading leaves no lasting trace (lasting events still do; cap 0 turns the memory off).")]
        [Range(0f, 1f)]
        [SerializeField] private float longTermDemandRate = 0.02f;
        [Tooltip("Share of the memory forgotten each week. 0.005 ≈ half-life of 2.7 years.")]
        [Range(0f, 1f)]
        [SerializeField] private float longTermDemandDecay = 0.005f;
        [Tooltip("Largest memory as a fraction of BaselineDemand, either way. 0.3 = demand can settle at most 30% above or below its baseline.")]
        [Range(0f, 1f)]
        [SerializeField] private float longTermDemandCap = 0.3f;

        [Header("Trade pressure")]
        [Tooltip("How much one trade moves its type's demand: + on a purchase or contract delivery, − when a piece " +
                 "is put on offer. Supply moves by one piece either way. Larger = trades leave more of a lasting " +
                 "trace (through the long-term memory), but the market also gets noisier.")]
        [Min(0f)]
        [SerializeField] private float tradeDemandImpulse = 0.1f;
        [Tooltip("How much one trade moves its type's supply: + when a piece is put on offer, - when it is bought or withdrawn. .")]
        [Min(0f)]
        [SerializeField] private float tradeSupplyImpulse = 1f;
        [Tooltip("Old behaviour: an anonymous offer that expires unsold gives back the demand it took when it " +
                 "appeared, so buying it and letting it expire end the same. Off: expiring only removes its " +
                 "supply, and unsold offers count as weak interest.")]
        [SerializeField] private bool expiredListingsRestoreDemand = false;


        [Header("Listing spawning")]
        [SerializeField] private int initialListingCount = 6;
        [FormerlySerializedAs("newListingsPerDay")]
        [SerializeField] private int newListingsPerWeek = 3;

        [Tooltip("Anonymous offers are withdrawn after this many weeks on the market, so it keeps refreshing. 0 = never.")]
        [FormerlySerializedAs("anonymousListingLifetimeDays")]
        [Min(0)][SerializeField] private int anonymousListingLifetimeWeeks = 14;

        /// <summary>
        /// Expected new anonymous listings per week, with the current season's effect — the same number
        /// the weekly roll uses. ContractManager estimates future supply from it.
        /// </summary>
        public float ExpectedNewListingsPerWeek => newListingsPerWeek * (_timeManager != null ? CurrentMarketSeason.NewListings : 1f);

        [Header("Private collectors (in-memory defaults if empty)")]
        [Tooltip("Outside buyers for owner-set listings — see CollectorDemandSettings.")]
        [SerializeField] private CollectorDemandSettings collectorSettings;

        public CollectorDemandSettings CollectorSettings
        {
            get
            {
                if (collectorSettings == null) collectorSettings = ScriptableObject.CreateInstance<CollectorDemandSettings>();
                return collectorSettings;
            }
        }

        /// <summary>
        /// Chance per day that a private collector buys this antique at the given asking price
        /// (the same number the daily roll uses — for UI hints).
        /// </summary>
        public float CollectorSaleChance(Antique antique, float askingPrice) =>
            antique == null || Market == null
                ? 0f
                : CollectorDemand.WeeklyChance(antique, askingPrice, Market.GetTypeState(antique.DefinitionId), CollectorSettings,
                    CurrentMarketSeason.CollectorChance);

        /// <summary>
        /// The season's effect on the market this week (demand per type, NPC activity, collectors,
        /// new offers), blended between the seasons around the current date — see SeasonSettings.
        /// </summary>
        public Seasons.SeasonSettings.MarketConditions CurrentMarketSeason =>
            _timeManager != null
                ? _timeManager.SeasonSettings.GetMarketConditions(MidWeek(_timeManager.CurrentWeek))
                : default;

        /// <summary>
        /// Expected price change of an antique type from the seasons alone, <paramref name="weeksAhead"/> weeks
        /// from now: 1.12 = 12% higher (its season is coming), 0.9 = 10% lower. Everything else held equal.
        /// </summary>
        public float SeasonalPriceOutlook(string definitionId, int weeksAhead)
        {
            if (_timeManager == null || Market == null || weeksAhead <= 0) return 1f;

            var typeState = Market.GetTypeState(definitionId);
            var definition = AntiqueDatabase.GetById(definitionId);
            if (typeState == null || definition == null) return 1f;

            var seasons = _timeManager.SeasonSettings;
            float now = seasons.GetMarketConditions(MidWeek(_timeManager.CurrentWeek)).DemandMultiplier(definition.Type);
            float later = seasons.GetMarketConditions(MidWeek(_timeManager.CurrentWeek + weeksAhead)).DemandMultiplier(definition.Type);

            float futureDemand = typeState.EffectiveDemand + typeState.BaselineDemand * (later - now);
            return PriceEngine.PriceRatioForDemand(typeState, futureDemand);
        }

        // The middle of a week (Thursday) stands for the whole week.
        private DateTime MidWeek(int week) => _timeManager.WeekToDate(week).AddDays(3);

        public Market.Market Market { get; private set; }

        // Field-initialised so traders can register from their own Awake regardless
        // of script execution order; the Market reads this same list.
        private readonly List<TraderInventory> _inventories = new List<TraderInventory>();

        /// <summary>Every registered trader inventory (player and NPCs).</summary>
        public IReadOnlyList<TraderInventory> Inventories => _inventories;

        private readonly Dictionary<string, TraderInventory> _inventoriesByOwnerId = new Dictionary<string, TraderInventory>();
        public IReadOnlyDictionary<string, TraderInventory> InventoriesByOwnerId => _inventoriesByOwnerId;

        public void RegisterInventory(TraderInventory inventory) => RegisterInventory(inventory, null);

        public void RegisterInventory(TraderInventory inventory, string ownerId)
        {
            if (inventory == null) return;

            if (!_inventories.Contains(inventory))
                _inventories.Add(inventory);

            if (!string.IsNullOrEmpty(ownerId))
            {
                if (_inventoriesByOwnerId.TryGetValue(ownerId, out var existing) && existing != inventory)
                    Debug.LogWarning($"EconomyManager: owner Id '{ownerId}' was already registered to another inventory — overwriting. Owner Ids must be unique or saves will mix traders up.");

                _inventoriesByOwnerId[ownerId] = inventory;

                inventory.SetOwnerId(ownerId);
            }

            // Ledger entries need the game day; read lazily since this may run before our Awake.
            if (inventory.WeekProvider == null)
                inventory.WeekProvider = () => _timeManager != null ? _timeManager.CurrentWeek : 1;
        }


        /// <summary>
        /// Removes the inventory from both lookups. Leaving it in _inventoriesByOwnerId would make
        /// removed traders (e.g. the NPCs replaced on load) reappear in the next save.
        /// </summary>
        public void UnregisterInventory(TraderInventory inventory)
        {
            if (inventory == null) return;

            _inventories.Remove(inventory);

            var staleOwnerIds = new List<string>();
            foreach (var pair in _inventoriesByOwnerId)
                if (pair.Value == inventory)
                    staleOwnerIds.Add(pair.Key);

            foreach (var ownerId in staleOwnerIds)
                _inventoriesByOwnerId.Remove(ownerId);
        }

        private Core.TimeManager _timeManager;
        public Core.TimeManager TimeManager => _timeManager;

        void Awake()
        {
            _timeManager = GetComponent<Core.TimeManager>();
            InitializeMarket();
        }

        void OnEnable()
        {
            _timeManager.OnWeekChanged += HandleWeekChanged;
        }

        void OnDisable()
        {
            _timeManager.OnWeekChanged -= HandleWeekChanged;
        }

        private void InitializeMarket()
        {
            Market = new Market.Market(_inventories);
            Market.SetLongTermDemand(longTermDemandRate, longTermDemandDecay, longTermDemandCap);
            Market.SetTradeDemandImpulse(tradeDemandImpulse);
            Market.SetTradeSupplyImpulse(tradeSupplyImpulse);
            Market.ExpiredListingsRestoreDemand = expiredListingsRestoreDemand;
            // The market history stamps entries with the game week; read lazily (time may start later).
            Market.Feed.WeekProvider = () => _timeManager != null ? _timeManager.CurrentWeek : 1;

            List<AntiqueDefinition> allDefinitions = AntiqueDatabase.GetAll();

            foreach (var definition in allDefinitions)
            {
                Market.RegisterType(definition.Id, defaultInitialSupply, defaultInitialDemand);
            }

            // The campaign starts mid-season: price the opening market with its seasonal demand.
            var season = CurrentMarketSeason;
            Market.ApplySeasonalDemand(season.DemandMultiplier);
            Market.RecalculateAllPrices();

            for (int i = 0; i < initialListingCount; i++)
            {
                Market.GenerateListing(_timeManager.CurrentWeek, addSupply: false);
            }

            Debug.Log($"EconomyManager: market initialized with {Market.Listings.Count} listings across {allDefinitions.Count} antique types.");
        }

        private void HandleWeekChanged(int newWeek)
        {
            var season = CurrentMarketSeason;

            // Seasonal demand first, so this week's revaluation (in ApplyMeanReversion) already includes it.
            Market.ApplySeasonalDemand(season.DemandMultiplier);
            // Re-read every week so values tuned in the inspector during play take effect.
            Market.SetLongTermDemand(longTermDemandRate, longTermDemandDecay, longTermDemandCap);
            Market.SetTradeDemandImpulse(tradeDemandImpulse);
            Market.SetTradeSupplyImpulse(tradeSupplyImpulse);
            Market.ExpiredListingsRestoreDemand = expiredListingsRestoreDemand;
            Market.ApplyMeanReversion(supplyReversionRate, demandReversionRate);
            Market.RecordWeeklyPrices(newWeek);

            int expired = Market.RemoveExpiredListings(newWeek, anonymousListingLifetimeWeeks);
            if (expired > 0)
                Debug.Log($"EconomyManager: {expired} old listing(s) withdrawn from the market.");

            int newListings = RollCount(newListingsPerWeek * season.NewListings);
            for (int i = 0; i < newListings; i++)
            {
                var listing = Market.GenerateListing(newWeek);
                if (listing != null)
                    Debug.Log($"EconomyManager: new listing appeared — {listing}");
            }

            RollCollectorPurchases(newWeek, season.CollectorChance);

            ChargeWeeklyCosts(newWeek);
        }

        /// <summary>
        /// Charges warehouse upkeep to every registered trader, so rent is one rule on one curve
        /// for the player and the NPCs alike. A trader without a warehouse is charged nothing.
        /// </summary>
        private void ChargeWeeklyCosts(int week)
        {
            float total = 0f;

            for (int i = 0; i < _inventories.Count; i++)
                total += _inventories[i].ChargeWarehouseUpkeep();

            if (total > 0f)
                Debug.Log($"EconomyManager: warehouse upkeep {Core.Money.Format(total)} charged on week {week}.");
        }

        /// <summary>2.6 → 2 or 3 (3 with a 60% chance), so fractional seasonal counts still average out.</summary>
        private static int RollCount(float expected)
        {
            if (expected <= 0f) return 0;
            int whole = Mathf.FloorToInt(expected);
            return whole + (UnityEngine.Random.value < expected - whole ? 1 : 0);
        }


        /// <summary>
        /// Each owner-set listing that has been on the market for at least a day gets one roll per
        /// day against CollectorDemand.WeeklyChance. Runs after the day's revaluation, so the price
        /// ratio uses today's market value.
        /// </summary>
        private void RollCollectorPurchases(int week, float seasonFactor)
        {
            var settings = CollectorSettings;
            if (!settings.Enabled) return;

            foreach (var listing in Market.Listings.ToList())
            {
                if (!listing.IsListedForSale || listing.MarketListedOnWeek >= week) continue;

                float chance = CollectorDemand.WeeklyChance(listing, listing.AskingPrice, Market.GetTypeState(listing.DefinitionId), settings, seasonFactor);
                if (chance <= 0f || UnityEngine.Random.value >= chance) continue;

                float price = listing.AskingPrice;
                if (Market.SellToCollector(listing))
                    Debug.Log($"EconomyManager: a private collector bought {listing.Name} for {Core.Money.Format(price)} (chance was {chance:P0}).");
            }
        }


        // ---------------------------------------------------------------- save / load
        public EconomyState CaptureState()
        {
            var state = new EconomyState { Market = Market != null ? Market.CaptureState() : null };

            foreach (var pair in _inventoriesByOwnerId)
                state.Inventories[pair.Key] = pair.Value.CaptureState();

            int unsaveable = _inventories.Count - _inventoriesByOwnerId.Count;
            if (unsaveable > 0)
                Debug.LogWarning($"EconomyManager: {unsaveable} inventory/ies registered without an owner Id and were left out of the save.");

            return state;
        }

        /// <summary>
        /// Pushes saved state into the inventories currently registered. Call AFTER every trader
        /// has registered (so each owner Id resolves) and after the clock has been restored, so
        /// ledger entries made afterwards get the right day.
        /// </param>
        public void RestoreState(EconomyState state, Func<string, WarehouseState, Warehouse> warehouseFactory = null)
        {
            if (state == null) return;

            // Inventories first: the market re-links owner-set listings to the Antique objects
            // these inventories hold, so they have to exist before Market.RestoreState runs.
            if (state.Inventories != null)
            {
                foreach (var pair in state.Inventories)
                {
                    if (!_inventoriesByOwnerId.TryGetValue(pair.Key, out var inventory))
                    {
                        Debug.LogWarning($"EconomyManager: save contains an inventory for owner '{pair.Key}', but no such trader is registered — skipped. Restore the traders (NPCManager.RestoreState) before the economy.");
                        continue;
                    }

                    inventory.RestoreState(
                        pair.Value,
                        warehouseFactory != null ? warehouseState => warehouseFactory(pair.Key, warehouseState) : (Func<WarehouseState, Warehouse>)null);
                }
            }

            if (Market == null)
                Debug.LogError("EconomyManager: RestoreState ran before Awake built the Market — load after the scene is initialised.");
            else if (state.Market != null)
                Market.RestoreState(state.Market);
            else
                Debug.LogWarning("EconomyManager: the save has no market state — keeping the freshly generated market from InitializeMarket.");
        }

    }
}
