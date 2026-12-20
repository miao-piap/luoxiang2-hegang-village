using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// ZZZ-style tag team: ONLY ONE hero is on screen. The
    /// standby hero is hidden (no renderers/colliders/physics)
    /// and never follows as a buddy.
    /// - Tab: swap-in attack (Luo shockwave / Xia sliding
    ///   thrust) + i-frames, cancels outgoing recovery.
    /// - Gold (yellow) flash + Tab in the parry window:
    ///   Parry Assist - partner tags in, cancels the enemy
    ///   swing, builds big Daze. Costs 1 assist point.
    /// - Red flash + Tab: Dodge Assist - partner tags in and
    ///   evades away with i-frames. Free.
    /// - Heavy hit on a Dazed (poise-broken) enemy arms the
    ///   Chain Attack prompt; Tab sends the partner in with
    ///   a finisher-class chain blow, restoring 1 assist pt.
    public class HeroSwap2D : MonoBehaviour
    {
        public HeroMotor2D heroA, heroB;
        public MeleeCombat2D combatA, combatB;
        public string nameA = "Luo", nameB = "Xia";
        public Color colorA = new Color(0.18f, 0.5f, 0.66f);
        public Color colorB = new Color(0.17f, 0.24f, 0.39f);
        public CameraRig2D cameraRig;
        public Hud2D hud;
        public float swapCooldown = 1.5f;
        public float entryInvulnTime = 0.25f;
        public int assistMax = 3;
        public float parryWindow = 0.4f;   // last seconds of windup
        public float assistRange = 3.4f;

        public bool AActive { get; private set; } = true;
        public float CooldownRatio => Mathf.Clamp01(cooldownLeft / swapCooldown);
        public bool Ready => cooldownLeft <= 0f;
        public int SwapCount { get; private set; }
        public int AssistPoints { get; private set; } = 3;
        public int ParryAssistCount { get; private set; }
        public int DodgeAssistCount { get; private set; }
        public int ChainCount { get; private set; }
        public bool ChainReady => chainTarget != null
            && !chainTarget.IsDown && chainTarget.IsDazed
            && Time.time < chainUntil;
        public event Action<bool, bool> OnSwap; // aActive, wasCancel
        public event Action<Npc2D> OnChainAttack;
        public event Action<Npc2D> OnParryAssist;
        public event Action<Npc2D> OnDodgeAssist;

        float cooldownLeft;
        float assistRegenAt;
        Npc2D chainTarget;
        float chainUntil;
        readonly List<VillagerAttack2D> attackers =
            new List<VillagerAttack2D>();

        public void RegisterAttackers(
            IEnumerable<VillagerAttack2D> list)
        {
            attackers.Clear();
            if (list != null)
                foreach (var a in list) if (a != null) attackers.Add(a);
        }

        /// Heavy hit landed on a Dazed enemy: prompt the chain.
        public void ArmChain(Npc2D target)
        {
            if (target == null || target.IsDown) return;
            chainTarget = target;
            chainUntil = Time.time + 3f;
        }

        void Awake()
        {
            // standby hero is authored inactive in the scene so
            // it never renders beside the active hero (editor
            // captures / first frame); wake both, then hide the
            // standby's renderers before the first frame draws
            if (heroA != null) heroA.gameObject.SetActive(true);
            if (heroB != null) heroB.gameObject.SetActive(true);
            ApplyActive();
        }

        void Update()
        {
            cooldownLeft -= Time.deltaTime;
            if (AssistPoints < assistMax && Time.time >= assistRegenAt)
            {
                AssistPoints++;
                assistRegenAt = Time.time + 6f;
            }
            var kb = Keyboard.current;
            if (kb != null && kb.tabKey.wasPressedThisFrame) TrySwap();
        }

        public void ResetCooldown() => cooldownLeft = 0f;

        VillagerAttack2D TelegraphingEnemy(out TelegraphKind kind)
        {
            kind = TelegraphKind.None;
            var active = AActive ? heroA : heroB;
            if (active == null) return null;
            VillagerAttack2D best = null;
            float bestDist = assistRange;
            foreach (var a in attackers)
            {
                if (a == null || !a.IsWindingUp
                    || a.WindupRemaining > parryWindow) continue;
                float d = Vector2.Distance(a.transform.position,
                                           active.transform.position);
                if (d < bestDist) { bestDist = d; best = a; }
            }
            if (best != null) kind = best.TelegraphKindCurrent;
            return best;
        }

        public bool TrySwap()
        {
            if (heroA == null || heroB == null) return false;
            // gold/red flash is time-critical: assist beats chain
            var threat = TelegraphingEnemy(out var kind);
            if (threat != null && kind == TelegraphKind.Yellow
                && AssistPoints > 0)
                return ParrySwap(threat);
            if (threat != null && kind == TelegraphKind.Red)
                return DodgeSwap(threat);
            if (ChainReady) return ChainSwap();
            if (cooldownLeft > 0f) return false;
            return NormalSwap();
        }

        bool NormalSwap()
        {
            var outgoing = AActive ? heroA : heroB;
            var incoming = AActive ? heroB : heroA;
            var outCombat = AActive ? combatA : combatB;
            var inCombat = AActive ? combatB : combatA;
            bool wasCancel = (outCombat != null && outCombat.IsAttacking)
                             || outgoing.IsDashing;
            outCombat?.CancelForSwap();
            PlaceIncoming(outgoing, incoming);
            AActive = !AActive;
            cooldownLeft = swapCooldown;
            SwapCount++;
            ApplyActive();
            incoming.GetComponent<HeroHealth2D>()
                    ?.GrantInvuln(entryInvulnTime);
            inCombat?.EntryAttack();
            OnSwap?.Invoke(AActive, wasCancel);
            return true;
        }

        bool ChainSwap()
        {
            var target = chainTarget;
            chainTarget = null;
            var outgoing = AActive ? heroA : heroB;
            var incoming = AActive ? heroB : heroA;
            var outCombat = AActive ? combatA : combatB;
            var inCombat = AActive ? combatB : combatA;
            outCombat?.CancelForSwap();
            // partner drops in beside the Dazed enemy, facing it
            int side = outgoing.transform.position.x
                       <= target.transform.position.x ? -1 : 1;
            incoming.transform.position = new Vector3(
                target.transform.position.x + side * 1.15f,
                target.transform.position.y + 0.1f, 0f);
            incoming.SetFacing(-side);
            AActive = !AActive;
            cooldownLeft = swapCooldown;
            SwapCount++; ChainCount++;
            AssistPoints = Mathf.Min(assistMax, AssistPoints + 1);
            ApplyActive();
            incoming.GetComponent<HeroHealth2D>()?.GrantInvuln(0.8f);
            inCombat?.ChainAttack();
            OnSwap?.Invoke(AActive, true);
            OnChainAttack?.Invoke(target);
            return true;
        }

        bool ParrySwap(VillagerAttack2D threat)
        {
            AssistPoints--;
            assistRegenAt = Time.time + 6f;
            var outgoing = AActive ? heroA : heroB;
            var incoming = AActive ? heroB : heroA;
            var outCombat = AActive ? combatA : combatB;
            var inCombat = AActive ? combatB : combatA;
            outCombat?.CancelForSwap();
            PlaceIncoming(outgoing, incoming);
            int face = threat.transform.position.x
                       >= incoming.transform.position.x ? 1 : -1;
            incoming.SetFacing(face);
            AActive = !AActive;
            cooldownLeft = swapCooldown;
            SwapCount++; ParryAssistCount++;
            ApplyActive();
            incoming.GetComponent<HeroHealth2D>()?.GrantInvuln(0.6f);
            // the parry itself: swing cancelled, big Daze build
            threat.CancelAttack();
            var npc = threat.GetComponent<Npc2D>();
            npc?.ApplyParry(45f);
            inCombat?.EntryAttack();
            if (npc != null && npc.IsDazed) ArmChain(npc);
            OnSwap?.Invoke(AActive, true);
            OnParryAssist?.Invoke(npc);
            return true;
        }

        bool DodgeSwap(VillagerAttack2D threat)
        {
            var outgoing = AActive ? heroA : heroB;
            var incoming = AActive ? heroB : heroA;
            var outCombat = AActive ? combatA : combatB;
            outCombat?.CancelForSwap();
            PlaceIncoming(outgoing, incoming);
            int away = incoming.transform.position.x
                       >= threat.transform.position.x ? 1 : -1;
            incoming.SetFacing(away);
            AActive = !AActive;
            cooldownLeft = Mathf.Max(cooldownLeft, 0.8f);
            SwapCount++; DodgeAssistCount++;
            ApplyActive();
            incoming.GetComponent<HeroHealth2D>()?.GrantInvuln(0.6f);
            var rb = incoming.GetComponent<Rigidbody2D>();
            if (rb != null)
                rb.linearVelocity = new Vector2(away * 9f, 3f);
            OnSwap?.Invoke(AActive, true);
            OnDodgeAssist?.Invoke(threat.GetComponent<Npc2D>());
            return true;
        }

        void PlaceIncoming(HeroMotor2D outgoing, HeroMotor2D incoming)
        {
            incoming.transform.position = outgoing.transform.position;
            var inRb = incoming.GetComponent<Rigidbody2D>();
            var outRb = outgoing.GetComponent<Rigidbody2D>();
            if (inRb != null)
                inRb.linearVelocity = new Vector2(
                    outRb != null ? outRb.linearVelocity.x * 0.4f : 0f,
                    outRb != null ? Mathf.Max(outRb.linearVelocity.y, 0f) : 0f);
            incoming.SetFacing(outgoing.Facing);
        }

        // --- single-hero presence: standby hero fully hidden ---
        class Presence
        {
            public Renderer[] renderers;
            public bool[] rendererOn;
            public Collider2D[] colliders;
            public bool[] colliderOn;
            public Rigidbody2D rb;
            public Animator animator;
        }
        readonly Dictionary<HeroMotor2D, Presence> presence =
            new Dictionary<HeroMotor2D, Presence>();

        void SetPresence(HeroMotor2D hero, bool onScreen)
        {
            if (hero == null) return;
            if (!presence.TryGetValue(hero, out var p))
            {
                p = new Presence
                {
                    renderers = hero.GetComponentsInChildren<Renderer>(true),
                    colliders = hero.GetComponentsInChildren<Collider2D>(true),
                    rb = hero.GetComponent<Rigidbody2D>(),
                    animator = hero.GetComponentInChildren<Animator>(true),
                };
                p.rendererOn = new bool[p.renderers.Length];
                for (int i = 0; i < p.renderers.Length; i++)
                    p.rendererOn[i] = p.renderers[i].enabled;
                p.colliderOn = new bool[p.colliders.Length];
                for (int i = 0; i < p.colliders.Length; i++)
                    p.colliderOn[i] = p.colliders[i].enabled;
                presence[hero] = p;
            }
            if (onScreen)
            {
                // re-capture weapon visibility is handled by the
                // socket; restore authored renderer states, then
                // let the socket re-apply its current weapon
                for (int i = 0; i < p.renderers.Length; i++)
                    if (p.renderers[i] != null)
                        p.renderers[i].enabled = p.rendererOn[i];
                for (int i = 0; i < p.colliders.Length; i++)
                    if (p.colliders[i] != null)
                        p.colliders[i].enabled = p.colliderOn[i];
                if (p.rb != null) p.rb.simulated = true;
                if (p.animator != null) p.animator.enabled = true;
                hero.GetComponentInChildren<WeaponSocket2D>(true)
                    ?.Apply();
            }
            else
            {
                // remember current states (weapon may have been
                // unlocked since) before hiding everything
                for (int i = 0; i < p.renderers.Length; i++)
                    if (p.renderers[i] != null)
                    {
                        p.rendererOn[i] = p.renderers[i].enabled;
                        p.renderers[i].enabled = false;
                    }
                for (int i = 0; i < p.colliders.Length; i++)
                    if (p.colliders[i] != null)
                    {
                        p.colliderOn[i] = p.colliders[i].enabled;
                        p.colliders[i].enabled = false;
                    }
                if (p.rb != null)
                {
                    p.rb.linearVelocity = Vector2.zero;
                    p.rb.simulated = false;
                }
                if (p.animator != null) p.animator.enabled = false;
            }
        }

        public bool HeroVisible(HeroMotor2D hero)
        {
            if (hero == null) return false;
            foreach (var r in hero.GetComponentsInChildren<Renderer>(true))
                if (r.enabled) return true;
            return false;
        }

        void ApplyActive()
        {
            if (heroA != null) { heroA.isActive = AActive; heroA.readKeyboard = AActive; }
            if (heroB != null) { heroB.isActive = !AActive; heroB.readKeyboard = !AActive; }
            if (combatA != null) { combatA.isActive = AActive; combatA.readKeyboard = AActive; }
            if (combatB != null) { combatB.isActive = !AActive; combatB.readKeyboard = !AActive; }
            SetPresence(heroA, AActive);
            SetPresence(heroB, !AActive);
            var active = AActive ? heroA : heroB;
            if (cameraRig != null && active != null) cameraRig.SetTarget(active.transform, active);
            if (hud != null && active != null)
                hud.Bind(AActive ? nameA : nameB, AActive ? colorA : colorB,
                    active.GetComponentInChildren<WeaponSocket2D>());
        }
    }
}
