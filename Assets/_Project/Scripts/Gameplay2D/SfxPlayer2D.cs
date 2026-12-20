using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    public enum SfxKind
    {
        SwingLight, SwingHeavy, HitFlesh, HitFleshHeavy, HitMetalXia,
        ShieldBreak, KnockbackLand, Down, Jump, Land, Footstep, Swap,
        WeaponUnlock, BellShatter, HurtLuo, HurtXia, UiConfirm, UiCancel,
        Clang,
        // He Shangsheng boss set (Audio2D/BossVillage manifest)
        BossBellTelegraph, BossSonic, BossPounceTelegraph, BossSlamLand,
        BossHurt, BossDown, BossEntrance,
        // village inner enemies (VILLAGE-INNER-AUDIO-MANIFEST)
        HoeAlert, HoeTelegraph, HoeSwing, HoeChopGround, HoeHit,
        HoePullOut, HoeHurt, HoeDownWake,
        LanternAlert, LanternTelegraph, LanternSwing, LanternHit,
        LanternHurt, LanternDownWake,
        // breakables + drops + collectibles
        // (BREAKABLES-COLLECTIBLES-AUDIO-MANIFEST, 40 clips)
        BreakWineJarHit, BreakWineJarBreak,
        BreakWoodBarrelHit, BreakWoodBarrelBreak,
        BreakWaterBarrierHit, BreakWaterBarrierBreak,
        BreakHayBaleHit, BreakHayBaleBreak,
        BreakCardboardHit, BreakCardboardBreak,
        BreakWoodCrateHit, BreakWoodCrateBreak,
        DropPop, DropLand, DropPickup,
        CollectKey, CollectFlyer, CollectBellShard,
        CollectFlyHud, CollectSlotConfirm,
        // checkpoint stands (CHECKPOINT-AUDIO manifest, 6 clips)
        CheckpointActivate, CheckpointRespawn, CheckpointNearby,
        // weapons (WEAPONS-AUDIO-MANIFEST, 39 clips): per-weapon
        // swing/hit so pipe/sign/screwdriver/nailgun don't borrow
        // the hammer/wrench sounds
        PipeSwing, PipeHit,
        RoadSignSwing, RoadSignBlock, RoadSignSlam,
        ScrewdriverThrust, ScrewdriverHit, ScrewdriverFinisher,
        NailGunFire, NailGunPin, NailGunPinWall,
        NailGunEmpty, NailGunReload,
        WeaponPickupGrab, WeaponSwitch,
        // dedicated street telegraphs (TELEGRAPH-AUDIO-MANIFEST,
        // 16 clips in Audio2D/Telegraph): yellow high double-ping,
        // red low triple-drum; the old pitch-split copper-bell
        // mapping is retired, no dual track
        TelegraphYellow, TelegraphRed,
        DeliveryHornWarn, DancerFanFlash, DeliverySweatDrop,
        GuardRageStart, TelegraphInterrupt, GuardShieldBlock,
        // firecracker string (C1 audio, Audio2D/Firecracker)
        FirecrackerFuse, FirecrackerBurst,
        // guns + chainsaw (GUNS-AUDIO-MANIFEST, 20 clips);
        // empty/reload are spares until a magazine system exists
        PistolFire, SmgFire, ShotgunFire, ShotgunPump,
        GunEmptyClick, GunReloadMag,
        ChainsawStart, ChainsawStop,
        // village door (DOOR-AUDIO manifest, 10 clips) +
        // collect-bell-full clear-heart chime (Q12)
        DoorLatch, DoorCreak, DoorOpenBump, DoorClose,
        DoorLockedRattle, CollectBellFull
    }

    /// Pooled SFX player (standard Unity approach: prewarmed
    /// AudioSources, PlayOneShot, zero Instantiate in combat).
    /// Clips are assigned by the scene builder and grouped by file
    /// name prefix; each play picks a random variant (never the same
    /// one twice in a row), random pitch 0.90-1.15 per category and
    /// +-10% volume. Priorities: break/unlock/bell > hit > swing >
    /// footstep/UI; a full pool steals the lowest-priority voice.
    public class SfxPlayer2D : MonoBehaviour
    {
        public AudioClip[] clips;                 // all sfx_* variants
        public AudioClip ambientStreet;           // amb_street_dusk_loop
        public AudioClip ambientRooftop;          // amb_rooftop_alley_loop
        public AudioClip ambientVillageGate;      // amb_village_dusk_loop
        public AudioClip ambientVillageInner;     // amb_village_inner_loop
        // sfx_chainsaw_cut_loop: builder skips _loop files in the
        // generic pool, so it is assigned by path and played on a
        // dedicated looping source (GUNS-AUDIO-MANIFEST red note)
        public AudioClip chainsawLoop;
        public int poolSize = 16;
        public float ambientVolume = 0.28f;       // with BGM playing

        public static SfxPlayer2D Instance { get; private set; }
        public Dictionary<SfxKind, int> PlayCounts { get; } =
            new Dictionary<SfxKind, int>();
        public float LastPitch { get; private set; } = 1f;
        public Dictionary<SfxKind, int> LastPlayFrame { get; } =
            new Dictionary<SfxKind, int>();
        public bool AmbientPlaying =>
            ambientSource != null && ambientSource.isPlaying;
        public int ActiveVoices
        {
            get { int n = 0; foreach (var v in voices) if (v.Source.isPlaying) n++; return n; }
        }

        struct Cfg { public float Vol, PitchMin, PitchMax; public int Priority; }
        static readonly Dictionary<SfxKind, Cfg> Config =
            new Dictionary<SfxKind, Cfg>
        {
            { SfxKind.SwingLight,    new Cfg { Vol = .70f, PitchMin = .92f, PitchMax = 1.12f, Priority = 2 } },
            { SfxKind.SwingHeavy,    new Cfg { Vol = .85f, PitchMin = .90f, PitchMax = 1.05f, Priority = 2 } },
            { SfxKind.HitFlesh,      new Cfg { Vol = .90f, PitchMin = .90f, PitchMax = 1.15f, Priority = 3 } },
            { SfxKind.HitFleshHeavy, new Cfg { Vol = 1.0f, PitchMin = .90f, PitchMax = 1.05f, Priority = 3 } },
            { SfxKind.HitMetalXia,   new Cfg { Vol = .90f, PitchMin = .95f, PitchMax = 1.15f, Priority = 3 } },
            { SfxKind.ShieldBreak,   new Cfg { Vol = 1.0f, PitchMin = .95f, PitchMax = 1.05f, Priority = 5 } },
            { SfxKind.KnockbackLand, new Cfg { Vol = .85f, PitchMin = .90f, PitchMax = 1.10f, Priority = 2 } },
            { SfxKind.Down,          new Cfg { Vol = .90f, PitchMin = .92f, PitchMax = 1.08f, Priority = 4 } },
            { SfxKind.Jump,          new Cfg { Vol = .60f, PitchMin = .95f, PitchMax = 1.10f, Priority = 1 } },
            { SfxKind.Land,          new Cfg { Vol = .65f, PitchMin = .92f, PitchMax = 1.08f, Priority = 1 } },
            { SfxKind.Footstep,      new Cfg { Vol = .50f, PitchMin = .92f, PitchMax = 1.10f, Priority = 0 } },
            { SfxKind.Swap,          new Cfg { Vol = .80f, PitchMin = .98f, PitchMax = 1.05f, Priority = 4 } },
            { SfxKind.WeaponUnlock,  new Cfg { Vol = 1.0f, PitchMin = 1f,   PitchMax = 1f,    Priority = 5 } },
            { SfxKind.BellShatter,   new Cfg { Vol = .95f, PitchMin = .98f, PitchMax = 1.03f, Priority = 5 } },
            { SfxKind.HurtLuo,       new Cfg { Vol = .80f, PitchMin = .94f, PitchMax = 1.08f, Priority = 3 } },
            { SfxKind.HurtXia,       new Cfg { Vol = .80f, PitchMin = .94f, PitchMax = 1.08f, Priority = 3 } },
            { SfxKind.UiConfirm,     new Cfg { Vol = .60f, PitchMin = 1f,   PitchMax = 1f,    Priority = 1 } },
            { SfxKind.UiCancel,      new Cfg { Vol = .60f, PitchMin = 1f,   PitchMax = 1f,    Priority = 1 } },
            { SfxKind.Clang,         new Cfg { Vol = .70f, PitchMin = 1.0f, PitchMax = 1.12f, Priority = 3 } },
            // boss manifest volumes/pitch ranges
            { SfxKind.BossBellTelegraph,   new Cfg { Vol = .90f, PitchMin = .98f, PitchMax = 1.03f, Priority = 4 } },
            { SfxKind.BossSonic,           new Cfg { Vol = 1.0f, PitchMin = .95f, PitchMax = 1.05f, Priority = 4 } },
            { SfxKind.BossPounceTelegraph, new Cfg { Vol = .90f, PitchMin = .95f, PitchMax = 1.05f, Priority = 4 } },
            { SfxKind.BossSlamLand,        new Cfg { Vol = 1.0f, PitchMin = .92f, PitchMax = 1.05f, Priority = 5 } },
            { SfxKind.BossHurt,            new Cfg { Vol = .80f, PitchMin = .94f, PitchMax = 1.10f, Priority = 3 } },
            { SfxKind.BossDown,            new Cfg { Vol = .95f, PitchMin = 1f,   PitchMax = 1f,    Priority = 5 } },
            { SfxKind.BossEntrance,        new Cfg { Vol = .95f, PitchMin = 1f,   PitchMax = 1f,    Priority = 5 } },
            // village manifest volumes / pitch ranges; telegraphs
            // priority 4 so they cut through BGM + ambient
            { SfxKind.HoeAlert,        new Cfg { Vol = .90f, PitchMin = .96f, PitchMax = 1.04f, Priority = 4 } },
            { SfxKind.HoeTelegraph,    new Cfg { Vol = .95f, PitchMin = .98f, PitchMax = 1.03f, Priority = 4 } },
            { SfxKind.HoeSwing,        new Cfg { Vol = .90f, PitchMin = .95f, PitchMax = 1.05f, Priority = 3 } },
            { SfxKind.HoeChopGround,   new Cfg { Vol = 1f,   PitchMin = .94f, PitchMax = 1.04f, Priority = 5 } },
            { SfxKind.HoeHit,          new Cfg { Vol = 1f,   PitchMin = .95f, PitchMax = 1.05f, Priority = 4 } },
            { SfxKind.HoePullOut,      new Cfg { Vol = .85f, PitchMin = .97f, PitchMax = 1.03f, Priority = 3 } },
            { SfxKind.HoeHurt,         new Cfg { Vol = .80f, PitchMin = .94f, PitchMax = 1.08f, Priority = 3 } },
            { SfxKind.HoeDownWake,     new Cfg { Vol = .95f, PitchMin = 1f,   PitchMax = 1f,    Priority = 5 } },
            { SfxKind.LanternAlert,    new Cfg { Vol = .90f, PitchMin = .97f, PitchMax = 1.04f, Priority = 4 } },
            { SfxKind.LanternTelegraph,new Cfg { Vol = .95f, PitchMin = .98f, PitchMax = 1.03f, Priority = 4 } },
            { SfxKind.LanternSwing,    new Cfg { Vol = .90f, PitchMin = .95f, PitchMax = 1.05f, Priority = 3 } },
            { SfxKind.LanternHit,      new Cfg { Vol = 1f,   PitchMin = .95f, PitchMax = 1.05f, Priority = 4 } },
            { SfxKind.LanternHurt,     new Cfg { Vol = .80f, PitchMin = .95f, PitchMax = 1.10f, Priority = 3 } },
            { SfxKind.LanternDownWake, new Cfg { Vol = .95f, PitchMin = 1f,   PitchMax = 1f,    Priority = 5 } },
            // breakables manifest volumes/pitch; priority ladder:
            // collect/slot 4 > break 3 > hit/drop-pickup 2 >
            // pop/land/fly 1 (all below shield-break/unlock 5)
            { SfxKind.BreakWineJarHit,      new Cfg { Vol = .80f, PitchMin = .94f, PitchMax = 1.10f, Priority = 2 } },
            { SfxKind.BreakWineJarBreak,    new Cfg { Vol = .90f, PitchMin = .95f, PitchMax = 1.08f, Priority = 3 } },
            { SfxKind.BreakWoodBarrelHit,   new Cfg { Vol = .80f, PitchMin = .92f, PitchMax = 1.08f, Priority = 2 } },
            { SfxKind.BreakWoodBarrelBreak, new Cfg { Vol = .90f, PitchMin = .94f, PitchMax = 1.06f, Priority = 3 } },
            { SfxKind.BreakWaterBarrierHit,   new Cfg { Vol = .80f, PitchMin = .92f, PitchMax = 1.08f, Priority = 2 } },
            { SfxKind.BreakWaterBarrierBreak, new Cfg { Vol = .90f, PitchMin = .94f, PitchMax = 1.06f, Priority = 3 } },
            { SfxKind.BreakHayBaleHit,      new Cfg { Vol = .70f, PitchMin = .94f, PitchMax = 1.12f, Priority = 2 } },
            { SfxKind.BreakHayBaleBreak,    new Cfg { Vol = .80f, PitchMin = .95f, PitchMax = 1.10f, Priority = 3 } },
            { SfxKind.BreakCardboardHit,    new Cfg { Vol = .70f, PitchMin = .94f, PitchMax = 1.12f, Priority = 2 } },
            { SfxKind.BreakCardboardBreak,  new Cfg { Vol = .80f, PitchMin = .95f, PitchMax = 1.10f, Priority = 3 } },
            { SfxKind.BreakWoodCrateHit,    new Cfg { Vol = .80f, PitchMin = .92f, PitchMax = 1.08f, Priority = 2 } },
            { SfxKind.BreakWoodCrateBreak,  new Cfg { Vol = .90f, PitchMin = .94f, PitchMax = 1.06f, Priority = 3 } },
            { SfxKind.DropPop,              new Cfg { Vol = .65f, PitchMin = .96f, PitchMax = 1.12f, Priority = 1 } },
            { SfxKind.DropLand,             new Cfg { Vol = .60f, PitchMin = .95f, PitchMax = 1.08f, Priority = 1 } },
            { SfxKind.DropPickup,           new Cfg { Vol = .75f, PitchMin = .98f, PitchMax = 1.06f, Priority = 2 } },
            { SfxKind.CollectKey,           new Cfg { Vol = .90f, PitchMin = 1f,   PitchMax = 1f,    Priority = 4 } },
            { SfxKind.CollectFlyer,         new Cfg { Vol = .90f, PitchMin = 1f,   PitchMax = 1f,    Priority = 4 } },
            { SfxKind.CollectBellShard,     new Cfg { Vol = .90f, PitchMin = 1f,   PitchMax = 1f,    Priority = 4 } },
            { SfxKind.CollectFlyHud,        new Cfg { Vol = .55f, PitchMin = .98f, PitchMax = 1.04f, Priority = 1 } },
            { SfxKind.CollectSlotConfirm,   new Cfg { Vol = .85f, PitchMin = 1f,   PitchMax = 1f,    Priority = 4 } },
            // checkpoint manifest: activate vol .9 pitch fixed 1.0
            // (same save sound every time builds trust), priority
            // below telegraphs (4) so warnings always win; nearby
            // is footstep-tier and the first voice dropped
            { SfxKind.CheckpointActivate,   new Cfg { Vol = .90f, PitchMin = 1f,   PitchMax = 1f,    Priority = 3 } },
            { SfxKind.CheckpointRespawn,    new Cfg { Vol = .85f, PitchMin = 1f,   PitchMax = 1f,    Priority = 3 } },
            { SfxKind.CheckpointNearby,     new Cfg { Vol = .70f, PitchMin = .98f, PitchMax = 1.02f, Priority = 0 } },
            // weapons manifest volumes/pitch; priority ladder:
            // sign slam/block + screwdriver finisher 5 > hit/pin 4 >
            // fire/swing 3 > switch/empty/reload 2
            { SfxKind.PipeSwing,            new Cfg { Vol = .80f, PitchMin = .92f, PitchMax = 1.08f, Priority = 3 } },
            { SfxKind.PipeHit,              new Cfg { Vol = .95f, PitchMin = .90f, PitchMax = 1.10f, Priority = 4 } },
            { SfxKind.RoadSignSwing,        new Cfg { Vol = .85f, PitchMin = .92f, PitchMax = 1.05f, Priority = 3 } },
            { SfxKind.RoadSignBlock,        new Cfg { Vol = 1f,   PitchMin = .94f, PitchMax = 1.06f, Priority = 5 } },
            { SfxKind.RoadSignSlam,         new Cfg { Vol = 1f,   PitchMin = .90f, PitchMax = 1.03f, Priority = 5 } },
            { SfxKind.ScrewdriverThrust,    new Cfg { Vol = .65f, PitchMin = .95f, PitchMax = 1.18f, Priority = 3 } },
            { SfxKind.ScrewdriverHit,       new Cfg { Vol = .80f, PitchMin = .95f, PitchMax = 1.18f, Priority = 4 } },
            { SfxKind.ScrewdriverFinisher,  new Cfg { Vol = .95f, PitchMin = .98f, PitchMax = 1.05f, Priority = 5 } },
            { SfxKind.NailGunFire,          new Cfg { Vol = .85f, PitchMin = .94f, PitchMax = 1.12f, Priority = 3 } },
            { SfxKind.NailGunPin,           new Cfg { Vol = .90f, PitchMin = .94f, PitchMax = 1.10f, Priority = 4 } },
            { SfxKind.NailGunPinWall,       new Cfg { Vol = .80f, PitchMin = .94f, PitchMax = 1.08f, Priority = 3 } },
            { SfxKind.NailGunEmpty,         new Cfg { Vol = .70f, PitchMin = .97f, PitchMax = 1.05f, Priority = 2 } },
            { SfxKind.NailGunReload,        new Cfg { Vol = .60f, PitchMin = .98f, PitchMax = 1.04f, Priority = 2 } },
            { SfxKind.WeaponPickupGrab,     new Cfg { Vol = .85f, PitchMin = 1f,   PitchMax = 1f,    Priority = 4 } },
            { SfxKind.WeaponSwitch,         new Cfg { Vol = .70f, PitchMin = .96f, PitchMax = 1.08f, Priority = 2 } },
            // telegraph manifest vol/pitch (narrow pitch: the
            // warning is the player's timing ruler); priority
            // ladder red/rage 5 > yellow/interrupt 4 > horn/fan 3
            // > shield-block 2 > sweat 1
            { SfxKind.TelegraphYellow,      new Cfg { Vol = .90f, PitchMin = .99f, PitchMax = 1.02f, Priority = 4 } },
            { SfxKind.TelegraphRed,         new Cfg { Vol = .90f, PitchMin = .99f, PitchMax = 1.01f, Priority = 5 } },
            { SfxKind.DeliveryHornWarn,     new Cfg { Vol = .65f, PitchMin = .98f, PitchMax = 1.03f, Priority = 3 } },
            { SfxKind.DancerFanFlash,       new Cfg { Vol = .60f, PitchMin = .98f, PitchMax = 1.04f, Priority = 3 } },
            { SfxKind.DeliverySweatDrop,    new Cfg { Vol = .55f, PitchMin = .97f, PitchMax = 1.05f, Priority = 1 } },
            // spare: no guard-rage logic sets enrage yet, so this
            // is NOT wired to any trigger (manifest red note)
            { SfxKind.GuardRageStart,       new Cfg { Vol = .95f, PitchMin = .99f, PitchMax = 1.01f, Priority = 5 } },
            { SfxKind.TelegraphInterrupt,   new Cfg { Vol = .85f, PitchMin = .98f, PitchMax = 1.04f, Priority = 4 } },
            { SfxKind.GuardShieldBlock,     new Cfg { Vol = .80f, PitchMin = .96f, PitchMax = 1.05f, Priority = 2 } },
            { SfxKind.FirecrackerFuse,      new Cfg { Vol = .90f, PitchMin = .97f, PitchMax = 1.03f, Priority = 2 } },
            { SfxKind.FirecrackerBurst,     new Cfg { Vol = .90f, PitchMin = .96f, PitchMax = 1.04f, Priority = 4 } },
            // guns manifest vol/pitch; priority: shotgun > pistol >
            // smg single > chainsaw start > pump/reload/empty
            { SfxKind.PistolFire,    new Cfg { Vol = .90f, PitchMin = .96f, PitchMax = 1.06f, Priority = 4 } },
            { SfxKind.SmgFire,       new Cfg { Vol = .85f, PitchMin = .94f, PitchMax = 1.12f, Priority = 3 } },
            { SfxKind.ShotgunFire,   new Cfg { Vol = 1.0f, PitchMin = .95f, PitchMax = 1.04f, Priority = 5 } },
            { SfxKind.ShotgunPump,   new Cfg { Vol = .70f, PitchMin = .97f, PitchMax = 1.05f, Priority = 2 } },
            { SfxKind.GunEmptyClick, new Cfg { Vol = .70f, PitchMin = .97f, PitchMax = 1.05f, Priority = 2 } },
            { SfxKind.GunReloadMag,  new Cfg { Vol = .70f, PitchMin = .98f, PitchMax = 1.04f, Priority = 2 } },
            { SfxKind.ChainsawStart, new Cfg { Vol = .85f, PitchMin = .97f, PitchMax = 1.03f, Priority = 3 } },
            { SfxKind.ChainsawStop,  new Cfg { Vol = .60f, PitchMin = .97f, PitchMax = 1.03f, Priority = 2 } },
            // door manifest vol/pitch; below combat/telegraphs,
            // creak/close pitch is overridden by the frame step
            { SfxKind.DoorLatch,        new Cfg { Vol = .85f, PitchMin = .97f, PitchMax = 1.03f, Priority = 2 } },
            { SfxKind.DoorCreak,        new Cfg { Vol = .90f, PitchMin = 1f,   PitchMax = 1f,    Priority = 2 } },
            { SfxKind.DoorOpenBump,     new Cfg { Vol = .80f, PitchMin = .95f, PitchMax = 1.05f, Priority = 2 } },
            { SfxKind.DoorClose,        new Cfg { Vol = .90f, PitchMin = 1f,   PitchMax = 1f,    Priority = 2 } },
            { SfxKind.DoorLockedRattle, new Cfg { Vol = .90f, PitchMin = .98f, PitchMax = 1.02f, Priority = 2 } },
            // Q12 clear-heart: vol .9 pitch fixed 1.0 (the 0.36s
            // big-bell point must not move), above combat hits,
            // below shield-break/unlock
            { SfxKind.CollectBellFull,  new Cfg { Vol = .90f, PitchMin = 1f,   PitchMax = 1f,    Priority = 4 } },
        };

        static string Prefix(SfxKind k) => k switch
        {
            SfxKind.SwingLight => "sfx_swing_light",
            SfxKind.SwingHeavy => "sfx_swing_heavy",
            SfxKind.HitFlesh => "sfx_hit_flesh_0",
            SfxKind.HitFleshHeavy => "sfx_hit_flesh_heavy",
            SfxKind.HitMetalXia => "sfx_hit_metal_xia",
            SfxKind.ShieldBreak => "sfx_shield_break",
            SfxKind.KnockbackLand => "sfx_knockback_land",
            SfxKind.Down => "sfx_down",
            SfxKind.Jump => "sfx_jump",
            SfxKind.Land => "sfx_land",
            SfxKind.Footstep => "sfx_footstep",
            SfxKind.Swap => "sfx_swap",
            SfxKind.WeaponUnlock => "sfx_weapon_unlock",
            SfxKind.BellShatter => "sfx_bell_shatter_wake",
            SfxKind.HurtLuo => "sfx_hurt_01",
            SfxKind.HurtXia => "sfx_hurt_02",
            SfxKind.UiConfirm => "sfx_ui_confirm",
            SfxKind.UiCancel => "sfx_ui_cancel",
            SfxKind.Clang => "sfx_hit_metal_xia",   // shield clang reuses metal hit
            SfxKind.BossBellTelegraph => "sfx_boss_bell_telegraph",
            SfxKind.BossSonic => "sfx_boss_sonic_release",
            SfxKind.BossPounceTelegraph => "sfx_boss_pounce_telegraph",
            SfxKind.BossSlamLand => "sfx_boss_slam_land",
            SfxKind.BossHurt => "sfx_boss_hurt",
            SfxKind.BossDown => "sfx_boss_down_bell_roll",
            SfxKind.BossEntrance => "sfx_boss_entrance_bell",
            SfxKind.HoeAlert => "sfx_hoe_alert",
            SfxKind.HoeTelegraph => "sfx_hoe_telegraph",
            SfxKind.HoeSwing => "sfx_hoe_swing",
            SfxKind.HoeChopGround => "sfx_hoe_chop_ground",
            SfxKind.HoeHit => "sfx_hoe_hit",
            SfxKind.HoePullOut => "sfx_hoe_pull_out",
            SfxKind.HoeHurt => "sfx_hoe_hurt",
            SfxKind.HoeDownWake => "sfx_hoe_down_wake",
            SfxKind.LanternAlert => "sfx_lantern_alert",
            SfxKind.LanternTelegraph => "sfx_lantern_telegraph",
            SfxKind.LanternSwing => "sfx_lantern_swing",
            SfxKind.LanternHit => "sfx_lantern_hit",
            SfxKind.LanternHurt => "sfx_lantern_hurt",
            SfxKind.LanternDownWake => "sfx_lantern_down_wake",
            SfxKind.BreakWineJarHit => "sfx_break_winejar_hit",
            SfxKind.BreakWineJarBreak => "sfx_break_winejar_break",
            SfxKind.BreakWoodBarrelHit => "sfx_break_woodbarrel_hit",
            SfxKind.BreakWoodBarrelBreak => "sfx_break_woodbarrel_break",
            SfxKind.BreakWaterBarrierHit => "sfx_break_waterbarrier_hit",
            SfxKind.BreakWaterBarrierBreak => "sfx_break_waterbarrier_break",
            SfxKind.BreakHayBaleHit => "sfx_break_haybale_hit",
            SfxKind.BreakHayBaleBreak => "sfx_break_haybale_break",
            SfxKind.BreakCardboardHit => "sfx_break_cardboard_hit",
            SfxKind.BreakCardboardBreak => "sfx_break_cardboard_break",
            SfxKind.BreakWoodCrateHit => "sfx_break_woodcrate_hit",
            SfxKind.BreakWoodCrateBreak => "sfx_break_woodcrate_break",
            SfxKind.DropPop => "sfx_drop_pop",
            SfxKind.DropLand => "sfx_drop_land",
            SfxKind.DropPickup => "sfx_drop_pickup",
            SfxKind.CollectKey => "sfx_collect_key",
            SfxKind.CollectFlyer => "sfx_collect_flyer",
            SfxKind.CollectBellShard => "sfx_collect_bellshard",
            SfxKind.CollectFlyHud => "sfx_collect_fly_hud",
            SfxKind.CollectSlotConfirm => "sfx_collect_slot_confirm",
            SfxKind.CheckpointActivate => "sfx_checkpoint_activate",
            SfxKind.CheckpointRespawn => "sfx_checkpoint_respawn",
            SfxKind.CheckpointNearby => "sfx_checkpoint_nearby",
            SfxKind.PipeSwing => "sfx_pipe_swing",
            SfxKind.PipeHit => "sfx_pipe_hit",
            SfxKind.RoadSignSwing => "sfx_roadsign_swing",
            SfxKind.RoadSignBlock => "sfx_roadsign_block",
            SfxKind.RoadSignSlam => "sfx_roadsign_slam",
            SfxKind.ScrewdriverThrust => "sfx_screwdriver_thrust",
            SfxKind.ScrewdriverHit => "sfx_screwdriver_hit",
            SfxKind.ScrewdriverFinisher => "sfx_screwdriver_finisher",
            SfxKind.NailGunFire => "sfx_nailgun_fire",
            // _0 keeps pin variants from swallowing pin_wall
            SfxKind.NailGunPin => "sfx_nailgun_pin_0",
            SfxKind.NailGunPinWall => "sfx_nailgun_pin_wall",
            SfxKind.NailGunEmpty => "sfx_nailgun_empty",
            SfxKind.NailGunReload => "sfx_nailgun_reload",
            SfxKind.WeaponPickupGrab => "sfx_weapon_pickup_grab",
            SfxKind.WeaponSwitch => "sfx_weapon_switch",
            SfxKind.TelegraphYellow => "sfx_telegraph_yellow",
            SfxKind.TelegraphRed => "sfx_telegraph_red",
            SfxKind.DeliveryHornWarn => "sfx_delivery_horn_warn",
            SfxKind.DancerFanFlash => "sfx_dancer_fan_flash",
            SfxKind.DeliverySweatDrop => "sfx_delivery_sweat_drop",
            SfxKind.GuardRageStart => "sfx_guard_rage_start",
            SfxKind.TelegraphInterrupt => "sfx_telegraph_interrupt",
            SfxKind.GuardShieldBlock => "sfx_guard_shield_block",
            SfxKind.FirecrackerFuse => "sfx_firecracker_fuse",
            SfxKind.FirecrackerBurst => "sfx_firecracker_burst",
            SfxKind.PistolFire => "sfx_pistol_fire",
            SfxKind.SmgFire => "sfx_smg_fire",
            SfxKind.ShotgunFire => "sfx_shotgun_fire",
            SfxKind.ShotgunPump => "sfx_shotgun_pump",
            SfxKind.GunEmptyClick => "sfx_gun_empty_click",
            SfxKind.GunReloadMag => "sfx_gun_reload_mag",
            SfxKind.ChainsawStart => "sfx_chainsaw_start",
            SfxKind.ChainsawStop => "sfx_chainsaw_stop",
            SfxKind.DoorLatch => "sfx_door_latch",
            SfxKind.DoorCreak => "sfx_door_creak_open",
            SfxKind.DoorOpenBump => "sfx_door_open_bump",
            SfxKind.DoorClose => "sfx_door_close",
            SfxKind.DoorLockedRattle => "sfx_door_locked_rattle",
            SfxKind.CollectBellFull => "sfx_collect_bell_full",
            _ => "",
        };

        class Voice
        {
            public AudioSource Source; public int Priority;
            public float StartedAt; public SfxKind Kind;
            public float FadeLeft, FadeDur, FadeFrom;
        }
        // one live telegraph warning (main + optional character
        // layer). Manifest cap: at most 2 warnings on screen,
        // red wins over yellow; layers ride their warning's slot.
        class TelegraphVoice
        {
            public object Owner; public bool Red;
            public Voice Main, Layer;
            public bool Audible =>
                (Main != null && Main.Source.isPlaying)
                || (Layer != null && Layer.Source.isPlaying);
        }
        readonly List<TelegraphVoice> telegraphs =
            new List<TelegraphVoice>();
        public int TelegraphDropped { get; private set; }
        public int TelegraphCutCount { get; private set; }
        public int LastInterruptFrame { get; private set; } = -1;
        public float LastTelegraphLayerVolume { get; private set; }
        public int ActiveTelegraphVoices
        { get { PruneTelegraphs(); return telegraphs.Count; } }
        void PruneTelegraphs() =>
            telegraphs.RemoveAll(t => !t.Audible);
        readonly List<Voice> voices = new List<Voice>();
        readonly Dictionary<SfxKind, List<AudioClip>> byKind =
            new Dictionary<SfxKind, List<AudioClip>>();
        readonly Dictionary<SfxKind, int> lastIndex =
            new Dictionary<SfxKind, int>();
        readonly Dictionary<SfxKind, float> lastPlayedAt =
            new Dictionary<SfxKind, float>();
        AudioSource ambientSource, ambientVillageSource;
        AudioSource chainsawSource;
        bool chainsawWanted, chainsawCutting;
        float chainsawOnAt = -99f;
        public bool ChainsawLoopPlaying =>
            chainsawSource != null && chainsawSource.isPlaying
            && chainsawSource.volume > 0.02f;
        float ambientDuckUntil = -99f;
        int ambientZone;   // 0 street, 1 village gate, 2 village inner
        public int AmbientZone => ambientZone;
        public bool VillageAmbientPlaying =>
            ambientVillageSource != null
            && ambientVillageSource.isPlaying
            && ambientVillageSource.volume > 0.02f;

        void Awake()
        {
            Instance = this;
            foreach (SfxKind k in System.Enum.GetValues(typeof(SfxKind)))
            {
                var list = new List<AudioClip>();
                string pre = Prefix(k);
                if (clips != null)
                    foreach (var c in clips)
                        if (c != null && c.name.StartsWith(pre)) list.Add(c);
                byKind[k] = list;
                PlayCounts[k] = 0;
                LastPlayFrame[k] = -1;
            }
            for (int i = 0; i < poolSize; i++)
            {
                var go = new GameObject("SfxVoice" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                voices.Add(new Voice { Source = src, Priority = -1 });
            }
            var ambGo = new GameObject("AmbientLoop");
            ambGo.transform.SetParent(transform, false);
            ambientSource = ambGo.AddComponent<AudioSource>();
            ambientSource.playOnAwake = false;
            ambientSource.loop = true;
            ambientSource.spatialBlend = 0f;
            ambientSource.priority = 200;
            var vGo = new GameObject("AmbientVillageLoop");
            vGo.transform.SetParent(transform, false);
            ambientVillageSource = vGo.AddComponent<AudioSource>();
            ambientVillageSource.playOnAwake = false;
            ambientVillageSource.loop = true;
            ambientVillageSource.spatialBlend = 0f;
            ambientVillageSource.priority = 200;
            ambientVillageSource.volume = 0f;
            var sawGo = new GameObject("ChainsawLoop");
            sawGo.transform.SetParent(transform, false);
            chainsawSource = sawGo.AddComponent<AudioSource>();
            chainsawSource.playOnAwake = false;
            chainsawSource.loop = true;
            chainsawSource.spatialBlend = 0f;
            chainsawSource.priority = 160;   // under telegraphs
            chainsawSource.volume = 0f;
            chainsawSource.pitch = 0.92f;
            if (chainsawLoop != null) chainsawSource.clip = chainsawLoop;
        }

        /// Chainsaw cut loop (manifest): on while attacking with
        /// the saw, ~80ms fades, pitch 0.92 free-spinning /
        /// 1.08 biting, volume 0.5 under hits + telegraphs.
        public void SetChainsawLoop(bool wanted, bool cutting)
        {
            chainsawCutting = cutting;
            if (wanted && !chainsawWanted) chainsawOnAt = Time.time;
            chainsawWanted = wanted;
            if (chainsawSource == null || chainsawLoop == null) return;
            if (wanted && !chainsawSource.isPlaying)
            {
                chainsawSource.clip = chainsawLoop;
                chainsawSource.Play();
            }
        }

        // true on the frame the loop fully stops after a real run
        // (>=0.5s) so Update can play the stop clip; taps stay quiet
        bool TickChainsawLoop()
        {
            if (chainsawSource == null) return false;
            float goal = chainsawWanted ? 0.5f : 0f;
            chainsawSource.volume = Mathf.MoveTowards(
                chainsawSource.volume, goal,
                Time.deltaTime / 0.08f * 0.5f);
            chainsawSource.pitch = Mathf.Lerp(chainsawSource.pitch,
                chainsawCutting ? 1.08f : 0.92f, Time.deltaTime * 10f);
            if (!chainsawWanted && chainsawSource.isPlaying
                && chainsawSource.volume <= 0.001f)
            {
                chainsawSource.Stop();
                return Time.time - chainsawOnAt >= 0.5f;
            }
            return false;
        }

        /// Delayed one-shot (shotgun pump 0.35s after the shot).
        public void PlayDelayed(SfxKind kind, float delay) =>
            StartCoroutine(PlayDelayedCo(kind, delay));

        System.Collections.IEnumerator PlayDelayedCo(
            SfxKind kind, float delay)
        {
            yield return new WaitForSeconds(delay);
            Play(kind);
        }

        /// Ambient bed by zone with a 1.5s crossfade (manifest:
        /// gate -> inner at the alley arch). Street keeps its own
        /// source; gate/inner share the village source (clip swap
        /// at the arch, volume dips through the swap).
        public void SetAmbientZone(int zone)
        {
            if (zone == ambientZone) return;
            ambientZone = zone;
            var clip = zone == 1 ? ambientVillageGate
                     : zone == 2 ? ambientVillageInner : null;
            if (clip != null && ambientVillageSource.clip != clip)
            {
                ambientVillageSource.clip = clip;
                ambientVillageSource.Play();
            }
        }

        void Start()
        {
            if (ambientStreet != null)
            {
                ambientSource.clip = ambientStreet;
                ambientSource.volume = ambientVolume;
                ambientSource.Play();
            }
        }

        void Update()
        {
            // 30-50ms interrupt fades (anti-click cut)
            foreach (var v in voices)
            {
                if (v.FadeLeft <= 0f) continue;
                v.FadeLeft -= Time.deltaTime;
                float k = v.FadeDur > 0f
                    ? Mathf.Clamp01(v.FadeLeft / v.FadeDur) : 0f;
                v.Source.volume = v.FadeFrom * k;
                if (v.FadeLeft <= 0f) v.Source.Stop();
            }
            if (TickChainsawLoop()) Play(SfxKind.ChainsawStop);
            if (ambientSource == null) return;
            float duck = Time.time < ambientDuckUntil ? 0.3f : 1f;
            // 1.5s crossfade between street and village beds;
            // village bed 0.3 with BGM playing (manifest)
            float step = Time.deltaTime / 1.5f;
            float streetGoal = ambientZone == 0
                ? ambientVolume * duck : 0f;
            float villageGoal = ambientZone == 0 ? 0f : 0.3f * duck;
            ambientSource.volume = Mathf.MoveTowards(
                ambientSource.volume, streetGoal,
                step * ambientVolume);
            if (ambientVillageSource != null)
            {
                ambientVillageSource.volume = Mathf.MoveTowards(
                    ambientVillageSource.volume, villageGoal, step * 0.3f);
                if (ambientZone == 0
                    && ambientVillageSource.volume <= 0.001f
                    && ambientVillageSource.isPlaying)
                    ambientVillageSource.Stop();
            }
        }

        /// Duck the ambient bed (unlock / bell moments).
        public void DuckAmbient(float seconds = 1f) =>
            ambientDuckUntil = Time.time + seconds;

        public int VariantCount(SfxKind k) =>
            byKind.TryGetValue(k, out var l) ? l.Count : 0;

        public void Play(SfxKind kind, float pitchOverride = 0f,
                         float volumeScale = 1f) =>
            PlayInternal(kind, pitchOverride, volumeScale);

        Voice PlayInternal(SfxKind kind, float pitchOverride,
                           float volumeScale)
        {
            if (!byKind.TryGetValue(kind, out var list) || list.Count == 0)
                return null;
            // hurt grunts: at most one per 0.25s so combos don't nag;
            // shield-block thud at most one per 0.15s (manifest:
            // repeated frontal hits must not become a machine gun)
            float throttle = kind == SfxKind.GuardShieldBlock ? 0.15f
                : (kind == SfxKind.HurtLuo || kind == SfxKind.HurtXia
                   || kind == SfxKind.BossHurt
                   || kind == SfxKind.HoeHurt
                   || kind == SfxKind.LanternHurt) ? 0.25f : 0f;
            if (throttle > 0f
                && lastPlayedAt.TryGetValue(kind, out float at)
                && Time.time - at < throttle) return null;
            lastPlayedAt[kind] = Time.time;

            int idx = Random.Range(0, list.Count);
            if (list.Count > 1 && lastIndex.TryGetValue(kind, out int last)
                && idx == last)
                idx = (idx + 1) % list.Count;
            lastIndex[kind] = idx;

            var cfg = Config[kind];
            Voice voice = null;
            foreach (var v in voices)
                if (!v.Source.isPlaying) { voice = v; break; }
            if (voice == null)
            {
                // steal lowest priority, then oldest
                foreach (var v in voices)
                    if (voice == null || v.Priority < voice.Priority
                        || (v.Priority == voice.Priority
                            && v.StartedAt < voice.StartedAt))
                        voice = v;
                if (voice.Priority > cfg.Priority) return null;
                voice.Source.Stop();
            }
            float pitch = pitchOverride > 0f
                ? pitchOverride
                : Random.Range(cfg.PitchMin, cfg.PitchMax);
            LastPitch = pitch;
            voice.Priority = cfg.Priority;
            voice.StartedAt = Time.time;
            voice.Kind = kind;
            voice.FadeLeft = 0f;
            voice.Source.pitch = pitch;
            voice.Source.priority = 128 - cfg.Priority * 16;
            // clip+Play (not PlayOneShot) so a telegraph voice can
            // be fade-cut on interrupt; each pool voice is one
            // sound at a time anyway. Telegraph family keeps exact
            // manifest volume (layer = exactly half), others get
            // the usual +-10% humanising jitter.
            bool exact = kind == SfxKind.TelegraphYellow
                || kind == SfxKind.TelegraphRed
                || kind == SfxKind.DeliveryHornWarn
                || kind == SfxKind.DancerFanFlash
                || kind == SfxKind.TelegraphInterrupt
                || kind == SfxKind.HoeTelegraph
                || kind == SfxKind.LanternTelegraph
                || kind == SfxKind.BossBellTelegraph
                || kind == SfxKind.BossPounceTelegraph;
            voice.Source.volume = cfg.Vol * volumeScale
                * (exact ? 1f : Random.Range(0.9f, 1.1f));
            voice.Source.clip = list[idx];
            voice.Source.loop = false;
            voice.Source.Play();
            PlayCounts[kind]++;
            LastPlayFrame[kind] = Time.frameCount;
            return voice;
        }

        void FadeCut(Voice v, float seconds = 0.04f)
        {
            if (v == null || !v.Source.isPlaying) return;
            v.FadeDur = seconds;
            v.FadeLeft = seconds;
            v.FadeFrom = v.Source.volume;
        }

        /// Street yellow/red warning, same frame as the badge.
        /// layerKind = character layer (delivery horn / dancer
        /// fan) riding the same slot at half volume. Cap 2 on
        /// screen; an incoming red fade-cuts the oldest yellow
        /// to make room, an incoming yellow over a full cap is
        /// dropped. Returns false when dropped.
        public bool PlayTelegraph(object owner, bool red,
                                  SfxKind? layerKind = null) =>
            PlayTelegraphKind(owner, red,
                red ? SfxKind.TelegraphRed
                    : SfxKind.TelegraphYellow, layerKind);

        /// Dedicated warning (hoe / lantern / boss): same cap and
        /// interrupt rules, but never stacked with yellow/red.
        public bool PlayTelegraphKind(object owner, bool red,
                                      SfxKind kind,
                                      SfxKind? layerKind = null)
        {
            PruneTelegraphs();
            telegraphs.RemoveAll(t => t.Owner == owner);
            if (telegraphs.Count >= 2)
            {
                var victim = red
                    ? telegraphs.Find(t => !t.Red) : null;
                if (victim == null)
                { TelegraphDropped++; return false; }
                FadeCut(victim.Main); FadeCut(victim.Layer);
                telegraphs.Remove(victim);
                TelegraphCutCount++;
            }
            var main = PlayInternal(kind, 0f, 1f);
            if (main == null) { TelegraphDropped++; return false; }
            Voice layer = null;
            if (layerKind.HasValue)
            {
                // same-frame character layer at half volume so the
                // generic warning stays the readable one
                layer = PlayInternal(layerKind.Value, 0f, 0.5f);
                LastTelegraphLayerVolume = layer != null
                    ? layer.Source.volume : 0f;
            }
            telegraphs.Add(new TelegraphVoice
            { Owner = owner, Red = red, Main = main, Layer = layer });
            return true;
        }

        /// Yellow windup interrupted: fade-cut the warning (and
        /// its horn/fan layer) over 40ms and play the interrupt
        /// sting this same frame. Red (hyper-armour) is never
        /// cut and never gets the sting. If the yellow clip had
        /// already finished / been capped out, the sting still
        /// plays - it is the interrupt feedback.
        public bool InterruptTelegraph(object owner)
        {
            PruneTelegraphs();
            var entry = telegraphs.Find(t => t.Owner == owner);
            if (entry != null && entry.Red) return false;
            if (entry != null)
            {
                FadeCut(entry.Main); FadeCut(entry.Layer);
                telegraphs.Remove(entry);
                TelegraphCutCount++;
            }
            PlayInternal(SfxKind.TelegraphInterrupt, 0f, 1f);
            LastInterruptFrame = Time.frameCount;
            return true;
        }
    }
}
