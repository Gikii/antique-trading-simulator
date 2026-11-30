using System;
using AntiqueTradingSimulator.Contracts;
using AntiqueTradingSimulator.Logistics;
using UnityEngine;

namespace AntiqueTradingSimulator.Diagnostics
{
    /// <summary>
    /// Contract-side measurements shared by the dimension, progress and eligibility passes.
    /// Mirrors what ContractManager and NPCTrader do.
    /// </summary>
    public static class ContractMath
    {
        /// <summary>The agents' own decision constants, so both sides judge a contract by their rules.</summary>
        private static Agents.TraderPolicy Policy => Agents.TraderPolicy.Default;

        public static float ContractCashShareBase => Policy.ContractCashShareBase;

        public static float ContractCashShareRiskSpan => Policy.ContractCashShareRiskSpan;

        public static float ContractRiskPremium => Policy.ContractRiskPremium;

        public static float CoverageConfidence => Policy.CoverageConfidence;

        public static float IncomeConfidence => Policy.IncomeConfidence;

        /// <summary>NPCTrader.ContractSlotsAllowed, mirrored. Slots one trader may spend on a contract a week.</summary>
        public static int ContractSlotsAllowed(Agents.NPCTrader npc, Agents.NpcBehaviorProfile profile, int ticksPerPeriod)
        {
            if (profile == null) return 1;

            float scale = npc != null ? Mathf.Max(0f, npc.ActivityScale) : 1f;
            int ticks = Mathf.Max(1, ticksPerPeriod);
            int full = Mathf.Clamp(Mathf.RoundToInt(profile.ActionsPerPeriod * scale), 1, ticks);

            return Mathf.Max(1, Mathf.CeilToInt(full * profile.ContractSlotShare));
        }

        /// <summary>NPCTrader.TargetWeeklyReturn, mirrored. The bar a contract must clear.</summary>
        public static float TargetWeeklyReturn(Agents.NpcBehaviorProfile profile)
        {
            if (profile == null || profile.NeverSells) return 0f;

            int holdWeeks = profile.PatientSellAfterWeeks > 0
                ? profile.PatientSellAfterWeeks
                : Mathf.Max(1, profile.MinHoldingWeeksBeforeSell);

            return Mathf.Max(0f, profile.ProfitTargetMultiplier - 1f) / holdWeeks;
        }

        /// <summary>NPCTrader.PlannedCost, mirrored. Unmatched units cost what a unit costs today.</summary>
        public static float PlannedCost(TelemetryRecorder host, Contract contract,
            System.Collections.Generic.List<float> offers, int needed)
        {
            float cost = 0f;
            int take = Mathf.Min(needed, offers.Count);
            for (int i = 0; i < take; i++) cost += offers[i];

            int unmatched = Mathf.Max(0, needed - take);
            if (unmatched <= 0) return cost;

            float unitCost;
            if (take > 0) unitCost = cost / take;
            else
            {
                var market = host != null ? host.Market : null;
                float estimate = market != null ? contract.Requirement.ExpectedUnitCost(market) : 0f;
                unitCost = estimate > 0f ? estimate : contract.RewardPerUnit;
            }

            return cost + unmatched * unitCost;
        }

        /// <summary>NPCTrader.RecentWeeklyIncome, mirrored. Reads the trail off a captured NPC state.</summary>
        public static float RecentWeeklyIncome(Agents.NPCTraderState state)
        {
            var trail = state != null ? state.IncomeTrail : null;
            if (trail == null || trail.Count == 0) return 0f;

            float sum = 0f;
            for (int i = 0; i < trail.Count; i++) sum += trail[i];

            return Mathf.Max(0f, sum / trail.Count);
        }

        /// <summary>NPCTrader.ExpectedCoverage, mirrored. Falls back to the board when no manager is set.</summary>
        public static float ExpectedCoverage(TelemetryRecorder host, Contract contract, int week, int foundNow)
        {
            var board = host != null ? host.Board : null;
            if (board == null) return foundNow;

            return Mathf.Max(foundNow, board.SupportableSupply(contract, week) * CoverageConfidence);
        }

        /// <summary>NPCTrader.FundingCapacity, mirrored. Income is the trader's recent weekly trading income.</summary>
        public static float FundingCapacity(float cash, float contractReserve, float recentWeeklyIncome,
            int weeksLeft, Agents.NpcBehaviorProfile profile)
        {
            float inHand = cash * ContractCashShareFor(profile) - contractReserve;
            return inHand + recentWeeklyIncome * Mathf.Max(1, weeksLeft) * IncomeConfidence;
        }

        /// <summary>NPCTrader.ContractCashShareFor, mirrored.</summary>
        public static float ContractCashShareFor(Agents.NpcBehaviorProfile profile)
        {
            if (profile == null) return ContractCashShareBase;
            return Mathf.Clamp01(ContractCashShareBase
                + ContractCashShareRiskSpan * Mathf.Clamp01(profile.RiskTolerance));
        }

        /// <summary>NPCTrader.SeasonalOutlook, mirrored.</summary>
        public static float SeasonalOutlook(TelemetryRecorder host, string definitionId,
            Agents.NpcBehaviorProfile profile)
        {
            if (profile == null || profile.SeasonalForesight <= 0f
                || profile.SeasonalHorizonWeeks <= 0 || host == null || host.Economy == null) return 0f;

            float ratio = host.Economy.SeasonalPriceOutlook(definitionId, profile.SeasonalHorizonWeeks);
            return profile.SeasonalForesight * (ratio - 1f);
        }

        /// <summary>NPCTrader.FairValue, mirrored.</summary>
        public static float FairValue(TelemetryRecorder host, Market.Antique listing,
            Agents.NpcBehaviorProfile profile)
        {
            if (listing == null || profile == null) return 0f;

            var market = host != null ? host.Market : null;
            var typeState = market != null ? market.GetTypeState(listing.DefinitionId) : null;
            float baseValue = Economy.PriceEngine.CalculateReferencePrice(listing.BasePrice, typeState)
                              * listing.Condition;

            return baseValue
                   * (1f + profile.ConditionPremium * Mathf.Max(0f, listing.Condition - 0.5f))
                   * (1f + SeasonalOutlook(host, listing.DefinitionId, profile));
        }

        /// <summary>
        /// NPCTrader.IsAcceptableContractPrice, mirrored: the ordinary ceiling widened by
        /// RiskTolerance. Without this the eligibility pass was profile-blind on price and reported
        /// identical supply for every profile.
        /// </summary>
        public static bool IsAcceptableContractPrice(TelemetryRecorder host, Market.Antique listing,
            Agents.NpcBehaviorProfile profile)
        {
            if (listing == null || profile == null) return false;

            return listing.SalePrice <= FairValue(host, listing, profile)
                * (1f + Mathf.Clamp01(profile.RiskTolerance) * ContractRiskPremium);
        }
        /// <summary>What a qualifying listing looks like to a buyer right now.</summary>
        public struct Supply
        {
            public int Qualifying;
            public int Reachable;
            public float CheapestPrice;
            public float CheapestTotal;

            public bool HasCheapest => !float.IsNaN(CheapestTotal);
        }

        public static Func<ShippingZone, int> ExpressWeeks(TelemetryRecorder host)
        {
            var settings = host.Transport != null ? host.Transport.Settings : null;
            if (settings == null) return _ => 1;
            return zone => settings.GetBaseDurationWeeks(zone, TransportOption.Express);
        }

        public static float ExpectedSupply(TelemetryRecorder host, ContractRequirement requirement, int deadlineWeek)
        {
            var market = host.Market;
            if (requirement == null || market == null || host.Economy == null) return 0f;

            return ContractFeasibility.ExpectedSupply(requirement, market, host.Clock.CurrentWeek, deadlineWeek,
                host.Economy.ExpectedNewListingsPerWeek, ExpressWeeks(host));
        }

        /// <summary>
        /// Listings that satisfy the requirement now, how many of them could still arrive before
        /// latestArrival by Express, and the cheapest of those with shipping.
        /// </summary>
        public static Supply Measure(TelemetryRecorder host, ContractRequirement requirement, int latestArrival)
        {
            var supply = new Supply { CheapestPrice = float.NaN, CheapestTotal = float.NaN };

            var market = host.Market;
            if (requirement == null || market == null) return supply;

            int week = host.Clock.CurrentWeek;
            var express = ExpressWeeks(host);
            var settings = host.Transport != null ? host.Transport.Settings : null;
            var listings = market.Listings;

            for (int i = 0; i < listings.Count; i++)
            {
                var listing = listings[i];
                if (listing == null || !requirement.IsSatisfiedBy(listing)) continue;

                supply.Qualifying++;
                if (week + express(listing.ShippingZone) > latestArrival) continue;

                supply.Reachable++;

                float shipping = settings != null
                    ? settings.GetCost(listing.SalePrice, listing.ShippingZone, TransportOption.Express)
                    : 0f;
                float total = listing.SalePrice + shipping;

                if (float.IsNaN(supply.CheapestTotal) || total < supply.CheapestTotal)
                {
                    supply.CheapestTotal = total;
                    supply.CheapestPrice = listing.SalePrice;
                }
            }

            return supply;
        }

        /// <summary>Deadline week less one: nothing arriving later can be handed in.</summary>
        public static int LatestUsefulArrivalWeek(Contract contract) => contract.DeadlineWeek - 1;

        /// <summary>Reserved for this contract and still matching, in transit included.</summary>
        public static int ReservedMatching(Economy.TraderInventory inventory, Contract contract)
        {
            if (inventory == null || contract == null) return 0;

            int count = 0;
            foreach (var pair in inventory.Holdings)
            {
                var holding = pair.Value;
                if (holding == null || holding.ReservedForContractId != contract.ContractId) continue;
                if (!contract.Requirement.IsSatisfiedBy(holding)) continue;
                count++;
            }
            return count;
        }

        /// <summary>Reserved, arrived and still matching: deliverable right now.</summary>
        public static int ReadyCount(Economy.TraderInventory inventory, Contract contract)
        {
            if (inventory == null || contract == null) return 0;

            int count = 0;
            foreach (var pair in inventory.Holdings)
            {
                var holding = pair.Value;
                if (holding == null || holding.ReservedForContractId != contract.ContractId) continue;
                if (!holding.IsAvailable) continue;
                if (!contract.Requirement.IsSatisfiedBy(holding)) continue;
                count++;
            }
            return count;
        }

        public static int ReservedInTransit(Economy.TraderInventory inventory, Contract contract)
        {
            if (inventory == null || contract == null) return 0;

            int count = 0;
            foreach (var pair in inventory.Holdings)
            {
                var holding = pair.Value;
                if (holding == null || holding.ReservedForContractId != contract.ContractId) continue;
                if (holding.IsInTransit) count++;
            }
            return count;
        }

        /// <summary>Normal, Pressing or Critical — the same slack test NPCTrader uses.</summary>
        public static string Urgency(Contract contract, int week, int missing, int worstTransitAhead, int panicWeeks)
        {
            if (missing <= 0) return "Normal";

            int slack = LatestUsefulArrivalWeek(contract) - week - Mathf.Max(1, worstTransitAhead);
            if (slack <= 0) return "Critical";
            return slack <= panicWeeks ? "Pressing" : "Normal";
        }

        /// <summary>How many other traders hold a live commitment to this contract.</summary>
        public static int CommittedCount(TelemetryRecorder host, string contractId, string excludeTraderId)
        {
            if (host.Economy == null) return 0;

            int count = 0;
            foreach (var pair in host.Economy.InventoriesByOwnerId)
            {
                if (pair.Key == excludeTraderId) continue;
                if (pair.Value != null && pair.Value.IsCommittedToContract(contractId)) count++;
            }
            return count;
        }
    }
}
