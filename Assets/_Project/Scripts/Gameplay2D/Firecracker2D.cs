using System.Collections.Generic;
using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Firecracker string (Q06 / C1 assets): a high hanging
    /// string Xia ignites with a ranged shot or a double-jump
    /// air attack. 1.2s fuse with sparks + a ground warning
    /// circle (radius 3.5u, edge = real effect radius), then
    /// 2.5s of bursting: controlled villagers inside lose
    /// shield / hyper-armour and gain a big clarity surge,
    /// low-hp ones wake outright, elites are stunned 2s.
    /// No friendly fire (heroes are never touched), one use,
    /// then burnt string + red paper debris stay on the ground.
    /// Art/audio are the authored C1 set; burst frames already
    /// carry paper scatter, so no extra particles (Q02 cap).
    public class Firecracker2D : MonoBehaviour
    {
        public enum State { Idle, Fuse, Burst, Spent }

        public const float FuseSeconds = 1.2f;
        public const float BurstSeconds = 2.5f;
        public const float Radius = 3.5f;
        public const float StringHeight = 2.5f;   // 640px / PPU256

        public State CurrentState { get; private set; } = State.Idle;
        public float StateTime { get; private set; }
        public int AffectedCount { get; private set; }
        public int WokeCount { get; private set; }
        public float BottomY => transform.position.y - StringHeight;
        public bool WarnCircleVisible => warnHandle >= 0;

        static readonly List<Firecracker2D> All =
            new List<Firecracker2D>();
        public static IReadOnlyList<Firecracker2D> Strings => All;

        SpriteRenderer stringSr, fuseSr, burstSr, burntSr, debrisSr;
        Sprite[] fuseFrames, burstFrames;
        int warnHandle = -1;
        float reapplyTimer;
        bool secondBurstSfx;
        readonly HashSet<Npc2D> affected = new HashSet<Npc2D>();

        void Awake() => All.Add(this);
        void OnDestroy() => All.Remove(this);

        /// Sprites come from VillageLevel2D's assigned set
        /// (VillageGate manifest); transform sits at the hang
        /// point, the string hangs StringHeight below it.
        public void Init(Sprite stringSprite, Sprite[] fuse,
                         Sprite[] burst, Sprite burnt, Sprite debris)
        {
            fuseFrames = fuse; burstFrames = burst;
            stringSr = MakeSr("FirecrackerString", stringSprite, -15);
            burntSr = MakeSr("FirecrackerBurnt", burnt, -15);
            burntSr.enabled = false;
            fuseSr = MakeSr("FirecrackerFuse", First(fuse), 70);
            fuseSr.enabled = false;
            burstSr = MakeSr("FirecrackerBurst", First(burst), 70);
            burstSr.enabled = false;
            debrisSr = MakeSr("FirecrackerDebris", debris, -32);
            debrisSr.transform.position = new Vector3(
                transform.position.x, 0.02f, 0f);
            debrisSr.enabled = false;
            // trigger box = the hanging string, for melee/nail
            // overlap queries; never blocks movement
            var col = gameObject.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(0.9f, StringHeight);
            col.offset = new Vector2(0f, -StringHeight * 0.5f);
        }

        static Sprite First(Sprite[] a) =>
            a != null && a.Length > 0 ? a[0] : null;

        SpriteRenderer MakeSr(string name, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        /// Xia air-attack / melee point ignite: the strike
        /// circle reaches the hanging string.
        public static bool TryIgniteAt(Vector2 point, float reach)
        {
            foreach (var f in All)
            {
                if (f.CurrentState != State.Idle) continue;
                if (Mathf.Abs(point.x - f.transform.position.x)
                        > reach + 0.45f) continue;
                if (point.y < f.BottomY - 0.35f
                    || point.y > f.transform.position.y + 0.35f)
                    continue;
                return f.Ignite();
            }
            return false;
        }

        /// Xia ranged ignite: a shot lane crossing the string.
        public static bool TryIgniteLane(Vector2 muzzle, int facing,
                                         float range, float laneY)
        {
            foreach (var f in All)
            {
                if (f.CurrentState != State.Idle) continue;
                float dx = (f.transform.position.x - muzzle.x)
                           * facing;
                if (dx < 0.2f || dx > range) continue;
                if (laneY < f.BottomY - 0.3f
                    || laneY > f.transform.position.y + 0.3f)
                    continue;
                return f.Ignite();
            }
            return false;
        }

        public bool Ignite()
        {
            if (CurrentState != State.Idle) return false;
            CurrentState = State.Fuse;
            StateTime = 0f;
            if (fuseSr != null) fuseSr.enabled = true;
            // ground warning circle: dashed edge IS the 3.5u
            // effect radius (7u wide), up for fuse + burst
            if (VfxPlayer2D.Instance != null)
                warnHandle = VfxPlayer2D.Instance.PlayGroundWarn(
                    new Vector3(transform.position.x, 0.12f, 0f),
                    Radius * 2f, red: true, height: 1.1f);
            SfxPlayer2D.Instance?.Play(SfxKind.FirecrackerFuse);
            Debug.Log("[Slice] firecracker fuse lit x="
                      + transform.position.x.ToString("F1"));
            return true;
        }

        void StartBurst()
        {
            CurrentState = State.Burst;
            StateTime = 0f;
            reapplyTimer = 0f;
            secondBurstSfx = false;
            if (stringSr != null) stringSr.enabled = false;
            if (fuseSr != null) fuseSr.enabled = false;
            if (burstSr != null) burstSr.enabled = true;
            SfxPlayer2D.Instance?.Play(SfxKind.FirecrackerBurst);
            ApplyBurst();
        }

        void ApplyBurst()
        {
            foreach (var npc in FindObjectsByType<Npc2D>(
                         FindObjectsSortMode.None))
            {
                if (npc == null || npc.IsDown
                    || !npc.gameObject.activeInHierarchy) continue;
                if (affected.Contains(npc)) continue;
                // ground circle: inside 3.5u and on the ground
                // band (a villager up on a roof is out of it)
                if (Mathf.Abs(npc.transform.position.x
                              - transform.position.x) > Radius)
                    continue;
                if (npc.transform.position.y > 1.6f) continue;
                affected.Add(npc);
                AffectedCount++;
                if (npc.ApplyFirecracker(npc.IsElite ? 35f : 50f))
                    WokeCount++;
            }
        }

        void Finish()
        {
            CurrentState = State.Spent;
            StateTime = 0f;
            if (burstSr != null) burstSr.enabled = false;
            if (burntSr != null) burntSr.enabled = true;
            if (debrisSr != null) debrisSr.enabled = true;
            if (warnHandle >= 0)
            {
                VfxPlayer2D.Instance?.HideGroundWarn(warnHandle);
                warnHandle = -1;
            }
            Debug.Log("[Slice] firecracker spent, affected="
                      + AffectedCount + " woke=" + WokeCount);
        }

        void Update()
        {
            if (CurrentState == State.Fuse)
            {
                StateTime += Time.deltaTime;
                if (fuseSr != null && fuseFrames != null
                    && fuseFrames.Length > 0)
                {
                    int idx = (int)(StateTime / 0.1f)
                              % fuseFrames.Length;
                    fuseSr.sprite = fuseFrames[idx];
                    float grow = 1f + 0.15f
                        * Mathf.Clamp01(StateTime / FuseSeconds);
                    fuseSr.transform.localScale =
                        Vector3.one * grow;
                }
                if (StateTime >= FuseSeconds) StartBurst();
            }
            else if (CurrentState == State.Burst)
            {
                StateTime += Time.deltaTime;
                if (burstSr != null && burstFrames != null
                    && burstFrames.Length > 0)
                {
                    // authored 6-frame burst at 8fps, looped for
                    // the full 2.5s sustained bang
                    int idx = (int)(StateTime * 8f)
                              % burstFrames.Length;
                    burstSr.sprite = burstFrames[idx];
                }
                if (!secondBurstSfx && StateTime >= 1.3f)
                {
                    secondBurstSfx = true;
                    SfxPlayer2D.Instance?.Play(
                        SfxKind.FirecrackerBurst, 0f, 0.8f);
                }
                reapplyTimer -= Time.deltaTime;
                if (reapplyTimer <= 0f)
                {
                    reapplyTimer = 0.4f;
                    ApplyBurst();   // late entrants get caught too
                }
                if (StateTime >= BurstSeconds) Finish();
            }
        }
    }
}
