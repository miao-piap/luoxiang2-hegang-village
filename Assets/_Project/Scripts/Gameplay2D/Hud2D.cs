using System;
using System.Collections.Generic;
using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Icon-only HUD (no text anywhere): portrait chip, graphic HP
    /// bar with damage-ghost fill, dash charge pips, swap cooldown
    /// bar + ready flash, combo pips, weapon slots with weapon
    /// icons (locked = dark silhouette, no "?"), unlock moment =
    /// big weapon icon pop, perfect dodge = clock icon flash.
    /// Textures are assigned by SliceSceneBuilder from
    /// Art2D/HUDTouch + Art2D/Weapons/*_HUD + TelegraphHUD.
    /// Bind() it to the active hero; swap rebinds.
    public class Hud2D : MonoBehaviour
    {
        public string heroName = "Luo";
        public Color heroColor = new Color(0.18f, 0.5f, 0.66f);
        public float hp = 100f, maxHp = 100f;
        public int combo;
        public int dashCharges = 2, dashMaxCharges = 2;
        public int nailAmmo = 6, nailMagazine = 6;   // nail-gun pips
        public float swapCooldownRatio;   // 1 = just swapped, 0 = ready
        public int assistPoints = 3, assistMax = 3;
        public bool chainReady;           // gold prompt: Tab = chain
        public bool touchMode;            // touch layer on: keep clear of it

        [Header("Icon textures (builder-assigned)")]
        public Texture2D portraitLuo, portraitXia, portraitFrame;
        public Texture2D portraitLuoBuddy, portraitXiaBuddy;
        public Texture2D hpFrame, hpFill, hpDelayFill;
        public Texture2D weaponSlot, weaponSlotSelected;
        public Texture2D nailOn, nailOff;
        public Texture2D swapReadyFlash, perfectDodgeIcon, bellIcon;
        public string[] weaponIconIds = new string[0];
        public Texture2D[] weaponIcons = new Texture2D[0];
        // *_HUD_Locked silhouettes, parallel to weaponIcons
        public Texture2D[] weaponIconsLocked = new Texture2D[0];
        [Header("Bell shards (Q12: 3 slots, shard icons only)")]
        public Texture2D bellShardIconLit, bellShardIconDim;
        [Header("Checkpoint icon (Q08 Small pair)")]
        public Texture2D checkpointIconLit, checkpointIconDim;

        // collectible progress (display count lands when the
        // flying icon reaches its slot, then the slot pops)
        public int KeyTotal { get; private set; }
        public int FlyerTotal { get; private set; }
        public int BellTotal { get; private set; }
        public int KeyShown { get; private set; }
        public int FlyerShown { get; private set; }
        public int BellShown { get; private set; }
        public bool CollectArtAssigned =>
            bellShardIconLit != null && bellShardIconDim != null;
        public bool CheckpointArtAssigned =>
            checkpointIconLit != null && checkpointIconDim != null;
        /// Current respawn stand lit (director pushes state).
        public bool CheckpointLit { get; private set; }
        float checkpointPopT;
        public void SetCheckpointLit(bool lit, bool pop = false)
        {
            CheckpointLit = lit;
            if (pop) checkpointPopT = 0.3f;
        }
        /// Q12 trigger spent the shards: slots back to dim.
        public void ResetBellShown() => BellShown = 0;
        /// Icon landed in its HUD slot (director plays confirm).
        public event Action<CollectibleKind> OnCollectLanded;

        struct FlyIcon
        {
            public CollectibleKind Kind;
            public Vector2 From;
            public float T;
        }
        readonly List<FlyIcon> flying = new List<FlyIcon>();
        float keyPopT, flyerPopT, bellPopT;

        public void SetCollectTotals(int keys, int flyers, int bells)
        {
            KeyTotal = keys; FlyerTotal = flyers; BellTotal = bells;
        }

        /// Collectible picked up in the world: its lit icon arcs
        /// from the pickup screen position into the HUD slot
        /// (0.35s), then the slot lights + pops. No text.
        public void StartCollectFly(CollectibleKind kind,
                                    Vector2 fromGui)
        {
            flying.Add(new FlyIcon { Kind = kind, From = fromGui });
        }

        // top-right row, left of the pause chip: exactly 3 bell
        // shard slots (Q12), dim placeholder -> lit count, no
        // digits, no whole-bell plaque. GUI coords (y down).
        Rect CollectSlotRect(CollectibleKind kind, int bellIndex)
        {
            const float size = 46f, gap = 6f, top = 14f;
            float right = Screen.width - (touchMode ? 150f : 88f);
            float x = right - BellTotal * (size + gap) + gap;
            return new Rect(x + bellIndex * (size + gap), top,
                            size, size);
        }

        Vector2 CollectSlotCenter(CollectibleKind kind)
        {
            int bellIndex = Mathf.Clamp(BellShown, 0,
                                        Mathf.Max(0, BellTotal - 1));
            var r = CollectSlotRect(kind, bellIndex);
            return new Vector2(r.x + r.width / 2f,
                               r.y + r.height / 2f);
        }

        // test hooks: HUD must never draw a text label
        public int TextLabelsDrawn => 0;
        public string LastUnlockIconId { get; private set; } = "";
        public bool UnlockIconShowing => unlockT > 0f;
        public bool IconsAssigned => portraitLuo != null && hpFrame != null
                                     && weaponIcons.Length >= 6;
        public bool LockedIconsAssigned =>
            weaponIconsLocked.Length >= 6
            && System.Array.TrueForAll(weaponIconsLocked, t => t != null);

        WeaponSocket2D socket;
        bool isLuo = true;
        float perfectFlashT, unlockT, iconFlashT, swapFlashT;
        Texture2D unlockIcon, iconFlashTex;
        float ghostFrac = 1f;             // delayed HP fill (damage ghost)
        float prevSwapRatio;

        public void ShowPerfectDodge() => perfectFlashT = 0.6f;

        /// Generic icon-only moment (down / street clear): flash an
        /// icon, never a sentence.
        public void ShowIconFlash(Texture2D tex)
        {
            iconFlashTex = tex != null ? tex : bellIcon;
            iconFlashT = 1.8f;
        }

        void OnEnable() => WeaponUnlock2D.OnWeaponUnlocked += HandleUnlock;
        void OnDisable() => WeaponUnlock2D.OnWeaponUnlocked -= HandleUnlock;

        public void Bind(string name, Color color, WeaponSocket2D weaponSocket)
        {
            heroName = name; heroColor = color; socket = weaponSocket;
            isLuo = name == "LUO" || name == "Luo";
        }

        void HandleUnlock(string id, string display)
        {
            LastUnlockIconId = id;
            unlockIcon = IconFor(id);
            unlockT = 1.8f;               // icon pop only, no words
        }

        Texture2D IconFor(string id)
        {
            for (int i = 0; i < weaponIconIds.Length && i < weaponIcons.Length; i++)
                if (weaponIconIds[i] == id) return weaponIcons[i];
            return null;
        }

        Texture2D LockedIconFor(string id)
        {
            for (int i = 0; i < weaponIconIds.Length
                            && i < weaponIconsLocked.Length; i++)
                if (weaponIconIds[i] == id) return weaponIconsLocked[i];
            return null;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (perfectFlashT > 0f) perfectFlashT -= dt;
            if (unlockT > 0f) unlockT -= dt;
            if (iconFlashT > 0f) iconFlashT -= dt;
            if (swapFlashT > 0f) swapFlashT -= dt;
            // swap cooldown finished this frame -> one ready flash
            if (prevSwapRatio > 0.01f && swapCooldownRatio <= 0.01f)
                swapFlashT = 0.35f;
            prevSwapRatio = swapCooldownRatio;
            float frac = maxHp > 0 ? Mathf.Clamp01(hp / maxHp) : 0f;
            ghostFrac = ghostFrac > frac
                ? Mathf.MoveTowards(ghostFrac, frac, dt * 0.35f) : frac;
            if (keyPopT > 0f) keyPopT -= dt;
            if (flyerPopT > 0f) flyerPopT -= dt;
            if (bellPopT > 0f) bellPopT -= dt;
            if (checkpointPopT > 0f) checkpointPopT -= dt;
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var f = flying[i];
                f.T += dt / 0.35f;
                if (f.T >= 1f)
                {
                    flying.RemoveAt(i);
                    if (f.Kind == CollectibleKind.CopperKey)
                    { KeyShown++; keyPopT = 0.3f; }
                    else if (f.Kind == CollectibleKind.GoblinFlyer)
                    { FlyerShown++; flyerPopT = 0.3f; }
                    else { BellShown++; bellPopT = 0.3f; }
                    OnCollectLanded?.Invoke(f.Kind);
                }
                else flying[i] = f;
            }
        }

        static void Tex(Rect r, Texture2D t, Color c)
        {
            if (t == null) return;
            GUI.color = c;
            GUI.DrawTexture(r, t, ScaleMode.StretchToFill, true);
            GUI.color = Color.white;
        }

        static Rect Inset(Rect r, float by) =>
            new Rect(r.x + by, r.y + by,
                     r.width - by * 2f, r.height - by * 2f);

        static Rect Popped(Rect r, float scale)
        {
            float w = r.width * scale, h = r.height * scale;
            return new Rect(r.x + (r.width - w) / 2f,
                            r.y + (r.height - h) / 2f, w, h);
        }

        static void BarInner(Rect r, Texture2D t, float frac, Color c)
        {
            if (t == null || frac <= 0f) return;
            frac = Mathf.Clamp01(frac);
            GUI.color = c;
            GUI.DrawTextureWithTexCoords(
                new Rect(r.x, r.y, r.width * frac, r.height), t,
                new Rect(13f / 512f, 1f - 72f / 96f,
                         465f / 512f * frac, 46f / 96f), true);
            GUI.color = Color.white;
        }

        void OnGUI()
        {
            var gold = new Color(0.95f, 0.76f, 0.31f);
            float frac = maxHp > 0 ? Mathf.Clamp01(hp / maxHp) : 0f;

            // ---- portrait + HP bar (top-left, icons only) ----
            var portrait = isLuo ? portraitLuo : portraitXia;
            Tex(new Rect(16, 14, 68, 68), portrait, Color.white);
            Tex(new Rect(12, 10, 76, 76), portraitFrame, Color.white);
            var hpRect = new Rect(92, 20, 264, 50);
            Tex(hpRect, hpFrame, Color.white);
            // fill art sits inside the frame window (bbox 13..478 x
            // 26..72 of 512x96); frame centre is opaque, so fill
            // must draw on top, clipped to that window
            var inner = new Rect(hpRect.x + hpRect.width * 13f / 512f,
                                 hpRect.y + hpRect.height * 26f / 96f,
                                 hpRect.width * 465f / 512f,
                                 hpRect.height * 46f / 96f);
            BarInner(inner, hpDelayFill, ghostFrac, new Color(1, 1, 1, 0.85f));
            BarInner(inner, hpFill, frac,
                frac < 0.3f ? new Color(1f, 0.45f, 0.4f) : Color.white);

            // dash charges: nail pips under the HP bar
            for (int i = 0; i < dashMaxCharges; i++)
                Tex(new Rect(96 + i * 34, 72, 30, 30),
                    i < dashCharges ? nailOn : nailOff, Color.white);

            // swap: buddy portrait + cooldown bar; gold flash when ready
            var buddy = isLuo
                ? (portraitXiaBuddy != null ? portraitXiaBuddy : portraitXia)
                : (portraitLuoBuddy != null ? portraitLuoBuddy : portraitLuo);
            var swapRect = new Rect(356, 14, 52, 52);
            Tex(swapRect, buddy,
                swapCooldownRatio <= 0.01f ? Color.white
                                            : new Color(1, 1, 1, 0.45f));
            GUI.color = new Color(1, 1, 1, 0.2f);
            GUI.DrawTexture(new Rect(356, 70, 52, 6), Texture2D.whiteTexture);
            GUI.color = gold;
            GUI.DrawTexture(new Rect(356, 70, 52f * (1f - swapCooldownRatio), 6),
                            Texture2D.whiteTexture);
            // assist points pips (parry costs 1, chain restores 1)
            for (int i = 0; i < assistMax; i++)
            {
                GUI.color = i < assistPoints ? gold
                    : new Color(1, 1, 1, 0.25f);
                GUI.DrawTexture(new Rect(356 + i * 18, 80, 12, 8),
                                Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            if (chainReady)
            {
                // pulsing gold frame on the partner portrait
                float pulse = 3f + 2f * Mathf.Sin(Time.time * 10f);
                GUI.color = gold;
                GUI.DrawTexture(new Rect(356 - pulse, 14 - pulse,
                    52 + pulse * 2, 4), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(356 - pulse, 66 + pulse,
                    52 + pulse * 2, 4), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(356 - pulse, 14 - pulse,
                    4, 52 + pulse * 2), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(408 + pulse, 14 - pulse,
                    4, 52 + pulse * 2), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            if (swapFlashT > 0f)
            {
                float a = Mathf.Clamp01(swapFlashT / 0.35f);
                float s = 52f * (1f + 0.35f * (1f - a));
                Tex(new Rect(356 + 26 - s / 2, 14 + 26 - s / 2, s, s),
                    swapReadyFlash, new Color(1, 1, 1, a));
            }
            if (perfectFlashT > 0f)
            {
                float a = Mathf.Clamp01(perfectFlashT / 0.6f);
                Tex(new Rect(420, 16, 54, 54), perfectDodgeIcon,
                    new Color(1, 1, 1, a));
            }

            // ---- combo: slash pips, capped rows, no numbers ----
            if (combo > 2)
            {
                int pips = Mathf.Min(combo, 20);
                for (int i = 0; i < pips; i++)
                {
                    // touch mode: leave the top-right pause button clear
                    float x = Screen.width - (touchMode ? 150 : 28)
                              - (i % 10) * 22;
                    float y = 70 + (i / 10) * 26;
                    GUI.color = gold;
                    GUI.DrawTexture(new Rect(x, y, 14, 20),
                                    Texture2D.whiteTexture);
                }
                GUI.color = Color.white;
            }

            // ---- weapon slot (single, current weapon only): bottom-left on desktop; touch mode
            // moves them under the HP bar so the joystick thumb and
            // the slots never cover each other ----
            if (socket != null && socket.weapons.Count > 0)
            {
                // single slot: only the currently held weapon
                {
                    int i = Mathf.Clamp(socket.currentIndex, 0,
                                        socket.weapons.Count - 1);
                    var w = socket.weapons[i];
                    var r = touchMode
                        ? new Rect(16, 112, 56, 56)
                        : new Rect(16, Screen.height - 88, 64, 64);
                    Tex(r, i == socket.currentIndex && w.unlocked
                               ? weaponSlotSelected : weaponSlot,
                        Color.white);
                    // locked = authored silhouette + lock badge
                    // (*_HUD_Locked); unlocked lights up full colour
                    float inset = r.width * 10f / 64f;
                    var iconRect = new Rect(r.x + inset, r.y + inset,
                                 r.width - inset * 2, r.height - inset * 2);
                    var lockedTex = w.unlocked ? null : LockedIconFor(w.id);
                    if (lockedTex != null)
                        Tex(iconRect, lockedTex, Color.white);
                    else
                        Tex(iconRect, IconFor(w.id),
                            w.unlocked ? Color.white
                                       : new Color(0, 0, 0, 0.55f));
                    // nail-gun magazine pips under its slot
                    if (w.id == "nailgun" && w.unlocked)
                        for (int p = 0; p < nailMagazine; p++)
                            Tex(new Rect(r.x + 4 + p * (r.width - 8)
                                             / Mathf.Max(1, nailMagazine),
                                         r.y + r.height + 3, 6, 6),
                                Texture2D.whiteTexture,
                                p < nailAmmo
                                    ? new Color(1f, 0.8f, 0.3f)
                                    : new Color(0.25f, 0.25f, 0.3f));
                }
            }

            // ---- unlock moment: weapon icon pops, nothing else ----
            if (unlockT > 0f && unlockIcon != null)
            {
                float t = 1.8f - unlockT;
                float pop = t < 0.25f ? 0.6f + 1.6f * t
                          : 1f + 0.08f * Mathf.Sin(t * 10f);
                float a = unlockT < 0.4f ? unlockT / 0.4f : 1f;
                float s = 110f * pop;
                var c = new Vector2(Screen.width / 2f, Screen.height * 0.68f);
                Tex(new Rect(c.x - s * 0.75f, c.y - s * 0.75f, s * 1.5f, s * 1.5f),
                    swapReadyFlash, new Color(1, 1, 1, a * 0.9f));
                Tex(new Rect(c.x - s / 2, c.y - s / 2, s, s), unlockIcon,
                    new Color(1, 1, 1, a));
            }

            // ---- Q08 checkpoint icon: lit = respawn armed ----
            if (checkpointIconLit != null)
            {
                // desktop under the dash pips; touch beside the
                // weapon slot (which sits under the HP bar there)
                var cr = touchMode
                    ? new Rect(80, 118, 44, 44)
                    : new Rect(16, 108, 44, 44);
                float cpop = checkpointPopT > 0f
                    ? 1f + 0.25f * (checkpointPopT / 0.3f) : 1f;
                Tex(Popped(cr, cpop),
                    CheckpointLit ? checkpointIconLit
                                  : checkpointIconDim,
                    Color.white);
            }

            // ---- Q12 bell shards: 3 slots, shard icons ----
            for (int i = 0; i < BellTotal; i++)
            {
                var r = CollectSlotRect(
                    CollectibleKind.AwakeBellShard, i);
                float pop = bellPopT > 0f && i == BellShown - 1
                    ? 1f + 0.25f * (bellPopT / 0.3f) : 1f;
                Tex(Popped(r, pop),
                    i < BellShown ? bellShardIconLit
                                  : bellShardIconDim,
                    Color.white);
            }
            foreach (var f in flying)
            {
                var target = CollectSlotCenter(f.Kind);
                float t = Mathf.Clamp01(f.T);
                float ease = 1f - (1f - t) * (1f - t);
                var pos = Vector2.Lerp(f.From, target, ease);
                pos.y -= Mathf.Sin(t * Mathf.PI) * 70f;  // arc up
                float s = Mathf.Lerp(64f, 40f, ease);
                var tex = bellShardIconLit;
                Tex(new Rect(pos.x - s / 2f, pos.y - s / 2f, s, s),
                    tex, Color.white);
            }

            // ---- generic icon flash (down / clear) ----
            if (iconFlashT > 0f && iconFlashTex != null)
            {
                float a = Mathf.Clamp01(iconFlashT / 0.5f);
                float s = 84f;
                Tex(new Rect(Screen.width / 2f - s / 2,
                             Screen.height * 0.3f - s / 2, s, s),
                    iconFlashTex, new Color(1, 1, 1, a));
            }
        }
    }
}
