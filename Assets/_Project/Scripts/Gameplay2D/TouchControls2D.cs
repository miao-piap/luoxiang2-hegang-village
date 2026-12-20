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
    public partial class TouchControls2D : MonoBehaviour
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
        // true only while the stick itself is holding Down:
        // the touch layer must never clear a DownHeld it did
        // not set (keyboard/scripted input shares that flag,
        // clearing it every frame ate Luo's air slam)
        bool touchDownOwned;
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
                if (want) CanvasDepth2D.Refresh(layer);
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
                SetTouchDown(lastMotor, false);
                lastMotor = null;
            }
        }

        void SetTouchDown(HeroMotor2D m, bool down)
        {
            if (down)
            {
                touchDownOwned = true;
                m.SetDownHeld(true);
            }
            else if (touchDownOwned)
            {
                touchDownOwned = false;
                m.SetDownHeld(false);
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
                    SetTouchDown(lastMotor, false);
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
                SetTouchDown(m, joyValue.y < DownThreshold);
            }
            else SetTouchDown(m, false);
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

    }
}
