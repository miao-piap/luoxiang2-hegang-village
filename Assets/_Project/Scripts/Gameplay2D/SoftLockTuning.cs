using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Soft-lock tuning (config
    /// tables). Principle: the counter hero is clearly faster, the
    /// other hero can always finish the job - never immunity, never
    /// 0 damage. Both heroes have similar station DPS on paper
    /// (Luo 25 dmg / 0.45s, Xia 10 dmg / 0.16s); the gap comes from
    /// mechanics: shield breaking, interrupting, circling behind,
    /// chasing a kiter, fighting over dust.
    ///
    /// Weapon damage fields are a BONUS on top of the hero base
    /// (weapons are still earned by pickup, never owned at start).
    public static class SoftLockTuning
    {
        // hero panel
        public const float LuoBaseDamage = 25f, LuoBasePoise = 25f;
        public const float XiaBaseDamage = 10f, XiaBasePoise = 6f;
        public const float LuoBareDamage = 10f, LuoBarePoise = 10f;
        public const float XiaBareDamage = 5f, XiaBarePoise = 3f;

        // weapon bonus on top of base: (damageBonus, poiseBonus, range)
        public static bool WeaponBonus(string id, out float dmg,
                                       out float poise, out float range)
        {
            switch (id)
            {
                case "hammer":      dmg = 5f; poise = 10f; range = 1.55f; return true;
                case "pipe":        dmg = 3f; poise = 4f;  range = 2.6f;  return true;
                case "sign":        dmg = 4f; poise = 6f;  range = 1.9f;  return true;
                case "wrench":      dmg = 2f; poise = 2f;  range = 1.55f; return true;
                case "screwdriver": dmg = 1f; poise = 1f;  range = 1.25f; return true;
                case "nailgun":     dmg = 3f; poise = 2f;  range = 7f;    return true;
                case "hoe":         dmg = 4f; poise = 5f;  range = 2.2f;  return true;
                case "pole":        dmg = 3f; poise = 6f;  range = 2.8f;  return true;
                case "shotgun":     dmg = 14f; poise = 18f; range = 5.5f; return true;
                case "chainsaw":    dmg = 9f; poise = 8f;  range = 1.7f;  return true;
                case "pistol":      dmg = 6f; poise = 3f;  range = 9f;    return true;
                case "smg":         dmg = 4f; poise = 2f;  range = 8f;    return true;
                default: dmg = 0f; poise = 0f; range = 1.15f; return false;
            }
        }

        // villager panel: HP / poise (guard poise = shield poise)
        public static void VillagerStats(VillagerKind kind, out float hp,
                                         out float poise, out float speed)
        {
            switch (kind)
            {
                case VillagerKind.Dancer:   hp = 80f;  poise = 30f; speed = 1.5f; break;
                case VillagerKind.Guard:    hp = 140f; poise = 70f; speed = 1.35f; break;
                case VillagerKind.Delivery: hp = 90f;  poise = 20f; speed = 2.3f; break;
                // village: hoe farmer thick + slow, lantern granny
                // thin + medium patrol pace (enemies manifest)
                case VillagerKind.HoeFarmer: hp = 150f; poise = 55f; speed = 1.15f; break;
                case VillagerKind.LanternPatrol: hp = 70f; poise = 25f; speed = 1.7f; break;
                default:                    hp = 110f; poise = 45f; speed = 1.3f; break;
            }
        }

        public static bool IsCounter(VillagerKind kind, bool heavyHero) =>
            kind == VillagerKind.Guard ? heavyHero : !heavyHero;

        // ---- solo TTK simulation ----------------------------------
        // Model: approach, then cycles of "opening" (hits landed at
        // combo rhythm) + re-engage time (chase after knockback,
        // dodge the enemy cycle, circle behind the guard, wait out
        // the delivery charge/brake window). Opening shapes come
        // from the mechanics implemented in Npc2D/VillagerAttack2D:
        // - counter hero pins/interrupts: long opening, short reset
        // - non-counter gets pushed out / kited / turned on: short
        //   opening, long reset. Damage is never reduced to zero;
        //   guard frontal hits still chip 25% and chew shield poise.
        // This is a script model of expected play, not a human
        // playtest; constants are exposed so tuning stays honest.
        struct Opening { public int Hits; public float Reset; }
        static Opening OpeningFor(VillagerKind kind, bool heavy)
        {
            switch (kind)
            {
                case VillagerKind.Dancer:
                    // Xia interrupts fan/speaker and stays in;
                    // Luo is fanned out both sides between combos
                    return heavy ? new Opening { Hits = 2, Reset = 2.6f }
                                 : new Opening { Hits = 4, Reset = 1.6f };
                case VillagerKind.Guard:
                    // Luo breaks the shield then harvests the stun;
                    // Xia must re-circle behind after each turn
                    return heavy ? new Opening { Hits = 3, Reset = 1.2f }
                                 : new Opening { Hits = 3, Reset = 2.4f };
                case VillagerKind.Delivery:
                    // Xia slide-catches and poise-pins; Luo only gets
                    // the charge/brake window each cycle
                    return heavy ? new Opening { Hits = 1, Reset = 3.6f }
                                 : new Opening { Hits = 6, Reset = 1.6f };
                default: // Cleaner
                    // Xia air-attacks over sweep/dust; Luo is swept
                    // out and slowed by dust on the ground
                    return heavy ? new Opening { Hits = 2, Reset = 3.2f }
                                 : new Opening { Hits = 6, Reset = 1.8f };
            }
        }

        static readonly float[] ComboMul = { 1f, 1.1f, 1.6f };
        static readonly float[] LuoCd = { 0.45f, 0.45f, 0.62f };
        static readonly float[] XiaCd = { 0.16f, 0.16f, 0.30f };

        /// Simulated solo time-to-kill with the first weapon earned
        /// (hammer / wrench). Returns seconds; hits landed via out.
        public static float SimulateTtk(VillagerKind kind, bool heavy,
                                        out int hits)
        {
            VillagerStats(kind, out float hp, out float poise, out _);
            float baseDmg = heavy ? LuoBaseDamage : XiaBaseDamage;
            float basePoise = heavy ? LuoBasePoise : XiaBasePoise;
            WeaponBonus(heavy ? "hammer" : "wrench",
                        out float wDmg, out float wPoise, out _);
            float[] cd = heavy ? LuoCd : XiaCd;
            var opening = OpeningFor(kind, heavy);
            float t = 1.0f + (heavy ? 0.20f : 0.09f);   // approach + first dodge + windup
            float shield = poise;
            bool broken = false;
            hits = 0;
            int step = 0;
            while (hp > 0f && hits < 200)
            {
                for (int i = 0; i < opening.Hits && hp > 0f; i++)
                {
                    float dmg = (baseDmg + wDmg) * ComboMul[step % 3];
                    float poi = (basePoise + wPoise)
                                * (step % 3 == 2 ? 1.3f : 1f);
                    if (kind == VillagerKind.Guard && heavy && !broken)
                    {
                        shield -= poi * 2.5f;   // Luo shield-break rate
                        hp -= dmg * 0.25f;      // frontal chip, never 0
                        if (shield <= 0f) broken = true;
                    }
                    else if (kind == VillagerKind.Guard && heavy && broken)
                        hp -= dmg * 1.5f;       // broken: vulnerable
                    else
                        hp -= dmg;              // back hits / other kinds
                    t += cd[step % 3];
                    step++; hits++;
                }
                if (hp > 0f)
                {
                    t += opening.Reset;
                    if (broken) { broken = false; shield = poise; }
                }
            }
            return t;
        }
    }
}
