using System.Collections.Generic;
using AntiqueTradingSimulator.Company;
using AntiqueTradingSimulator.UI.Charts;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AntiqueTradingSimulator.UI
{
    /// <summary>
    /// Everything Company → Reputation shows: value card with trend and 30-week chart,
    /// tier ladder with current/next level and unlocks, and the list of recent changes.
    /// The referenced objects may live in different rows of the page — this component
    /// only fills them.
    /// </summary>
    public class ReputationColumnUI : MonoBehaviour
    {
        private const int TrendWeeks = 7;
        private const int ChartWeeks = 30;

        [Header("Value card")]
        [Tooltip("Optional. Picture of this measure, from UIIllustrations.")]
        [SerializeField] private Image illustration;
        [SerializeField] private TMP_Text valueText;
        [SerializeField] private TMP_Text changeText;
        [SerializeField] private UILineChart chart;
        [SerializeField] private TMP_Text chartStartText;

        [Header("Level")]
        [SerializeField] private TierBarUI tierBar;
        [Tooltip("Optional. Badge of the current level from UIIcons.")]
        [SerializeField] private Image tierIcon;
        [SerializeField] private TMP_Text currentTierText;
        [SerializeField] private TMP_Text currentDescriptionText;
        [SerializeField] private TMP_Text nextHeaderText;
        [SerializeField] private TMP_Text nextProgressText;
        [SerializeField] private TMP_Text nextUnlocksText;

        [Header("History")]
        [SerializeField] private ReputationChangeListUI changeList;

        private readonly List<float> _chartValues = new List<float>();
        private readonly List<ReputationChange> _changes = new List<ReputationChange>();

        public ReputationChangeListUI ChangeList => changeList;

        private bool _chartConfigured;

        // Lazy instead of Awake: the tab may refresh this column before its Awake has run.
        private void ConfigureChart()
        {
            if (_chartConfigured || chart == null) return;
            _chartConfigured = true;

            chart.LabelFormatter = UIFormat.Number;
        }

        public void Refresh(CompanyManager company, bool expanded)
        {
            if (company == null) return;
            ConfigureChart();

            var reputation = company.Reputation;
            float value = reputation.Reputation;

            RefreshValueCard(company, value);
            RefreshLevel(company, value);

            if (changeList != null)
            {
                _changes.Clear();
                var history = reputation.History;
                for (int i = history.Count - 1; i >= 0; i--)
                    _changes.Add(history[i]);
                changeList.Set(_changes, expanded);
            }
        }

        // ------------------------------------------------------------------ value card

        private void RefreshValueCard(CompanyManager company, float value)
        {
            var illustrations = UIIllustrations.Load();
            if (illustrations != null) UIIllustrations.Show(illustration, illustrations.Reputation);

            if (valueText != null) valueText.text = UIFormat.Number(value);

            float change = company.Change(ScoreCriterion.Reputation, TrendWeeks);
            if (changeText != null)
                changeText.text = UIFormat.ColorBySign($"{UIFormat.TrendArrow(change)} {UIFormat.SignedNumber(change)}", change) +
                                  " " + UIFormat.Colorize($"({UIFormat.Weeks(TrendWeeks)})", UIFormat.MutedColor);

            if (chart == null) return;

            // Daily snapshots of the last 30 days, with today's live value as the last point.
            _chartValues.Clear();
            int thisWeek = company.CurrentWeek;
            foreach (var snapshot in company.History)
                if (snapshot.Week > thisWeek - ChartWeeks && snapshot.Week < thisWeek)
                    _chartValues.Add(snapshot.Reputation);
            _chartValues.Add(value);

            chart.SetValues(_chartValues);
            if (chartStartText != null)
                chartStartText.text = _chartValues.Count > 1 ? $"-{_chartValues.Count - 1}d" : "";
        }

        // ------------------------------------------------------------------ level

        private void RefreshLevel(CompanyManager company, float value)
        {
            var reputation = company.Reputation;
            var tiers = reputation.Tiers;
            int currentIndex = reputation.TierIndex;
            if (tierBar != null)
                tierBar.Set(tiers, value, i => RangeLabel(tiers, i), _ => UIFormat.AccentColor);

            var current = reputation.CurrentTier;
            var next = reputation.NextTier;

            if (currentTierText != null) currentTierText.text = current?.Name ?? "";
            var icons = UIIcons.Load();
            if (icons != null) UIIcons.Show(tierIcon, icons.ForTier(currentIndex, tiers.Count));
            if (currentDescriptionText != null) currentDescriptionText.text = current?.Description ?? "";

            if (next == null)
            {
                SetText(nextHeaderText, "Highest level reached");
                SetText(nextProgressText, $"Reputation: {UIFormat.Number(value)}");
                SetText(nextUnlocksText, current != null ? Bullets(company.UnlocksFor(currentIndex), UIFormat.PositiveColor) : "");
            }
            else
            {
                SetText(nextHeaderText, $"Next level: {UIFormat.Colorize(next.Name, UIFormat.AccentColor)}");
                SetText(nextProgressText,
                    $"Reputation: {UIFormat.Number(value)} / {UIFormat.Number(next.MinValue)}  " +
                    UIFormat.Colorize($"({UIFormat.Number(next.MinValue - value)} to go)", UIFormat.MutedColor));
                SetText(nextUnlocksText, Bullets(company.UnlocksFor(currentIndex + 1), Color.white));
            }
        }

        // Unlocks backed by a game system in the given colour; the rest muted, marked "coming soon".
        private static string Bullets(List<ReputationUnlock> items, Color color)
        {
            if (items == null || items.Count == 0) return "";

            var lines = new List<string>(items.Count);
            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.Text)) continue;

                string text = item.Active
                    ? UIFormat.Colorize(item.Text, color)
                    : UIFormat.Colorize($"{item.Text} <size=80%>(coming soon)</size>", UIFormat.MutedColor);
                lines.Add(UIFormat.Colorize("• ", UIFormat.AccentColor) + text);
            }
            return string.Join("\n", lines);
        }

        private static string RangeLabel(IReadOnlyList<ReputationTier> tiers, int i)
        {
            float min = tiers[i].MinValue;
            if (i == tiers.Count - 1)
                return $"{UIFormat.Number(min)}+";

            float nextMin = tiers[i + 1].MinValue;
            return $"{UIFormat.Number(min)} - {UIFormat.Number(nextMin - 1)}";
        }

        // ------------------------------------------------------------------ helpers

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null) text.text = value;
        }
    }
}
