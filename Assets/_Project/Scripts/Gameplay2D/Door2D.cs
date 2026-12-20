using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Luo2.Gameplay2D
{
    /// Interactive village door (Q09, DOOR-COLLECTIBLES-CHECK /
    /// DOOR-AUDIO manifests): closed -> half -> open frame swap
    /// on the same canvas/pivot (no jump), frame step 0.15s,
    /// latch at t=0, creak on the half frame, soft bump 0.02s
    /// after the open frame; closing plays the frames backwards
    /// with the close clip only (no extra latch). A locked door
    /// shows the brass lock icon on the centre seam and rattles
    /// (icon pop + door shake on the 0/0.13/0.26s knocks, 0.6s
    /// cooldown) - icon only, never floating text. Interact =
    /// E / W / Up near the door, or the touch BtnInteract (which
    /// fades in only while a door is in reach). This door starts
    /// locked; the hoe farmer guarding it holds the key, so his
    /// down event unlocks it (wired by SliceBootstrap2D) and the
    /// first opening drops a supply - a small exploration reward
    /// that teaches "locked things open" without a word.
    public class Door2D : MonoBehaviour
    {
        public Sprite closedSprite, halfSprite, openSprite;
        public Sprite lockIconSprite;
        public bool startLocked = true;
        public float frameStep = 0.15f;      // manifest nominal
        public float interactRange = 1.15f;

        public bool Locked { get; private set; }
        public bool IsOpen { get; private set; }
        public bool Animating { get; private set; }
        public bool HeroInReach { get; private set; }
        public int RattleCount { get; private set; }
        public int OpenCount { get; private set; }
        public string FrameName => sr != null && sr.sprite != null
            ? sr.sprite.name : "";
        public bool LockIconVisible =>
            lockSr != null && lockSr.enabled;
        public bool ArtAssigned => closedSprite != null
            && halfSprite != null && openSprite != null
            && lockIconSprite != null;
        /// First full opening (director drops the supply reward).
        public event Action<Door2D> OnFirstOpened;

        static Door2D nearestInReach;
        /// Touch BtnInteract target: the door the hero stands by.
        public static Door2D NearestInReach => nearestInReach;

        SpriteRenderer sr, lockSr;
        Vector3 basePos;
        float rattleCooldownUntil;
        bool rewardGiven;
        Coroutine anim;

        // Start, not Awake: VillageLevel assigns the sprites
        // after AddComponent, which fires Awake immediately
        void Start()
        {
            basePos = transform.position;
            sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = closedSprite;
            sr.sortingOrder = -58;   // wall scenery, behind heroes
            var lockGo = new GameObject("LockIcon");
            lockGo.transform.SetParent(transform, false);
            // centre seam, ~1.5u up, ~0.45u across (manifest)
            lockGo.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            lockGo.transform.localScale = Vector3.one * 0.45f;
            lockSr = lockGo.AddComponent<SpriteRenderer>();
            lockSr.sprite = lockIconSprite;
            lockSr.sortingOrder = -57;   // above door, below heroes
            Locked = startLocked;
            lockSr.enabled = Locked;
        }

        void OnDisable()
        {
            if (nearestInReach == this) nearestInReach = null;
        }

        void Update()
        {
            if (Time.timeScale <= 0f) return;   // menu/pause freeze
            HeroInReach = false;
            foreach (var m in HeroFinder2D.Motors)
            {
                if (!m.isActive) continue;
                Vector3 p = m.transform.position;
                if (Mathf.Abs(p.x - basePos.x) <= interactRange
                    && p.y < 1.1f)
                    HeroInReach = true;
            }
            if (HeroInReach) nearestInReach = this;
            else if (nearestInReach == this) nearestInReach = null;
            var kb = Keyboard.current;
            if (HeroInReach && kb != null
                && (kb.eKey.wasPressedThisFrame
                    || kb.wKey.wasPressedThisFrame
                    || kb.upArrowKey.wasPressedThisFrame))
                Interact();
        }

        /// The guard is down: lock drops with a latch click if
        /// the hero is close enough to hear it.
        public void Unlock()
        {
            if (!Locked) return;
            Locked = false;
            if (lockSr != null) lockSr.enabled = false;
            if (HeroInReach)
                SfxPlayer2D.Instance?.Play(SfxKind.DoorLatch);
            Debug.Log("[Slice] door unlocked");
        }

        public void Interact()
        {
            if (Animating) return;
            if (Locked)
            {
                if (Time.time < rattleCooldownUntil) return;
                rattleCooldownUntil = Time.time + 0.6f;
                RattleCount++;
                SfxPlayer2D.Instance?.Play(SfxKind.DoorLockedRattle);
                StartCoroutine(RattleShake());
                return;
            }
            anim = StartCoroutine(IsOpen ? CloseCo() : OpenCo());
        }

        float CreakPitch =>
            Mathf.Clamp(0.15f / Mathf.Max(0.05f, frameStep),
                        0.85f, 1.18f);

        IEnumerator OpenCo()
        {
            Animating = true;
            var sfx = SfxPlayer2D.Instance;
            sfx?.Play(SfxKind.DoorLatch);          // t=0, bolt slides
            yield return new WaitForSeconds(frameStep);
            sr.sprite = halfSprite;                // bolt clear, door moves
            sfx?.Play(SfxKind.DoorCreak, CreakPitch);
            yield return new WaitForSeconds(frameStep);
            sr.sprite = openSprite;
            yield return new WaitForSeconds(0.02f);
            sfx?.Play(SfxKind.DoorOpenBump);       // leaf meets the wall
            IsOpen = true;
            Animating = false;
            OpenCount++;
            if (!rewardGiven)
            {
                rewardGiven = true;
                OnFirstOpened?.Invoke(this);
            }
        }

        IEnumerator CloseCo()
        {
            Animating = true;
            var sfx = SfxPlayer2D.Instance;
            // close clip carries its own bolt thunk at +0.30s,
            // aligned with the closed frame; no latch on top
            sfx?.Play(SfxKind.DoorClose, CreakPitch);
            yield return new WaitForSeconds(frameStep);
            sr.sprite = halfSprite;
            yield return new WaitForSeconds(frameStep);
            sr.sprite = closedSprite;
            IsOpen = false;
            Animating = false;
        }

        IEnumerator RattleShake()
        {
            // three knocks at 0/0.13/0.26s in the clip: door and
            // lock icon shake/pop in time with them
            float t0 = Time.time;
            while (Time.time - t0 < 0.4f)
            {
                float t = Time.time - t0;
                float knock = Mathf.Max(
                    1f - Mathf.Abs(t - 0f) / 0.06f,
                    1f - Mathf.Abs(t - 0.13f) / 0.06f,
                    1f - Mathf.Abs(t - 0.26f) / 0.06f);
                knock = Mathf.Clamp01(knock);
                float dx = Mathf.Sin(t * 90f) * 0.012f * knock;
                transform.position = basePos + Vector3.right * dx;
                if (lockSr != null)
                    lockSr.transform.localScale =
                        Vector3.one * 0.45f * (1f + 0.18f * knock);
                yield return null;
            }
            transform.position = basePos;
            if (lockSr != null)
                lockSr.transform.localScale = Vector3.one * 0.45f;
        }
    }
}
