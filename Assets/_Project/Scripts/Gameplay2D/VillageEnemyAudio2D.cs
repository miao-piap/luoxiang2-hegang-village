using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Village enemy audio (VILLAGE-INNER-AUDIO-MANIFEST):
    /// - patrol loop (hoe drag / lantern bell) as a positional
    ///   source, "hear them before you see them"; only the nearest
    ///   enemy of each kind plays it (manifest mixing rule)
    /// - alert sting on patrol -> combat, loop stops
    /// - telegraph at windup start (same frame as the warn icon),
    ///   swing whoosh 0.1s before contact, hit vs ground-chop are
    ///   different sounds so the player hears whether it landed
    /// - hoe pull-out at recovery end = punish window closing
    /// - hurt (0.3s throttle in SfxPlayer2D), down-wake sting
    [RequireComponent(typeof(Npc2D))]
    [RequireComponent(typeof(VillagerAttack2D))]
    public class VillageEnemyAudio2D : MonoBehaviour
    {
        public AudioClip patrolLoop;   // drag / patrol bell loop
        public float patrolVolume = 0.6f;
        public Transform target;       // active hero, set by bootstrap

        static readonly List<VillageEnemyAudio2D> All =
            new List<VillageEnemyAudio2D>();

        Npc2D npc;
        VillagerAttack2D attack;
        Rigidbody2D rb;
        AudioSource loopSource;
        bool aggro, hitThisStrike;
        float windupSeconds;

        bool IsHoe => npc.kind == VillagerKind.HoeFarmer;

        void Awake()
        {
            npc = GetComponent<Npc2D>();
            attack = GetComponent<VillagerAttack2D>();
            rb = GetComponent<Rigidbody2D>();
            windupSeconds = IsHoe ? 0.7f : 0.5f;
            var go = new GameObject("PatrolLoop");
            go.transform.SetParent(transform, false);
            loopSource = go.AddComponent<AudioSource>();
            loopSource.clip = patrolLoop;
            loopSource.loop = true;
            loopSource.playOnAwake = false;
            loopSource.spatialBlend = 0f;   // volume by distance below
            loopSource.volume = 0f;
            loopSource.priority = 160;
            All.Add(this);
            attack.OnWindup += OnWindup;
            attack.OnStrike += OnStrike;
            attack.OnStrikeHit += _ => hitThisStrike = true;
            npc.OnHitLanded += OnHitLanded;
            npc.OnDownEvent += OnDown;
        }

        void OnDestroy()
        {
            All.Remove(this);
            if (attack != null)
            {
                attack.OnWindup -= OnWindup;
                attack.OnStrike -= OnStrike;
            }
            if (npc != null)
            {
                npc.OnHitLanded -= OnHitLanded;
                npc.OnDownEvent -= OnDown;
            }
        }

        void Update()
        {
            if (target == null || npc.IsDown)
            {
                SetLoop(0f);
                if (npc.IsDown) aggro = false;
                return;
            }
            float dist = Mathf.Abs(target.position.x
                                   - transform.position.x);
            bool nowAggro = dist < npc.aggroRange;
            if (nowAggro && !aggro)
            {
                aggro = true;
                SfxPlayer2D.Instance?.Play(IsHoe
                    ? SfxKind.HoeAlert : SfxKind.LanternAlert);
            }
            else if (!nowAggro && dist > npc.aggroRange + 2.5f)
                aggro = false;

            bool patrolling = !aggro
                && Mathf.Abs(rb.linearVelocity.x) > 0.15f
                && IsNearestOfKind();
            float goal = patrolling
                ? patrolVolume * Mathf.Clamp01(1f - dist / 13f)
                : 0f;
            SetLoop(goal);
        }

        bool IsNearestOfKind()
        {
            if (target == null) return true;
            float mine = Mathf.Abs(target.position.x
                                   - transform.position.x);
            foreach (var other in All)
            {
                if (other == this || other.npc == null
                    || other.npc.kind != npc.kind
                    || other.npc.IsDown
                    || !other.gameObject.activeInHierarchy)
                    continue;
                float d = Mathf.Abs(target.position.x
                                    - other.transform.position.x);
                if (d < mine - 0.01f) return false;
            }
            return true;
        }

        void SetLoop(float goal)
        {
            if (loopSource == null || patrolLoop == null) return;
            if (goal > 0.001f && !loopSource.isPlaying)
                loopSource.Play();
            loopSource.volume = Mathf.MoveTowards(
                loopSource.volume, goal, Time.deltaTime * 1.5f);
            if (goal <= 0.001f && loopSource.volume <= 0.001f
                && loopSource.isPlaying)
                loopSource.Stop();
        }

        public bool PatrolLoopAudible =>
            loopSource != null && loopSource.isPlaying
            && loopSource.volume > 0.02f;

        void OnWindup(VillagerAttack2D _)
        {
            // final-chapter street kinds also carry this component;
            // their warn sfx is the shared yellow/red bell instead
            if (npc.kind != VillagerKind.HoeFarmer
                && npc.kind != VillagerKind.LanternPatrol) return;
            hitThisStrike = false;
            // dedicated warning registered in the same cap-2 /
            // red-priority / interrupt-cut system as street
            // yellow/red, but never stacked with them: hoe is
            // red (hyper-armour, never cut), lantern is yellow
            // (interrupt cuts it + sting, via VillagerAttack2D)
            SfxPlayer2D.Instance?.PlayTelegraphKind(
                attack, IsHoe,
                IsHoe ? SfxKind.HoeTelegraph
                      : SfxKind.LanternTelegraph);
            StartCoroutine(SwingWhoosh());
        }

        IEnumerator SwingWhoosh()
        {
            // whoosh peak aligns with contact (manifest)
            yield return new WaitForSeconds(
                Mathf.Max(0.05f, windupSeconds - 0.1f));
            if (!npc.IsDown)
                SfxPlayer2D.Instance?.Play(IsHoe
                    ? SfxKind.HoeSwing : SfxKind.LanternSwing);
        }

        void OnStrike(VillagerAttack2D _)
        {
            if (npc.kind != VillagerKind.HoeFarmer
                && npc.kind != VillagerKind.LanternPatrol) return;
            if (IsHoe)
            {
                SfxPlayer2D.Instance?.Play(hitThisStrike
                    ? SfxKind.HoeHit : SfxKind.HoeChopGround);
                StartCoroutine(PullOut());
            }
            else if (hitThisStrike)
                SfxPlayer2D.Instance?.Play(SfxKind.LanternHit);
        }

        IEnumerator PullOut()
        {
            yield return new WaitForSeconds(0.6f);  // stuck recovery
            if (!npc.IsDown)
                SfxPlayer2D.Instance?.Play(SfxKind.HoePullOut);
        }

        void OnHitLanded(Npc2D _, VillagerHitResult __)
        {
            if (!npc.IsDown)
                SfxPlayer2D.Instance?.Play(IsHoe
                    ? SfxKind.HoeHurt : SfxKind.LanternHurt);
        }

        void OnDown(Npc2D _)
        {
            aggro = false;
            SetLoop(0f);
            SfxPlayer2D.Instance?.Play(IsHoe
                ? SfxKind.HoeDownWake : SfxKind.LanternDownWake);
        }
    }
}
