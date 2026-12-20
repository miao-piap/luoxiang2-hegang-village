using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Phone landscape touch layer (Docs/HUD-TOUCH-ART-MANIFEST.md):
    /// floating joystick bottom-left, fan of icon buttons bottom-right
    /// (attack / jump / dodge / swap / weapon), pause top-right.
    /// Icon-only, no text anywhere. Shown only on touch devices
    /// (mobile platform, or after the first real touch on a hybrid
    /// machine; keyboard use on non-mobile hides it again) and only
    /// while playing - menu/pause/result keep their own buttons.
    /// Every control feeds the same public calls the keyboard uses:
    /// HeroMotor2D.SetMoveInput/QueueJump/TryDash/SetDownHeld,
    /// MeleeCombat2D.QueueAttack, HeroSwap2D.TrySwap,
    /// WeaponSocket2D.SwapNext, GameFlow2D.PauseGame. Weapons stay
    /// earned by pickup: the weapon button only appears once the
    /// active hero has unlocked 2+ weapons.
    /// Layout numbers are the manifest dp values x2.4 on a 1920x1080
    /// reference canvas (800x360dp), anchors on the screen edges,
    /// everything inside Screen.safeArea.
    public class TouchControls2D : MonoBehaviour
    {
        [Header("Wiring (builder-assigned)")]
        public HeroMotor2D heroA, heroB;
        public MeleeCombat2D combatA, combatB;
        public HeroSwap2D swap;
        public GameFlow2D flow;
        public Hud2D hud;
        public TutorialHints2D hints;

        [Header("Button art (builder-assigned, HUDTouch/TouchControls)")]
        public Sprite btnAttack, btnAttackPressed;
        public Sprite btnJump, btnJumpPressed;
        public Sprite btnDodge, btnDodgePressed;
        public Sprite btnSwapLuo, btnSwapLuoPressed;
        public Sprite btnSwapXia, btnSwapXiaPressed;
        public Sprite btnWeapon, btnWeaponPressed;
        public Sprite btnPause, btnPausePressed;
        public Sprite joyBase, joyBaseActive, joyKnob, joyKnobPressed;
        public Sprite cooldownRing;
        [Header("Q11 guide + interact art (TouchControls)")]
        public Sprite guideRing, guidePulse, guideTap, guideArrow;
        public Sprite guideDrag, btnInteract, btnInteractPressed;

        const float Dp = 2.4f;              // 800x360dp -> 1920x1080
        const float JoyRadiusDp = 52f;
        const float DeadZone = 0.15f;
        const float DownThreshold = -0.55f; // stick pulled down = S key
        const float AttackRepeat = 0.12f;   // hold-to-attack cadence
                                            // (< 0.14s attack buffer)

        GameObject layer;
        RectTransform safeRoot, joyBaseRt, joyKnobRt;
        Image joyBaseImg, joyKnobImg, swapImg, swapRingImg, dodgeImg;
        TouchButton attackBtn, jumpBtn, dodgeBtn, swapBtn, weaponBtn,
                    pauseBtn, interactBtn;
        Image joyGuideDrag, guideArrowImg, guideTapImg;
        readonly System.Collections.Generic.Dictionary<TouchButton, Image>
            guideRings =
                new System.Collections.Generic.Dictionary<TouchButton, Image>();
        Image interactGuidePulse;
        int guideOverride = -1;   // test staging only
        Rect lastSafeArea;

        bool? forceVisible;
        bool touchSeen, layerOn, inputsLive;
        Vector2 joyValue;                   // dead-zoned -1..1
        bool joyHeld, attackHeld, jumpHeld;
        float attackTimer;
        HeroMotor2D lastMotor;
        int joyPointerId = int.MinValue;
        Vector2 joyOrigin;                  // canvas-local, safe root

        HeroMotor2D ActiveMotor =>
            swap != null && !swap.AActive ? heroB : heroA;
        MeleeCombat2D ActiveCombat =>
            swap != null && !swap.AActive ? combatB : combatA;

        // ---- test hooks ----
        public bool IsVisible => layer != null && layer.activeSelf;
        public bool ArtAssigned => btnAttack != null && btnJump != null
            && btnDodge != null && btnSwapLuo != null
            && btnSwapXia != null && btnWeapon != null
            && btnPause != null && joyBase != null && joyKnob != null;
        public Vector2 JoystickValue => joyValue;
        public bool WeaponButtonVisible =>
            weaponBtn != null && weaponBtn.gameObject.activeSelf;
        public bool SwapShowsXia =>
            swapImg != null && (swapImg.sprite == btnSwapXia
                                || swapImg.sprite == btnSwapXiaPressed);
        public GameObject AttackButtonGo =>
            attackBtn != null ? attackBtn.gameObject : null;
        public int TextLabelsDrawn => layer == null ? 0
            : layer.GetComponentsInChildren<Text>(true).Length;
        public static bool WeaponButtonShouldShow(int unlockedCount) =>
            unlockedCount >= 2;
        public void SetForceVisible(bool on) => forceVisible = on;
        public void ClearForceVisible() => forceVisible = null;

        /// Dead zone with rescale so output rises from 0, not 0.15.
        public static Vector2 ApplyDeadZone(Vector2 raw)
        {
            float m = raw.magnitude;
            if (m <= DeadZone) return Vector2.zero;
            return raw / m * Mathf.Clamp01((m - DeadZone) / (1f - DeadZone));
        }

        void Awake()
        {
            if (string.Join(" ", Environment.GetCommandLineArgs())
                    .Contains("luo2-touch"))
                forceVisible = true;
            BuildUi();
        }

        void Update()
        {
            DetectInputKind();
            bool want = (forceVisible ?? AutoVisible())
                        && (flow == null || flow.State == FlowState.Playing);
            if (want != layerOn)
            {
                layerOn = want;
                layer.SetActive(want);
                if (hud != null) hud.touchMode = want;
                if (hints != null) hints.touchMode = want;
                if (flow != null) flow.SetTouchPauseChipHidden(want);
                if (!want) ReleaseAll();
            }
            ApplySafeArea();
            if (!layerOn) return;
            inputsLive = true;
            ApplyJoystickToMotor();
            if (attackHeld)
            {
                attackTimer -= Time.deltaTime;
                if (attackTimer <= 0f)
                {
                    attackTimer = AttackRepeat;
                    ActiveCombat?.QueueAttack();
                }
            }
            RefreshDynamicButtons();
            RefreshGuides();
        }

        // Q11: guide overlay follows the current tutorial hint;
        // interact button + pulse only while a door is in reach.
        // Guides never eat touches (raycastTarget off).
        void RefreshGuides()
        {
            bool doorNear = Door2D.NearestInReach != null;
            if (interactBtn != null)
                interactBtn.gameObject.SetActive(doorNear);
            if (interactGuidePulse != null)
            {
                interactGuidePulse.gameObject.SetActive(doorNear);
                if (doorNear)
                {
                    float k = 1f + 0.18f * Mathf.Sin(
                        Time.unscaledTime * Mathf.PI * 2f / 0.9f);
                    interactGuidePulse.rectTransform.localScale =
                        Vector3.one * k;
                }
            }
            var hint = guideOverride >= 0
                ? (HintId)guideOverride
                : hints != null ? hints.Current : HintId.None;
            TouchButton target = hint switch
            {
                HintId.Jump => jumpBtn,
                HintId.DoubleJump => jumpBtn,
                HintId.Attack => attackBtn,
                HintId.Dodge => dodgeBtn,
                HintId.PerfectDodge => dodgeBtn,
                HintId.Swap => swapBtn,
                HintId.WeaponCycle => weaponBtn,
                _ => null,
            };
            ActiveGuideName = "";
            foreach (var kv in guideRings)
            {
                bool on = kv.Key == target
                          && kv.Key.gameObject.activeSelf;
                kv.Value.gameObject.SetActive(on);
                if (on)
                {
                    ActiveGuideName = "GuideRing";
                    float k = 1f + 0.06f * Mathf.Sin(
                        Time.unscaledTime * Mathf.PI * 2f / 1.1f);
                    kv.Value.rectTransform.localScale =
                        Vector3.one * k;
                }
            }
            if (joyGuideDrag != null)
            {
                bool on = hint == HintId.Move;
                joyGuideDrag.gameObject.SetActive(on);
                if (on) ActiveGuideName = "GuideDrag";
            }
            if (guideTapImg != null)
            {
                bool on = hint == HintId.Pickup;
                guideTapImg.gameObject.SetActive(on);
                if (on) ActiveGuideName = "GuideTap";
            }
            if (guideArrowImg != null)
            {
                bool on = target != null
                          && target.gameObject.activeSelf;
                guideArrowImg.gameObject.SetActive(on);
                if (on)
                {
                    var brt = (RectTransform)target.transform;
                    guideArrowImg.rectTransform.anchorMin =
                        brt.anchorMin;
                    guideArrowImg.rectTransform.anchorMax =
                        brt.anchorMax;
                    float bob = Mathf.Sin(
                        Time.unscaledTime * 4f) * 6f * Dp / 2.4f;
                    guideArrowImg.rectTransform.anchoredPosition =
                        brt.anchoredPosition
                        + new Vector2(0f, 64f * Dp + bob);
                    if (ActiveGuideName.Length == 0)
                        ActiveGuideName = "GuideArrow";
                }
            }
            if (doorNear && ActiveGuideName.Length == 0)
                ActiveGuideName = "GuidePulse";
        }

        bool AutoVisible() =>
            Application.isMobilePlatform || touchSeen;

        void DetectInputKind()
        {
            
            var ts = Touchscreen.current;
            if (ts != null && ts.primaryTouch.press.isPressed)
                touchSeen = true;
            // hybrid laptop: keyboard use puts the touch layer away
            if (!Application.isMobilePlatform && touchSeen
                && !joyHeld && !attackHeld)
            {
                var kb = Keyboard.current;
                if (kb != null && kb.anyKey.wasPressedThisFrame)
                    touchSeen = false;
            }
        }

        // ---------- input actions (pointer handlers + tests) ----------
        public void SimulateJoystick(Vector2 value)
        {
            joyHeld = true;
            joyValue = ApplyDeadZone(Vector2.ClampMagnitude(value, 1f));
            ShowJoystickAtHome();
            UpdateKnobVisual();
        }

        public void SimulateJoystickRelease() => ReleaseJoystick();

        public void PressAttack(bool down)
        {
            attackHeld = down;
            if (down)
            {
                attackTimer = AttackRepeat;
                ActiveCombat?.QueueAttack();
            }
        }

        public void PressJump(bool down)
        {
            jumpHeld = down;
            var m = ActiveMotor;
            if (m == null) return;
            m.SetJumpHeld(down);
            if (down) m.QueueJump();
        }

        public void PressDodge() => ActiveMotor?.TryDash();
        public void PressSwap() => swap?.TrySwap();

        public void PressWeapon()
        {
            var socket = ActiveMotor != null
                ? ActiveMotor.GetComponentInChildren<WeaponSocket2D>()
                : null;
            socket?.SwapNext();
        }

        public void PressPause() => flow?.PauseGame();

        /// Q11 interact (door): same call the E key makes.
        public void PressInteract() =>
            Door2D.NearestInReach?.Interact();
        public bool GuideArtAssigned => guideRing != null
            && guidePulse != null && guideTap != null
            && guideArrow != null && guideDrag != null
            && btnInteract != null && btnInteractPressed != null;
        public bool InteractButtonVisible =>
            interactBtn != null
            && interactBtn.gameObject.activeSelf;
        public string ActiveGuideName { get; private set; } = "";
        /// Test staging: force one hint's guide on screen.
        public void DebugShowGuide(int hintId) =>
            guideOverride = hintId;

        void ReleaseJoystick()
        {
            joyHeld = false;
            joyPointerId = int.MinValue;
            joyValue = Vector2.zero;
            if (joyBaseImg != null)
            {
                joyBaseImg.sprite = joyBase;
                joyBaseImg.color = new Color(1, 1, 1, 0.75f);
                joyKnobImg.sprite = joyKnob;
                joyKnobImg.color = new Color(1, 1, 1, 0.75f);
                joyKnobRt.anchoredPosition = Vector2.zero;
                PlaceJoystickHome();
            }
        }

        void ReleaseAll()
        {
            if (!inputsLive && lastMotor == null) return;
            inputsLive = false;
            attackHeld = false;
            if (jumpHeld && lastMotor != null)
                lastMotor.SetJumpHeld(false);
            jumpHeld = false;
            ReleaseJoystick();
            if (lastMotor != null)
            {
                lastMotor.touchMoveActive = false;
                lastMotor.SetMoveInput(0f);
                lastMotor.SetDownHeld(false);
                lastMotor = null;
            }
        }

        void ApplyJoystickToMotor()
        {
            var m = ActiveMotor;
            if (m != lastMotor)
            {
                if (lastMotor != null)
                {
                    lastMotor.touchMoveActive = false;
                    lastMotor.SetMoveInput(0f);
                    lastMotor.SetDownHeld(false);
                    if (jumpHeld) lastMotor.SetJumpHeld(false);
                }
                lastMotor = m;
                if (jumpHeld && m != null) m.SetJumpHeld(true);
            }
            if (m == null) return;
            // while the stick is held the keyboard must not zero it
            m.touchMoveActive = joyHeld;
            if (joyHeld)
            {
                m.SetMoveInput(joyValue.x);
                m.SetDownHeld(joyValue.y < DownThreshold);
            }
            else m.SetDownHeld(false);
        }

        void RefreshDynamicButtons()
        {
            // swap button always shows the OTHER hero + cooldown ring
            bool aActive = swap == null || swap.AActive;
            var normal = aActive ? btnSwapXia : btnSwapLuo;
            var pressed = aActive ? btnSwapXiaPressed : btnSwapLuoPressed;
            swapBtn.normalSprite = normal;
            swapBtn.pressedSprite = pressed;
            if (!swapBtn.IsDown) swapImg.sprite = normal;
            float ratio = swap != null ? swap.CooldownRatio : 0f;
            swapRingImg.fillAmount = ratio;
            swapRingImg.gameObject.SetActive(ratio > 0.01f);
            swapImg.color = ratio > 0.01f
                ? new Color(0.55f, 0.55f, 0.6f) : Color.white;
            // dodge greys out with no charges left
            var m = ActiveMotor;
            dodgeImg.color = m != null && m.DashCharges <= 0
                ? new Color(0.55f, 0.55f, 0.6f) : Color.white;
            // weapon button only once 2+ weapons are earned
            int unlocked = 0;
            var socket = m != null
                ? m.GetComponentInChildren<WeaponSocket2D>() : null;
            if (socket != null)
                foreach (var w in socket.weapons)
                    if (w.unlocked) unlocked++;
            weaponBtn.gameObject.SetActive(
                WeaponButtonShouldShow(unlocked));
        }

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
            var canvasGo = new GameObject("TouchCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;   // under GameFlow (100)
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            layer = new GameObject("TouchLayer");
            var layerRt = layer.AddComponent<RectTransform>();
            layerRt.SetParent(canvasGo.transform, false);
            Stretch(layerRt);
            safeRoot = Rect(layerRt, "SafeArea");
            Stretch(safeRoot);

            // joystick touch zone: left 45%, lower 78% (clear of HUD)
            var zone = Rect(safeRoot, "JoystickZone");
            zone.anchorMin = Vector2.zero;
            zone.anchorMax = new Vector2(0.45f, 0.78f);
            zone.offsetMin = zone.offsetMax = Vector2.zero;
            var zoneImg = zone.gameObject.AddComponent<Image>();
            zoneImg.color = new Color(0, 0, 0, 0);
            // alpha-0 graphics are mesh-culled by default and
            // GraphicRaycaster skips culled graphics: without
            // this the invisible touch zone never receives taps
            zoneImg.canvasRenderer.cullTransparentMesh = false;
            zone.gameObject.AddComponent<JoystickZone>().owner = this;

            // floating joystick visuals (faint home position when idle)
            joyBaseRt = Rect(safeRoot, "JoyBase");
            joyBaseRt.anchorMin = joyBaseRt.anchorMax = Vector2.zero;
            joyBaseRt.sizeDelta = Vector2.one * (JoyRadiusDp * 2f * Dp);
            joyBaseImg = joyBaseRt.gameObject.AddComponent<Image>();
            joyBaseImg.sprite = joyBase;
            joyBaseImg.raycastTarget = false;
            joyKnobRt = Rect(joyBaseRt, "JoyKnob");
            joyKnobRt.anchorMin = joyKnobRt.anchorMax =
                new Vector2(0.5f, 0.5f);
            joyKnobRt.sizeDelta = Vector2.one * (46f * Dp);
            joyKnobImg = joyKnobRt.gameObject.AddComponent<Image>();
            joyKnobImg.sprite = joyKnob;
            joyKnobImg.raycastTarget = false;
            PlaceJoystickHome();
            ReleaseJoystick();

            // right-hand fan (manifest centres, dp from right/bottom)
            attackBtn = MakeButton("BtnAttack", btnAttack,
                btnAttackPressed, 84, 72, 72,
                down => PressAttack(down));
            jumpBtn = MakeButton("BtnJump", btnJump, btnJumpPressed,
                72, 168, 64, down => PressJump(down));
            dodgeBtn = MakeButton("BtnDodge", btnDodge, btnDodgePressed,
                64, 232, 72, down => { if (down) PressDodge(); });
            dodgeImg = dodgeBtn.GetComponent<Image>();
            swapBtn = MakeButton("BtnSwap", btnSwapXia,
                btnSwapXiaPressed, 64, 72, 168,
                down => { if (down) PressSwap(); });
            swapImg = swapBtn.GetComponent<Image>();
            var ringRt = Rect((RectTransform)swapBtn.transform,
                              "CooldownRing");
            Stretch(ringRt);
            swapRingImg = ringRt.gameObject.AddComponent<Image>();
            swapRingImg.sprite = cooldownRing;
            swapRingImg.type = Image.Type.Filled;
            swapRingImg.fillMethod = Image.FillMethod.Radial360;
            swapRingImg.fillOrigin = (int)Image.Origin360.Top;
            swapRingImg.fillClockwise = true;
            swapRingImg.color = new Color(0.1f, 0.08f, 0.14f, 0.6f);
            swapRingImg.raycastTarget = false;
            weaponBtn = MakeButton("BtnWeapon", btnWeapon,
                btnWeaponPressed, 56, 168, 156,
                down => { if (down) PressWeapon(); });
            weaponBtn.gameObject.SetActive(false);
            // pause top-right (manifest: centre 34dp right, 36dp top)
            pauseBtn = MakeButton("BtnPause", btnPause, btnPausePressed,
                52, 40, -40, down => { if (down) PressPause(); },
                topRight: true);
            // Q11 interact: above the attack button, only while
            // an interactable (door) is in reach
            interactBtn = MakeButton("BtnInteract", btnInteract,
                btnInteractPressed, 56, 168, 232,
                down => { if (down) PressInteract(); });
            interactBtn.gameObject.SetActive(false);
            BuildGuides();
            layer.SetActive(false);
        }

        Image MakeGuide(Transform parent, Sprite sprite,
                        Vector2 sizeDp, string name)
        {
            var rt = Rect(parent, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sizeDp * Dp;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            rt.gameObject.SetActive(false);
            return img;
        }

        void BuildGuides()
        {
            // ring = target button diameter x1.35, breathing
            foreach (var (btn, size) in new[]
                     {
                         (attackBtn, 84f), (jumpBtn, 72f),
                         (dodgeBtn, 60f), (swapBtn, 64f),
                         (weaponBtn, 56f),
                     })
                guideRings[btn] = MakeGuide(btn.transform,
                    guideRing, Vector2.one * size * 1.35f,
                    "GuideRing");
            interactGuidePulse = MakeGuide(interactBtn.transform,
                guidePulse, Vector2.one * 56f * 1.6f,
                "GuidePulse");
            joyGuideDrag = MakeGuide(joyBaseRt, guideDrag,
                new Vector2(104f, 64f), "GuideDrag");
            guideTapImg = MakeGuide(safeRoot, guideTap,
                Vector2.one * 72f, "GuideTap");
            guideTapImg.rectTransform.anchorMin =
                guideTapImg.rectTransform.anchorMax =
                    new Vector2(0.5f, 0.35f);
            guideArrowImg = MakeGuide(safeRoot, guideArrow,
                Vector2.one * 52f, "GuideArrow");
        }

        TouchButton MakeButton(string name, Sprite normal,
            Sprite pressed, float sizeDp, float fromRightDp,
            float fromBottomDp, Action<bool> onPress,
            bool topRight = false)
        {
            var rt = Rect(safeRoot, name);
            var anchor = topRight ? new Vector2(1, 1) : new Vector2(1, 0);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.one * (sizeDp * Dp);
            rt.anchoredPosition = new Vector2(-fromRightDp * Dp,
                                              fromBottomDp * Dp);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = normal;
            // Hit area 6dp larger per side than the art (manifest).
            // Image.raycastPadding did not expand the hit rect in
            // practice (autotest raycast 5px below the art hit
            // nothing), so use a transparent HitArea child sized
            // art+12dp: pointer events bubble up to TouchButton.
            var hitRt = Rect(rt, "HitArea");
            hitRt.anchorMin = hitRt.anchorMax = new Vector2(0.5f, 0.5f);
            hitRt.pivot = new Vector2(0.5f, 0.5f);
            hitRt.sizeDelta = Vector2.one * ((sizeDp + 12f) * Dp);
            hitRt.anchoredPosition = Vector2.zero;
            var hitImg = hitRt.gameObject.AddComponent<Image>();
            hitImg.color = new Color(0, 0, 0, 0);
            hitImg.raycastTarget = true;
            // same culling trap as the joystick zone above: an
            // alpha-0 Image is culled and raycasts skip it
            hitImg.canvasRenderer.cullTransparentMesh = false;
            var btn = rt.gameObject.AddComponent<TouchButton>();
            btn.normalSprite = normal;
            btn.pressedSprite = pressed;
            btn.onPress = onPress;
            return btn;
        }

        void PlaceJoystickHome()
        {
            // idle home: centre 118dp from left, 96dp from bottom
            joyBaseRt.anchoredPosition =
                new Vector2(104f * Dp, 88f * Dp);
            joyOrigin = joyBaseRt.anchoredPosition;
        }

        void ShowJoystickAtHome()
        {
            PlaceJoystickHome();
            joyBaseImg.sprite = joyBaseActive != null
                ? joyBaseActive : joyBase;
            joyBaseImg.color = Color.white;
            joyKnobImg.sprite = joyKnobPressed;
            joyKnobImg.color = Color.white;
        }

        void UpdateKnobVisual()
        {
            float r = JoyRadiusDp * Dp;
            joyKnobRt.anchoredPosition = joyValue * r;
        }

        void ApplySafeArea()
        {
            var area = Screen.safeArea;
            if (area == lastSafeArea || safeRoot == null) return;
            lastSafeArea = area;
            safeRoot.anchorMin = new Vector2(area.x / Screen.width,
                                             area.y / Screen.height);
            safeRoot.anchorMax = new Vector2(
                (area.x + area.width) / Screen.width,
                (area.y + area.height) / Screen.height);
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
        }

        static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        // ---------- pointer handling ----------
        void OnJoystickDown(PointerEventData e)
        {
            if (joyHeld) return;
            joyPointerId = e.pointerId;
            joyHeld = true;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    safeRoot, e.position, e.pressEventCamera,
                    out var local))
            {
                // floating origin where the thumb lands, kept on screen
                float r = JoyRadiusDp * Dp;
                var size = safeRoot.rect.size;
                joyOrigin = new Vector2(
                    Mathf.Clamp(local.x, r * 0.6f, size.x * 0.55f),
                    Mathf.Clamp(local.y, r * 0.6f, size.y - r * 0.6f));
                joyBaseRt.anchoredPosition = joyOrigin;
            }
            joyBaseImg.sprite = joyBaseActive != null
                ? joyBaseActive : joyBase;
            joyBaseImg.color = Color.white;
            joyKnobImg.sprite = joyKnobPressed;
            joyKnobImg.color = Color.white;
            OnJoystickDrag(e);
        }

        void OnJoystickDrag(PointerEventData e)
        {
            if (!joyHeld || e.pointerId != joyPointerId) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    safeRoot, e.position, e.pressEventCamera,
                    out var local)) return;
            float r = JoyRadiusDp * Dp;
            Vector2 delta = local - joyOrigin;
            if (delta.magnitude > r)
            {
                // thumb slid past the rim: base follows, still full tilt
                joyOrigin += delta - delta.normalized * r;
                joyBaseRt.anchoredPosition = joyOrigin;
                delta = delta.normalized * r;
            }
            joyValue = ApplyDeadZone(delta / r);
            joyKnobRt.anchoredPosition = delta;
        }

        void OnJoystickUp(PointerEventData e)
        {
            if (e.pointerId != joyPointerId) return;
            ReleaseJoystick();
        }

        class JoystickZone : MonoBehaviour, IPointerDownHandler,
            IDragHandler, IPointerUpHandler
        {
            public TouchControls2D owner;
            public void OnPointerDown(PointerEventData e) =>
                owner.OnJoystickDown(e);
            public void OnDrag(PointerEventData e) =>
                owner.OnJoystickDrag(e);
            public void OnPointerUp(PointerEventData e) =>
                owner.OnJoystickUp(e);
        }

        /// One fan button: pressed sprite the same frame the finger
        /// lands, stays pressed if the thumb slides off, releases on
        /// lift. Tracked by pointerId so buttons work multi-touch
        /// alongside the joystick.
        class TouchButton : MonoBehaviour, IPointerDownHandler,
            IPointerUpHandler
        {
            public Sprite normalSprite, pressedSprite;
            public Action<bool> onPress;
            public bool IsDown { get; private set; }
            int pointerId = int.MinValue;
            Image img;

            void Awake() => img = GetComponent<Image>();

            public void OnPointerDown(PointerEventData e)
            {
                if (IsDown) return;
                IsDown = true;
                pointerId = e.pointerId;
                if (pressedSprite != null) img.sprite = pressedSprite;
                onPress?.Invoke(true);
            }

            public void OnPointerUp(PointerEventData e)
            {
                if (!IsDown || e.pointerId != pointerId) return;
                IsDown = false;
                pointerId = int.MinValue;
                if (normalSprite != null) img.sprite = normalSprite;
                onPress?.Invoke(false);
            }

            void OnDisable()
            {
                if (!IsDown) return;
                IsDown = false;
                pointerId = int.MinValue;
                if (img != null && normalSprite != null)
                    img.sprite = normalSprite;
                onPress?.Invoke(false);
            }
        }
    }
}
