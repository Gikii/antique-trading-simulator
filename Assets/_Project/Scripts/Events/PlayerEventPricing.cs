using System.Collections.Generic;
using AntiqueTradingSimulator.Dependency;
using AntiqueTradingSimulator.Economy;
using UnityEngine;

namespace AntiqueTradingSimulator.Events
{
    /// <summary>
    /// Prices Player events: rate x the value of the antiques granted, discounted for FailureChance,
    /// raised for repeats and CostMultiplier, floored at one average piece of the event's scope.
    /// </summary>
    public static class PlayerEventPricing
    {
        /// <summary>
        /// Prices one event. The market sets pool prices, the purse is checked for the blocker (null
        /// skips the check), and repeatCount is how many Player events already move the same value.
        /// </summary>
        public static PlayerEventQuote Quote(EventDefinition definition, Market.Market market,
                                             TraderInventory purse, int repeatCount,
                                             PlayerEventSettings settings = null)
        {
            var s = settings != null ? settings : PlayerEventSettings.Active;
            var quote = new PlayerEventQuote
            {
                Definition = definition,
                Market = market,
                RepeatCount = Mathf.Max(0, repeatCount)
            };

            if (definition == null)
            {
                quote.Blocker = "No event selected.";
                return quote;
            }

            if (definition.EventType != EventType.Player)
            {
                quote.Blocker = "Only Player events can be created.";
                return quote;
            }

            foreach (var effect in definition.Effects)
                effect?.ContributeToQuote(quote);

            // Grants set the price; an event that hands over nothing is priced off its scope by the floor.
            quote.AveragePiecePrice = quote.ChargeableValue > 0f && quote.ExpectedPieces > 0f
                ? quote.ChargeableValue / quote.ExpectedPieces
                : ScopeAveragePrice(quote);

            quote.GoodsValue = Core.Money.RoundToShilling(quote.GoodsSum);

            float cost = s.RateFor(quote.IsPatronage) * quote.ChargeableValue;
            cost *= 1f - Mathf.Clamp01(definition.FailureChance);
            cost *= 1f + Mathf.Max(0f, s.RepeatSurcharge) * quote.RepeatCount;
            cost *= Mathf.Max(0f, definition.CostMultiplier);

            cost = Mathf.Max(cost, Mathf.Max(s.MinFee, quote.AveragePiecePrice));
            quote.Cost = Core.Money.RoundToShilling(cost);

            if (purse != null && !Core.Money.Covers(purse.Cash, quote.Cost))
                quote.Blocker = "Not enough cash.";

            return quote;
        }

        /// <summary>The attribute values a Player event moves, without pricing its grant pools.</summary>
        public static List<MarketFacet> TargetFacets(EventDefinition definition)
        {
            var quote = new PlayerEventQuote { Definition = definition, FacetsOnly = true };
            if (definition == null) return quote.TargetFacets;

            foreach (var effect in definition.Effects)
                effect?.ContributeToQuote(quote);

            return quote.TargetFacets;
        }

        /// <summary>Average reference price across the values the event moves.</summary>
        private static float ScopeAveragePrice(PlayerEventQuote quote)
        {
            float sum = 0f;
            int count = 0;

            foreach (var facet in quote.TargetFacets)
            {
                float average = quote.AveragePriceOf(MarketFacets.ResolveDefinitionIds(facet));
                if (average <= 0f) continue;
                sum += average;
                count++;
            }

            return count > 0 ? sum / count : 0f;
        }
    }
}
