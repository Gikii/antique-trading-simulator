using AntiqueTradingSimulator.Core;
using AntiqueTradingSimulator.Dependency;
using AntiqueTradingSimulator.Events;
using AntiqueTradingSimulator.Market;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AntiqueTradingSimulator.Events.EventEffect;
using static AntiqueTradingSimulator.Market.AntiqueEnums;

namespace AntiqueTradingSimulator.UI
{
    /// <summary>
    /// "Create Event" modal: pick an event template, see its details, choose in how many days
    /// it starts and schedule it through EventManager (news are then generated as for any other event).
    /// The hierarchy is built by Tools > UI > News & Events > Build Create Event Modal.
    /// Children are found by name.
    /// </summary>
    public class CreateEventModalUI : MonoBehaviour
    {
        [Header("Game systems (auto-found if empty)")]
        [SerializeField] private TimeManager timeManager;
        [SerializeField] private EventManager eventManager;

        [Header("Colors")]
        [SerializeField] private Color itemNormal = new Color32(0x40, 0x40, 0x40, 0xFF);
        [SerializeField] private Color itemSelected = new Color32(0x6B, 0x5E, 0x40, 0xFF);
        [SerializeField] private Color hintColor = new Color32(0x9E, 0x9E, 0x9E, 0xFF);
        [SerializeField] private Color errorColor = new Color32(0xD1, 0x4C, 0x4C, 0xFF);

        [Header("Options")]
        [Tooltip("Pause the game clock while the modal is open.")]
        [SerializeField] private bool pauseTimeWhileOpen = true;

        [Tooltip("How many templates fit in the list without scrolling. One target normally has two.")]
        [SerializeField] private int maxVisibleTemplates = 6;

        [Header("Target picker layout")]
        [Tooltip("Height of the Type / Country / Century row.")]
        [SerializeField, Min(12f)] private float scopeRowHeight = 28f;

        [Tooltip("Gap between the scope buttons.")]
        [SerializeField, Min(0f)] private float scopeRowSpacing = 4f;

        [Tooltip("Height of the value dropdown.")]
        [SerializeField, Min(12f)] private float dropdownHeight = 26f;

        /// <summary>Raised after an event was scheduled: definition, trigger day.</summary>
        public event Action<EventDefinition, int> EventCreated;

        private const string NoValue = "—";

        // References
        private Transform templateList;
        private GameObject itemTemplate;
        private TMP_Text selectedNameText;
        private TMP_Text selectedDescriptionText;
        private TMP_Text categoryValue, regionValue, periodValue, durationValue, newsValue, costValue;
        private TMP_Text leadText, dateText, hintText;
        private Button closeButton, cancelButton, createButton, decreaseButton, increaseButton;
        private Button scopeTypeButton, scopeCountryButton, scopeCenturyButton;
        private TMP_Dropdown valueDropdown;

        // State
        private readonly List<(EventDefinition definition, GameObject item)> items =
            new List<(EventDefinition, GameObject)>();

        /// <summary>Which attribute the player is picking a value of.</summary>
        private TargetScope targetScope = TargetScope.AntiqueType;

        /// <summary>The values in the dropdown, in its own order.</summary>
        private readonly List<MarketFacet> values = new List<MarketFacet>();

        private EventDefinition selected;
        private PlayerEventQuote quote;
        private int leadWeeks;
        private bool initialized;
        private bool pausedByModal;

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------

        public void Open()
        {
            EnsureInitialized();

            gameObject.SetActive(true);
            transform.SetAsLastSibling(); // draw above everything else

            if (pauseTimeWhileOpen && timeManager != null && timeManager.IsRunning)
            {
                timeManager.Pause();
                pausedByModal = true;
            }

            PopulateValues();
            ShowTemplatesForValue();
        }

        public void Close() => gameObject.SetActive(false);

        // ------------------------------------------------------------------
        // Unity
        // ------------------------------------------------------------------

        private void OnDisable()
        {
            // Resume even if something else hides the modal.
            if (pausedByModal && timeManager != null)
                timeManager.Resume();

            pausedByModal = false;
        }

        // ------------------------------------------------------------------
        // Setup
        // ------------------------------------------------------------------

        private void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;

            if (timeManager == null) timeManager = FindAnyObjectByType<TimeManager>();
            if (eventManager == null) eventManager = FindAnyObjectByType<EventManager>();

            const string details = "Window/Body/DetailsColumn/";

            closeButton = FindComponent<Button>("Window/Header/CloseButton");
            cancelButton = FindComponent<Button>("Window/Footer/CancelButton");
            createButton = FindComponent<Button>("Window/Footer/CreateButton");

            templateList = transform.Find("Window/Body/TemplatesColumn/TemplateList");
            if (templateList != null && templateList.childCount > 0)
            {
                itemTemplate = templateList.GetChild(0).gameObject;
                itemTemplate.SetActive(false);
            }
            else
            {
                Debug.LogError("[CreateEventModalUI] TemplateList or its template item not found.", this);
            }

            const string templates = "Window/Body/TemplatesColumn/";

            scopeTypeButton = FindOptional<Button>(templates + "ScopeRow/TypeButton");
            scopeCountryButton = FindOptional<Button>(templates + "ScopeRow/CountryButton");
            scopeCenturyButton = FindOptional<Button>(templates + "ScopeRow/CenturyButton");
            valueDropdown = FindOptional<TMP_Dropdown>(templates + "ValueDropdown");

            selectedNameText = FindComponent<TMP_Text>(details + "SelectedTemplate/Info/NameText");
            selectedDescriptionText = FindComponent<TMP_Text>(details + "SelectedTemplate/Info/DescriptionText");

            categoryValue = FindComponent<TMP_Text>(details + "DetailRows/TargetCategory/Value");
            regionValue = FindComponent<TMP_Text>(details + "DetailRows/TargetRegion/Value");
            periodValue = FindComponent<TMP_Text>(details + "DetailRows/TargetPeriod/Value");
            durationValue = FindComponent<TMP_Text>(details + "DetailRows/Duration/Value");
            newsValue = FindComponent<TMP_Text>(details + "DetailRows/GeneratedNews/Value");
            costValue = FindComponent<TMP_Text>(details + "DetailRows/Cost/Value");
            SetChildText(transform, details + "DetailRows/Cost/Label", "Cost:");

            decreaseButton = FindComponent<Button>(details + "ScheduleRow/LeadStepper/DecreaseButton");
            increaseButton = FindComponent<Button>(details + "ScheduleRow/LeadStepper/IncreaseButton");
            leadText = FindComponent<TMP_Text>(details + "ScheduleRow/LeadStepper/LeadText");
            dateText = FindComponent<TMP_Text>(details + "ScheduleRow/DateText");
            hintText = FindComponent<TMP_Text>(details + "ScheduleHint");

            AddListener(closeButton, Close);
            AddListener(cancelButton, Close);
            AddListener(createButton, CreateSelectedEvent);
            AddListener(decreaseButton, () => ChangeLeadWeeks(-1));
            AddListener(increaseButton, () => ChangeLeadWeeks(+1));

            AddListener(scopeTypeButton, () => SetScope(TargetScope.AntiqueType));
            AddListener(scopeCountryButton, () => SetScope(TargetScope.Country));
            AddListener(scopeCenturyButton, () => SetScope(TargetScope.Century));

            if (valueDropdown != null)
                valueDropdown.onValueChanged.AddListener(_ => ShowTemplatesForValue());

            ConfigureScopeRow();
        }

        /// <summary>
        /// Sizes the picker from the fields above: the row keeps its height instead of stretching
        /// with the column, and the three buttons share its width.
        /// </summary>
        private void ConfigureScopeRow()
        {
            var row = transform.Find("Window/Body/TemplatesColumn/ScopeRow") as RectTransform;

            if (row != null)
            {
                var layout = row.GetComponent<HorizontalLayoutGroup>();
                if (layout == null) layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();

                layout.spacing = scopeRowSpacing;
                layout.padding = new RectOffset(0, 0, 0, 0);
                layout.childAlignment = TextAnchor.MiddleCenter;
                layout.childControlWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = true;

                FixHeight(row.gameObject, scopeRowHeight);

                foreach (Button button in new[] { scopeTypeButton, scopeCountryButton, scopeCenturyButton })
                {
                    if (button == null) continue;

                    var element = FixHeight(button.gameObject, scopeRowHeight);
                    element.minWidth = 0f;
                    element.preferredWidth = 0f;
                    element.flexibleWidth = 1f;
                }
            }

            if (valueDropdown != null) FixHeight(valueDropdown.gameObject, dropdownHeight);
        }

        /// <summary>Pins a layout child to one height, so the column cannot stretch it.</summary>
        private static LayoutElement FixHeight(GameObject target, float height)
        {
            var element = target.GetComponent<LayoutElement>();
            if (element == null) element = target.AddComponent<LayoutElement>();

            element.minHeight = height;
            element.preferredHeight = height;
            element.flexibleHeight = 0f;
            return element;
        }

        /// <summary>Like FindComponent, without the warning: the picker may not be built yet.</summary>
        private T FindOptional<T>(string path) where T : Component
        {
            var child = transform.Find(path);
            return child != null ? child.GetComponent<T>() : null;
        }

        private T FindComponent<T>(string path) where T : Component
        {
            var t = transform.Find(path);
            if (t == null)
            {
                Debug.LogWarning($"[CreateEventModalUI] '{path}' not found.", this);
                return null;
            }
            return t.GetComponent<T>();
        }

        private static void AddListener(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button != null) button.onClick.AddListener(action);
        }

        // ------------------------------------------------------------------
        // Template list
        // ------------------------------------------------------------------

        /// <summary>Sets which attribute the dropdown lists, and lists it.</summary>
        private void SetScope(TargetScope scope)
        {
            if (targetScope == scope) return;

            targetScope = scope;
            PopulateValues();
            ShowTemplatesForValue();
        }

        /// <summary>Fills the dropdown with the chosen attribute's values and paints the scope row.</summary>
        private void PopulateValues()
        {
            PaintScope();

            values.Clear();
            var labels = new List<string>();

            switch (targetScope)
            {
                case TargetScope.Country:
                    foreach (Country country in Enum.GetValues(typeof(Country)))
                        if (country != Country.Other) { values.Add(MarketFacet.Of(country)); labels.Add(country.ToDisplayString()); }
                    break;

                case TargetScope.Century:
                    foreach (Century century in Enum.GetValues(typeof(Century)))
                        if (century != Century.Unknown) { values.Add(MarketFacet.Of(century)); labels.Add(century.ToDisplayString()); }
                    break;

                default:
                    foreach (AntiqueType type in Enum.GetValues(typeof(AntiqueType)))
                        if (type != AntiqueType.Other) { values.Add(MarketFacet.Of(type)); labels.Add(type.ToDisplayString()); }
                    break;
            }

            if (valueDropdown == null) return;

            valueDropdown.onValueChanged.RemoveAllListeners();
            valueDropdown.ClearOptions();
            valueDropdown.AddOptions(labels);
            valueDropdown.SetValueWithoutNotify(0);
            valueDropdown.RefreshShownValue();
            valueDropdown.onValueChanged.AddListener(_ => ShowTemplatesForValue());
        }

        /// <summary>Paints the scope row so the attribute being listed reads as chosen.</summary>
        private void PaintScope()
        {
            PaintScopeButton(scopeTypeButton, targetScope == TargetScope.AntiqueType);
            PaintScopeButton(scopeCountryButton, targetScope == TargetScope.Country);
            PaintScopeButton(scopeCenturyButton, targetScope == TargetScope.Century);
        }

        private void PaintScopeButton(Button button, bool chosen)
        {
            if (button == null) return;

            button.interactable = !chosen;
            UITheme.ApplyTabState(button, chosen, itemSelected, itemNormal);
        }

        /// <summary>Lists the events that move the value the dropdown shows, and selects the first.</summary>
        private void ShowTemplatesForValue()
        {
            BuildTemplateList(SelectedFacet());
            Select(items.Count > 0 ? items[0].definition : null);
        }

        /// <summary>The value the dropdown shows, or null when the picker is not built yet.</summary>
        private MarketFacet? SelectedFacet()
        {
            if (valueDropdown == null || values.Count == 0) return null;

            int index = Mathf.Clamp(valueDropdown.value, 0, values.Count - 1);
            return values[index];
        }

        /// <summary>
        /// Rebuilds the list under the picker: the Player events that move the given value, or every
        /// one of them when no value is given.
        /// </summary>
        private void BuildTemplateList(MarketFacet? facet)
        {
            foreach (var entry in items)
            {
                entry.item.SetActive(false);
                Destroy(entry.item);
            }
            items.Clear();

            if (itemTemplate == null) return;

            List<EventDefinition> definitions = EventDatabase.GetAllByType(AntiqueTradingSimulator.Events.EventType.Player);
            var matching = new List<EventDefinition>();

            foreach (EventDefinition definition in definitions)
            {
                if (definition == null) continue;
                if (facet.HasValue && !PlayerEventPricing.TargetFacets(definition).Contains(facet.Value)) continue;

                matching.Add(definition);
            }

            int count = Mathf.Min(matching.Count, maxVisibleTemplates);

            if (matching.Count > maxVisibleTemplates)
                Debug.LogWarning($"[CreateEventModalUI] {matching.Count} templates for this target, only " +
                                 $"{maxVisibleTemplates} fit.", this);

            for (int i = 0; i < count; i++)
            {
                EventDefinition definition = matching[i];

                GameObject item = Instantiate(itemTemplate, templateList);
                item.name = $"Template_{definition.DisplayName}";
                item.SetActive(true);

                SetChildText(item.transform, "Info/NameText", definition.DisplayName);
                SetChildText(item.transform, "Info/DescriptionText", GetDescription(definition));

                var button = item.GetComponent<Button>();
                if (button != null) button.onClick.AddListener(() => Select(definition));

                items.Add((definition, item));
            }
        }

        private void Select(EventDefinition definition)
        {
            selected = definition;

            foreach (var entry in items)
            {
                var background = entry.item.GetComponent<Image>();
                if (background != null)
                    background.color = entry.definition == selected ? itemSelected : itemNormal;
            }

            FillDetails();

            if (selected != null)
                leadWeeks = MinLead(selected); // start from the earliest possible day

            UpdateSchedule();
        }

        // ------------------------------------------------------------------
        // Details
        // ------------------------------------------------------------------

        private void FillDetails()
        {
            if (selected == null)
            {
                SetText(selectedNameText, "Nothing to arrange");
                SetText(selectedDescriptionText, valueDropdown != null
                    ? "No event can be arranged for the target chosen above."
                    : "There are no Player event definitions in the database.");
                SetText(categoryValue, NoValue);
                SetText(regionValue, NoValue);
                SetText(periodValue, NoValue);
                SetText(durationValue, NoValue);
                SetText(newsValue, NoValue);
                SetText(costValue, NoValue);
                quote = null;
                return;
            }

            quote = eventManager != null ? eventManager.QuotePlayerEvent(selected) : null;

            var effects = NewsPresentation.BuildEventEffects(selected);

            SetText(selectedNameText, selected.DisplayName);
            SetText(selectedDescriptionText, GetDescription(selected));

            SetText(categoryValue, NewsPresentation.JoinTargets(effects, EventEffect.TargetScope.AntiqueType, NoValue));
            SetText(regionValue, NewsPresentation.JoinTargets(effects, EventEffect.TargetScope.Country, NoValue));
            SetText(periodValue, NewsPresentation.JoinTargets(effects, EventEffect.TargetScope.Century, NoValue));
            SetText(durationValue, NewsPresentation.WeeksLabel(Mathf.Max(1, selected.DurationWeeks)));
            SetText(newsValue, NewsPresentation.GeneratedNewsLabel(selected));
            SetText(costValue, CostLabel());
        }

        /// <summary>The price, the player's cash, and what the antiques are likely to fetch.</summary>
        private string CostLabel()
        {
            if (quote == null) return NoValue;

            float cash = eventManager != null ? eventManager.PlayerCash : 0f;
            string label = $"{UIFormat.Money(quote.Cost)}  ·  you hold {UIFormat.Money(cash)}";

            if (quote.GoodsValue > 0f)
                label += $"  ·  for antiques worth about {UIFormat.Money(quote.GoodsValue)}";

            return label;
        }

        /// <summary>Description from the definition, or a generated one if it's empty.</summary>
        private static string GetDescription(EventDefinition definition)
        {
            return string.IsNullOrWhiteSpace(definition.Description)
                ? NewsPresentation.DescribeEffects(NewsPresentation.BuildEventEffects(definition))
                : Helpers.TextHelper.Resolve(definition.Description, future: true);
        }

        // ------------------------------------------------------------------
        // Schedule
        // ------------------------------------------------------------------

        private static int MinLead(EventDefinition definition) => Mathf.Max(1, definition.MinLeadWeeks);

        private static int MaxLead(EventDefinition definition) => Mathf.Max(MinLead(definition), definition.MaxLeadWeeks);

        private void ChangeLeadWeeks(int delta)
        {
            if (selected == null || !selected.PlayerSelectsLeadTime) return;

            leadWeeks = Mathf.Clamp(leadWeeks + delta, MinLead(selected), MaxLead(selected));
            UpdateSchedule();
        }

        private void UpdateSchedule()
        {
            if (selected == null || timeManager == null)
            {
                SetText(leadText, NoValue);
                SetText(dateText, "");
                SetHint("", false);
                SetInteractable(decreaseButton, false);
                SetInteractable(increaseButton, false);
                SetInteractable(createButton, false);
                return;
            }

            int min = MinLead(selected);
            int max = MaxLead(selected);

            if (selected.PlayerSelectsLeadTime)
                UpdateScheduleForPlayerChoice(min, max);
            else
                UpdateScheduleForRandomLead(min, max);
        }

        private void UpdateScheduleForPlayerChoice(int min, int max)
        {
            int triggerWeek = timeManager.CurrentWeek + leadWeeks;

            SetText(leadText, NewsPresentation.WeeksLabel(leadWeeks));
            SetText(dateText, TimeManager.FormatLong(timeManager.WeekToDate(triggerWeek)));

            SetInteractable(decreaseButton, leadWeeks > min);
            SetInteractable(increaseButton, leadWeeks < max);

            bool afterCampaign = triggerWeek > timeManager.CampaignLength;
            string blocker = quote != null ? quote.Blocker : null;

            // Player events are never blocked by what's already scheduled that day (Minor/Major/
            // Spontaneous/other Player events), so there's no "day taken" case to check for here.
            if (afterCampaign)
                SetHint("This date is after the end of the campaign.", true);
            else if (blocker != null)
                SetHint(blocker, true);
            else
                SetHint($"This event can be scheduled between {NewsPresentation.WeeksLabel(min)} " +
                        $"and {NewsPresentation.WeeksLabel(max)} from now.", false);

            SetInteractable(createButton, !afterCampaign && blocker == null);
        }

        /// <summary>
        /// PlayerSelectsLeadTime == false: the lead time is rolled randomly (between min and max)
        /// only when the event is actually created, so there's no single day to show yet — the
        /// stepper is disabled and shows the range instead of a value, and no specific date is shown.
        /// </summary>
        private void UpdateScheduleForRandomLead(int min, int max)
        {
            SetText(leadText, $"{min} - {max} weeks");
            SetText(dateText, "");

            SetInteractable(decreaseButton, false);
            SetInteractable(increaseButton, false);

            // Checked against the worst case (max lead) so "Create" is never enabled for a roll
            // that could land past the end of the campaign.
            int worstCaseWeek = timeManager.CurrentWeek + max;
            bool afterCampaign = worstCaseWeek > timeManager.CampaignLength;
            string blocker = quote != null ? quote.Blocker : null;

            if (afterCampaign)
                SetHint("This date is after the end of the campaign.", true);
            else if (blocker != null)
                SetHint(blocker, true);
            else
                SetHint($"This event will be scheduled at random between {NewsPresentation.WeeksLabel(min)} " +
                        $"and {NewsPresentation.WeeksLabel(max)} from now.", false);

            SetInteractable(createButton, !afterCampaign && blocker == null);
        }

        private void CreateSelectedEvent()
        {
            if (selected == null || eventManager == null || timeManager == null) return;

            // TryCreate* charge the player; the week is rolled unless the template lets them pick it.
            if (selected.PlayerSelectsLeadTime)
            {
                int chosenWeek = timeManager.CurrentWeek + leadWeeks;
                if (!eventManager.TryCreatePlayerEventAt(selected, chosenWeek, out string chosenError))
                {
                    SetHint(chosenError, true);
                    FillDetails();
                    return;
                }

                EventCreated?.Invoke(selected, chosenWeek);
                Close();
                return;
            }

            if (!eventManager.TryCreatePlayerEvent(selected, out int triggerWeek, out string error))
            {
                SetHint(error, true);
                FillDetails();
                return;
            }

            EventCreated?.Invoke(selected, triggerWeek);
            Close();
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private void SetHint(string text, bool isError)
        {
            if (hintText == null) return;
            hintText.text = text;
            hintText.color = isError ? errorColor : hintColor;
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null) text.text = value;
        }

        private static void SetChildText(Transform root, string path, string value)
        {
            var t = root.Find(path);
            if (t != null) SetText(t.GetComponent<TMP_Text>(), value);
        }

        private static void SetInteractable(Button button, bool value)
        {
            if (button != null) button.interactable = value;
        }
    }
}