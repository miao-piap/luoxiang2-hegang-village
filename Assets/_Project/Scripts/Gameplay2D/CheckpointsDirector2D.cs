using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Wires the checkpoint stands to the heroes: activation arms
    /// the respawn point for BOTH heroes (the buddy respawns at
    /// the same stand), plays the activate bell + BellBurst /
    /// BellHalo (existing VFX, no new art) and flashes the HUD
    /// bell icon - no floating text. Respawn plays the soft
    /// single-bell + halo at the ring; HeroHealth2D grants the
    /// brief invulnerability. Passing an already-lit stand
    /// re-arms it silently (CHECKPOINT-AUDIO manifest).
    public class CheckpointsDirector2D : MonoBehaviour
    {
        public Hud2D hud;
        public GameFlow2D flow;   // pause map strip (Q08)

        public int Count { get; private set; }
        public int ActivatedCount
        {
            get
            {
                int n = 0;
                if (stands != null)
                    foreach (var s in stands)
                        if (s != null && s.Activated) n++;
                return n;
            }
        }
        public string CurrentId { get; private set; } = "";
        /// Respawn chime scheduled this run (Q08c test hook):
        /// down time + 1.2s = 0.2s before the 1.4s teleport.
        public float RespawnSfxScheduledAt { get; private set; } = -99f;
        public float RespawnSfxDelay { get; private set; } = -1f;
        /// Stand order for the pause map (west -> east).
        public Checkpoint2D[] StandsByX
        {
            get
            {
                if (stands == null) return new Checkpoint2D[0];
                var arr = (Checkpoint2D[])stands.Clone();
                System.Array.Sort(arr, (a, b) =>
                    a.transform.position.x
                     .CompareTo(b.transform.position.x));
                return arr;
            }
        }
        public bool HasCurrent => CurrentId.Length > 0;
        public bool AllArtAssigned
        {
            get
            {
                if (stands == null || stands.Length == 0) return false;
                foreach (var s in stands)
                    if (s == null || !s.ArtAssigned) return false;
                return true;
            }
        }

        Checkpoint2D[] stands;
        HeroHealth2D[] heroes;

        void Awake()
        {
            stands = FindObjectsByType<Checkpoint2D>(
                FindObjectsSortMode.None);
            Count = stands.Length;
            foreach (var s in stands)
            {
                s.OnActivated += HandleActivated;
                s.OnTouched += Arm;
                s.OnNearby += _ =>
                    SfxPlayer2D.Instance?.Play(
                        SfxKind.CheckpointNearby);
            }
            heroes = FindObjectsByType<HeroHealth2D>(
                FindObjectsSortMode.None);
            foreach (var h in heroes)
            {
                h.OnRespawned += HandleRespawned;
                h.OnDown += HandleHeroDown;
            }
            PushUiState(pop: false);
            Debug.Log($"[Slice] checkpoints={Count} "
                      + $"already lit={ActivatedCount}");
        }

        public Checkpoint2D Find(string id)
        {
            if (stands != null)
                foreach (var s in stands)
                    if (s != null && s.id == id) return s;
            return null;
        }

        void HandleActivated(Checkpoint2D stand)
        {
            Arm(stand);
            var sfx = SfxPlayer2D.Instance;
            sfx?.Play(SfxKind.CheckpointActivate);
            sfx?.DuckAmbient(0.8f);
            var vfx = VfxPlayer2D.Instance;
            if (vfx != null)
            {
                // burst at the bell, halo spreading over the ring
                vfx.Play(VfxKind.BellBurst,
                         stand.transform.position
                         + Vector3.up * 1.3f, false, 0.8f);
                vfx.Play(VfxKind.BellHalo,
                         stand.transform.position
                         + Vector3.up * 0.35f, false, 1.6f);
            }
            hud?.ShowIconFlash(null);   // bell icon, no words
            PushUiState(pop: true);
            Debug.Log("[Slice] checkpoint activated " + stand.id);
        }

        /// Make this stand the respawn point for both heroes.
        void Arm(Checkpoint2D stand)
        {
            foreach (var s in stands)
                if (s != null) s.IsCurrent = s == stand;
            CurrentId = stand.id;
            PushUiState(pop: false);
SaveService.ArmCheckpoint(stand.id);
            if (heroes != null)
                foreach (var h in heroes)
                    if (h != null) h.respawnPoint = stand.RespawnPoint;
        }

        /// Q08c: respawn chime starts 0.2s BEFORE the hero
        /// fades back in (down lasts 1.4s, so schedule at +1.2s;
        /// the clip's single bell at +0.20s lands on the
        /// teleport/halo frame). Street-start fallback stays
        /// quiet, same as before.
        void HandleHeroDown(HeroHealth2D hero)
        {
            if (!HasCurrent) return;
            RespawnSfxDelay = 1.2f;
            RespawnSfxScheduledAt = Time.time + RespawnSfxDelay;
            SfxPlayer2D.Instance?.PlayDelayed(
                SfxKind.CheckpointRespawn, RespawnSfxDelay);
        }

        void HandleRespawned(HeroHealth2D hero)
        {
            if (!HasCurrent) return;
            VfxPlayer2D.Instance?.Play(VfxKind.BellHalo,
                hero.transform.position + Vector3.up * 0.35f,
                false, 1.6f);
            Debug.Log("[Slice] respawned at " + CurrentId);
        }

        /// HUD checkpoint icon + pause map strip follow state.
        void PushUiState(bool pop)
        {
            hud?.SetCheckpointLit(HasCurrent, pop);
            if (flow == null) return;
            var ordered = StandsByX;
            var lit = new bool[ordered.Length];
            int current = -1;
            for (int i = 0; i < ordered.Length; i++)
            {
                lit[i] = ordered[i] != null && ordered[i].Activated;
                if (ordered[i] != null && ordered[i].IsCurrent)
                    current = i;
            }
            flow.SetCheckpointMap(lit, current);
        }

        /// Test staging: forget every save bool + disarm.
        public void ClearSaveForTest()
        {
            SaveService.ClearLastCheckpointForTest();
            if (stands != null)
                foreach (var s in stands)
                    if (s != null) s.ClearSaveForTest();
            CurrentId = "";
            PushUiState(pop: false);
            if (heroes != null)
                foreach (var h in heroes)
                    if (h != null)
                        h.respawnPoint = new Vector3(0f, 0.1f, 0f);
        }
    }
}
