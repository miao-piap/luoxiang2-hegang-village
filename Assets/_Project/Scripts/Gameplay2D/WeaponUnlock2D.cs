using System;
using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Walk-over weapon unlock: weapons are NOT owned at start,
    /// not even the first one - every weapon is earned by pickup
    /// (hammer early, wrench at the alley toolbox). Only the hero
    /// being controlled can pick up; the following buddy must not
    /// vacuum up the other hero's weapon. Pickups unlock + equip
    /// with a clear "new weapon" moment (event -> HUD toast).
    /// Save data must store unlocked ids, never grant all on load.
    [RequireComponent(typeof(Collider2D))]
    public class WeaponUnlock2D : MonoBehaviour
    {
        public string weaponId = "pipe";
        public string displayNameEn = "Steel Pipe";
        public string displayNameZh = "钢管";
        public float bobAmplitude = 0.08f;
        public float bobSpeed = 3f;

        public static event Action<string, string> OnWeaponUnlocked; // id, displayNameEn
        bool taken;
        Vector3 basePos;
        Transform icon;                 // bobs; root + glow stay put
        SpriteRenderer glowSr;          // PickupGlow layer underneath
        Vector3 glowBaseScale = Vector3.one;
        // test hooks
        public string GlowSpriteName =>
            glowSr != null && glowSr.sprite != null ? glowSr.sprite.name : "";
        public float GlowScaleNow =>
            glowSr != null ? glowSr.transform.localScale.x : 0f;
        public float GlowAlphaNow =>
            glowSr != null ? glowSr.color.a : 0f;

        void Awake()
        {
            basePos = transform.position;
            var col = GetComponent<Collider2D>();
            col.isTrigger = true;
            var iconT = transform.Find("Icon");
            icon = iconT != null ? iconT : transform;
            var glowT = transform.Find("Glow");
            if (glowT != null)
            {
                glowSr = glowT.GetComponent<SpriteRenderer>();
                glowBaseScale = glowT.localScale;
            }
        }

        void Update()
        {
            if (taken) return;
            float bob = Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
            if (icon == transform)
                transform.position = basePos + Vector3.up * bob;
            else
                icon.localPosition = Vector3.up * bob;
            // glow breathes (scale + alpha) while the weapon floats
            // above it; the ground shadow inside the glow art stays
            // planted so the pickup reads as sitting on the floor
            if (glowSr != null)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 2.6f);
                glowSr.transform.localScale =
                    glowBaseScale * (0.92f + 0.16f * pulse);
                var c = glowSr.color;
                c.a = 0.65f + 0.35f * pulse;
                glowSr.color = c;
            }
        }

        void OnTriggerEnter2D(Collider2D other)
        {
            if (taken) return;
            var motor = other.GetComponentInParent<HeroMotor2D>();
            if (motor == null || !motor.isActive) return;
            var socket = other.GetComponentInChildren<WeaponSocket2D>();
            if (socket == null) return;
            if (socket.Unlock(weaponId, equipNow: true))
            {
                taken = true;
                OnWeaponUnlocked?.Invoke(weaponId, displayNameEn);
                gameObject.SetActive(false);
            }
            else if (socket.IsUnlocked(weaponId))
            {
                taken = true;               // already owned: just remove pickup
                gameObject.SetActive(false);
            }
        }
    }
}
