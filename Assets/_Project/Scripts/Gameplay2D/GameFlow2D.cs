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
    public class GameFlow2D : MonoBehaviour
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

        // ---------- UI construction ----------
        void BuildUi()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                // New Input System only (activeInputHandler=1): the old
                // StandaloneInputModule throws every frame and kills
                // all UI/touch clicks. Use the Input System UI module.
                es.AddComponent<InputSystemUIInputModule>();
            }
            var canvasGo = new GameObject("FlowCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var root = (RectTransform)canvasGo.transform;

            // full-bleed layers live outside the safe area
            menuRoot = FullScreen(root, "Menu");
            pauseRoot = FullScreen(root, "Pause");
            resultRoot = FullScreen(root, "Result");
            failRoot = FullScreen(root, "Fail");
            Img(menuRoot.transform, titleBg, Vector2.zero,
                new Vector2(1920, 1080), stretch: true);
            foreach (var r in new[] { pauseRoot, resultRoot, failRoot })
                Img(r.transform, dimOverlay, Vector2.zero,
                    new Vector2(1920, 1080), stretch: true);

            safeRoot = Rect(root, "SafeArea");
            Stretch(safeRoot);
            // each screen gets a safe-area twin for its controls
            var menuSafe = SafeTwin(menuRoot);
            var pauseSafe = SafeTwin(pauseRoot);
            var resultSafe = SafeTwin(resultRoot);
            var failSafe = SafeTwin(failRoot);

            BuildMenu(menuSafe);
            BuildPause(pauseSafe);
            BuildResult(resultSafe);
            BuildFail(failSafe);

            // in-game pause chip (top-right, inside safe area)
            pauseBtnGo = new GameObject("PauseChip");
            var prt = pauseBtnGo.AddComponent<RectTransform>();
            prt.SetParent(safeRoot, false);
            Anchor(prt, new Vector2(1, 1), new Vector2(1, 1),
                   new Vector2(-54, -54), new Vector2(96, 96));
            var pimg = pauseBtnGo.AddComponent<Image>();
            pimg.sprite = chipPlate; pimg.type = Image.Type.Sliced;
            var pbtn = pauseBtnGo.AddComponent<Button>();
            pbtn.targetGraphic = pimg;
            pbtn.onClick.AddListener(PauseGame);
            var picon = Img(prt, iconSettings, Vector2.zero,
                            new Vector2(64, 64));
            picon.raycastTarget = false;
            ApplySafeArea(force: true);
        }

        RectTransform SafeTwin(GameObject screen)
        {
            var rt = Rect((RectTransform)screen.transform, "Safe");
            Stretch(rt);
            safeTwins.Add(rt);
            return rt;
        }
        readonly List<RectTransform> safeTwins = new List<RectTransform>();

        void ApplySafeArea(bool force = false)
        {
            var area = Screen.safeArea;
            if (!force && area == lastSafeArea) return;
            lastSafeArea = area;
            var min = new Vector2(area.x / Screen.width,
                                  area.y / Screen.height);
            var max = new Vector2((area.x + area.width) / Screen.width,
                                  (area.y + area.height) / Screen.height);
            foreach (var rt in safeTwins) Inset(rt, min, max);
            if (safeRoot != null) Inset(safeRoot, min, max);
        }

        static void Inset(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        void BuildMenu(RectTransform safe)
        {
            // title plate, top-left; the one place EN + ZH share
            var plate = Img(safe, titlePlate, Vector2.zero,
                            new Vector2(1000, 266), sliced: true);
            Anchor(plate.rectTransform, new Vector2(0, 1),
                   new Vector2(0, 1), new Vector2(90, -70),
                   new Vector2(1000, 266));
            var titleEn = Label(plate.transform,
                "LUOXIANG & XIAWEISONG 2", 54, Cream,
                new Vector2(0, 42), new Vector2(880, 90));
            titleEn.fontStyle = FontStyle.Bold;
            var titleZh = Label(plate.transform,
                "罗想与夏威松2 · 勇闯何岗村", 40, Gold,
                new Vector2(0, -52), new Vector2(880, 70));
            titleZh.fontStyle = FontStyle.Bold;

            // Start: the one dominant button (widest, tallest)
            startBtn = PlateButton(safe, btnPrimary, btnPrimaryPressed,
                iconStart, "START", "开始游戏", 44,
                new Vector2(120, -430), new Vector2(640, 136),
                StartGame);
            PlateButton(safe, btnPlate, btnPlatePressed,
                iconSettings, "SETTINGS", "设置", 38,
                new Vector2(120, -592), new Vector2(500, 104),
                () => menuSettingsRow.SetActive(
                    !menuSettingsRow.activeSelf));
            menuSettingsRow = SettingsRow(safe,
                new Vector2(120, -700), out menuSpeakerImg);
            menuSettingsRow.SetActive(false);
            LangChip(safe);
        }

        void BuildPause(RectTransform safe)
        {
            var panel = Img(safe, panelPause, Vector2.zero,
                            new Vector2(870, 960), sliced: true);
            Header(panel.transform, "PAUSED", "暂停", 360);
            resumeBtn = ComboButton(panel.transform, btnResume,
                btnResumePressed, "RESUME", "继续", 45,
                new Vector2(0, 205), new Vector2(600, 150),
                ResumeGame);
            ComboButton(panel.transform, btnRestart, btnRestartPressed,
                "RESTART", "重开", 42, new Vector2(0, 35),
                new Vector2(576, 144), RestartGame);
            ComboButton(panel.transform, btnSettings,
                btnSettingsPressed, "SETTINGS", "设置", 42,
                new Vector2(0, -135), new Vector2(576, 144),
                () =>
                {
                    bool open = !pauseSettingsRow.activeSelf;
                    pauseSettingsRow.SetActive(open);
                    // settings row shares the map strip's band
                    if (checkpointMapRoot != null)
                        checkpointMapRoot.SetActive(!open);
                });
            ComboButton(panel.transform, btnHome, btnHomePressed,
                "HOME", "回主菜单", 42, new Vector2(0, -305),
                new Vector2(576, 144), GoHome);
            pauseSettingsRow = SettingsRow(panel.transform,
                new Vector2(-288, -425), out pauseSpeakerImg);
            pauseSettingsRow.SetActive(false);
            BuildCheckpointMap(panel.transform);
        }

        // Q08 pause route strip along the panel foot: 5 stands
        // west->east on a route line, gold frame = respawn point.
        // Icons only, no station words, not tappable.
        void BuildCheckpointMap(Transform panel)
        {
            checkpointMapRoot = new GameObject("CheckpointMap");
            var rt = checkpointMapRoot.AddComponent<RectTransform>();
            rt.SetParent(panel, false);
            Anchor(rt, new Vector2(0.5f, 0.5f),
                   new Vector2(0.5f, 0.5f),
                   new Vector2(0, -418), new Vector2(760, 96));
            var lineGo = new GameObject("RouteLine");
            var lrt = lineGo.AddComponent<RectTransform>();
            lrt.SetParent(rt, false);
            Anchor(lrt, new Vector2(0.5f, 0.5f),
                   new Vector2(0.5f, 0.5f),
                   Vector2.zero, new Vector2(640, 6));
            var line = lineGo.AddComponent<Image>();
            line.color = new Color(0.72f, 0.62f, 0.85f, 0.55f);
            line.raycastTarget = false;
            for (int i = 0; i < 5; i++)
            {
                float x = -320f + i * 160f;
                var icon = Img(rt, checkpointDim,
                               new Vector2(x, 0),
                               new Vector2(96, 96));
                icon.raycastTarget = false;
                checkpointMapIcons.Add(icon);
                var frame = Img(rt, checkpointCurrent,
                                new Vector2(x, 0),
                                new Vector2(96, 96));
                frame.raycastTarget = false;
                frame.gameObject.SetActive(false);
                checkpointMapFrames.Add(frame);
            }
            ApplyCheckpointMap();
        }

        void BuildResult(RectTransform safe)
        {
            var panel = Img(safe, panelResult, Vector2.zero,
                            new Vector2(1140, 930), sliced: true);
            Header(panel.transform, "STREET CLEAR!", "街道清了！", 355);
            ratingImg = Img(panel.transform, rating3,
                            new Vector2(0, 185), new Vector2(630, 210));
            statTimeText = StatPlate(panel.transform, iconTime, -330);
            statKosText = StatPlate(panel.transform, iconKOs, 0);
            statComboText = StatPlate(panel.transform, iconCombo, 330);
            Img(panel.transform, divider, new Vector2(0, -125),
                new Vector2(900, 56), sliced: true);
            nextBtn = ComboButton(panel.transform, btnNext,
                btnNextPressed, "NEXT", "下一关", 45,
                new Vector2(0, -240), new Vector2(540, 135), NextGame);
            ComboButton(panel.transform, btnReplay, btnReplayPressed,
                "REPLAY", "重玩", 42, new Vector2(-245, -385),
                new Vector2(450, 112), RestartGame);
            ComboButton(panel.transform, btnHome, btnHomePressed,
                "HOME", "回主菜单", 42, new Vector2(245, -385),
                new Vector2(450, 112), GoHome);
        }

        void BuildFail(RectTransform safe)
        {
            var panel = Img(safe, panelFail, Vector2.zero,
                            new Vector2(960, 900), sliced: true);
            Header(panel.transform, "DOWNED", "倒下了", 335);
            Img(panel.transform, iconDowned, new Vector2(0, 140),
                new Vector2(255, 255));
            var cheer = Label(panel.transform, "", 39, Cream,
                new Vector2(0, -35), new Vector2(800, 60));
            labels.Add((cheer, "Get up. One more try.",
                        "站起来，再试一次"));
            // retry: biggest thing on the screen, one tap
            retryBtn = ComboButton(panel.transform, btnRetryBig,
                btnRetryBigPressed, "RETRY", "重试", 52,
                new Vector2(0, -180), new Vector2(720, 180),
                RetryGame);
            ComboButton(panel.transform, btnHome, btnHomePressed,
                "HOME", "回主菜单", 42, new Vector2(0, -345),
                new Vector2(480, 120), GoHome);
        }

        void Header(Transform panel, string en, string zh, float y)
        {
            var plate = Img(panel, headerPlate, new Vector2(0, y),
                            new Vector2(600, 126), sliced: true);
            var t = Label(plate.transform, "", 51, Cream,
                          Vector2.zero, new Vector2(520, 90));
            t.fontStyle = FontStyle.Bold;
            labels.Add((t, en, zh));
        }

        Text StatPlate(Transform panel, Sprite icon, float x)
        {
            var plate = Img(panel, statPlate, new Vector2(x, -15),
                            new Vector2(300, 144), sliced: true);
            Img(plate.transform, icon, new Vector2(-82, 0),
                new Vector2(96, 96));
            return Label(plate.transform, "0", 51, Cream,
                         new Vector2(48, 0), new Vector2(170, 90));
        }

        // volume slider + language chip row (menu & pause settings)
        GameObject SettingsRow(Transform parent, Vector2 topLeft,
                               out Image speakerImg)
        {
            var row = new GameObject("SettingsRow");
            var rt = row.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            bool inPanel = parent.name.Contains("Panel")
                           || topLeft.x < 0;
            if (inPanel)
                Anchor(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                       new Vector2(0, topLeft.y), new Vector2(700, 90));
            else
                Anchor(rt, new Vector2(0, 1), new Vector2(0, 1),
                       topLeft, new Vector2(700, 90));

            speakerImg = Img(rt, iconSpeaker, new Vector2(-310, 0),
                             new Vector2(72, 72));
            var sliderGo = new GameObject("Volume");
            var srt = sliderGo.AddComponent<RectTransform>();
            srt.SetParent(rt, false);
            Anchor(srt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                   new Vector2(-30, 0), new Vector2(440, 54));
            var track = Img(srt, sliderTrack, Vector2.zero,
                            new Vector2(440, 54), sliced: true);
            var fillArea = Rect(srt, "Fill Area");
            Stretch(fillArea, 8, 8);
            var fill = Img(fillArea, sliderFill, Vector2.zero,
                           Vector2.zero, sliced: true);
            Stretch(fill.rectTransform);
            var handleArea = Rect(srt, "Handle Slide Area");
            Stretch(handleArea, 20, 0);
            var knob = Img(handleArea, sliderKnob, Vector2.zero,
                           new Vector2(72, 72));
            var slider = sliderGo.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = knob.rectTransform;
            slider.targetGraphic = knob;
            slider.minValue = 0f; slider.maxValue = 1f;
            slider.value = AudioListener.volume;
            slider.onValueChanged.AddListener(SetVolume);

            var chip = ChipButton(rt, new Vector2(285, 0),
                                  new Vector2(180, 90));
            return row;
        }

        void LangChip(RectTransform safe)
        {
            var holder = new GameObject("LangChipHolder");
            var rt = holder.AddComponent<RectTransform>();
            rt.SetParent(safe, false);
            Anchor(rt, new Vector2(1, 1), new Vector2(1, 1),
                   new Vector2(-70, -60), new Vector2(180, 90));
            ChipButton(rt, Vector2.zero, new Vector2(180, 90));
        }

        Button ChipButton(Transform parent, Vector2 pos, Vector2 size)
        {
            var img = Img(parent, chipPlate, pos, size, sliced: true);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(ToggleLanguage);
            var icon = Img(img.transform, iconLanguage,
                           new Vector2(-42, 0), new Vector2(62, 62));
            icon.raycastTarget = false;
            var t = Label(img.transform, "EN", 34, Cream,
                          new Vector2(38, 0), new Vector2(96, 60));
            t.raycastTarget = false;
            langChipLabels.Add(t);
            return btn;
        }

        // 9-slice plate + separate icon (menu buttons)
        Button PlateButton(Transform parent, Sprite normal,
            Sprite pressed, Sprite icon, string en, string zh,
            int fontSize, Vector2 topLeft, Vector2 size, Action onClick)
        {
            var img = Img(parent, normal, Vector2.zero, size,
                          sliced: true);
            Anchor(img.rectTransform, new Vector2(0, 1),
                   new Vector2(0, 1), topLeft, size);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.spriteState = new SpriteState
                { pressedSprite = pressed, selectedSprite = normal };
            btn.onClick.AddListener(() => onClick());
            var ic = Img(img.transform, icon,
                         new Vector2(-size.x / 2 + 64, 0),
                         new Vector2(72, 72));
            ic.raycastTarget = false;
            var t = Label(img.transform, "", fontSize, Cream,
                          new Vector2(48, 0),
                          new Vector2(size.x - 150, size.y));
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            labels.Add((t, en, zh));
            return btn;
        }

        // combined art button: icon baked in, scale uniformly,
        // words sit in the blank right-hand area
        Button ComboButton(Transform parent, Sprite normal,
            Sprite pressed, string en, string zh, int fontSize,
            Vector2 pos, Vector2 size, Action onClick)
        {
            var img = Img(parent, normal, pos, size);   // Simple
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.spriteState = new SpriteState
                { pressedSprite = pressed, selectedSprite = normal };
            btn.onClick.AddListener(() => onClick());
            var t = Label(img.transform, "", fontSize, Cream,
                          new Vector2(size.x * 0.13f, 0),
                          new Vector2(size.x * 0.68f, size.y));
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            labels.Add((t, en, zh));
            return btn;
        }

        // ---------- small builders ----------
        GameObject FullScreen(RectTransform root, string name)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(root, false);
            Stretch(rt);
            return go;
        }

        static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stretch(RectTransform rt, float padX = 0,
                            float padY = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        static void Anchor(RectTransform rt, Vector2 anchor,
                           Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor; rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        Image Img(Transform parent, Sprite sprite, Vector2 pos,
                  Vector2 size, bool sliced = false,
                  bool stretch = false)
        {
            var go = new GameObject(sprite != null ? sprite.name : "Img");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            if (stretch) Stretch(rt);
            else Anchor(rt, new Vector2(0.5f, 0.5f),
                        new Vector2(0.5f, 0.5f), pos, size);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            img.preserveAspect = false;
            return img;
        }

        Text Label(Transform parent, string text, int size,
                   Color color, Vector2 pos, Vector2 box)
        {
            var go = new GameObject("Label");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            Anchor(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                   pos, box);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = Ink;
            outline.effectDistance = new Vector2(2, -2);
            return t;
        }
    }
}
