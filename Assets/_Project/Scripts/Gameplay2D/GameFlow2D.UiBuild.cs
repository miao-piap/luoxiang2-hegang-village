using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Luo2.Gameplay2D
{
    public partial class GameFlow2D
    {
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
            canvas.sortingOrder = SortingLayers.FlowOverlay;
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
            BuildMenuUpdate(safe);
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
    }
}
