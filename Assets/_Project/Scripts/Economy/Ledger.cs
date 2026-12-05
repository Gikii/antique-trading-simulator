using Newtonsoft.Json;
using System;
using System.Collections.Generic;

namespace AntiqueTradingSimulator.Economy
{
    /// <summary>
    /// What a cash movement was for. The sign of LedgerEntry.Amount says whether it was
    /// income or an expense; the category says why. Kept fine-grained so the Finances
    /// screen can group them however it likes.
    /// </summary>
    public enum LedgerCategory
    {
        Sale,         // own listing sold to a buyer or a collector (gross price)
        DistressSale, // antique sold to the market at the instant price, after the spread
        Contract,     // contract reward
        Auction,      // proceeds of selling at auction (winning a lot is a Purchase + Commission)
        Purchase,     // antique bought on the market (price only)
        Transport,    // shipping paid together with a purchase
        Warehouse,    // daily warehouse upkeep
        Commission,   // market fee kept from an own listing
        Upgrade,      // one-off price of a company upgrade
        Upkeep,       // daily upkeep of company upgrades (staff, experts, ...)
        Penalty,      // failed contract penalty
        Restoration,  // conservator's fee for restoring an antique
        Rumour,       // paid to plant a fake rumour
        Other,
        PlayerEvent   // arranging a Player event; appended because saves store the number
    }

    public static class LedgerCategoryExtensions
    {
        /// <summary>Counts toward market trading volume (used for market share).</summary>
        public static bool IsTrade(this LedgerCategory category) =>
            category == LedgerCategory.Sale ||
            category == LedgerCategory.DistressSale ||
            category == LedgerCategory.Purchase ||
            category == LedgerCategory.Auction;

        public static string DisplayName(this LedgerCategory category) => category switch
        {
            LedgerCategory.Sale => "Sales (Market)",
            LedgerCategory.DistressSale => "Sales (to the market)",
            LedgerCategory.Contract => "Contracts",
            LedgerCategory.Auction => "Auctions",
            LedgerCategory.Purchase => "Purchases (Market)",
            LedgerCategory.Transport => "Transport",
            LedgerCategory.Warehouse => "Warehouse Maintenance",
            LedgerCategory.Commission => "Market Commissions",
            LedgerCategory.Upgrade => "Upgrades",
            LedgerCategory.Upkeep => "Company Upkeep",
            LedgerCategory.Penalty => "Penalties",
            LedgerCategory.Restoration => "Restoration",
            LedgerCategory.Rumour => "Rumours",
            LedgerCategory.PlayerEvent => "Arranged Events",
            _ => "Other"
        };
    }

    /// <summary>One cash movement. Amount is signed: positive = income, negative = expense.</summary>
    public readonly struct LedgerEntry
    {
        public readonly int Week;
        public readonly LedgerCategory Category;
        public readonly float Amount;
        public readonly string Description;

        [JsonConstructor]
        public LedgerEntry(int week, LedgerCategory category, float amount, string description)
        {
            Week = week;
            Category = category;
            Amount = amount;
            Description = description ?? "";
        }

        [JsonIgnore]
        public bool IsIncome => Amount > 0f;

        [JsonIgnore]
        public bool IsExpense => Amount < 0f;
    }

    /// <summary>
    /// Chronological record of every cash movement of one TraderInventory (player and NPCs
    /// alike). TraderInventory writes to it; the Finances screen and market share read it.
    /// Entries are never removed — a 90-day campaign stays small.
    /// </summary>
    public class Ledger
    {
        private readonly List<LedgerEntry> _entries = new List<LedgerEntry>();

        /// <summary>Oldest first.</summary>
        public IReadOnlyList<LedgerEntry> Entries => _entries;

        public event Action<LedgerEntry> OnEntryAdded;

        public void Add(LedgerEntry entry)
        {
            if (Math.Abs(entry.Amount) < 0.005f) return;

            _entries.Add(entry);
            OnEntryAdded?.Invoke(entry);
        }

        /// <summary>Entries from fromDay to toDay inclusive.</summary>
        public IEnumerable<LedgerEntry> Between(int fromWeek, int toWeek)
        {
            foreach (var entry in _entries)
                if (entry.Week >= fromWeek && entry.Week <= toWeek)
                    yield return entry;
        }

        /// <summary>Newest first, at most count entries.</summary>
        public List<LedgerEntry> Latest(int count)
        {
            var result = new List<LedgerEntry>(Math.Max(0, count));
            for (int i = _entries.Count - 1; i >= 0 && result.Count < count; i--)
                result.Add(_entries[i]);
            return result;
        }

        public float Income(int fromWeek, int toWeek)
        {
            float sum = 0f;
            foreach (var entry in Between(fromWeek, toWeek))
                if (entry.IsIncome) sum += entry.Amount;
            return sum;
        }

        /// <summary>Total expenses as a positive number.</summary>
        public float Expenses(int fromWeek, int toWeek)
        {
            float sum = 0f;
            foreach (var entry in Between(fromWeek, toWeek))
                if (entry.IsExpense) sum -= entry.Amount;
            return sum;
        }

        /// <summary>Signed sum of one category.</summary>
        public float Sum(LedgerCategory category, int fromWeek, int toWeek)
        {
            float sum = 0f;
            foreach (var entry in Between(fromWeek, toWeek))
                if (entry.Category == category) sum += entry.Amount;
            return sum;
        }

        /// <summary>Absolute value of all sales and purchases — this trader's market volume.</summary>
        public float TradeVolume(int fromWeek, int toWeek)
        {
            float sum = 0f;
            foreach (var entry in Between(fromWeek, toWeek))
                if (entry.Category.IsTrade()) sum += Math.Abs(entry.Amount);
            return sum;
        }

        // ---------------------------------------------------------------- save / load

        public LedgerState CaptureState() => new LedgerState { Entries = new List<LedgerEntry>(_entries) };
        public void RestoreState(LedgerState state)
        {
            _entries.Clear();
            if (state?.Entries == null) return;

            _entries.AddRange(state.Entries);
        }

    }
}
