using System.Collections.Generic;
using AntiqueTradingSimulator.Dependency;
using AntiqueTradingSimulator.Market;
using UnityEngine;

namespace AntiqueTradingSimulator.Events
{
    /// <summary>
    /// The price of one Player event and the parts it is built from. The event's effects fill it in
    /// through <see cref="EventEffect.ContributeToQuote"/>, then PlayerEventPricing works out Cost.
    /// </summary>
    public class PlayerEventQuote
    {
        public EventDefinition Definition;

        /// <summary>The event raises supply for good, so it pays the sponsor rate.</summary>
        public bool IsPatronage;

        /// <summary>Antiques the event is expected to hand over: each grant's Min and Max averaged.</summary>
        public float ExpectedPieces;

        /// <summary>Reference price of an average piece handed over, or of the event's scope.</summary>
        public float AveragePiecePrice;

        /// <summary>What those pieces are likely to fetch once condition and price factor are rolled.</summary>
        public float GoodsValue;

        /// <summary>Player events already scheduled or running on the same attribute value.</summary>
        public int RepeatCount;

        /// <summary>The price, rounded to a shilling.</summary>
        public float Cost;

        /// <summary>Why the event cannot be created, or null.</summary>
        public string Blocker;

        public bool CanCreate => Blocker == null;

        /// <summary>The attribute values the event moves; the repeat count is counted on these.</summary>
        public readonly List<MarketFacet> TargetFacets = new List<MarketFacet>();

        /// <summary>Set before the effects contribute, so each pool is priced at market prices.</summary>
        internal Market.Market Market;

        /// <summary>Set when only TargetFacets is wanted, so grant pools are left unpriced.</summary>
        internal bool FacetsOnly;

        /// <summary>Pool average price x expected pieces, summed over the grants: what the rate buys.</summary>
        internal float ChargeableValue { get; private set; }

        /// <summary>The same, discounted for the condition the antiques arrive in.</summary>
        internal float GoodsSum { get; private set; }

        /// <summary>An effect that raises supply for good puts the whole event on the sponsor rate.</summary>
        public void MarkPatronage() => IsPatronage = true;

        /// <summary>Records an attribute value this event moves.</summary>
        public void AddTargetFacet(MarketFacet facet)
        {
            if (!TargetFacets.Contains(facet)) TargetFacets.Add(facet);
        }

        /// <summary>
        /// Adds one grant: the antiques it hands over, the definitions it draws from, and the condition
        /// they arrive in (negative rolls it). Each grant is priced against its own pool.
        /// </summary>
        public void AddGrant(float expectedCount, List<AntiqueDefinition> pool, float fixedQuality)
        {
            expectedCount = Mathf.Max(0f, expectedCount);
            ExpectedPieces += expectedCount;
            if (pool == null || pool.Count == 0) return;

            float sum = 0f;
            int counted = 0;

            foreach (var definition in pool)
            {
                if (definition == null) continue;
                sum += ReferencePrice(definition);
                counted++;
            }

            if (counted == 0) return;

            float average = sum / counted;
            float condition = fixedQuality >= 0f
                ? Mathf.Clamp(fixedQuality, Antique.MinCondition, Antique.MaxCondition)
                : (Antique.MinCondition + Antique.MaxCondition) * 0.5f;
            float priceFactor = (Antique.MinPriceFactor + Antique.MaxPriceFactor) * 0.5f;

            ChargeableValue += average * expectedCount;
            GoodsSum += average * expectedCount * condition * priceFactor;
        }

        /// <summary>Average reference price of a set of definitions, used for the event's scope.</summary>
        internal float AveragePriceOf(IReadOnlyList<string> definitionIds)
        {
            if (definitionIds == null || definitionIds.Count == 0) return 0f;

            float sum = 0f;
            int count = 0;

            foreach (string id in definitionIds)
            {
                if (!AntiqueDatabase.TryGetById(id, out AntiqueDefinition definition)) continue;
                sum += ReferencePrice(definition);
                count++;
            }

            return count > 0 ? sum / count : 0f;
        }

        /// <summary>Price at current demand and supply, or the base price when there is no market.</summary>
        private float ReferencePrice(AntiqueDefinition definition)
        {
            var typeState = Market != null ? Market.GetTypeState(definition.Id) : null;
            return typeState != null
                ? Economy.PriceEngine.CalculateReferencePrice(definition.BasePrice, typeState)
                : definition.BasePrice;
        }
    }
}
