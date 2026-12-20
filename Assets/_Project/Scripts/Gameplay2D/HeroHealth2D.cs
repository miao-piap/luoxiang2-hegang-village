using System;
using System.Collections;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Hero hit points for the 2D slice: enemy swings land here.
    /// Brief i-frames + flash + knockback; down = respawn at the
    /// armed checkpoint ring (street start until one is lit) with
    /// full HP and brief invulnerability so he never revives
    /// inside an enemy swing.
    [RequireComponent(typeof(Rigidbody2D))]
    public class HeroHealth2D : MonoBehaviour
    {
        public float maxHp = 100f;
        public float hp = 100f;
        public Vector3 respawnPoint = new Vector3(0f, 0.1f, 0f);
        public float respawnInvulnSeconds = 2f;
        public bool IsDown { get; private set; }
        public bool IsInvulnerable => Time.time < invulnUntil;
        public int PerfectDodgeCount { get; private set; }
        public event Action<HeroHealth2D> OnChanged;
        public event Action<HeroHealth2D> OnDown;
        /// Back on his feet at the respawn point (checkpoint bell
        /// + halo are wired to this by CheckpointsDirector2D).
        public event Action<HeroHealth2D> OnRespawned;
        /// Enemy strike grazed the first 0.12s of a dash: slow-mo +
        /// swap-cooldown reset + next-hit bonus (wired by bootstrap).
        public event Action<HeroHealth2D> OnPerfectDodge;

        Rigidbody2D rb;
        SpriteRenderer[] renderers;
        float invulnUntil;
        float dashStartAt = -99f, dashInvulnUntil = -99f;

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            renderers = GetComponentsInChildren<SpriteRenderer>();
            hp = maxHp;
        }

        /// Swap-in / scripted i-frames (entry attack grants 0.25s).
        public void GrantInvuln(float seconds) =>
            invulnUntil = Mathf.Max(invulnUntil, Time.time + seconds);

        /// Dash i-frames; a strike landing in the first 0.12s of the
        /// dash counts as a perfect dodge instead of a plain whiff.
        public void GrantDashIFrames(float seconds)
        {
            dashStartAt = Time.time;
            dashInvulnUntil = Time.time + seconds;
            GrantInvuln(seconds);
        }

        public bool TakeHit(float damage, int fromDir, float knockbackMul = 1f)
        {
            if (IsDown) return false;
            if (Time.time < invulnUntil)
            {
                if (Time.time < dashInvulnUntil
                    && Time.time - dashStartAt <= 0.12f)
                {
                    dashInvulnUntil = -99f;   // one perfect dodge per dash
                    PerfectDodgeCount++;
                    OnPerfectDodge?.Invoke(this);
                }
                return false;
            }
            invulnUntil = Time.time + 0.65f;
            hp = Mathf.Max(0f, hp - damage);
            rb.linearVelocity = new Vector2(fromDir * 3.6f * knockbackMul,
                                            3.2f * Mathf.Min(knockbackMul, 1.4f));
            StartCoroutine(Flash());
            OnChanged?.Invoke(this);
            if (hp <= 0f) StartCoroutine(DownAndRespawn());
            return true;
        }

        IEnumerator Flash()
        {
            foreach (var r in renderers) if (r != null) r.color = new Color(2f, 0.6f, 0.6f);
            yield return new WaitForSeconds(0.09f);
            foreach (var r in renderers) if (r != null) r.color = Color.white;
        }

        IEnumerator DownAndRespawn()
        {
            IsDown = true;
            OnDown?.Invoke(this);
            var visual = transform.Find("Visual");
            if (visual != null) visual.localRotation = Quaternion.Euler(0, 0, -80f);
            yield return new WaitForSeconds(1.4f);
            transform.position = respawnPoint;
            rb.linearVelocity = Vector2.zero;
            if (visual != null) visual.localRotation = Quaternion.identity;
            hp = maxHp;
            IsDown = false;
            invulnUntil = Time.time + respawnInvulnSeconds;
            StartCoroutine(RespawnBlink());
            OnChanged?.Invoke(this);
            OnRespawned?.Invoke(this);
        }

        /// Fade-in blink while respawn i-frames run, so the
        /// protection window reads without any text.
        IEnumerator RespawnBlink()
        {
            float until = Time.time + respawnInvulnSeconds;
            while (Time.time < until)
            {
                float a = Mathf.PingPong(Time.time * 6f, 1f) < 0.5f
                    ? 0.35f : 1f;
                foreach (var r in renderers)
                    if (r != null)
                    {
                        var c = r.color; c.a = a; r.color = c;
                    }
                yield return null;
            }
            foreach (var r in renderers)
                if (r != null) r.color = Color.white;
        }
    }
}
