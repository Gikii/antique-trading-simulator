using AntiqueTradingSimulator.Logistics;
using Newtonsoft.Json;
using System;
using UnityEngine;
using static AntiqueTradingSimulator.Market.AntiqueEnums;

namespace AntiqueTradingSimulator.Market
{
    /// <summary>
    /// Runtime instance of an antique on the market. Holds only dynamic data
    /// (price, condition) plus a reference to its static definition by Id —
    /// never a direct object reference, so this class stays cleanly serializable
    /// for future save/load.
    /// </summary>
    [Serializable]
    public class Antique
    {
        public string ListingId;
        public string DefinitionId;

        // Day this specific item was placed on the REGULAR MARKET (Market._listings).
        // -1 = never listed on the regular market yet (e.g. exists only as part of an
        // auction pool). Set exclusively by Market.AddListing — not by the constructor,
        // since an Antique can exist without being a market listing.
        public int MarketListedOnWeek = -1;

        // Purely descriptive physical condition (drives the "Good"/"Poor" label
        // shown in UI). Still factors into price, but is no longer the only
        // source of price randomness — see PriceFactor below.
         public const float MinCondition = 0.3f;
        public const float MaxCondition = 1f;

        public const float ConditionStep = 0.01f;

        public static float QuantizeCondition(float condition) =>
            Snap(condition, 0.5f);
        public static float QuantizeConditionDown(float condition) =>
            Snap(condition, 0f);

        public static int ConditionPercent(float condition) =>
            Mathf.RoundToInt(QuantizeCondition(condition) * 100f);

        private static float Snap(float condition, float bias)
        {
            float steps = Mathf.Floor(condition / ConditionStep + bias + 0.0001f);
            return Mathf.Clamp(steps * ConditionStep, MinCondition, MaxCondition);
        }

        public static float RandomCondition() =>
            QuantizeCondition(UnityEngine.Random.Range(MinCondition, MaxCondition));

        // Independent price variance unrelated to physical condition — think
        // negotiation quirks, seller mood, market noise for this one listing.
        // Two items with identical Condition can still sell for different prices.
        public const float MinPriceFactor = 0.7f;
        public const float MaxPriceFactor = 1.25f;

        public const string PlayerOwnerId = "Player";

        // Which numbered copy this is within its edition (e.g. 1 for "1/5").
        // Meaningful only when Definition.EditionSize > 0 — left at 0 otherwise.
        public int EditionNumber = 0;

        // Empty = unowned / anonymous market seller. Set to PlayerOwnerId on
        // purchase; will hold an NPC Id once NpcProfileDatabase exists.
        public string OwnerId = "";


        // --- Dynamic data ---
        public float CurrentPrice;
        public float Condition;
        public float PriceFactor;


        // Free-form provenance text for this specific instance (e.g. "Dawna kolekcja
        // rodziny Li z prowincji Zhejiang"). Purely descriptive for now — not wired
        // into pricing until there's a concrete mechanic for it.
        public string History = "";

        // Acquisition record for the current owner. PurchasedOnWeek = -1 means the
        // item has no acquisition record (e.g. an anonymous market listing).
        // Items received for free (event rewards) keep PurchasePrice = 0.
        public float PurchasePrice = 0f;
        public int PurchasedOnWeek = -1;

        // Part of PurchasePrice that was paid for transport (0 if none). PurchasePrice
        // stays the full cost basis; this is only kept so the UI can break it down.
        public float TransportCost = 0f;

        // Part of PurchasePrice paid for restorations (0 if none) — like TransportCost, only
        // kept so the UI can break the cost basis down.
        public float RestorationCost = 0f;
        public bool HasPurchaseRecord => PurchasedOnWeek >= 0;

        public void RecordAcquisition(float price, int week)
        {
            PurchasePrice = Mathf.Max(0f, price);
            PurchasedOnWeek = week;
        }

        public void ClearAcquisition()
        {
            PurchasePrice = 0f;
            PurchasedOnWeek = -1;
            TransportCost = 0f;
            RestorationCost = 0f;
        }

        /// <summary>
        /// Adds what a restoration cost to the cost basis, so profit and ROI stay net of it.
        /// An item without an acquisition record gets one dated <paramref name="day"/>.
        /// </summary>
        public void AddRestorationCost(float cost, int week)
        {
            if (cost <= 0f) return;

            if (!HasPurchaseRecord)
                PurchasedOnWeek = week;

            PurchasePrice += cost;
            RestorationCost += cost;
        }

        // Price asked by the owner while the antique is listed on the market by them
        // (Market.ListForSale). 0 = not an owner listing — buyers pay the market-driven
        // CurrentPrice. CurrentPrice keeps meaning "market value" either way.
        public float AskingPrice = 0f;
        public bool IsListedForSale => AskingPrice > 0f;

        // What this owner listing did to its type's Supply/Demand when it went up, after the zero
        // floors (Supply +impulse, Demand -impulse or less), faded every week at the mean-reversion
        // rates like the rest of the type's deviation. CancelListing takes back exactly what is left,
        // so listing and withdrawing never move the market on their own. False for listings that went
        // up before this was tracked (older saves): those are withdrawn the old way.
        public bool HasListingPressure;
        public float ListingSupplyPressure;
        public float ListingDemandPressure;

        public void SetListingPressure(float supplyDelta, float demandDelta)
        {
            HasListingPressure = true;
            ListingSupplyPressure = supplyDelta;
            ListingDemandPressure = demandDelta;
        }

        /// <summary>One week of mean reversion acting on this listing's own push (rates as in ApplyMeanReversion).</summary>
        public void FadeListingPressure(float supplyRate, float demandRate)
        {
            if (!HasListingPressure) return;

            ListingSupplyPressure *= 1f - Mathf.Clamp01(supplyRate);
            ListingDemandPressure *= 1f - Mathf.Clamp01(demandRate);
        }

        public void ClearListingPressure()
        {
            HasListingPressure = false;
            ListingSupplyPressure = 0f;
            ListingDemandPressure = 0f;
        }

        /// <summary>What a buyer pays for this antique right now.</summary>
        public float SalePrice => IsListedForSale ? AskingPrice : CurrentPrice;

        public string ReservedForContractId = null;
        public bool IsReservedForContract => ReservedForContractId != null;

        // --- Logistics ---

        // How far this item travels to whoever buys it. Rolled for anonymous market
        // listings; owner-made listings (player/NPC) ship Domestic.
        public ShippingZone ShippingZone = ShippingZone.Domestic;

        // InTransit = owned (counts toward collection value, takes a warehouse slot),
        // but cannot be sold, listed or handed in for a contract until it arrives.
        // It CAN be reserved for a contract while still on the way.
        public AntiqueStatus Status = AntiqueStatus.Available;
        public int ArrivalWeek = -1;

        public bool IsInTransit => Status == AntiqueStatus.InTransit;
        public bool IsAvailable => Status == AntiqueStatus.Available;

        // At a conservator's workshop (RestorationManager). Like InTransit: owned and counted in
        // the collection, but it can't be sold, listed or handed in until the work is done.
        public bool IsInRestoration => Status == AntiqueStatus.InRestoration;
        public int RestorationEndWeek = -1;

        public void MarkInRestoration(int endWeek)
        {
            Status = AntiqueStatus.InRestoration;
            RestorationEndWeek = endWeek;
        }

        public void CompleteRestoration()
        {
            Status = AntiqueStatus.Available;
            RestorationEndWeek = -1;
        }

        public void MarkInTransit(int arrivalWeek)
        {
            Status = AntiqueStatus.InTransit;
            ArrivalWeek = arrivalWeek;
        }

        public void MarkArrived()
        {
            Status = AntiqueStatus.Available;
            ArrivalWeek = -1;
        }

        public void AppendHistory(string entry)
        {
            if (string.IsNullOrWhiteSpace(entry)) return;
            History = string.IsNullOrWhiteSpace(History) ? entry : $"{History}\n{entry}";
        }


        [NonSerialized]
        private AntiqueDefinition _definitionCache;

        public Antique(string definitionId, float condition, float priceFactor, string history = "", int editionNumber = 0, string ownerId = "")
        {
            ListingId = Core.IdFactory.NewId();
            DefinitionId = definitionId;
            Condition = Mathf.Clamp(condition, MinCondition, MaxCondition);
            PriceFactor = Mathf.Clamp(priceFactor, MinPriceFactor, MaxPriceFactor);
            History = history;
            EditionNumber = editionNumber;
            OwnerId = ownerId;

            var def = Definition;
            CurrentPrice = def != null ? Core.Money.RoundToShilling(def.BasePrice * Condition * PriceFactor) : 0f;

        }

        [JsonIgnore]
        public AntiqueDefinition Definition
        {
            get
            {
                if (_definitionCache == null)
                    _definitionCache = AntiqueDatabase.GetById(DefinitionId);
                return _definitionCache;
            }
        }

        public string Id => ListingId;
        public string Name => Definition != null ? Definition.DisplayName : "Unknown";
        public string Category => Definition != null ? Definition.Type.ToDisplayString() : "Unknown";
        public AntiqueType Type => Definition != null ? Definition.Type : AntiqueType.Other;
        public Century Century => Definition != null ? Definition.Century : Century.Unknown;
        public Country Country => Definition != null ? Definition.Country : Country.Other;
        public string Description => Definition != null ? Definition.Description : "";
        public int EditionSize => Definition != null ? Definition.EditionSize : 0;
        public bool IsLimitedEdition => EditionSize > 0;
        public string RarityLabel => IsLimitedEdition ? $"{EditionNumber}/{EditionSize}" : "";



        public float BasePrice => Definition != null ? Definition.BasePrice : 0f;

        public override string ToString()
        {
            string rarity = IsLimitedEdition ? $", Rarity: {RarityLabel}" : "";
            return $"{Name} [{Category}] — Price: {CurrentPrice:F2}, Condition: {Condition:F2}, PriceFactor: {PriceFactor:F2}{rarity}";
        }
    }
}