using AntiqueTradingSimulator.Logistics;
using AntiqueTradingSimulator.Market;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static AntiqueTradingSimulator.Market.AntiqueEnums;

namespace AntiqueTradingSimulator.Economy
{
    /// <summary>
    /// Tracks a trader's (player or NPC) cash and antique holdings, and wraps
    /// Market.Buy/Sell so cash and inventory only ever change together with a successful trade.
    /// Holdings are keyed by ListingId rather than definition Id, since each owned antique
    /// is a distinct individual item with its own Condition/price.
    ///
    /// Not serialized directly — most of its state sits in private collections behind
    /// IReadOnly* views that no serializer can write back. Saves go through
    /// CaptureState/RestoreState and the TraderInventoryState object.
    /// </summary>
    [Serializable]
    public class TraderInventory
    {
        /// <summary>
        /// Stable Id of the trader this inventory belongs to (Antique.PlayerOwnerId for the
        /// player, NPCTrader.Id for an NPC), set by EconomyManager.RegisterInventory. It is what
        /// gets stamped onto an antique's OwnerId when this trader buys it.
        ///
        /// Not saved: registration sets it again on every run, and EconomyState already keys
        /// each inventory by the same Id.
        /// </summary>
        [JsonIgnore]
        public string OwnerId { get; private set; } = "";

        /// <summary>Called by EconomyManager.RegisterInventory; see OwnerId.</summary>
        public void SetOwnerId(string ownerId) => OwnerId = ownerId ?? "";

        public float Cash { get; private set; }

        /// <summary>
        /// Every change to Cash goes through here: cash is kept in whole shillings (amounts are rounded
        /// where they are worked out — see Core.Money.RoundToShilling), which also wipes out float drift.
        /// </summary>
        private void SetCash(float value) => Cash = Mathf.Max(0f, Core.Money.RoundToShilling(value));

        /// <summary>Every cash movement of this trader, with what it was for.</summary>
        public Ledger Ledger { get; } = new Ledger();

        /// <summary>
        /// This trader's trading terms (market fee, transport discounts). Neutral unless
        /// something sets them — for the player, CompanyUpgrades. Not saved: derived data.
        /// </summary>
        [JsonIgnore]
        public TraderModifiers Modifiers { get; } = new TraderModifiers();

        /// <summary>
        /// Supplies the current game day for ledger entries made by methods that don't get
        /// a day passed in (upkeep, contract payouts, ...). Set by EconomyManager.RegisterInventory.
        /// </summary>
        [JsonIgnore]
        public Func<int> WeekProvider { get; set; }

        // Last day seen through a method parameter — fallback when there's no WeekProvider.
        private int _lastKnownWeek;

        private readonly Dictionary<string, Antique> _holdings = new Dictionary<string, Antique>();
        public IReadOnlyDictionary<string, Antique> Holdings => _holdings;

        public event Action<float> OnCashChanged;
        public event Action<string, Antique> OnHoldingChanged; // (listingId, listing — null if it was just removed)

        // Fired after the market re-values the holdings (daily tick, events), so UI
        // showing collection value can refresh without polling.
        public event Action OnHoldingsRevalued;

        // (antique, proceeds) — an antique this trader listed on the market was bought.
        public event Action<Antique, float> OnListingSold;

        /// <summary>
        /// Raised once after a save was loaded and cash, holdings, ledger and warehouse were all replaced at once.
        /// </summary>
        public event Action OnStateRestored;

        // Daily snapshot of the total market value of all holdings — feeds the
        // "collection value over time" chart. Recorded by Market.RecordWeeklyPrices.
        private const int MaxValueHistoryWeeks = 90;
        private readonly List<PricePoint> _valueHistory = new List<PricePoint>();
        public IReadOnlyList<PricePoint> ValueHistory => _valueHistory;

        public float TotalHoldingsValue => _holdings.Values.Sum(h => h.CurrentPrice);

        /// <summary>
        /// Total worth of this trader: cash plus the market value of every owned antique
        /// (including items in transit and items listed on the market, at market value).
        /// </summary>
        public float Wealth => Cash + TotalHoldingsValue;

        // ---------------------------------------------------------------- warehouse

        // Null = unlimited storage (NPCs). The player gets one from PlayerTrader.
        public Warehouse Warehouse { get; private set; }

        /// <summary>Fired when the warehouse is attached or upgraded.</summary>
        public event Action OnWarehouseChanged;

        /// <summary>(amount charged) — daily warehouse upkeep was deducted.</summary>
        public event Action<float> OnWarehouseUpkeepCharged;

        // Every owned antique takes a slot: stored, in transit (space reserved at
        // purchase) and listed on the market (still physically in the warehouse).
        public int UsedSlots => _holdings.Count;

        // What the per-slot upkeep is charged on: a piece at sea or at a workshop holds
        // its space but is not in the warehouse to be looked after.
        public int StoredSlots =>
            _holdings.Values.Count(h => h != null && !h.IsInTransit && !h.IsInRestoration);

        public bool HasWarehouseLimit => Warehouse != null;
        public int Capacity => Warehouse != null ? Warehouse.Capacity : int.MaxValue;
        public int FreeSlots => Mathf.Max(0, Capacity - UsedSlots);
        public bool HasFreeSlot => UsedSlots < Capacity;

        // Possible after an event reward overflows the warehouse — buying is blocked
        // until enough items are sold.
        public bool IsOverCapacity => UsedSlots > Capacity;

        public void AttachWarehouse(Warehouse warehouse)
        {
            Warehouse = warehouse;
            OnWarehouseChanged?.Invoke();
        }

        public bool TryUpgradeWarehouseCapacity()
        {
            if (Warehouse == null || !Warehouse.CanUpgradeCapacity) return false;

            float cost = Warehouse.NextCapacityUpgradeCost;
            if (!Core.Money.Covers(Cash, cost)) return false;

            RemoveCash(cost, LedgerCategory.Upgrade, $"Upgraded warehouse capacity to level {Warehouse.CapacityLevel + 2}");
            Warehouse.RaiseCapacityLevel();
            OnWarehouseChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Deducts one day of warehouse upkeep. Returns the amount that was due.
        /// Cash is clamped at 0 for now (no debt mechanic yet).
        /// </summary>
        public float ChargeWarehouseUpkeep()
        {
            if (Warehouse == null) return 0f;

            float upkeep = Warehouse.CalculateWeeklyUpkeep(StoredSlots);
            if (upkeep <= 0f) return 0f;

            RemoveCash(upkeep, LedgerCategory.Warehouse, "Warehouse maintenance");
            OnWarehouseUpkeepCharged?.Invoke(upkeep);
            return upkeep;
        }

        public List<Antique> GetAvailableHoldings() => _holdings.Values.Where(h => h.IsAvailable).ToList();

        public List<Antique> GetInTransitHoldings() => _holdings.Values.Where(h => h.IsInTransit).ToList();

        public TraderInventory(float startingCash = 0f)
        {
            SetCash(startingCash);
        }

        public bool Owns(string listingId) => _holdings.ContainsKey(listingId);

        public Antique GetHolding(string listingId)
        {
            _holdings.TryGetValue(listingId, out var listing);
            return listing;
        }

        /// <summary>
        /// Returns every individually-owned listing that matches a given antique definition
        /// (e.g. all the "Chinese Vase" items this trader owns, each with its own quality/state).
        /// </summary>
        public List<Antique> GetHoldingsByDefinition(string definitionId)
        {
            //var result = new List<Antique>();
            //foreach (var listing in _holdings.Values)
            //{
            //    if (listing.DefinitionId == definitionId)
            //        result.Add(listing);
            //}
            //return result;
            return _holdings.Values.Where(h => h.DefinitionId == definitionId).ToList();
        }

        public List<Antique> GetByType(AntiqueType type)
        {
            return _holdings.Values.Where(l => l.Type == type).ToList();
        }

        public List<Antique> GetByCentury(Century century)
        {
            return _holdings.Values.Where(l => l.Century == century).ToList();
        }

        public List<Antique> GetByCountry(Country country)
        {
            return _holdings.Values.Where(l => l.Country == country).ToList();
        }

        /// <summary>
        /// Adds an antique straight into the holdings, bypassing the Market entirely — e.g. an
        /// event reward (a financed expedition's finds), not a purchase off a listing. The antique
        /// is never added to Market.Listings, so it never appears for sale and its
        /// MarketListedOnWeek stays -1 until the owner lists it themselves.
        /// </summary>
        /// <param name="transport">If given, the antique arrives via TransportManager (InTransit until
        /// the quote's ArrivalWeek); the caller dispatches the shipment. Grants ignore warehouse
        /// capacity on purpose — a reward may overflow the warehouse (see IsOverCapacity).</param>
        public bool GrantHolding(Antique antique, int currentWeek = -1, TransportQuote transport = null)
        {
            if (antique == null) return false;

            // Free acquisition — cost basis 0, but remember when it arrived.
            if (currentWeek >= 0 && !antique.HasPurchaseRecord)
                antique.RecordAcquisition(0f, currentWeek);

            if (transport != null)
                antique.MarkInTransit(transport.ArrivalWeek);

            _holdings[antique.Id] = antique;

            OnHoldingChanged?.Invoke(antique.Id, antique);
            return true;
        }

        /// <summary>
        /// Buys a listing off the market. With a transport quote the shipping cost is paid
        /// together with the price and the antique enters the holdings as InTransit — the
        /// caller then hands the same quote to TransportManager.Dispatch. Without a quote
        /// (no TransportManager in the scene) the antique is available immediately.
        /// </summary>
        public bool Buy(Market.Market market, string listingId, int currentWeek = -1, TransportQuote transport = null)
        {
            var listing = market.GetById(listingId);
            if (listing == null) return false;

            // Can't buy your own listing — cancel it instead.
            if (Owns(listingId)) return false;

            if (!HasFreeSlot)
            {
                Debug.Log($"TraderInventory: cannot buy {listing.Name} — warehouse full ({UsedSlots}/{Capacity}).");
                return false;
            }

            float price = listing.SalePrice;
            float shippingCost = transport != null ? transport.Cost : 0f;
            float cost = price + shippingCost;
            if (!Core.Money.Covers(Cash, cost)) return false;

            // Stamp the antique with THIS trader's Id. Market.Buy defaults the parameter to
            // Antique.PlayerOwnerId, so omitting it recorded every NPC purchase as the player's.
            if (string.IsNullOrEmpty(OwnerId))
                Debug.LogWarning($"TraderInventory: buying {listing.Name} with no OwnerId — this inventory was registered without one, so the antique will be marked unowned.");

            if (!market.Buy(listingId, OwnerId)) return false;

            SetCash(Cash - cost);
            RememberWeek(currentWeek);
            Record(LedgerCategory.Purchase, -price, $"Bought \"{listing.Name}\"");
            Record(LedgerCategory.Transport, -shippingCost, $"Transport cost ({listing.Name})");
            // Cost basis includes shipping, so "profit" everywhere (UI, NPC sell targets)
            // is already net of transport — as the design doc requires.
            listing.RecordAcquisition(cost, currentWeek);
            listing.TransportCost = shippingCost;
            if (transport != null)
                listing.MarkInTransit(transport.ArrivalWeek);
            _holdings[listing.Id] = listing;

            OnCashChanged?.Invoke(Cash);
            OnHoldingChanged?.Invoke(listing.Id, listing);
            return true;
        }

        /// <summary>
        /// Total an auction win costs: hammer price, buyer's premium and shipping.
        /// </summary>
        public static float AuctionCost(float hammerPrice, float buyersPremium, TransportQuote transport) =>
            hammerPrice + buyersPremium + (transport != null ? transport.Cost : 0f);

        /// <summary>
        /// Takes a won auction lot: pays hammer price + buyer's premium + shipping and adds the antique
        /// to the holdings (InTransit with a quote — the caller dispatches it, as with Buy). The lot was
        /// never on the regular market, so the Market is not involved. False (nothing changes) without a
        /// free slot or enough cash.
        /// </summary>
        public bool BuyAtAuction(Antique antique, float hammerPrice, float buyersPremium, int currentWeek, TransportQuote transport = null)
        {
            if (antique == null || Owns(antique.Id)) return false;

            if (!HasFreeSlot)
            {
                Debug.Log($"TraderInventory: cannot take auction lot {antique.Name} — warehouse full ({UsedSlots}/{Capacity}).");
                return false;
            }

            float shippingCost = transport != null ? transport.Cost : 0f;
            float cost = AuctionCost(hammerPrice, buyersPremium, transport);
            if (!Core.Money.Covers(Cash, cost)) return false;

            SetCash(Cash - cost);
            RememberWeek(currentWeek);
            Record(LedgerCategory.Purchase, -hammerPrice, $"Bought \"{antique.Name}\" at auction");
            if (buyersPremium > 0f)
                Record(LedgerCategory.Commission, -buyersPremium, $"Buyer's premium ({antique.Name})");
            Record(LedgerCategory.Transport, -shippingCost, $"Transport cost ({antique.Name})");

            antique.OwnerId = OwnerId;
            antique.AskingPrice = 0f;
            antique.RecordAcquisition(cost, currentWeek);
            antique.TransportCost = shippingCost;
            if (transport != null)
                antique.MarkInTransit(transport.ArrivalWeek);
            _holdings[antique.Id] = antique;

            OnCashChanged?.Invoke(Cash);
            OnHoldingChanged?.Invoke(antique.Id, antique);
            return true;
        }

        public bool Sell(Market.Market market, string listingId, int currentWeek)
        {
            if (!_holdings.TryGetValue(listingId, out var listing)) return false;

            if (listing.IsInTransit)
            {
                Debug.LogWarning($"TraderInventory: refused to sell {listingId} — still in transit (arrives week {listing.ArrivalWeek}).");
                return false;
            }

            if (listing.IsInRestoration)
            {
                Debug.LogWarning($"TraderInventory: refused to sell {listingId} — being restored (ready week {listing.RestorationEndWeek}).");
                return false;
            }

            if (listing.IsReservedForContract)
            {
                Debug.LogWarning($"TraderInventory: refused to sell {listingId} — reserved for contract {listing.ReservedForContractId}.");
                return false;
            }

            if (listing.IsListedForSale)
            {
                Debug.LogWarning($"TraderInventory: refused to sell {listingId} — it is listed on the market; cancel the listing first.");
                return false;
            }

            _holdings.Remove(listingId);
            listing.ClearAcquisition();
            market.Sell(listing, currentWeek);

            // The market buys at wholesale: the spread is the price of selling in a hurry. The gross
            // is booked and the spread taken off it, so the two entries net to the cash received.
            float gross = listing.CurrentPrice;
            float proceeds = Market.Market.InstantSaleProceeds(gross);

            SetCash(Cash + proceeds);
            RememberWeek(currentWeek);
            Record(LedgerCategory.DistressSale, gross, $"Sold \"{listing.Name}\" (instant sale)");

            float spread = Core.Money.RoundToShilling(Mathf.Max(0f, gross - proceeds));
            if (spread > 0f)
                Record(LedgerCategory.Commission, -spread, $"Market spread on \"{listing.Name}\"");

            OnCashChanged?.Invoke(Cash);
            OnHoldingChanged?.Invoke(listingId, null);
            return true;
        }

        /// <summary>Called by TransportManager when a shipment reaches this trader.</summary>
        public bool CompleteDelivery(string listingId)
        {
            if (!_holdings.TryGetValue(listingId, out var antique)) return false;

            antique.MarkArrived();
            OnHoldingChanged?.Invoke(listingId, antique);
            return true;
        }

        /// <summary>Re-raises OnHoldingChanged for a holding whose data changed outside this class
        /// (e.g. a transport delay moved its ArrivalWeek).</summary>
        public void NotifyHoldingUpdated(string listingId)
        {
            if (_holdings.TryGetValue(listingId, out var antique))
                OnHoldingChanged?.Invoke(listingId, antique);
        }

        public bool RemoveHolding(string listingId)
        {
            if (!_holdings.Remove(listingId)) return false;

            OnHoldingChanged?.Invoke(listingId, null);
            return true;

        }

        /// <summary>Marks down a standing listing of this trader's. The listing is not re-made.</summary>
        public bool RepriceListing(Market.Market market, string listingId, float askingPrice)
        {
            if (market == null || askingPrice <= 0f) return false;
            if (!_holdings.TryGetValue(listingId, out var antique)) return false;
            if (!antique.IsListedForSale) return false;

            if (!market.RepriceListing(antique, askingPrice)) return false;

            OnHoldingChanged?.Invoke(listingId, antique);
            return true;
        }

        /// <summary>
        /// Lists an owned antique on the market at the given price. The antique stays in
        /// the holdings until a buyer takes it (see CompleteListingSale).
        /// </summary>
        public bool ListForSale(Market.Market market, string listingId, float askingPrice, int currentWeek)
        {
            if (market == null || askingPrice <= 0f) return false;
            if (!_holdings.TryGetValue(listingId, out var antique)) return false;
            if (antique.IsListedForSale || antique.IsReservedForContract || antique.IsInTransit || antique.IsInRestoration) return false;

            if (!market.ListForSale(antique, askingPrice, currentWeek)) return false;

            OnHoldingChanged?.Invoke(listingId, antique);
            return true;
        }

        public bool CancelListing(Market.Market market, string listingId)
        {
            if (market == null) return false;
            if (!_holdings.TryGetValue(listingId, out var antique)) return false;

            if (!market.CancelListing(antique)) return false;

            OnHoldingChanged?.Invoke(listingId, antique);
            return true;
        }

        /// <summary>
        /// Called by the Market when someone buys an antique this trader listed:
        /// hands the item over and pays the proceeds (price minus the market fee).
        /// grossPrice is the price the buyer paid; when given, the ledger
        /// records the sale at that price and the market fee as a separate commission.
        /// </summary>
        public void CompleteListingSale(Antique antique, float proceeds, float grossPrice = -1f)
        {
            if (antique == null || !_holdings.Remove(antique.Id)) return;

            antique.ClearAcquisition();
            SetCash(Cash + Mathf.Max(0f, proceeds));

            if (grossPrice > 0f)
            {
                Record(LedgerCategory.Sale, grossPrice, $"Sold \"{antique.Name}\" (Market)");
                Record(LedgerCategory.Commission, -(grossPrice - Mathf.Max(0f, proceeds)), $"Market commission ({antique.Name})");
            }
            else
            {
                Record(LedgerCategory.Sale, Mathf.Max(0f, proceeds), $"Sold \"{antique.Name}\" (Market)");
            }

            OnCashChanged?.Invoke(Cash);
            OnHoldingChanged?.Invoke(antique.Id, null);
            OnListingSold?.Invoke(antique, proceeds);
        }

        /// <summary>
        /// Re-prices every holding against the current market state. Called by the Market
        /// whenever it re-prices its own listings, so owned items don't keep the price
        /// they had on the day they were bought.
        /// </summary>
        public void RevalueHoldings(Market.Market market, string definitionId = null)
        {
            if (market == null) return;

            bool any = false;
            foreach (var holding in _holdings.Values)
            {
                if (definitionId != null && holding.DefinitionId != definitionId) continue;
                market.RecalculatePrice(holding);
                any = true;
            }

            if (any)
                OnHoldingsRevalued?.Invoke();
        }

        public void RecordValue(int week)
        {
            _valueHistory.Add(new PricePoint(week, TotalHoldingsValue));
            if (_valueHistory.Count > MaxValueHistoryWeeks)
                _valueHistory.RemoveAt(0);
        }

        /// <summary>
        /// Adds cash not tied to a market transaction — e.g. a contract reward payout.
        /// </summary>
        public void AddCash(float amount, LedgerCategory category = LedgerCategory.Other, string description = null)
        {
            amount = Core.Money.RoundToShilling(amount);
            if (amount <= 0f) return;

            SetCash(Cash + amount);
            Record(category, amount, description);
            OnCashChanged?.Invoke(Cash);
        }

        /// <summary>
        /// Deducts cash not tied to a market transaction — e.g. a contract penalty.
        /// Clamped so Cash never goes negative; logs if the full amount couldn't be taken.
        /// The ledger records what was actually taken.
        /// </summary>
        public void RemoveCash(float amount, LedgerCategory category = LedgerCategory.Other, string description = null)
        {
            amount = Core.Money.RoundToShilling(amount);
            if (amount <= 0f) return;

            if (amount > Cash)
                Debug.LogWarning($"TraderInventory: tried to deduct {Core.Money.Format(amount)} but only {Core.Money.Format(Cash)} cash available — clamping to 0.");

            float taken = Mathf.Min(amount, Cash);
            SetCash(Mathf.Max(0f, Cash - amount));
            Record(category, -taken, description);
            OnCashChanged?.Invoke(Cash);
        }

        // ---------------------------------------------------------------- ledger helpers

        private int CurrentWeek => WeekProvider != null ? WeekProvider() : _lastKnownWeek;

        private void RememberWeek(int week)
        {
            if (week >= 0) _lastKnownWeek = week;
        }

        private void Record(LedgerCategory category, float amount, string description) =>
            Ledger.Add(new LedgerEntry(CurrentWeek, category, amount, description));

        /// <summary>
        /// Tags an owned listing as being gathered for a specific contract. Returns false if the listing isn't
        /// owned or is already reserved for something else.
        /// </summary>
        public bool ReserveForContract(string listingId, string contractId)
        {
            if (string.IsNullOrEmpty(contractId)) return false;
            if (!_holdings.TryGetValue(listingId, out var listing)) return false;
            if (listing.IsReservedForContract) return false;
            if (listing.IsListedForSale) return false;

            listing.ReservedForContractId = contractId;
            OnHoldingChanged?.Invoke(listingId, listing);
            return true;
        }

        public void ReleaseReservation(string listingId)
        {
            if (!_holdings.TryGetValue(listingId, out var listing)) return;
            if (!listing.IsReservedForContract) return;

            listing.ReservedForContractId = null;
            OnHoldingChanged?.Invoke(listingId, listing);
        }

        public void ReleaseAllReservationsForContract(string contractId)
        {
            foreach (var listing in _holdings.Values)
            {
                if (listing.ReservedForContractId == contractId)
                    listing.ReservedForContractId = null;
            }
        }

        public List<Antique> GetReservedForContract(string contractId)
        {
            return _holdings.Values.Where(h => h.ReservedForContractId == contractId).ToList();
        }

        public List<Antique> GetUnreservedHoldings()
        {
            return _holdings.Values.Where(h => !h.IsReservedForContract).ToList();
        }

        private readonly HashSet<string> _committedContractIds = new();
        public IReadOnlyCollection<string> CommittedContractIds => _committedContractIds;

        public bool IsCommittedToContract(string contractId) =>
            !string.IsNullOrEmpty(contractId) && _committedContractIds.Contains(contractId);

        public bool CommitToContract(string contractId)
        {
            if (string.IsNullOrEmpty(contractId)) return false;
            return _committedContractIds.Add(contractId);
        }

        public bool ReleaseCommittedContract(string contractId) => _committedContractIds.Remove(contractId);

        // ---------------------------------------------------------------- save / load

        public TraderInventoryState CaptureState()
        {
            var state = new TraderInventoryState
            {
                Cash = Cash,
                LastKnownWeek = _lastKnownWeek,
                Ledger = Ledger.CaptureState(),
                ValueHistory = new List<PricePoint>(_valueHistory),
                CommittedContractIds = new List<string>(_committedContractIds),
                Warehouse = Warehouse != null
                    ? new WarehouseState
                    {
                        CapacityLevel = Warehouse.CapacityLevel
                    }
                    : null
            };

            foreach (var holding in _holdings.Values)
            {
                if (holding == null) continue;
                state.Holdings.Add(AntiqueState.Capture(holding));
            }

            return state;
        }

        public void RestoreState(TraderInventoryState state, Func<WarehouseState, Warehouse> warehouseFactory = null)
        {
            if (state == null) return;

            SetCash(state.Cash);
            _lastKnownWeek = state.LastKnownWeek;

            _holdings.Clear();
            if (state.Holdings != null)
            {
                foreach (var holdingState in state.Holdings)
                {
                    var antique = holdingState?.Restore();
                    if (antique == null) continue;

                    if (_holdings.ContainsKey(antique.Id))
                    {
                        Debug.LogWarning($"TraderInventory: duplicate ListingId '{antique.Id}' in the save — keeping the first one.");
                        continue;
                    }
                    _holdings.Add(antique.Id, antique);
                }
            }

            Ledger.RestoreState(state.Ledger);

            _valueHistory.Clear();
            if (state.ValueHistory != null)
                _valueHistory.AddRange(state.ValueHistory);

            _committedContractIds.Clear();
            if (state.CommittedContractIds != null)
                foreach (var contractId in state.CommittedContractIds)
                    _committedContractIds.Add(contractId);

            if (warehouseFactory != null)
            {
                Warehouse = state.Warehouse != null ? warehouseFactory(state.Warehouse) : null;
                OnWarehouseChanged?.Invoke();
            }

            OnCashChanged?.Invoke(Cash);
            OnStateRestored?.Invoke();
        }
    }
}