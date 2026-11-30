namespace AntiqueTradingSimulator.Agents
{
    /// <summary>
    /// The decision constants the NPC logic and the telemetry mirrors share, so both judge a
    /// trade by one set of rules.
    /// </summary>
    public readonly struct TraderPolicy
    {
        /// <summary>Exclusive contracts must leave at least this share of the reward as profit.</summary>
        public readonly float ExclusiveMinProfitShare;

        /// <summary>Share of cash a trader may tie up in contract purchases at once.</summary>
        public readonly float ContractCashShareBase;

        /// <summary>How much of its cash RiskTolerance 1 adds to ContractCashShareBase.</summary>
        public readonly float ContractCashShareRiskSpan;

        /// <summary>How far RiskTolerance 1 lifts the price ceiling when buying to fill a contract.</summary>
        public readonly float ContractRiskPremium;

        /// <summary>A discretionary purchase may not take cash below the reserves times this.</summary>
        public readonly float ReserveSafetyMargin;

        /// <summary>Weeks of fixed costs a purchase must leave behind at RiskTolerance 1.</summary>
        public readonly float SolvencyRunwayMinWeeks;

        /// <summary>Weeks of fixed costs a purchase must leave behind at RiskTolerance 0.</summary>
        public readonly float SolvencyRunwayMaxWeeks;

        /// <summary>The return hurdle is multiplied by this while a contract is outstanding.</summary>
        public readonly float CommittedBargainPenalty;

        /// <summary>Share of the board's own supply estimate a trader will commit against.</summary>
        public readonly float CoverageConfidence;

        /// <summary>Share of projected trading income a trader will count towards a contract.</summary>
        public readonly float IncomeConfidence;

        /// <summary>Weeks of trading income averaged into the projection.</summary>
        public readonly int IncomeTrailWeeks;

        /// <summary>Share of CollectorDemand.MaxPriceRatio an NPC will ask, so its listings stay buyable.</summary>
        public readonly float AskCeilingShare;

        public TraderPolicy(float exclusiveMinProfitShare, float contractCashShareBase,
            float contractCashShareRiskSpan, float contractRiskPremium,
            float reserveSafetyMargin, float committedBargainPenalty,
            float solvencyRunwayMinWeeks, float solvencyRunwayMaxWeeks,
            float coverageConfidence, float incomeConfidence, int incomeTrailWeeks,
            float askCeilingShare)
        {
            ExclusiveMinProfitShare = exclusiveMinProfitShare;
            ContractCashShareBase = contractCashShareBase;
            ContractCashShareRiskSpan = contractCashShareRiskSpan;
            ContractRiskPremium = contractRiskPremium;
            ReserveSafetyMargin = reserveSafetyMargin;
            CommittedBargainPenalty = committedBargainPenalty;
            SolvencyRunwayMinWeeks = solvencyRunwayMinWeeks;
            SolvencyRunwayMaxWeeks = solvencyRunwayMaxWeeks;
            CoverageConfidence = coverageConfidence;
            IncomeConfidence = incomeConfidence;
            IncomeTrailWeeks = incomeTrailWeeks;
            AskCeilingShare = askCeilingShare;
        }

        /// <summary>
        /// The live rules. Get-only, so a -set: override cannot half-write the struct mid-run.
        /// </summary>
        public static TraderPolicy Default { get; } = new TraderPolicy(0.15f, 0.40f, 0.35f, 0.35f, 1.25f, 2f, 2f, 6f, 0.85f, 0.5f, 8, 0.9f);
    }
}
