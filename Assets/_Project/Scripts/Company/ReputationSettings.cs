using System;
using System.Collections.Generic;
using UnityEngine;

namespace AntiqueTradingSimulator.Company
{
    /// <summary>
    /// One step on the reputation ladder. Reputation tiers double as the
    /// company's title ("Local Shop", "Recognised Dealer", ...). Reputation gives access,
    /// it never changes prices. What a tier unlocks is listed by ReputationUnlocks: contract
    /// classes and upgrade levels automatically, then the hand-written Unlocks below.
    /// </summary>
    [Serializable]
    public class ReputationTier
    {
        public string Name;

        [Tooltip("Lowest reputation (points) of this tier.")]
        public float MinValue;

        [TextArea(2, 4)]
        public string Description;

        [Tooltip("Unlocks no game system enforces yet — shown as \"coming soon\". Don't list contract classes " +
                 "or upgrade levels here: those are added automatically from ContractManager and CompanyUpgradeSettings.")]
        public List<string> Unlocks = new List<string>();

        public ReputationTier() { }

        public ReputationTier(string name, float minValue, string description, params string[] unlocks)
        {
            Name = name;
            MinValue = minValue;
            Description = description;
            Unlocks = new List<string>(unlocks);
        }
    }

    /// <summary>
    /// Tunable numbers for company reputation (prestige, how well-known the firm is).
    /// If none is assigned to CompanyManager, an in-memory default is used.
    /// </summary>
    [CreateAssetMenu(fileName = "ReputationSettings", menuName = "AntiqueTradingSimulator/Company/Reputation Settings")]
    public class ReputationSettings : ScriptableObject
    {
        [Header("Starting values")]
        [Min(0)] public int StartingReputation = 100;

        [Header("Reputation tiers (ascending, first must start at 0)")]
        public List<ReputationTier> ReputationTiers = new List<ReputationTier>
        {
            new ReputationTier("Local Shop", 0,
                "A small antique shop inherited from your grandfather. Few collectors know your name yet."),
            new ReputationTier("Local Dealer", 200,
                "Local collectors know and visit your shop."),
            new ReputationTier("Known Dealer", 500,
                "Your name is known among dealers in the country."),
            new ReputationTier("Recognised Dealer", 1000,
                "A recognised dealer with a solid reputation in the antique world.",
                "Access to international auctions", "Higher chance for rare items"),
            new ReputationTier("Renowned Dealer", 1500,
                "Collectors across Europe seek your opinion and your stock."),
            new ReputationTier("Elite House", 2500,
                "One of the most respected antique houses in Europe.",
                "Invitations to private sales"),
        };

        [Header("Contracts")]
        public int ContractFulfilledReputation = 15;
        [Tooltip("Extra reputation per £ of contract reward (0.3 = +3 per £10).")]
        [Min(0f)] public float ReputationPerContractReward = 0.3f;
        public int ExclusiveContractBonusReputation = 10;
        [Tooltip("Reputation lost for a contract that runs out unfulfilled, before the part scaled by its reward.")]
        public int ContractFailedReputation = -15;
        [Tooltip("Extra reputation lost per £ of a failed contract's reward (0.3 = −3 per £10): failing a big " +
                 "contract hurts more, just as fulfilling it helps more.")]
        [Min(0f)] public float ReputationLostPerContractReward = 0.3f;

        /// <summary>Reputation a trader gains for fulfilling this contract (TraderRecord applies it; the UI shows it).</summary>
        public int ReputationGainFor(Contracts.Contract contract)
        {
            if (contract == null) return ContractFulfilledReputation;

            return ContractFulfilledReputation
                   + Mathf.RoundToInt(contract.TotalReward * ReputationPerContractReward)
                   + (contract.Type == Contracts.ContractType.Exclusive ? ExclusiveContractBonusReputation : 0);
        }

        /// <summary>Reputation change (negative) for failing this contract — scaled by its reward like the gain.</summary>
        public int ReputationLossFor(Contracts.Contract contract)
        {
            if (contract == null) return ContractFailedReputation;
            if (contract.Type == Contracts.ContractType.Open) return 0;

            return ContractFailedReputation - Mathf.RoundToInt(contract.TotalReward * ReputationLostPerContractReward);
        }

        [Header("Market sales")]
        [Tooltip("Reputation per £ of market sales, summed per week (0.6 = +3 per £5).")]
        [Min(0f)] public float ReputationPerSaleValue = 0.6f;

        [Header("History")]
        [Tooltip("How many reputation changes are kept for the history list.")]
        [Min(10)] public int MaxHistoryEntries = 200;
    }
}
