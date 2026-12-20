using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Luo2.Gameplay2D
{
    public enum FlowState { Menu, Playing, Paused, Result, Fail }

    /// Whole-game screen flow for the slice: main menu -> play ->
    /// pause / street-clear result / downed fail, built at runtime
    /// from the Menu + PauseResult art batches (no baked text;
    /// button words are engine text, one language at a time,
    /// English by default, tap the globe chip for Chinese).
    /// Conventional rules applied: one dominant primary button per
    /// screen (Start / Resume / Next / big Retry), pause truly
    /// freezes the game (Time.timeScale = 0, UI on unscaled time),
    /// result shows stars first then time/KO/combo numbers, fail
    /// retry is one tap (or Enter), interactive UI sits inside
    /// Screen.safeArea on a 1920x1080 reference canvas, combined
    /// Btn* art is scaled uniformly (never sliced - the baked
    /// icon would squash), plate buttons use 9-slice.
    /// Restart / retry / next / home reload the scene; a static
    /// flag decides whether the reload lands on the menu or
    /// straight in the street. Weapons still start locked.
    public partial class GameFlow2D : MonoBehaviour
    {
        [Header("Menu art (builder-assigned)")]
        public Sprite titleBg, titlePlate;
        public Sprite btnPrimary, btnPrimaryPressed, btnPrimaryDisabled;
        public Sprite btnPlate, btnPlatePressed, btnPlateDisabled;
        public Sprite chipPlate, iconStart, iconSettings, iconLanguage;
        public Sprite iconVolume, iconVolumeMute, bellLarge;

        [Header("Pause/Result art (builder-assigned)")]
        public Sprite dimOverlay, headerPlate, divider;
        public Sprite panelPause, panelResult, panelFail;
        public Sprite btnResume, btnResumePressed;
        public Sprite btnRestart, btnRestartPressed;
        public Sprite btnSettings, btnSettingsPressed;
        public Sprite btnHome, btnHomePressed;
        public Sprite btnNext, btnNextPressed;
        public Sprite btnReplay, btnReplayPressed;
        public Sprite btnRetryBig, btnRetryBigPressed;
        public Sprite rating1, rating2, rating3;
        public Sprite statPlate, iconTime, iconKOs, iconCombo, iconDowned;
        public Sprite sliderTrack, sliderFill, sliderKnob;
        public Sprite iconSpeaker, iconSpeakerMute;
        public Font font;

        [Header("Pause map checkpoint icons (Q08 Small pair)")]
        public Sprite checkpointLit, checkpointDim, checkpointCurrent;

        public Hud2D hud;
        public TutorialHints2D hints;

        public FlowState State { get; private set; } = FlowState.Menu;
        public bool Chinese { get; private set; }
        public int LastStars { get; private set; }
        public float LastTimeSec { get; private set; }
        public int LastKOs { get; private set; }
        public int LastBestCombo { get; private set; }
        public event Action OnPlayStarted;

        // survives the scene reloads used for restart/home
        static bool startAtMenu = true;

        static readonly Color Cream = new Color(0.953f, 0.898f, 0.765f);
        static readonly Color Gold = new Color(0.95f, 0.76f, 0.31f);
        static readonly Color Ink = new Color(0.14f, 0.11f, 0.16f);

        RectTransform safeRoot;
        GameObject menuRoot, pauseRoot, resultRoot, failRoot, pauseBtnGo;
        bool touchPauseHidden;   // touch layer brings its own pause btn
        GameObject menuSettingsRow, pauseSettingsRow;
        Button startBtn, resumeBtn, retryBtn, nextBtn;
        Image ratingImg, menuSpeakerImg, pauseSpeakerImg;
        Text statTimeText, statKosText, statComboText;
        readonly List<(Text t, string en, string zh)> labels =
            new List<(Text, string, string)>();
        readonly List<Text> langChipLabels = new List<Text>();
        Rect lastSafeArea;
        // pause map strip (Q08): station icons west->east,
        // lit/dim + gold current frame, route line behind
        GameObject checkpointMapRoot;
        readonly List<Image> checkpointMapIcons = new List<Image>();
        readonly List<Image> checkpointMapFrames = new List<Image>();
        bool[] checkpointMapLit = new bool[0];
        int checkpointMapCurrent = -1;
        public int CheckpointMapCount => checkpointMapLit.Length;
        public int CheckpointMapCurrent => checkpointMapCurrent;
        public int CheckpointMapLitCount
        {
            get { int n = 0; foreach (var b in checkpointMapLit)
                      if (b) n++; return n; }
        }
        public bool CheckpointMapArtAssigned =>
            checkpointLit != null && checkpointDim != null
            && checkpointCurrent != null;

        /// Director pushes stand states; safe before BuildUi.
        public void SetCheckpointMap(bool[] lit, int current)
        {
            checkpointMapLit = lit ?? new bool[0];
            checkpointMapCurrent = current;
            ApplyCheckpointMap();
        }

        void ApplyCheckpointMap()
        {
            for (int i = 0; i < checkpointMapIcons.Count; i++)
            {
                bool lit = i < checkpointMapLit.Length
                           && checkpointMapLit[i];
                checkpointMapIcons[i].sprite =
                    lit ? checkpointLit : checkpointDim;
                checkpointMapFrames[i].gameObject.SetActive(
                    i == checkpointMapCurrent);
            }
        }

        void Awake()
        {
            Chinese = SaveService.Chinese;
            AudioListener.volume =
                SaveService.Volume;
            BuildUi();
            ApplyLanguage();
            SetState(startAtMenu ? FlowState.Menu : FlowState.Playing);
            if (!startAtMenu) OnPlayStarted?.Invoke();
        }

        void Update()
        {
            ApplySafeArea();
            var kb = Keyboard.current;
            if (kb != null && (kb.escapeKey.wasPressedThisFrame
                || kb.pKey.wasPressedThisFrame))
            {
                if (State == FlowState.Playing) PauseGame();
                else if (State == FlowState.Paused) ResumeGame();
            }
            if (State == FlowState.Paused
                && checkpointMapCurrent >= 0
                && checkpointMapCurrent < checkpointMapFrames.Count)
            {
                float breathe = 1f + 0.04f
                    + 0.04f * Mathf.Sin(Time.unscaledTime
                                        * Mathf.PI * 2f / 1.2f);
                checkpointMapFrames[checkpointMapCurrent]
                    .rectTransform.localScale =
                        Vector3.one * breathe;
            }
            if (kb != null && (kb.enterKey.wasPressedThisFrame
                || kb.numpadEnterKey.wasPressedThisFrame))
            {
                if (State == FlowState.Menu) StartGame();
                else if (State == FlowState.Fail) RetryGame();
                else if (State == FlowState.Result) NextGame();
            }
        }

        // ---------- state ----------
        void SetState(FlowState s)
        {
            State = s;
            menuRoot.SetActive(s == FlowState.Menu);
            pauseRoot.SetActive(s == FlowState.Paused);
            resultRoot.SetActive(s == FlowState.Result);
            failRoot.SetActive(s == FlowState.Fail);
            pauseBtnGo.SetActive(s == FlowState.Playing
                                 && !touchPauseHidden);
            // shown screen's buttons need raycast depth (see
            // CanvasDepth2D: depth -1 renders but never taps)
            CanvasDepth2D.Refresh(
                s == FlowState.Menu ? menuRoot
                : s == FlowState.Paused ? pauseRoot
                : s == FlowState.Result ? resultRoot
                : s == FlowState.Fail ? failRoot : pauseBtnGo);
            if (hud != null) hud.enabled = s == FlowState.Playing;
            if (hints != null) hints.enabled = s == FlowState.Playing;
            // menu/pause/result/fail freeze the street; the UI
            // itself never depends on scaled time
            Time.timeScale = s == FlowState.Playing ? 1f : 0f;
            Debug.Log($"[Flow] state={s} timeScale={Time.timeScale}");
        }

        public void StartGame()
        {
            if (State != FlowState.Menu) return;
            SetState(FlowState.Playing);
            OnPlayStarted?.Invoke();
        }

        public void PauseGame()
        {
            if (State != FlowState.Playing) return;
            SetState(FlowState.Paused);
        }

        /// Touch layer visible: hide the gear pause chip so only the
        /// touch pause button sits top-right (no double button).
        public void SetTouchPauseChipHidden(bool hidden)
        {
            if (touchPauseHidden == hidden) return;
            touchPauseHidden = hidden;
            if (pauseBtnGo != null)
                pauseBtnGo.SetActive(State == FlowState.Playing
                                     && !hidden);
        }

        public void ResumeGame()
        {
            if (State != FlowState.Paused) return;
            SetState(FlowState.Playing);
        }

        public void ShowResult(float timeSec, int kos, int bestCombo,
                               int heroDowns)
        {
            LastTimeSec = timeSec; LastKOs = kos;
            LastBestCombo = bestCombo;
            // stars first, numbers second: clear = 1, fast = +1,
            // nobody went down = +1
            LastStars = 1 + (timeSec <= 180f ? 1 : 0)
                          + (heroDowns == 0 ? 1 : 0);
            ratingImg.sprite = LastStars >= 3 ? rating3
                : LastStars == 2 ? rating2 : rating1;
            statTimeText.text =
                $"{(int)timeSec / 60}:{(int)timeSec % 60:00}";
            statKosText.text = kos.ToString();
            statComboText.text = bestCombo.ToString();
            SetState(FlowState.Result);
        }

        public void ShowFail() => SetState(FlowState.Fail);

        // one-tap reloads; timeScale must be restored before load
        // or the fresh scene inherits the freeze
        void Reload(bool toMenu)
        {
            startAtMenu = toMenu;
            Time.timeScale = 1f;
            SceneManager.LoadScene(
                SceneManager.GetActiveScene().buildIndex);
        }
        public void RestartGame() => Reload(toMenu: false);
        public void RetryGame() => Reload(toMenu: false);
        public void NextGame() => Reload(toMenu: false);
        public void GoHome() => Reload(toMenu: true);

        public void ToggleLanguage()
        {
            Chinese = !Chinese;
SaveService.Chinese = Chinese;
            ApplyLanguage();
        }

        void ApplyLanguage()
        {
            foreach (var (t, en, zh) in labels)
                if (t != null) t.text = Chinese ? zh : en;
            foreach (var t in langChipLabels)
                if (t != null) t.text = Chinese ? "中文" : "EN";
            RefreshUpdatePanel();
        }

        void SetVolume(float v)
        {
            AudioListener.volume = v;
            SaveService.Volume = v; // flushes (old write skipped Save)
            var sp = v <= 0.01f ? iconSpeakerMute : iconSpeaker;
            if (menuSpeakerImg != null) menuSpeakerImg.sprite =
                v <= 0.01f ? iconVolumeMute : iconVolume;
            if (pauseSpeakerImg != null) pauseSpeakerImg.sprite = sp;
        }

        // ---------- test hooks ----------
        public bool ArtAssigned => titleBg != null && panelPause != null
            && panelResult != null && panelFail != null
            && btnRetryBig != null && font != null;
        public Vector2 StartButtonSize =>
            ((RectTransform)startBtn.transform).sizeDelta;
        public Vector2 RetryButtonSize =>
            ((RectTransform)retryBtn.transform).sizeDelta;
        public bool ResultStatsShown => resultRoot.activeSelf
            && ratingImg.sprite != null
            && statKosText.text.Length > 0;
        public string StartLabel => labels.Count > 0
            ? startBtn.GetComponentInChildren<Text>().text : "";
        public void ClickStart() => startBtn.onClick.Invoke();
        /// Scripted-test hook: back to the street without a reload.
        public void DebugReturnToPlaying() => SetState(FlowState.Playing);
        public void ClickResume() => resumeBtn.onClick.Invoke();

    }
}
