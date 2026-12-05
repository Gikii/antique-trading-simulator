using AntiqueTradingSimulator.Economy;
using AntiqueTradingSimulator.Logistics;
using AntiqueTradingSimulator.Market;
using AntiqueTradingSimulator.News;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static AntiqueTradingSimulator.Market.AntiqueEnums;

namespace AntiqueTradingSimulator.Events
{
    [Serializable]
    public class GrantAntiquesEffect : EventEffect
    {
        [Header("Quantity")]
        [Tooltip("Minimum number of antiques granted.")]
        public int MinCount = 1;
        [Tooltip("Maximum number of antiques granted.")]
        public int MaxCount = 1;

        [Header("Antique type")]
        [Tooltip("If true, each granted antique's type is picked at random. If false, only AntiqueType below is used.")]
        public bool RandomizeAntiqueType = true;
        public AntiqueType AntiqueType = AntiqueType.Other;

        [Header("Century")]
        [Tooltip("If true, each granted antique's century is picked at random. If false, only Century below is used.")]
        public bool RandomizeCentury = true;
        public Century Century = Century.Unknown;

        [Header("Country")]
        [Tooltip("If true, each granted antique's country is picked at random. If false, only Country below is used.")]
        public bool RandomizeCountry = true;
        public Country Country = Country.Other;

        [Header("Quality")]
        [Tooltip("If true, each granted antique's Condition is rolled randomly within its normal range. " +
                 "If false, every granted antique uses the fixed Quality value below.")]
        public bool RandomizeQuality = true;
        [Range(Antique.MinCondition, Antique.MaxCondition)]
        public float Quality = Antique.MaxCondition;

        [Header("Delivery")]
        [Tooltip("If true, granted antiques are shipped to the player for free (InTransit until they arrive). " +
                 "If false, they appear in the warehouse immediately.")]
        public bool DeliverViaTransport = true;
        public ShippingZone DeliveryZone = ShippingZone.International;
        public TransportOption DeliveryOption = TransportOption.Standard;

        /// <summary>The granted antiques are what the player is charged for.</summary>
        public override void ContributeToQuote(PlayerEventQuote quote)
        {
            if (quote == null) return;

            quote.AddGrant(ExpectedCount(), quote.FacetsOnly ? null : MatchingDefinitions(),
                           RandomizeQuality ? -1f : Quality);
        }

        public override void Apply(EventContext context)
        {
            var playerInventory = context.PlayerInventory;
            if (playerInventory == null)
            {
                Debug.LogWarning("GrantAntiquesEffect: no player inventory available — nothing granted.");
                return;
            }

            int min = Mathf.Max(0, Mathf.Min(MinCount, MaxCount));
            int max = Mathf.Max(min, MaxCount);
            int count = UnityEngine.Random.Range(min, max + 1);

            var transport = DeliverViaTransport ? context.Transport : null;

            int granted = 0;
            for (int i = 0; i < count; i++)
            {
                if (GrantOne(playerInventory, context.CurrentWeek, transport))
                    granted++;
            }

            Debug.Log($"GrantAntiquesEffect: granted {granted}/{count} antique(s) to the player.");
        }

        public override void Revert(EventContext context)
        {
        }

        /// <summary>Reports the attribute the grant is pinned to, so news names it.</summary>
        public override NewsEventData CreateNewsData()
        {
            TargetScope scope = !RandomizeAntiqueType ? TargetScope.AntiqueType
                              : !RandomizeCountry ? TargetScope.Country
                              : !RandomizeCentury ? TargetScope.Century
                              : TargetScope.Other;

            return new NewsEventData(scope, AntiqueType, Country, Century, true);
        }

        public override EventEffect Clone()
        {
            return new GrantAntiquesEffect
            {
                MinCount = MinCount,
                MaxCount = MaxCount,
                RandomizeAntiqueType = RandomizeAntiqueType,
                AntiqueType = AntiqueType,
                RandomizeCentury = RandomizeCentury,
                Century = Century,
                RandomizeCountry = RandomizeCountry,
                Country = Country,
                RandomizeQuality = RandomizeQuality,
                Quality = Quality,
                DeliverViaTransport = DeliverViaTransport,
                DeliveryZone = DeliveryZone,
                DeliveryOption = DeliveryOption
            };
        }

        private bool GrantOne(TraderInventory playerInventory, int currentWeek, TransportManager transport)
        {
            AntiqueDefinition definition = PickDefinition();
            if (definition == null) return false;

            float condition = RandomizeQuality
                ? UnityEngine.Random.Range(Antique.MinCondition, Antique.MaxCondition)
                : Mathf.Clamp(Quality, Antique.MinCondition, Antique.MaxCondition);

            float priceFactor = UnityEngine.Random.Range(Antique.MinPriceFactor, Antique.MaxPriceFactor);

            var antique = new Antique(definition.Id, condition, priceFactor, ownerId: Antique.PlayerOwnerId);
            antique.ShippingZone = DeliveryZone;

            // Free shipping; may overflow the warehouse on purpose (see TraderInventory.GrantHolding).
            TransportQuote quote = transport != null ? transport.Quote(antique, DeliveryOption, free: true) : null;
            if (!playerInventory.GrantHolding(antique, currentWeek, quote)) return false;

            if (quote != null)
                transport.Dispatch(antique, playerInventory, quote, "Player");
            return true;
        }

        /// <summary>
        /// The definitions this grant draws from: every antique, narrowed by each attribute whose
        /// Randomize flag is off.
        /// </summary>
        public List<AntiqueDefinition> MatchingDefinitions()
        {
            List<AntiqueDefinition> pool = AntiqueDatabase.GetAll();

            if (!RandomizeAntiqueType)
                pool = pool.Where(d => d.Type == AntiqueType).ToList();
            if (!RandomizeCentury)
                pool = pool.Where(d => d.Century == Century).ToList();
            if (!RandomizeCountry)
                pool = pool.Where(d => d.Country == Country).ToList();

            return pool;
        }

        /// <summary>Antiques this grant is expected to hand over, matching the roll in Apply.</summary>
        public float ExpectedCount()
        {
            int min = Mathf.Max(0, Mathf.Min(MinCount, MaxCount));
            int max = Mathf.Max(min, MaxCount);
            return (min + max) * 0.5f;
        }

        private AntiqueDefinition PickDefinition()
        {
            List<AntiqueDefinition> pool = MatchingDefinitions();

            if (pool.Count == 0)
            {
                Debug.LogWarning("GrantAntiquesEffect: no AntiqueDefinition matches the configured filters — skipping one item.");
                return null;
            }

            return pool[UnityEngine.Random.Range(0, pool.Count)];
        }
    }
}