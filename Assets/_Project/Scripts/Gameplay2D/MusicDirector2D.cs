using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Layered BGM: stem_base (always) + stem_combat (fades in for
    /// fights). Both stems are the same length/tempo and start
    /// sample-aligned via PlayScheduled on the dsp clock; after that
    /// only volumes move, neither layer is ever stopped/restarted.
    /// The bgm_* full mixes are audition files and are NOT used here.
    /// Parameters from the music manifest: 116 BPM, 1 bar = 2.07s,
    /// base/combat target 0.75, combat fade-in 1 bar, fade-out after
    /// 3s clear over 2 bars, duck to 40% on unlock/bell.
    public class MusicDirector2D : MonoBehaviour
    {
        public AudioClip stemBase;
        public AudioClip stemCombat;
        public AudioClip bossBgm;   // bgm_village_combat_loop (ogg)
        // village inner BGM (VILLAGE-INNER-AUDIO-MANIFEST): explore
        // + combat, same 116 BPM / 16 bars, ogg only (wav = master)
        public AudioClip villageExploreBgm;
        public AudioClip villageCombatBgm;
        public float targetVolume = 0.75f;
        public float fadeInTime = 2.07f;    // 1 bar at 116 BPM
        public float fadeOutTime = 4.14f;   // 2 bars
        public float clearDelay = 3f;       // confirm out of combat
        public float duckFactor = 0.4f;
        public float duckTime = 0.9f;

        public static MusicDirector2D Instance { get; private set; }
        public bool InCombat { get; private set; }
        public bool Started { get; private set; }
        public float CombatVolume =>
            combatSource != null ? combatSource.volume : 0f;
        public float BaseVolume =>
            baseSource != null ? baseSource.volume : 0f;
        public float CurrentDuck { get; private set; } = 1f;
        public int DuckCount { get; private set; }
        public bool BossMode { get; private set; }
        public bool BossPlaying =>
            bossSource != null && bossSource.isPlaying;
        public float BossVolume =>
            bossSource != null ? bossSource.volume : 0f;
        public bool VillageMode { get; private set; }
        public bool VillagePlaying =>
            villageExploreSource != null
            && villageExploreSource.isPlaying;
        public float VillageExploreVolume =>
            villageExploreSource != null
                ? villageExploreSource.volume : 0f;
        public float VillageCombatVolume =>
            villageCombatSource != null
                ? villageCombatSource.volume : 0f;

        AudioSource baseSource, combatSource, bossSource;
        AudioSource villageExploreSource, villageCombatSource;
        float bossLevel;                     // 0..1 crossfade
        float villageLevel, villageCombatLevel;
        float combatLevel;                  // 0..1 before duck/target
        float clearTimer;
        float duckUntil = -99f;

        void Awake()
        {
            Instance = this;
            baseSource = MakeSource("MusicBase", stemBase);
            combatSource = MakeSource("MusicCombat", stemCombat);
            bossSource = MakeSource("MusicBoss", bossBgm);
            villageExploreSource = MakeSource("MusicVillageExplore",
                                              villageExploreBgm);
            villageCombatSource = MakeSource("MusicVillageCombat",
                                             villageCombatBgm);
        }

        AudioSource MakeSource(string name, AudioClip clip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.priority = 48;
            src.volume = 0f;
            return src;
        }

        void Start()
        {
            if (stemBase == null || stemCombat == null)
            {
                Debug.LogWarning("[Music] stems not assigned");
                return;
            }
            double t = AudioSettings.dspTime + 0.1;
            baseSource.PlayScheduled(t);
            combatSource.PlayScheduled(t);   // silent but in sync
            Started = true;
            Debug.Log("[Music] stems scheduled together");
        }

        /// Combat state from gameplay (aggro / recent hits).
        public void SetCombat(bool combat)
        {
            if (combat) { InCombat = true; clearTimer = 0f; }
            else if (InCombat) clearTimer = Mathf.Max(clearTimer, 0.0001f);
        }

        /// Boss fight: 1-bar (2.07s) equal-power crossfade from the
        /// street stems to bgm_village_combat_loop (same 116 BPM /
        /// D minor, manifest); never stack with stem_combat. On
        /// defeat crossfades back and stops the boss source.
        public void SetBossMode(bool on)
        {
            if (bossBgm == null) { Duck(); return; }
            BossMode = on;
            if (on && !bossSource.isPlaying) bossSource.Play();
        }

        /// Village inner: 1-bar crossfade from street stems to the
        /// village explore loop; combat loop is phase-aligned with
        /// explore (same length/tempo) and only its volume moves.
        /// Never stacks with boss BGM or stem_combat.
        public void SetVillageMode(bool on)
        {
            if (villageExploreBgm == null) return;
            VillageMode = on;
            if (on && !villageExploreSource.isPlaying)
            {
                double t = AudioSettings.dspTime + 0.05;
                villageExploreSource.PlayScheduled(t);
                if (villageCombatBgm != null)
                    villageCombatSource.PlayScheduled(t);
            }
        }

        /// Unlock / bell wake: pull both layers to 40% briefly.
        public void Duck()
        {
            duckUntil = Time.time + duckTime;
            DuckCount++;
        }

        void Update()
        {
            if (!Started) return;
            float dt = Time.unscaledDeltaTime;
            if (InCombat && clearTimer > 0f)
            {
                clearTimer += dt;
                if (clearTimer >= clearDelay)
                { InCombat = false; clearTimer = 0f; }
            }
            float goal = InCombat ? 1f : 0f;
            float rate = dt / Mathf.Max(0.01f,
                                        InCombat ? fadeInTime : fadeOutTime);
            // smoothstep-flavoured approach, reverses mid-fade cleanly
            combatLevel = Mathf.MoveTowards(combatLevel, goal, rate);
            float duckGoal = Time.time < duckUntil ? duckFactor : 1f;
            CurrentDuck = Mathf.MoveTowards(CurrentDuck, duckGoal,
                                            dt / 0.25f);
            float smooth = combatLevel * combatLevel
                           * (3f - 2f * combatLevel);
            bossLevel = Mathf.MoveTowards(bossLevel,
                BossMode ? 1f : 0f, dt / fadeInTime);
            float bossSmooth = bossLevel * bossLevel
                               * (3f - 2f * bossLevel);
            if (!BossMode && bossLevel <= 0f && bossSource.isPlaying)
                bossSource.Stop();
            villageLevel = Mathf.MoveTowards(villageLevel,
                VillageMode && !BossMode ? 1f : 0f, dt / fadeInTime);
            float villageSmooth = villageLevel * villageLevel
                                  * (3f - 2f * villageLevel);
            villageCombatLevel = Mathf.MoveTowards(villageCombatLevel,
                InCombat ? 1f : 0f, rate);
            float vCombatSmooth = villageCombatLevel
                * villageCombatLevel * (3f - 2f * villageCombatLevel);
            if (!VillageMode && villageLevel <= 0f
                && villageExploreSource.isPlaying)
            {
                villageExploreSource.Stop();
                villageCombatSource.Stop();
            }
            float stemGain = Mathf.Sqrt(1f
                - Mathf.Max(bossSmooth, villageSmooth));
            baseSource.volume = targetVolume * CurrentDuck * stemGain;
            combatSource.volume = targetVolume * smooth * CurrentDuck
                                  * stemGain;
            bossSource.volume = targetVolume * CurrentDuck
                                * Mathf.Sqrt(bossSmooth);
            float villageGain = targetVolume * CurrentDuck
                                * Mathf.Sqrt(villageSmooth);
            villageExploreSource.volume =
                villageGain * (1f - vCombatSmooth);
            villageCombatSource.volume =
                villageGain * vCombatSmooth;
        }
    }
}
