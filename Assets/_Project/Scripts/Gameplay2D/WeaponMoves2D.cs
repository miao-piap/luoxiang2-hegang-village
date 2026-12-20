namespace Luo2.Gameplay2D
{
    /// Shared weapon pool, unique style per hero x weapon.
    /// Every weapon has its own mechanic (not just damage):
    /// arc shape, cadence, movement, on-hit effect - and its
    /// own Chain Attack + Assist move per hero combo.
    public enum WeaponSpecial
    {
        None, Launch, Pull, Pin, BothSides, Knockback,
        ShieldBreak, Shred, ThrowArc, Bleed, Crit, Slow
    }

    public struct WeaponMove
    {
        public string name;        // normal combo style
        public string chainName;   // chain attack on Dazed
        public string assistName;  // parry/dodge assist entry
        public float cooldownMul;  // cadence
        public float strikeDelay;  // windup feel
        public float rangeMul;
        public float originX;      // hit circle offset
        public float originY;
        public float pulse;        // forward movement on swing
        public float hop;          // vertical movement on swing
        public float animSpeed;    // swing animation speed
        public float swingArc;     // weapon rotation arc (deg)
        public float knockMul;
        public float poiseMul;
        public float chainDmgMul;
        public float chainRange;
        public WeaponSpecial special;
    }

    public static class WeaponMoves2D
    {
        public static readonly string[] AllIds =
        {
            "hammer", "pipe", "hoe", "pole", "shotgun", "sign",
            "chainsaw", "wrench", "pistol", "screwdriver",
            "smg", "nailgun"
        };

        public static WeaponMove For(bool luo, string id)
        {
            var m = new WeaponMove
            {
                cooldownMul = 1f, strikeDelay = 0.15f, rangeMul = 1f,
                originX = 0.75f, originY = 1.0f, pulse = 3.4f,
                animSpeed = 1f, swingArc = 110f, knockMul = 1f,
                poiseMul = 1f, chainDmgMul = 2.6f, chainRange = 2.3f,
                special = WeaponSpecial.None,
            };
            switch (id)
            {
                case "hammer": // overhead slam, ground shock, launch
                    m.cooldownMul = 1.35f; m.strikeDelay = 0.22f;
                    m.originX = 0.55f; m.originY = 0.6f; m.pulse = 1.6f;
                    m.animSpeed = 0.8f; m.swingArc = 170f;
                    m.knockMul = 1.6f; m.poiseMul = 1.5f;
                    m.chainDmgMul = 3.2f; m.chainRange = 2.6f;
                    m.special = WeaponSpecial.Launch; break;
                case "pipe": // long poke, pulls enemy in
                    m.cooldownMul = 0.95f; m.strikeDelay = 0.12f;
                    m.rangeMul = 1.15f; m.originX = 1.5f;
                    m.pulse = 4.2f; m.swingArc = 35f;
                    m.special = WeaponSpecial.Pull; break;
                case "hoe": // overhead chop, pins to ground
                    m.cooldownMul = 1.2f; m.strikeDelay = 0.2f;
                    m.originX = 0.9f; m.originY = 0.5f; m.pulse = 2.2f;
                    m.swingArc = 180f; m.poiseMul = 1.3f;
                    m.special = WeaponSpecial.Pin; break;
                case "pole": // spinning sweep, both sides
                    m.cooldownMul = 1.1f; m.strikeDelay = 0.16f;
                    m.originX = 0f; m.pulse = 1.2f; m.hop = 2.5f;
                    m.swingArc = 360f; m.rangeMul = 1.2f;
                    m.special = WeaponSpecial.BothSides; break;
                case "shotgun": // point-blank blast, huge knockback
                    m.cooldownMul = 1f; m.strikeDelay = 0.05f;
                    m.pulse = -2.5f; m.swingArc = 15f;
                    m.knockMul = 2.2f; m.chainDmgMul = 3.4f;
                    m.special = WeaponSpecial.Knockback; break;
                case "sign": // shield bash, breaks guard
                    m.cooldownMul = 1.15f; m.strikeDelay = 0.18f;
                    m.originX = 0.85f; m.pulse = 5f; m.swingArc = 60f;
                    m.poiseMul = 1.8f;
                    m.special = WeaponSpecial.ShieldBreak; break;
                case "chainsaw": // shredding multi-tick, bleed
                    m.cooldownMul = 0.5f; m.strikeDelay = 0.06f;
                    m.pulse = 2.6f; m.animSpeed = 1.5f;
                    m.swingArc = 45f; m.chainDmgMul = 3f;
                    m.special = WeaponSpecial.Shred; break;
                case "wrench": // thrown arc, far hit circle
                    m.cooldownMul = 0.9f; m.strikeDelay = 0.14f;
                    m.originX = 1.9f; m.originY = 1.3f;
                    m.pulse = 2.4f; m.swingArc = 140f;
                    m.special = WeaponSpecial.ThrowArc; break;
                case "pistol": // precise crit every 3rd shot
                    m.strikeDelay = 0.03f; m.swingArc = 10f;
                    m.pulse = -0.8f; m.chainDmgMul = 2.8f;
                    m.special = WeaponSpecial.Crit; break;
                case "screwdriver": // fast stab, bleed stack
                    m.cooldownMul = 0.55f; m.strikeDelay = 0.07f;
                    m.originX = 0.8f; m.pulse = 4.6f;
                    m.animSpeed = 1.45f; m.swingArc = 25f;
                    m.special = WeaponSpecial.Bleed; break;
                case "smg": // suppression spray, slows enemies
                    m.strikeDelay = 0.03f; m.swingArc = 20f;
                    m.pulse = 1.8f;
                    m.special = WeaponSpecial.Slow; break;
                case "nailgun": // pins enemy to the spot
                    m.strikeDelay = 0.05f; m.swingArc = 10f;
                    m.pulse = 0.8f;
                    m.special = WeaponSpecial.Pin; break;
                default: // bare fists
                    m.cooldownMul = 0.8f; m.strikeDelay = 0.1f;
                    m.pulse = 3.8f; m.swingArc = 80f; break;
            }
            // hero style: Luo = heavy/slow/big, Xia = fast/mobile
            if (luo)
            {
                m.cooldownMul *= 1.12f; m.animSpeed *= 0.88f;
                m.knockMul *= 1.35f; m.poiseMul *= 1.3f;
                m.swingArc *= 1.15f; m.chainDmgMul *= 1.1f;
            }
            else
            {
                m.cooldownMul *= 0.78f; m.animSpeed *= 1.25f;
                m.pulse *= 1.35f; m.hop += 1.2f;
                m.strikeDelay *= 0.8f; m.rangeMul *= 0.95f;
            }
            m.name = Name(luo, id, 0);
            m.chainName = Name(luo, id, 1);
            m.assistName = Name(luo, id, 2);
            return m;
        }

        static string Name(bool luo, string id, int kind)
        {
            // kind: 0 normal, 1 chain, 2 assist. All 72 unique.
            string[,] luoNames =
            {
                { "震地重锤", "天降陨锤", "横锤招架" },
                { "横扫钢管", "钢管勾魂", "钢管格挡" },
                { "开山锄劈", "锄定乾坤", "锄柄架招" },
                { "扁担旋风", "扁担大回环", "扁担撑地闪" },
                { "贴脸霰弹", "零距离处决", "霰弹退步炮" },
                { "路牌盾冲", "路牌拍扁", "路牌举盾" },
                { "电锯横切", "电锯绞肉机", "电锯火花架" },
                { "扳手重砸", "扳手回旋镖", "扳手钳制" },
                { "手炮重弹", "手炮贯穿", "手炮贴身射" },
                { "螺丝刀凿击", "螺丝刀穿心", "螺丝刀格挡" },
                { "冲锋压制", "冲锋扫射", "冲锋掩护" },
                { "钉枪钉墙", "钉枪十字钉", "钉枪封路" },
            };
            string[,] xiaNames =
            {
                { "借力旋锤", "锤影连环", "锤面滑步架" },
                { "撑杆飞踢", "钢管挑飞", "钢管撑跳闪" },
                { "锄头勾脚", "锄头旋风斩", "锄头借力翻" },
                { "扁担挑月", "扁担连环挑", "扁担撑杆跳" },
                { "霰弹后空翻", "霰弹空中处决", "霰弹借力退" },
                { "路牌滑铲拍", "路牌回旋拍", "路牌借盾闪" },
                { "电锯贴身锯", "电锯穿身过", "电锯火花闪" },
                { "扳手飞掷", "扳手三连掷", "扳手精准架" },
                { "手枪点射", "手枪爆头", "手枪闪避射" },
                { "螺丝刀连刺", "螺丝刀千针", "螺丝刀卸力" },
                { "冲锋走射", "冲锋环绕射", "冲锋滑步射" },
                { "钉枪定身", "钉枪钉影", "钉枪封脚" },
            };
            int i = System.Array.IndexOf(AllIds, id);
            if (i < 0) return luo ? "兽人重拳" : "矮人快拳";
            return luo ? luoNames[i, kind] : xiaNames[i, kind];
        }
    }
}
