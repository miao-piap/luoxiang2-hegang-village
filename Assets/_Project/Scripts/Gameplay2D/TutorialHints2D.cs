using System.Collections.Generic;
using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    public enum HintId
    {
        None, Move, Jump, Pickup, Attack, Dodge, Swap,
        WeaponCycle, DoubleJump, Slam, PerfectDodge
    }

    /// Contextual tutorial: one small icon at a time, shown only
    /// when the situation first calls for it, gone the moment the
    /// player does it right (HintDone flash), then remembered via
    /// SaveService so it never nags again. No text boxes; desktop
    /// shows the action icon + a blank keycap with the key glyph.
    /// Game never pauses and input is never locked for a hint.
    /// Icons: Art2D/Tutorial (see Docs/TUTORIAL-ART-MANIFEST.md).
    public class TutorialHints2D : MonoBehaviour
    {
        [Header("Hint icons (builder-assigned)")]
        public Texture2D hintMove, hintJump, hintPickup, hintAttack;
        public Texture2D hintDodge, hintSwap, hintWeaponCycle;
        public Texture2D hintDoubleJump, hintSlam;
        public Texture2D hintPointer, hintDone, keycap, keycapWide;
        // Q11 completion batch: plate behind icon+keycap, mouse
        // glyph beside the desktop attack hint, perfect-dodge
        // hint. HoldCharge art is loaded but has no trigger yet:
        // there is no hold-charge mechanic to teach (attack hold
        // is repeat swings), showing it would lie.
        public Texture2D hintPerfectDodge, hintPlate, hintMouseLeft;
        public Texture2D hintHoldCharge;

        [Header("Wiring (bootstrap)")]
        public HeroMotor2D heroA, heroB;
        public MeleeCombat2D combatA, combatB;
        public HeroSwap2D swap;
        public bool touchMode;   // touch layer on: no desktop keycap
        public Transform[] enemies = new Transform[0];

        public HintId Current { get; private set; } = HintId.None;
        public int LearnedCount => learned.Count;
        public int SwingCount => swingCount;
        public bool IsLearned(HintId id) => learned.Contains(id);
        public bool IconsAssigned => hintMove != null && hintAttack != null
                                     && hintDone != null
                                     && hintPerfectDodge != null
                                     && hintPlate != null
                                     && hintMouseLeft != null
                                     && hintHoldCharge != null;
        /// Q11: an enemy telegraph is up - the hint fades and
        /// drops so the warning is never covered.
        public bool TelegraphSuppressed { get; private set; }
        public float CurrentAlpha { get; private set; }

        readonly HashSet<HintId> learned = new HashSet<HintId>();
        WeaponUnlock2D[] pickups = new WeaponUnlock2D[0];
        Vector3 startPosA, startPosB;
        float shownAt, doneFlashT;
        HintId doneFlashId = HintId.None;
        int swingCount, weaponsUnlocked;
        bool wired;

        HeroMotor2D Active => swap != null && !swap.AActive ? heroB : heroA;
        MeleeCombat2D ActiveCombat =>
            swap != null && !swap.AActive ? combatB : combatA;


        public void ClearLearnedForTest()
        {
            SaveService.ClearHintsForTest();
            learned.Clear();
        }

        void Start()
        {
            foreach (HintId id in System.Enum.GetValues(typeof(HintId)))
                if (id != HintId.None
                    && SaveService.HintLearned(id))
                    learned.Add(id);
            pickups = FindObjectsByType<WeaponUnlock2D>(
                FindObjectsSortMode.None);
            foreach (var h in FindObjectsByType<HeroHealth2D>(
                         FindObjectsSortMode.None))
                h.OnPerfectDodge += _ => Learn(HintId.PerfectDodge);
            if (heroA != null) startPosA = heroA.transform.position;
            if (heroB != null) startPosB = heroB.transform.position;
            Wire();
        }

        void Wire()
        {
            if (wired) return;
            wired = true;
            foreach (var m in new[] { heroA, heroB })
            {
                if (m == null) continue;
                m.Jumped += () => Learn(HintId.Jump);
                m.DoubleJumped += () => Learn(HintId.DoubleJump);
                m.Dashed += () => Learn(HintId.Dodge);
                m.SlamLanded += () => Learn(HintId.Slam);
            }
            foreach (var c in new[] { combatA, combatB })
            {
                if (c == null) continue;
                c.OnSwing += (heavy, step, facing) =>
                {
                    swingCount++;
                    if (swingCount >= 2) Learn(HintId.Attack); // key action: twice
                };
            }
            if (swap != null) swap.OnSwap += (a, cancel) => Learn(HintId.Swap);
            WeaponUnlock2D.OnWeaponUnlocked += OnUnlocked;
            foreach (var h in new[] { heroA, heroB })
            {
                var socket = h != null
                    ? h.GetComponentInChildren<WeaponSocket2D>() : null;
                if (socket != null)
                    socket.OnChanged += entry =>
                    {
                        if (weaponsUnlocked >= 2 && entry != null
                            && entry.unlocked)
                            Learn(HintId.WeaponCycle);
                    };
            }
        }

        void OnDestroy() => WeaponUnlock2D.OnWeaponUnlocked -= OnUnlocked;

        void OnUnlocked(string id, string display)
        {
            weaponsUnlocked++;
            Learn(HintId.Pickup);
        }

        void Learn(HintId id)
        {
            if (learned.Contains(id)) return;
            learned.Add(id);
SaveService.MarkHintLearned(id);
            if (Current == id)
            {
                doneFlashId = id;
                doneFlashT = 0.45f;
                Current = HintId.None;
            }
        }

        float NearestEnemyDist()
        {
            float best = 999f;
            if (Active == null) return best;
            foreach (var e in enemies)
            {
                if (e == null || !e.gameObject.activeInHierarchy) continue;
                var npc = e.GetComponent<Npc2D>();
                if (npc != null && npc.IsDown) continue;
                best = Mathf.Min(best, Mathf.Abs(
                    e.position.x - Active.transform.position.x));
            }
            return best;
        }

        WeaponUnlock2D NearestPickup(float maxDist)
        {
            WeaponUnlock2D best = null;
            float bd = maxDist;
            if (Active == null) return null;
            foreach (var p in pickups)
            {
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                float d = Vector2.Distance(p.transform.position,
                                           Active.transform.position);
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        void Update()
        {
            if (doneFlashT > 0f) doneFlashT -= Time.unscaledDeltaTime;
            TelegraphSuppressed = false;
            foreach (var e in enemies)
            {
                if (e == null || !e.gameObject.activeInHierarchy)
                    continue;
                var npc = e.GetComponent<Npc2D>();
                if (npc != null && npc.TelegraphVisible)
                { TelegraphSuppressed = true; break; }
            }
            var active = Active;
            if (active == null) { Current = HintId.None; return; }

            // did the player just do the move hint by walking?
            if (!learned.Contains(HintId.Move))
            {
                float moved = Mathf.Max(
                    heroA != null ? Mathf.Abs(
                        heroA.transform.position.x - startPosA.x) : 0f,
                    heroB != null ? Mathf.Abs(
                        heroB.transform.position.x - startPosB.x) : 0f);
                if (moved > 1.2f) Learn(HintId.Move);
            }

            // one hint at a time, most urgent context first
            HintId want = HintId.None;
            float enemyDist = NearestEnemyDist();
            if (!learned.Contains(HintId.Move)) want = HintId.Move;
            else if (!learned.Contains(HintId.Pickup)
                     && NearestPickup(3.4f) != null) want = HintId.Pickup;
            else if (!learned.Contains(HintId.Attack)
                     && weaponsUnlocked > 0 && enemyDist < 3.2f)
                want = HintId.Attack;
            else if (!learned.Contains(HintId.Dodge) && enemyDist < 2.4f)
                want = HintId.Dodge;
            else if (!learned.Contains(HintId.PerfectDodge)
                     && learned.Contains(HintId.Dodge)
                     && enemyDist < 2.6f)
                want = HintId.PerfectDodge;
            else if (!learned.Contains(HintId.Swap)
                     && active.transform.position.x > 20f)
                want = HintId.Swap;
            else if (!learned.Contains(HintId.Jump)
                     && active.IsGrounded
                     && active.transform.position.x > 4.6f)
                want = HintId.Jump;
            else if (!learned.Contains(HintId.DoubleJump)
                     && !active.IsGrounded
                     && active.transform.position.y > 1.6f)
                want = HintId.DoubleJump;
            else if (!learned.Contains(HintId.Slam)
                     && swap != null && swap.AActive
                     && !active.IsGrounded && enemyDist < 2.6f)
                want = HintId.Slam;
            else if (!learned.Contains(HintId.WeaponCycle)
                     && weaponsUnlocked >= 2)
                want = HintId.WeaponCycle;

            if (want != Current)
            {
                Current = want;
                shownAt = Time.unscaledTime;
            }
        }

        Texture2D IconFor(HintId id) => id switch
        {
            HintId.Move => hintMove,
            HintId.Jump => hintJump,
            HintId.Pickup => hintPickup,
            HintId.Attack => hintAttack,
            HintId.Dodge => hintDodge,
            HintId.Swap => hintSwap,
            HintId.WeaponCycle => hintWeaponCycle,
            HintId.DoubleJump => hintDoubleJump,
            HintId.Slam => hintSlam,
            HintId.PerfectDodge => hintPerfectDodge,
            _ => null,
        };

        // desktop key glyph shown on the blank keycap ("" = wide cap)
        static string KeyFor(HintId id) => id switch
        {
            HintId.Move => "A D",
            HintId.Jump => "Space",
            HintId.Attack => "J",
            HintId.Dodge => "Shift",
            HintId.Swap => "Tab",
            HintId.WeaponCycle => "Q",
            HintId.DoubleJump => "Space",
            HintId.Slam => "S+J",
            HintId.PerfectDodge => "Shift",
            _ => "",
        };

        void OnGUI()
        {
            GUI.depth = 10;   // under HUD (depth 0) GUI elements
            HintId show = doneFlashT > 0f ? doneFlashId : Current;
            if (show == HintId.None) return;
            var icon = doneFlashT > 0f ? hintDone : IconFor(show);
            if (icon == null) return;

            float age = Time.unscaledTime - shownAt;
            float alpha = doneFlashT > 0f
                ? Mathf.Clamp01(doneFlashT / 0.45f)
                : age > 8f ? 0.4f : Mathf.Clamp01(age / 0.25f);
            // telegraph up: hint steps back (fade + sink) so the
            // warning badge/ground edge always read first
            if (TelegraphSuppressed && doneFlashT <= 0f)
                alpha *= 0.25f;
            CurrentAlpha = alpha;
            float bob = Mathf.Sin(Time.unscaledTime * 4f) * 5f;
            const float size = 88f;

            Vector2 center;
            var pickup = show == HintId.Pickup ? NearestPickup(4f) : null;
            if (pickup != null && Camera.main != null)
            {
                // world-anchored: floats over the weapon itself
                Vector3 sp = Camera.main.WorldToScreenPoint(
                    pickup.transform.position + Vector3.up * 1.15f);
                center = new Vector2(sp.x, Screen.height - sp.y + bob);
            }
            else
            {
                center = new Vector2(Screen.width / 2f,
                                     Screen.height - 168f + bob
                                     + (TelegraphSuppressed
                                        ? 36f : 0f));
            }

            // translucent plate behind icon + keycap (Q11)
            if (hintPlate != null)
            {
                GUI.color = new Color(1, 1, 1, alpha * 0.75f);
                GUI.DrawTexture(
                    new Rect(center.x - 120, center.y - 58,
                             240, 176),
                    hintPlate, ScaleMode.StretchToFill, true);
            }

            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTexture(new Rect(center.x - size / 2, center.y - size / 2,
                                     size, size), icon,
                            ScaleMode.StretchToFill, true);
            if (hintPointer != null && doneFlashT <= 0f)
                GUI.DrawTexture(new Rect(center.x - 18, center.y + size / 2 - 4,
                                         36, 36), hintPointer,
                                ScaleMode.StretchToFill, true);
            GUI.color = Color.white;

            // keycap + key glyph under the icon (desktop only;
            // touch players get the icon alone, no floating letters)
            string key = KeyFor(show);
            if (!touchMode && key.Length > 0 && doneFlashT <= 0f)
            {
                bool wide = key.Length > 2;
                var cap = wide ? keycapWide : keycap;
                float w = wide ? 112f : 56f;
                var r = new Rect(center.x - w / 2, center.y + size / 2 + 18,
                                 w, 56f);
                if (cap != null)
                {
                    GUI.color = new Color(1, 1, 1, alpha);
                    GUI.DrawTexture(r, cap, ScaleMode.StretchToFill, true);
                }
                // desktop attack also shows the mouse glyph
                if (show == HintId.Attack && hintMouseLeft != null)
                {
                    GUI.color = new Color(1, 1, 1, alpha);
                    GUI.DrawTexture(
                        new Rect(r.x - 62, r.y, 56, 56),
                        hintMouseLeft, ScaleMode.StretchToFill,
                        true);
                }
                GUI.color = new Color(0.14f, 0.11f, 0.16f, alpha);
                GUI.Label(r, key, new GUIStyle(GUI.skin.label)
                {
                    fontSize = wide ? 20 : 24,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                });
                GUI.color = Color.white;
            }
        }
    }
}
