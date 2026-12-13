using System;
using System.Collections.Generic;
using UnityEngine;

namespace AntiqueTradingSimulator.Core
{
    /// <summary>
    /// Keeps the game window on the chosen display at 1920x1080.
    /// Defaults to the display Windows calls the primary one.
    /// </summary>
    public static class DisplayBootstrap
    {
        public const string PreferredDisplayKey = "Settings.PreferredDisplay";

        /// <summary>Stands for the display Windows calls the primary one.</summary>
        public const int PrimaryDisplay = -1;

        /// <summary>The resolution the UI is laid out for.</summary>
        public const int TargetWidth = 1920;
        public const int TargetHeight = 1080;

        /// <summary>Raised once the window has arrived on a new display.</summary>
        public static event Action Changed;

        private static readonly List<DisplayInfo> Displays = new List<DisplayInfo>();

        /// <summary>True while a move is still running, as moving takes several frames.</summary>
        private static bool _moveInProgress;

        /// <summary>True while the window is still on its way to another display.</summary>
        public static bool MoveInProgress => _moveInProgress;

        /// <summary>True when a display or a size came from the command line.</summary>
        public static bool OverriddenOnCommandLine { get; private set; }

        /// <summary>
        /// The display to open on, counted from zero, PrimaryDisplay.
        /// Kept in PlayerPrefs and applied as soon as it is set.
        /// </summary>
        public static int PreferredDisplayIndex
        {
            get => PlayerPrefs.GetInt(PreferredDisplayKey, PrimaryDisplay);
            set
            {
                if (PreferredDisplayIndex == value) return;

                PlayerPrefs.SetInt(PreferredDisplayKey, value);
                PlayerPrefs.Save();
                ApplyNow();
            }
        }

        /// <summary>Fills the list with the connected displays, in Unity's order.</summary>
        public static void GetDisplays(List<DisplayInfo> into)
        {
            if (into == null) return;

            into.Clear();
            Screen.GetDisplayLayout(into);
        }

        public static int ActiveDisplayIndex
        {
            get
            {
                Screen.GetDisplayLayout(Displays);
                DisplayInfo current = Screen.mainWindowDisplayInfo;

                for (int i = 0; i < Displays.Count; i++)
                {
                    if (Displays[i].Equals(current)) return i;
                }

                return 0;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Begin()
        {
            Changed = null;
            _moveInProgress = false;

            if (Application.isEditor) return;

            foreach (string argument in Environment.GetCommandLineArgs())
            {
                if (argument == "-monitor" || argument == "-screen-width" || argument == "-screen-height")
                {
                    OverriddenOnCommandLine = true;
                    return;
                }
            }

            ApplyNow();
        }

        /// <summary>
        /// Moves the window to the chosen display and sets 1920x1080.
        /// Does nothing once the command line has settled the matter.
        /// </summary>
        public static void ApplyNow()
        {
            if (OverriddenOnCommandLine || Application.isEditor || _moveInProgress) return;

            Screen.GetDisplayLayout(Displays);

            if (Displays.Count <= 1)
            {
                ForceTargetResolution(Screen.fullScreenMode);
                return;
            }

            DisplayInfo target = Displays[ResolveIndex(Displays)];
            FullScreenMode mode = Screen.fullScreenMode;

            if (target.Equals(Screen.mainWindowDisplayInfo))
            {
                ForceTargetResolution(mode);
                return;
            }

            if (mode == FullScreenMode.ExclusiveFullScreen)
                Screen.SetResolution(TargetWidth, TargetHeight, FullScreenMode.Windowed);

            _moveInProgress = true;
            AsyncOperation move = Screen.MoveMainWindowTo(target, PositionFor(target, mode));
            if (move == null || move.isDone)
            {
                Finish(mode);
                return;
            }

            move.completed += _ => Finish(mode);
        }

        private static void Finish(FullScreenMode mode)
        {
            _moveInProgress = false;
            ForceTargetResolution(mode);
            Changed?.Invoke();
        }

        /// <summary>The stored display when it still exists, otherwise the Windows primary one.</summary>
        private static int ResolveIndex(List<DisplayInfo> displays)
        {
            int pinned = PreferredDisplayIndex;
            if (pinned >= 0 && pinned < displays.Count) return pinned;

            for (int i = 0; i < displays.Count; i++)
            {
                if (displays[i].workArea.x == 0 && displays[i].workArea.y == 0) return i;
            }

            return 0;
        }

        /// <summary>Where the window is asked to go on the target display.</summary>
        private static Vector2Int PositionFor(DisplayInfo display, FullScreenMode mode)
        {
            if (mode == FullScreenMode.Windowed) return Vector2Int.zero;

            return new Vector2Int(display.width / 2, display.height / 2);
        }

        /// <summary>
        /// Sets 1920x1080 so the window does not keep the size of the display it came from.
        /// </summary>
        private static void ForceTargetResolution(FullScreenMode mode)
        {
            if (Screen.width == TargetWidth && Screen.height == TargetHeight && Screen.fullScreenMode == mode)
                return;

            Screen.SetResolution(TargetWidth, TargetHeight, mode);
        }
    }
}
