using System;
using System.Collections.Generic;
using AntiqueTradingSimulator.Core;
using AntiqueTradingSimulator.Saving;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AntiqueTradingSimulator.UI
{
    /// <summary>
    /// The player's settings, shared by the pause menu and the main menu. 
    /// Every change is stored straight away (PlayerPrefs, through SavePreferences) 
    /// and a running game picks it up at once,there is no Apply button.
    /// </summary>
    public class SettingsPanelUI : MonoBehaviour
    {
        [Header("Autosave")]
        [SerializeField] private Toggle autosaveToggle;
        [SerializeField] private TMP_Text intervalText;
        [SerializeField] private Button intervalDownButton;
        [SerializeField] private Button intervalUpButton;
        [Tooltip("The interval row, dimmed while autosave is off.")]
        [SerializeField] private CanvasGroup intervalGroup;

        [Header("Display")]
        [SerializeField] private TMP_Dropdown displayDropdown;
        [SerializeField] private GameObject displayRow;

        [SerializeField] private Button closeButton;

        [Tooltip("Interval steps offered, in in-game weeks.")]
        [SerializeField] private int[] intervalSteps = { 1, 2, 3, 5, 7 };

        private readonly List<DisplayInfo> _displays = new List<DisplayInfo>();

        /// <summary>Spare dropdown entries, reused so refreshing allocates nothing.</summary>
        private readonly List<TMP_Dropdown.OptionData> _optionCache = new List<TMP_Dropdown.OptionData>();

        public bool IsOpen => gameObject.activeSelf;

        public event Action Closed;

        private void Awake()
        {
            if (autosaveToggle != null) autosaveToggle.onValueChanged.AddListener(SetAutosave);
            if (intervalDownButton != null) intervalDownButton.onClick.AddListener(() => StepInterval(-1));
            if (intervalUpButton != null) intervalUpButton.onClick.AddListener(() => StepInterval(+1));
            if (displayDropdown != null) displayDropdown.onValueChanged.AddListener(SetDisplay);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
        }

        private void OnEnable() => DisplayBootstrap.Changed += RefreshDisplays;

        private void OnDisable() => DisplayBootstrap.Changed -= RefreshDisplays;

        public void Show()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen) return;

            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        private void Refresh()
        {
            bool isOn = SavePreferences.AutosaveEnabled;
            if (autosaveToggle != null) autosaveToggle.SetIsOnWithoutNotify(isOn);

            int weeks = SavePreferences.AutosaveIntervalWeeks;
            if (intervalText != null) intervalText.text = weeks == 1 ? "Every week" : $"Every {weeks} weeks";

            int index = StepIndex(weeks);
            if (intervalDownButton != null) intervalDownButton.interactable = isOn && index > 0;
            if (intervalUpButton != null) intervalUpButton.interactable = isOn && index < intervalSteps.Length - 1;

            if (intervalGroup != null)
            {
                intervalGroup.alpha = isOn ? 1f : 0.45f;
                intervalGroup.interactable = isOn;
            }

            RefreshDisplays();
        }

        private void SetAutosave(bool isOn)
        {
            SavePreferences.AutosaveEnabled = isOn;
            Refresh();
        }

        private void StepInterval(int direction)
        {
            if (intervalSteps == null || intervalSteps.Length == 0) return;

            int index = Mathf.Clamp(StepIndex(SavePreferences.AutosaveIntervalWeeks) + direction, 0, intervalSteps.Length - 1);
            SavePreferences.AutosaveIntervalWeeks = intervalSteps[index];
            Refresh();
        }

        /// <summary>The step equal to days, or the nearest one below it.</summary>
        private int StepIndex(int weeks)
        {
            int index = 0;
            for (int i = 0; i < intervalSteps.Length; i++)
                if (intervalSteps[i] <= weeks) index = i;
            return index;
        }

        /// <summary>
        /// Lists the monitors and selects the one the window is on.
        /// Hides the whole row while only one monitor is connected.
        /// </summary>
        private void RefreshDisplays()
        {
            if (displayDropdown == null) return;

            DisplayBootstrap.GetDisplays(_displays);

            bool choosable = _displays.Count > 1 && !DisplayBootstrap.OverriddenOnCommandLine;
            if (displayRow != null) displayRow.SetActive(choosable);
            if (!choosable) return;

            List<TMP_Dropdown.OptionData> options = displayDropdown.options;
            MoveOptionsToCache(options);

            DisplayInfo currentDisplay = Screen.mainWindowDisplayInfo;
            int currentDisplayIndex = 0;

            for (int i = 0; i < _displays.Count; i++)
            {
                DisplayInfo display = _displays[i];

                TMP_Dropdown.OptionData option = GetNewOption();
                option.text = string.IsNullOrWhiteSpace(display.name) ? $"Display {i + 1}" : display.name;
                options.Add(option);

                if (display.Equals(currentDisplay))
                    currentDisplayIndex = i;
            }

            displayDropdown.SetValueWithoutNotify(currentDisplayIndex);
            displayDropdown.RefreshShownValue();
            displayDropdown.interactable = !DisplayBootstrap.MoveInProgress;
        }

        /// <summary>Empties the dropdown, keeping its entries for the next refresh.</summary>
        private void MoveOptionsToCache(List<TMP_Dropdown.OptionData> options)
        {
            _optionCache.AddRange(options);
            options.Clear();
        }

        /// <summary>A spare dropdown entry, or a new one when the cache is empty.</summary>
        private TMP_Dropdown.OptionData GetNewOption()
        {
            if (_optionCache.Count == 0)
                return new TMP_Dropdown.OptionData();

            TMP_Dropdown.OptionData last = _optionCache[_optionCache.Count - 1];
            _optionCache.RemoveAt(_optionCache.Count - 1);
            return last;
        }

        /// <summary>Stores the chosen monitor and moves the window to it.</summary>
        private void SetDisplay(int index)
        {
            if (index < 0 || index >= _displays.Count) return;

            DisplayBootstrap.PreferredDisplayIndex = index;
            if (displayDropdown != null) displayDropdown.interactable = !DisplayBootstrap.MoveInProgress;
        }
    }
}
