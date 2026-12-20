using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Composition root for the 2-minute vertical slice scene
    /// (Luo2_Slice). Wires the Gameplay2D layer onto the Rig2D
    /// characters at runtime without touching art/rig assets:
    /// - weapons start LOCKED (bare fists), pickups unlock + equip
    /// - ONLY ONE hero on screen (ZZZ-style); Tab tag-swaps with an
    ///   entry attack, Shift/K dash-dodges, Space double-jumps
    /// - villagers hunt the active hero and can actually hurt him
    /// - icon HUD mirrors HP / combo; no floating world text
    /// Run the player with -luo2-slice-test for the scripted smoke
    /// test (screenshots + [Slice] PASS/FAIL log lines, then quit).
    public partial class SliceBootstrap2D : MonoBehaviour
    {
        public HeroMotor2D heroA, heroB;
        public MeleeCombat2D combatA, combatB;
        public HeroHealth2D healthA, healthB;
        public HeroSwap2D swap;
        public Hud2D hud;
        public TutorialHints2D hints;
        public CameraRig2D cameraRig;
        public VillagerAttack2D[] villagers;        // street
        public VillagerAttack2D[] villageVillagers; // gate -> inner
        public VillagerAttack2D[] finalVillagers;   // all 32, waves
        public FinalWaveDirector2D finalDirector;
        public VillageLevel2D villageLevel;
        public GameObject villageBarrier;  // paifang gate until boss down
        public BossHeShangSheng2D boss;
        public GameFlow2D flow;
        public TouchControls2D touch;
        public BreakablesDirector2D breakables;
        public CheckpointsDirector2D checkpoints;
        public SfxPlayer2D sfx;
        public MusicDirector2D music;
        public VfxPlayer2D vfx;
        public Material flashMaterial;   // SpriteFlash2D (_FlashAmount)

        bool cleared;
        bool bossStarted;
        bool villageOpened;
        public bool VillageOpened => villageOpened;
        float playStartedAt;
        int koCount, bestCombo, heroDowns;
        float lastCombatAt = -99f;
        float footstepAccum;
        Vector3 lastActivePos;
        public int PerfectDodgeTotal { get; private set; }

        HeroMotor2D Active => swap != null && !swap.AActive ? heroB : heroA;
        HeroMotor2D Buddy => swap != null && !swap.AActive ? heroA : heroB;
        HeroHealth2D ActiveHealth => swap != null && !swap.AActive ? healthB : healthA;
        MeleeCombat2D ActiveCombat => swap != null && !swap.AActive ? combatB : combatA;

        void Awake()
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;   // headless displays report 0 Hz
            Application.targetFrameRate = 60;
        }

        void Start()
        {
            ShareWeaponPool();
            LockAllWeapons(heroA);
            LockAllWeapons(heroB);
            RestoreEarnedWeapons();
            if (swap != null)
            {
                swap.OnSwap += OnSwap;
                swap.RegisterAttackers(AllVillagers());
                swap.OnChainAttack += _ =>
                { sfx?.Play(SfxKind.Swap); hud?.ShowIconFlash(null);
                  StartCoroutine(SlowMo()); };
                swap.OnParryAssist += _ =>
                { sfx?.Play(SfxKind.Clang); hud?.ShowPerfectDodge(); };
                swap.OnDodgeAssist += _ => sfx?.Play(SfxKind.Jump);
            }
            // heavy hit on a Dazed enemy arms the chain prompt
            foreach (var c in new[] { combatA, combatB })
                if (c != null)
                    c.OnHitDetailed += (victim, dmg, step, result, pos, heavy) =>
                    {
                        var npc = victim.GetComponent<Npc2D>();
                        if (npc != null && npc.IsDazed && step >= 2)
                            swap?.ArmChain(npc);
                    };
            playStartedAt = Time.time;
            if (flow != null)
                flow.OnPlayStarted += () => playStartedAt = Time.time;
            foreach (var h in new[] { healthA, healthB })
                if (h != null)
                {
                    var health = h;
                    h.OnDown += _ => OnHeroDown(health);
                    h.OnPerfectDodge += OnPerfectDodge;
                }
            foreach (var c in new[] { combatA, combatB })
                if (c != null)
                    c.OnComboChanged += n =>
                        bestCombo = Mathf.Max(bestCombo, n);
            RetargetVillagers();
            WireDoorAndShardDrops();
            WireAudioVfx();
            WireTutorialHints();
            Debug.Log("[Slice] bootstrap ready, weapons locked at start");
            if (IsTestRun)
            {
                // deterministic start: no checkpoint lit from a
                // previous run's save bools
                checkpoints?.ClearSaveForTest();
                StartCoroutine(AutoTest());
            }
        }

        /// Q09+Q12 wiring: elite downs drop bell shards; the
        /// hoe farmer nearest the village door holds its key;
        /// first door opening pops a supply reward.
        void WireDoorAndShardDrops()
        {
            foreach (var v in AllVillagers())
            {
                var npc = v.GetComponent<Npc2D>();
                if (npc != null)
                    npc.OnDownEvent += n =>
                        breakables?.OnEliteDown(n);
            }
            var door = villageLevel != null ? villageLevel.Door
                                            : null;
            if (door == null) return;
            Npc2D guard = null;
            float best = 999f;
            if (villageVillagers != null)
                foreach (var v in villageVillagers)
                {
                    var npc = v.GetComponent<Npc2D>();
                    if (npc == null
                        || npc.kind != VillagerKind.HoeFarmer)
                        continue;
                    float d = Mathf.Abs(npc.transform.position.x
                                        - door.transform.position.x);
                    if (d < best) { best = d; guard = npc; }
                }
            if (guard != null)
                guard.OnDownEvent += _ => door.Unlock();
            door.OnFirstOpened += d =>
                breakables?.SpawnSupplyAt(
                    d.transform.position
                    + new Vector3(0f, 0.8f, 0f), 1, 0f);
        }

        void WireTutorialHints()
        {
            if (hints == null) return;
            hints.heroA = heroA; hints.heroB = heroB;
            hints.combatA = combatA; hints.combatB = combatB;
            hints.swap = swap;
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var v in AllVillagers()) list.Add(v.transform);
            if (list.Count > 0) hints.enemies = list.ToArray();
            if (IsTestRun)
                hints.ClearLearnedForTest();
        }

        /// Shared pool: both heroes can use every weapon;
        /// style differs per hero x weapon (WeaponMoves2D).
        void ShareWeaponPool()
        {
            var a = heroA?.GetComponentInChildren<WeaponSocket2D>();
            var b = heroB?.GetComponentInChildren<WeaponSocket2D>();
            if (a == null || b == null) return;
            foreach (var (src, dst) in new[] { (a, b), (b, a) })
                foreach (var w in src.weapons)
                    if (!dst.weapons.Exists(x => x.id == w.id))
                        dst.weapons.Add(new WeaponSocket2D.WeaponEntry
                        {
                            id = w.id, displayName = w.displayName,
                            sprite = w.sprite,
                            localOffset = w.localOffset,
                            localAngle = w.localAngle, scale = w.scale,
                            damage = w.damage,
                            poiseBonus = w.poiseBonus,
                            range = w.range, unlocked = false,
                        });
        }

        void LockAllWeapons(HeroMotor2D hero)
        {
            if (hero == null) return;
            var socket = hero.GetComponentInChildren<WeaponSocket2D>();
            if (socket == null) return;
            // chapter weapons, all locked, earned by pickup:
            // Luo hammer/pipe/hoe/pole/shotgun/sign/chainsaw
            // Xia wrench/pistol/screwdriver/smg/nailgun
            // shared pool: keep all 12, all locked at start
            foreach (var w in socket.weapons)
            {
                w.unlocked = false;
                // damage/poise fields are a bonus over the hero panel
                if (SoftLockTuning.WeaponBonus(w.id, out float bd,
                                               out float bp, out float br))
                { w.damage = bd; w.poiseBonus = bp; w.range = br; }
            }
            socket.currentIndex = 0;
            var sr = socket.GetComponent<SpriteRenderer>();
            if (sr != null) sr.enabled = false;   // empty hands until pickup
            socket.OnChanged += entry =>
            {
                if (sr != null) sr.enabled = entry != null && entry.unlocked;
            };
        }

        static bool IsTestRun =>
            string.Join(" ", System.Environment.GetCommandLineArgs())
                .Contains("luo2-slice-test");

        /// Weapons are earned by pickup and remembered by id
        /// (SaveService). Restore ONLY ids already earned; a
        /// fresh save restores nothing, heroes start unarmed.
        /// Restored weapons are not auto-equipped. Test runs
        /// clear the save first so "start unarmed" is real.
        void RestoreEarnedWeapons()
        {
            var a = heroA?.GetComponentInChildren<WeaponSocket2D>();
            if (a == null) return;
            var ids = a.weapons.ConvertAll(w => w.id);
            if (IsTestRun) SaveService.ClearWeaponsForTest(ids);
            foreach (var id in SaveService.UnlockedWeaponIds(ids))
                foreach (var h in new[] { heroA, heroB })
                    h?.GetComponentInChildren<WeaponSocket2D>()
                     ?.Unlock(id, equipNow: false);
        }

        void OnSwap(bool aActive, bool wasCancel)
        {
            sfx?.Play(SfxKind.Swap);
            if (vfx != null && Active != null)
                vfx.Play(VfxKind.DustDash,
                         Active.transform.position + Vector3.up * 0.25f,
                         Active.Facing < 0);
            RetargetVillagers();
            Debug.Log($"[Slice] swap -> {(aActive ? "Luo" : "Xia")} cancel={wasCancel}");
        }

        // Perfect dodge: 0.35s slow-mo, swap cooldown reset,
        // next landed hit +35%. Icon flash only, no floating text.
        void OnPerfectDodge(HeroHealth2D _)
        {
            PerfectDodgeTotal++;
            swap?.ResetCooldown();
            if (ActiveCombat != null) ActiveCombat.nextHitMul = 1.35f;
            hud?.ShowPerfectDodge();
            StartCoroutine(SlowMo());
            Debug.Log("[Slice] PERFECT DODGE");
        }

        IEnumerator SlowMo()
        {
            Time.timeScale = 0.25f;
            yield return new WaitForSecondsRealtime(0.35f);
            Time.timeScale = 1f;
        }

        // Active hero down: with a lit checkpoint armed he
        // respawns at its ring (bell + brief invulnerability, no
        // fail wall); only with no checkpoint yet does the fail
        // screen (big one-tap retry) show. Buddy always respawns.
        void OnHeroDown(HeroHealth2D health)
        {
            heroDowns++;
            bool savedByCheckpoint = checkpoints != null
                                     && checkpoints.HasCurrent;
            if (health == ActiveHealth && !savedByCheckpoint
                && flow != null && flow.State == FlowState.Playing)
                StartCoroutine(FailAfterDelay());
            else
                hud?.ShowIconFlash(null); // icon only, no words
        }

        IEnumerator FailAfterDelay()
        {
            yield return new WaitForSeconds(1f);  // see him fall first
            if (flow.State == FlowState.Playing) flow.ShowFail();
        }

        IEnumerator ResultAfterDelay()
        {
            yield return new WaitForSeconds(1.2f); // bell moment first
            while (flow.State == FlowState.Paused)
                yield return null;
            if (flow.State == FlowState.Playing)
                flow.ShowResult(Time.time - playStartedAt, koCount,
                                bestCombo, heroDowns);
        }

        System.Collections.Generic.IEnumerable<VillagerAttack2D>
            AllVillagers()
        {
            if (villagers != null)
                foreach (var v in villagers) if (v != null) yield return v;
            if (villageVillagers != null)
                foreach (var v in villageVillagers)
                    if (v != null) yield return v;
            if (finalVillagers != null)
                foreach (var v in finalVillagers)
                    if (v != null) yield return v;
        }

        void RetargetVillagers()
        {
            if (Active == null) return;
            foreach (var v in AllVillagers())
            {
                v.target = Active.transform;
                var npc = v.GetComponent<Npc2D>();
                if (npc != null) npc.target = Active.transform;
                var audio = v.GetComponent<VillageEnemyAudio2D>();
                if (audio != null) audio.target = Active.transform;
            }
            if (boss != null) boss.target = Active.transform;
            if (villageLevel != null)
                villageLevel.heroTarget = Active.transform;
        }

        void Update()
        {
            FollowBuddy();
            TickCombatState();
            TickFootsteps();
            if (hud != null)
            {
                if (ActiveHealth != null)
                { hud.hp = ActiveHealth.hp; hud.maxHp = ActiveHealth.maxHp; }
                if (ActiveCombat != null) hud.combo = ActiveCombat.ComboCount;
                if (combatB != null)
                {
                    hud.nailAmmo = combatB.NailAmmo;
                    hud.nailMagazine = combatB.nailMagazine;
                }
                if (Active != null)
                {
                    hud.dashCharges = Active.DashCharges;
                    hud.dashMaxCharges = Active.dashMaxCharges;
                }
                if (swap != null)
                {
                    hud.swapCooldownRatio = swap.CooldownRatio;
                    hud.assistPoints = swap.AssistPoints;
                    hud.assistMax = swap.assistMax;
                    hud.chainReady = swap.ChainReady;
                }
            }
            if (!bossStarted && villagers != null && villagers.Length > 0)
            {
                bool all = true;
                foreach (var v in villagers) if (v != null && !v.IsDown) all = false;
                if (all)
                {
                    bossStarted = true;
                    hud?.ShowIconFlash(null);
                    Debug.Log("[Slice] street clear");
                    if (boss != null)
                    {
                        // street-end mini-boss drops in; small heal
                        // so the fight starts fair after the street
                        foreach (var h in new[] { healthA, healthB })
                            if (h != null)
                                h.hp = Mathf.Min(h.maxHp, h.hp + 25f);
                        boss.ActivateEntrance(Active.transform);
                    }
                    else
                    {
                        cleared = true;
                        if (flow != null)
                            StartCoroutine(ResultAfterDelay());
                    }
                }
            }
            // village clear -> final waves (all 32 kinds) -> result
            if (villageOpened && !cleared
                && villageVillagers != null
                && villageVillagers.Length > 0)
            {
                bool all = true;
                foreach (var v in villageVillagers)
                    if (v != null && !v.IsDown) all = false;
                bool finalDone = finalDirector == null
                                 || finalDirector.AllWavesDown;
                if (all && finalDone)
                {
                    cleared = true;
                    hud?.ShowIconFlash(null);
                    Debug.Log("[Slice] village + final clear");
                    if (flow != null)
                        StartCoroutine(ResultAfterDelay());
                }
            }
            TickZones();
            TickChainsaw();
        }

        // Chainsaw cut loop follows the active hero: on while he
        // is attacking with the saw equipped, pitch up when a hit
        // just landed (biting), free-spin pitch otherwise.
        void TickChainsaw()
        {
            if (sfx == null) return;
            var c = ActiveCombat;
            bool wanted = c != null && c.CurrentWeaponId == "chainsaw"
                          && c.IsAttacking;
            bool cutting = Time.time - lastCombatAt < 0.35f;
            sfx.SetChainsawLoop(wanted, cutting);
        }

        // Ambient bed + BGM by hero zone: street / village gate /
        // village inner (arch at x~60.8). Boss BGM overrides all.
        void TickZones()
        {
            if (Active == null) return;
            float x = Active.transform.position.x;
            int zone = x >= 60.8f ? 2 : x >= 39f ? 1 : 0;
            sfx?.SetAmbientZone(zone);
            music?.SetVillageMode(zone > 0 && villageOpened);
        }

        /// Boss down: paifang gate opens, village enemies wake,
        /// camera range extends, small heal. No result yet.
        void OpenVillage()
        {
            if (villageOpened) return;
            villageOpened = true;
            if (villageBarrier != null)
                villageBarrier.SetActive(false);
            if (villageVillagers != null)
                foreach (var v in villageVillagers)
                    if (v != null) v.gameObject.SetActive(true);
            if (cameraRig != null) cameraRig.maxX = 100f;
            foreach (var h in new[] { healthA, healthB })
                if (h != null)
                    h.hp = Mathf.Min(h.maxHp, h.hp + 25f);
            hud?.ShowIconFlash(null);
            RetargetVillagers();
            Debug.Log("[Slice] village gate open");
        }


        // ---------- Day-2 audio / VFX wiring ----------
        void WireAudioVfx()
        {
            ApplyFlashMaterial();
            foreach (var combat in new[] { combatA, combatB })
            {
                if (combat == null) continue;
                var c = combat;
                c.OnSwing += (heavy, step, facing) =>
                {
                    // per-weapon swing (WEAPONS-AUDIO-MANIFEST);
                    // bare fists / entry / slam keep the hero swing
                    // guns/chainsaw get their own sounds (GUNS
                    // manifest), never the generic swing; entry /
                    // slam keep the hero swing (LastSwingWeaponId
                    // is only set by a real swing)
                    string swingId = c.LastSwingWeaponId;
                    if (swingId != "chainsaw")   // loop is its voice
                    sfx?.Play(swingId switch
                    {
                        "pipe" => SfxKind.PipeSwing,
                        "sign" => SfxKind.RoadSignSwing,
                        "screwdriver" => SfxKind.ScrewdriverThrust,
                        "nailgun" => c.LastSwingDry
                            ? SfxKind.NailGunEmpty
                            : SfxKind.NailGunFire,
                        "pistol" => SfxKind.PistolFire,
                        "smg" => SfxKind.SmgFire,
                        "shotgun" => SfxKind.ShotgunFire,
                        _ => heavy ? SfxKind.SwingHeavy
                                   : SfxKind.SwingLight,
                    });
                    if (swingId == "shotgun")
                        sfx?.PlayDelayed(SfxKind.ShotgunPump, 0.35f);
                    // no slash arc for guns / chainsaw (tracer +
                    // muzzle flash / saw teeth are the tell)
                    if (!MeleeCombat2D.IsGun(swingId)
                        && swingId != "chainsaw")
                        vfx?.Play(heavy ? VfxKind.SlashLuo
                                        : VfxKind.SlashXia,
                            c.transform.position
                            + new Vector3(facing * 0.85f, 1.15f, 0f),
                            facing < 0, step >= 2 ? 1.15f : 1f);
                };
                c.OnHitDetailed += (victim, dmg, step, result, hitPos, heavy) =>
                {
                    lastCombatAt = Time.time;
                    bool frontalShield =
                        result == VillagerHitResult.PostureHit;
                    // per-weapon hit; sign frontal = iron-plate block
                    // clang, screwdriver finisher = bell burst
                    // (replaces the normal hit, never stacked)
                    string wid = c.LastSwingWeaponId;
                    if (wid == "sign" && frontalShield)
                        sfx?.Play(SfxKind.RoadSignBlock);
                    else if (frontalShield)
                        // dedicated shield-face thud (manifest),
                        // replaces the generic hit/clang this hit;
                        // back hits never play it (not frontal)
                        sfx?.Play(SfxKind.GuardShieldBlock);
                    else if (wid == "sign" && step >= 2)
                        sfx?.Play(SfxKind.RoadSignSlam);
                    else if (wid == "nailgun")
                        sfx?.Play(SfxKind.NailGunPin);
                    else if (wid == "pipe") sfx?.Play(SfxKind.PipeHit);
                    else if (wid == "screwdriver")
                        sfx?.Play(step >= 2
                            ? SfxKind.ScrewdriverFinisher
                            : SfxKind.ScrewdriverHit);
                    else if (heavy)
                        sfx?.Play(step >= 2 || frontalShield
                            ? SfxKind.HitFleshHeavy : SfxKind.HitFlesh);
                    else sfx?.Play(SfxKind.HitMetalXia);
                    if (vfx == null) return;
                    bool finisher = step >= 2 || frontalShield;
                    vfx.Play(heavy || finisher ? VfxKind.SparkHeavy
                                               : VfxKind.SparkLight,
                             hitPos, c.motor != null && c.motor.Facing < 0);
                    if (finisher)
                    {
                        vfx.Play(VfxKind.ImpactRing, hitPos);
                        vfx.BurstShards(hitPos, bell: false,
                                        heavy ? 10 : 5);
                    }
                    else if (!heavy)
                        vfx.BurstShards(hitPos, bell: true, 4, 2.2f);
                };
            }
            // weapon cycle click (Q / touch button), distinct from
            // the hero-swap bells; unlock-equip does not fire this
            foreach (var hero in new[] { heroA, heroB })
            {
                var socket = hero != null
                    ? hero.GetComponentInChildren<WeaponSocket2D>()
                    : null;
                if (socket != null)
                    socket.OnSwitched += entry =>
                    {
                        // chainsaw pull-start on equip, stop clip
                        // when put away (manifest); others click
                        if (entry != null && entry.id == "chainsaw")
                            sfx?.Play(SfxKind.ChainsawStart);
                        else
                            sfx?.Play(SfxKind.WeaponSwitch);
                    };
            }
            foreach (var motor in new[] { heroA, heroB })
            {
                if (motor == null) continue;
                var m = motor;
                m.Jumped += () =>
                {
                    if (m.isActive) sfx?.Play(SfxKind.Jump);
                    vfx?.Play(VfxKind.DustLand,
                              m.transform.position + Vector3.up * 0.2f,
                              m.Facing < 0, 0.7f);
                };
                m.DoubleJumped += () =>
                {
                    if (m.isActive) sfx?.Play(SfxKind.Jump, 1.12f);
                    vfx?.Play(VfxKind.DustDash,
                              m.transform.position + Vector3.up * 0.2f,
                              m.Facing < 0, 0.8f);
                };
                m.Landed += () =>
                {
                    if (m.isActive) sfx?.Play(SfxKind.Land);
                    vfx?.Play(VfxKind.DustLand,
                              m.transform.position + Vector3.up * 0.2f,
                              m.Facing < 0);
                };
                m.Dashed += () =>
                {
                    if (m.isActive) sfx?.Play(SfxKind.SwingLight);
                    vfx?.Play(VfxKind.DustDash,
                              m.transform.position + Vector3.up * 0.25f,
                              m.Facing < 0);
                };
                m.SlamLanded += () =>
                {
                    sfx?.Play(SfxKind.HitFleshHeavy);
                    if (vfx == null) return;
                    var feet = m.transform.position + Vector3.up * 0.15f;
                    vfx.Play(VfxKind.DustLand, feet, m.Facing < 0, 1.4f);
                    vfx.Play(VfxKind.SlamCrack, feet + Vector3.down * 0.05f);
                    vfx.Play(VfxKind.ImpactRing,
                             feet + Vector3.up * 0.2f, false, 1.6f, 0.45f);
                };
                EnsureGrounded(m.gameObject);
                vfx?.AttachShadow(m.transform, 1.15f);
            }
            foreach (var h in new[] { healthA, healthB })
            {
                if (h == null) continue;
                var health = h;
                health.OnChanged += _ =>
                    sfx?.Play(health == healthA ? SfxKind.HurtLuo
                                                : SfxKind.HurtXia);
            }
            foreach (var v in AllVillagers())
                {
                    var npc = v.GetComponent<Npc2D>();
                    if (npc == null) continue;
                    EnsureGrounded(npc.gameObject);
                    vfx?.AttachShadow(npc.transform, 1.05f);
                    if (npc.kind == VillagerKind.Guard)
                    {
                        vfx?.AttachCrackIcon(npc);
                        vfx?.AttachGuardArc(npc);
                    }
                    // prewarm HitFlash at startup: first hit must
                    // not AddComponent mid-combat (Q02)
                    if (npc.GetComponent<Luo2.Combat.Feel.HitFlash>() == null)
                        npc.gameObject.AddComponent<Luo2.Combat.Feel.HitFlash>();
                    npc.OnShieldBroken += n =>
                    {
                        lastCombatAt = Time.time;
                        sfx?.Play(SfxKind.ShieldBreak);
                        if (vfx == null) return;
                        var pos = n.transform.position
                                  + new Vector3(n.FacingDir * 0.6f, 1.1f, 0f);
                        vfx.Play(VfxKind.ImpactRing, pos, false, 1.2f);
                        vfx.BurstShards(pos, bell: false, 10, 3.6f);
                    };
                    npc.OnPoiseBroken += n =>
                    {
                        sfx?.Play(SfxKind.HitFleshHeavy);
                        vfx?.Play(VfxKind.ImpactRing,
                                  n.transform.position + Vector3.up * 1f,
                                  false, 0.9f);
                    };
                    npc.OnDownEvent += n =>
                    {
                        koCount++;
                        // copper bell breaks, villager wakes up;
                        // village kinds have their own down-wake
                        // sting (bell included) - don't stack
                        bool villageKind =
                            n.kind == VillagerKind.HoeFarmer
                            || n.kind == VillagerKind.LanternPatrol;
                        if (!villageKind)
                        {
                            sfx?.Play(SfxKind.BellShatter);
                            sfx?.Play(SfxKind.Down);
                        }
                        sfx?.DuckAmbient(1f);
                        music?.Duck();
                        if (vfx == null) return;
                        var pos = n.transform.position + Vector3.up * 1.2f;
                        vfx.Play(VfxKind.BellBurst, pos);
                        vfx.Play(VfxKind.BellHalo,
                                 n.transform.position + Vector3.up * 2.15f);
                        vfx.BurstShards(pos, bell: true, 12, 3.4f);
                        vfx.Play(VfxKind.DustLand,
                                 n.transform.position + Vector3.up * 0.2f);
                    };
                }
            if (boss != null)
            {
                EnsureGrounded(boss.gameObject);
                vfx?.AttachShadow(boss.transform, 0.95f);
                if (boss.GetComponent<Luo2.Combat.Feel.HitFlash>() == null)
                    boss.gameObject.AddComponent<Luo2.Combat.Feel.HitFlash>();
                boss.OnEntrance += b =>
                {
                    lastCombatAt = Time.time;
                    sfx?.Play(SfxKind.BossEntrance);
                    music?.Duck();   // ducked under entrance bells
                    music?.SetBossMode(true);  // crossfade to boss BGM
                    vfx?.Play(VfxKind.ImpactRing,
                              b.transform.position + Vector3.up * 0.4f,
                              false, 1.6f);
                    vfx?.Play(VfxKind.DustLand,
                              b.transform.position + Vector3.up * 0.2f,
                              false, 1.4f);
                };
                // boss warnings are dedicated red: registered in
                // the cap-2 system (red priority), never stacked
                // with a generic red, never cut / stinged
                boss.OnSonicWindup += b =>
                    sfx?.PlayTelegraphKind(b, true,
                        SfxKind.BossBellTelegraph);
                boss.OnSlamWindup += b =>
                    sfx?.PlayTelegraphKind(b, true,
                        SfxKind.BossPounceTelegraph);
                boss.OnHurt += b => sfx?.Play(SfxKind.BossHurt);
                boss.OnSonic += b =>
                {
                    lastCombatAt = Time.time;
                    sfx?.Play(SfxKind.BossSonic);
                    vfx?.Play(VfxKind.ImpactRing,
                              b.transform.position + Vector3.up * 1f,
                              false, 1.3f);
                };
                boss.OnSlamLand += b =>
                {
                    lastCombatAt = Time.time;
                    // loudest tier; manifest: do not stack heavy hit
                    sfx?.Play(SfxKind.BossSlamLand);
                    if (vfx == null) return;
                    var feet = b.transform.position + Vector3.up * 0.15f;
                    vfx.Play(VfxKind.DustLand, feet, false, 1.6f);
                    vfx.Play(VfxKind.SlamCrack, feet + Vector3.down * 0.05f);
                    vfx.Play(VfxKind.ImpactRing,
                             feet + Vector3.up * 0.2f, false, 1.8f, 0.45f);
                };
                boss.OnPhase2 += b =>
                {
                    sfx?.Play(SfxKind.BossBellTelegraph);
                    sfx?.Play(SfxKind.ShieldBreak);
                    vfx?.Play(VfxKind.BellHalo,
                              b.transform.position + Vector3.up * 1.9f);
                };
                boss.OnStaggered += b =>
                {
                    sfx?.Play(SfxKind.HitFleshHeavy);
                    vfx?.Play(VfxKind.ImpactRing,
                              b.transform.position + Vector3.up * 1f,
                              false, 1.1f);
                };
                boss.OnDefeated += b =>
                {
                    koCount++;
                    sfx?.Play(SfxKind.BossDown);
                    sfx?.Play(SfxKind.BellShatter);
                    sfx?.DuckAmbient(1f);
                    music?.Duck();
                    music?.SetBossMode(false); // fade back to stems
                    if (vfx != null)
                    {
                        var pos = b.transform.position + Vector3.up * 1.1f;
                        vfx.Play(VfxKind.BellBurst, pos);
                        vfx.Play(VfxKind.BellHalo,
                                 b.transform.position + Vector3.up * 2f);
                        vfx.BurstShards(pos, bell: true, 14, 3.6f);
                    }
                    Debug.Log("[Slice] boss defeated");
                    OpenVillage();   // into the village, not result
                };
            }
            WeaponUnlock2D.OnWeaponUnlocked += HandleUnlockFx;
        }

        void HandleUnlockFx(string id, string display)
        {
            SaveService.MarkWeaponUnlocked(id);
            // shared pool: partner unlocks too (not auto-equipped)
            foreach (var h in new[] { heroA, heroB })
                h?.GetComponentInChildren<WeaponSocket2D>()
                 ?.Unlock(id, equipNow: false);
            // grab layer (hand on the grip) under the unlock sting
            sfx?.Play(SfxKind.WeaponPickupGrab);
            sfx?.Play(SfxKind.WeaponUnlock);
            sfx?.DuckAmbient(1f);
            music?.Duck();
            if (vfx != null && Active != null)
                vfx.Play(VfxKind.ImpactRing,
                         Active.transform.position + Vector3.up * 1.1f,
                         false, 1.1f);
        }

        void OnDestroy() =>
            WeaponUnlock2D.OnWeaponUnlocked -= HandleUnlockFx;

        // Shared sprite material with _FlashAmount so HitFlash can
        // white-flash any character part (manifest: no flash sprites).
        void ApplyFlashMaterial()
        {
            var mat = flashMaterial;
            if (mat == null)
            {
                var shader = Shader.Find("Luo2/SpriteFlash2D");
                if (shader == null)
                {
                    Debug.LogWarning("[Slice] SpriteFlash2D shader missing");
                    return;
                }
                mat = new Material(shader);
            }
            var roots = new System.Collections.Generic.List<GameObject>();
            if (heroA != null) roots.Add(heroA.gameObject);
            if (heroB != null) roots.Add(heroB.gameObject);
            foreach (var v in AllVillagers())
                roots.Add(v.gameObject);
            if (boss != null) roots.Add(boss.gameObject);
            int n = 0;
            foreach (var root in roots)
                foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (sr.gameObject.name.StartsWith("ShieldTell")
                        || sr.gameObject.name.StartsWith("PosturePip")
                        || sr.gameObject.name.StartsWith("Telegraph"))
                        continue;
                    sr.sharedMaterial = mat;
                    n++;
                }
            Debug.Log($"[Slice] flash material on {n} sprite renderers");
        }

        void TickCombatState()
        {
            if (music == null || Active == null) return;
            bool combat = Time.time - lastCombatAt < 4f
                || (boss != null && boss.IsActive && !boss.IsDown);
            if (!combat)
                foreach (var v in AllVillagers())
                {
                    if (v.IsDown || !v.gameObject.activeInHierarchy)
                        continue;
                    if (Mathf.Abs(v.transform.position.x
                                  - Active.transform.position.x) < 7f)
                    { combat = true; break; }
                }
            music.SetCombat(combat);
        }

        // Every rig character gets stride/ground grounding
        // (anti-float): heroes, all villagers, boss.
        static void EnsureGrounded(GameObject go)
        {
            if (go != null
                && go.GetComponent<GroundedLocomotion2D>() == null)
                go.AddComponent<GroundedLocomotion2D>();
        }

        void TickFootsteps()
        {
            if (Active == null) return;
            Vector3 p = Active.transform.position;
            if (Active.IsGrounded)
            {
                footstepAccum += Mathf.Abs(p.x - lastActivePos.x);
                if (footstepAccum > 0.95f) // one stride = half run cycle
                {
                    footstepAccum = 0f;
                    sfx?.Play(SfxKind.Footstep);
                }
            }
            lastActivePos = p;
        }

        void FollowBuddy()
        {
            // ZZZ-style: standby hero is OFF screen, never a
            // visible follower. Keep him parked at the active
            // hero so checkpoints/respawn stay consistent.
            var buddy = Buddy; var active = Active;
            if (buddy == null || active == null) return;
            buddy.transform.position = active.transform.position;
        }

    }
}
