// MeleeCombat2D partial: melee strike resolution, per-weapon specials, entry projectile clear.
// Split from MeleeCombat2D.cs (architecture audit P4); whole
// methods moved verbatim, no behaviour change.
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Luo2.Rig2D;
using Luo2.Combat.Feel;

namespace Luo2.Gameplay2D
{
    public partial class MeleeCombat2D
    {
        void Strike()
        {
            if (pendingKind == 0 && IsGun(LastSwingWeaponId)) { FireGun(); pendingKind = 0; return; }
            float baseDmg = BaseDamage(out float weaponRange, out _, out float basePoise);
            int facing = motor != null ? motor.Facing : 1;
            float dmg, range;
            Vector2 origin;
            bool radial = pendingKind != 0;
            if (pendingKind == 1)          // entry attack
            {
                dmg = baseDmg * (heavyHero ? entryDamageMulLuo : entryDamageMulXia);
                range = heavyHero ? entryRadiusLuo : Mathf.Max(weaponRange, 1.35f);
                origin = (Vector2)transform.position
                         + new Vector2(heavyHero ? 0f : facing * 0.7f, 0.9f);
            }
            else if (pendingKind == 3)     // chain attack
            {
                var cmv = WeaponMoves2D.For(heavyHero, LastSwingWeaponId);
                dmg = baseDmg * cmv.chainDmgMul;
                range = cmv.chainRange;
                origin = (Vector2)transform.position
                         + new Vector2(facing * 0.6f, 1.0f);
            }
            else if (pendingKind == 2)     // slam shockwave
            {
                dmg = baseDmg * slamDamageMul;
                range = slamRadius;
                origin = (Vector2)transform.position + new Vector2(0f, 0.6f);
            }
            else                           // combo swing
            {
                var mv = WeaponMoves2D.For(heavyHero, LastSwingWeaponId);
                dmg = baseDmg * comboDamageMul[
                    Mathf.Clamp(pendingStep, 0, comboDamageMul.Length - 1)];
                range = weaponRange * mv.rangeMul;
                origin = (Vector2)transform.position
                         + new Vector2(facing * mv.originX, mv.originY);
                if (mv.special == WeaponSpecial.BothSides)
                    origin = (Vector2)transform.position
                             + new Vector2(0f, mv.originY);
            }
            float poiseDmg = basePoise * (pendingKind == 1 && heavyHero ? 2f
                               : pendingKind == 2 ? 1.4f : 1f)
                * WeaponMoves2D.For(heavyHero, LastSwingWeaponId).poiseMul;
            // Q03: Luo tag-in ALWAYS breaks shield / hyper-armour,
            // even bare-handed before the first pickup (guard shield
            // 70, hoe poise 55; floor 60 x finisher 1.3 = 78, and
            // the guard frontal multiplier takes it far past 70).
            // Cooldown 1.5s / i-frames 0.25s stay as tuned.
            if (pendingKind == 1 && heavyHero)
                poiseDmg = Mathf.Max(poiseDmg, 60f);
            dmg *= nextHitMul;
            // Xia tag-in (entry OR chain: TrySwap prefers chain
            // when armed, so gating on entry alone silently lost
            // the meal-box clear whenever a chain was ready)
            bool xiaTagIn = !heavyHero
                && (pendingKind == 1 || pendingKind == 3);
            if (xiaTagIn)
                ClearTagInProjectiles(facing);
            int n = Physics2D.OverlapCircleNonAlloc(origin, range, HitBuffer, enemyMask);
            if (xiaTagIn)
            {
                // Q03: Xia tag-in reaches UP - a second high circle
                // so an enemy standing on an awning/roof edge in
                // front of her is face-checked, not whiffed under.
                var high = (Vector2)transform.position
                           + new Vector2(facing * 0.9f, 2.05f);
                var extra = new Collider2D[16];
                int m = Physics2D.OverlapCircleNonAlloc(
                    high, 1.35f, extra, enemyMask);
                for (int i = 0; i < m && n < HitBuffer.Length; i++)
                {
                    bool dup = false;
                    for (int j = 0; j < n; j++)
                        if (HitBuffer[j] == extra[i]) { dup = true; break; }
                    if (!dup) HitBuffer[n++] = extra[i];
                }
            }
            bool landed = false;
            for (int i = 0; i < n; i++)
            {
                // smashable props share the melee query (same hit
                // path as enemies); their own material sfx plays
                // via BreakablesDirector2D, never flesh/metal
                var prop = HitBuffer[i]
                    .GetComponentInParent<Breakable2D>();
                if (prop != null)
                {
                    if (prop.IsBroken) continue;
                    int pDir = radial
                        ? (prop.transform.position.x
                           >= transform.position.x ? 1 : -1)
                        : facing;
                    if (!prop.TakeHit(dmg, pDir)) continue;
                    landed = true;
                    OnHit?.Invoke(prop.gameObject, dmg, pendingStep);
                    if (prop.IsBroken)
                    {
                        // light 40ms-class hitstop on the break
                        // only, never the heavy enemy freeze
                        var pFeel = HitFeelProfile.DefaultParams(
                            HitTier.Light, ShakeDirection.Horizontal);
                        Hitstop.Play(gameObject, prop.gameObject,
                                     pFeel);
                    }
                    continue;
                }
                var npc = HitBuffer[i].GetComponentInParent<Npc2D>();
                if (npc == null)
                {
                    // street-end mini-boss shares the same hit path
                    var boss = HitBuffer[i]
                        .GetComponentInParent<BossHeShangSheng2D>();
                    if (boss == null || boss.IsDown || !boss.IsActive)
                        continue;
                    int bDir = radial
                        ? (boss.transform.position.x >= transform.position.x
                           ? 1 : -1)
                        : facing;
                    if (!boss.TakeHit(dmg, bDir, heavyHero, pendingStep,
                                      poiseDmg))
                        continue;
                    Vector3 bPos = boss.transform.position
                                   + new Vector3(bDir * -0.3f, 1.0f, 0f);
                    OnHitDetailed?.Invoke(boss.gameObject, dmg, pendingStep,
                                          VillagerHitResult.Landed, bPos,
                                          heavyHero);
                    landed = true;
                    BloodFx2D.Burst(bPos, bDir, pendingStep >= 2 ? 26 : 16,
                                    pendingStep >= 2 ? 1.5f : 1f);
                    OnHit?.Invoke(boss.gameObject, dmg, pendingStep);
                    var bTier = pendingStep >= 2
                        ? HitTier.Heavy : HitTier.Light;
                    var bFeel = HitFeelProfile.DefaultParams(
                        bTier, ShakeDirection.Horizontal);
                    Hitstop.Play(gameObject, boss.gameObject, bFeel);
                    if (Camera.main != null)
                        DirectionalShake.On(Camera.main)
                            .Shake(bFeel, facing);
                    var bFlash = boss.GetComponent<HitFlash>()
                        ?? boss.gameObject.AddComponent<HitFlash>();
                    bFlash.Play(bFeel);
                    continue;
                }
                if (npc.hp <= 0f) continue;
                int hitDir = radial
                    ? (npc.transform.position.x >= transform.position.x ? 1 : -1)
                    : facing;
                bool wasHyper = npc.HyperArmour;
                var result = npc.TakeHit(dmg, hitDir, heavyHero, pendingStep, poiseDmg);
                ApplyWeaponSpecial(npc, hitDir);
                if (pendingKind == 1 && heavyHero && wasHyper
                    && !npc.IsDown)
                {
                    // Q03: red-telegraph hyper-armour gets LAUNCHED
                    // by Luo's tag-in, not just poise-chipped - the
                    // tactical answer to a cleaner/hoe windup.
                    var nrb = npc.GetComponent<Rigidbody2D>();
                    if (nrb != null)
                        nrb.linearVelocity = new Vector2(
                            hitDir * 6.5f, 4.5f);
                    EntryHyperArmourBreaks++;
                }
                Vector3 hitPos = npc.transform.position
                                 + new Vector3(hitDir * -0.3f, 1.1f, 0f);
                OnHitDetailed?.Invoke(npc.gameObject, dmg, pendingStep,
                                      result, hitPos, heavyHero);
                if (result == VillagerHitResult.PostureHit && !heavyHero)
                {
                    // Xia frontal on the shield: chip damage landed
                    // (soft lock, never immune) but she recoils and
                    // loses rhythm - circling behind is the answer
                    var rb = GetComponent<Rigidbody2D>();
                    if (rb != null && pendingKind == 0)
                        rb.linearVelocity = new Vector2(-facing * 3.4f, 1.6f);
                    cooldown = Mathf.Max(cooldown, 0.34f);
                    if (Camera.main != null)
                        DirectionalShake.On(Camera.main).Shake(
                            HitFeelProfile.DefaultParams(HitTier.Light,
                                ShakeDirection.Horizontal), -facing);
                    landed = true;
                    OnHit?.Invoke(npc.gameObject, dmg, pendingStep);
                    continue;
                }
                landed = true;
                BloodFx2D.Burst(hitPos, hitDir,
                    npc.hp <= 0f ? 34 : pendingStep >= 2 ? 24 : 15,
                    npc.hp <= 0f ? 1.7f : pendingStep >= 2 ? 1.4f : 1f);
                OnHit?.Invoke(npc.gameObject, dmg, pendingStep);
                // feel: freeze attacker+victim animators only, directional shake
                var tier = pendingStep >= 2
                           || result == VillagerHitResult.PostureHit
                    ? HitTier.Heavy : HitTier.Light;
                var feel = HitFeelProfile.DefaultParams(tier,
                    ShakeDirection.Horizontal);
                Hitstop.Play(gameObject, npc.gameObject, feel);
                if (Camera.main != null) DirectionalShake.On(Camera.main).Shake(feel, facing);
                var flash = npc.GetComponent<HitFlash>() ?? npc.gameObject.AddComponent<HitFlash>();
                flash.Play(feel);
            }
            if (landed)
            {
                nextHitMul = 1f;   // perfect-dodge bonus spent
                lastCombatActionAt = Time.time;
                if (!IsGun(LastSwingWeaponId))
                    NailAmmo = Mathf.Min(nailMagazine, NailAmmo + 2);
            }
            ComboCount = landed ? ComboCount + 1 : 0;
            OnComboChanged?.Invoke(ComboCount);
            pendingKind = 0;
        }
        /// Per-weapon on-hit mechanic (not just damage).
        void ApplyWeaponSpecial(Npc2D npc, int hitDir)
        {
            if (npc.IsDown) return;
            var mv = WeaponMoves2D.For(heavyHero, LastSwingWeaponId);
            var nrb = npc.GetComponent<Rigidbody2D>();
            switch (mv.special)
            {
                case WeaponSpecial.Launch:
                    if (nrb != null) nrb.linearVelocity =
                        new Vector2(hitDir * 3f * mv.knockMul, 6f);
                    break;
                case WeaponSpecial.Pull:
                    if (nrb != null) nrb.linearVelocity =
                        new Vector2(-hitDir * 5f, 1.5f);
                    break;
                case WeaponSpecial.Pin:
                    npc.ApplyPin(heavyHero ? 1.4f : 0.9f); break;
                case WeaponSpecial.Knockback:
                    if (nrb != null) nrb.linearVelocity =
                        new Vector2(hitDir * 8f * mv.knockMul, 3f);
                    break;
                case WeaponSpecial.Shred:
                case WeaponSpecial.Bleed:
                    BloodFx2D.Burst(npc.transform.position
                        + Vector3.up * 1.1f, hitDir, 22, 1.5f);
                    npc.ApplySlow(1.2f);
                    break;
                case WeaponSpecial.Slow:
                    npc.ApplySlow(1.6f); break;
                case WeaponSpecial.ShieldBreak:
                    if (nrb != null) nrb.linearVelocity =
                        new Vector2(hitDir * 5f, 2f);
                    break;
            }
        }

        /// Q03: Xia tag-in (entry or chain) swats enemy
        /// projectiles (delivery meal boxes) out of the air around
        /// her, so swapping to her is the answer to incoming弹幕.
        /// Pooled boxes just deactivate; a spark marks each clear
        /// (no floating text).
        void ClearTagInProjectiles(int facing)
        {
            Vector2 centre = (Vector2)transform.position
                             + new Vector2(facing * 0.6f, 1.1f);
            foreach (var proj in FindObjectsByType<VillagerProjectile2D>(
                         FindObjectsSortMode.None))
            {
                if (!proj.gameObject.activeInHierarchy) continue;
                if (Vector2.Distance(proj.transform.position, centre)
                    > 3.0f) continue;
                VfxPlayer2D.Instance?.Play(VfxKind.SparkLight,
                    proj.transform.position, facing < 0, 0.9f);
                proj.gameObject.SetActive(false);
                EntryProjectilesCleared++;
            }
        }
    }
}
