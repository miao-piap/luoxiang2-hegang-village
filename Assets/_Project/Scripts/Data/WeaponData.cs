using UnityEngine;

namespace Luo2.Data
{
    /// Weapon tuning. Assets live in Assets/_Project/ScriptableObjects/Weapons.
    /// startsUnlocked=false weapons (pipe, sign) only unlock via world pickups.
    [CreateAssetMenu(menuName = "Luo2/Data/Weapon Data", fileName = "Weapon_")]
    public class WeaponData : ScriptableObject
    {
        public string id = "hammer";            // also the ProceduralAnimator.AttachWeapon key
        public string displayName = "Hammer";
        public float damage = 20f;
        public float range = 1.9f;
        public float cooldown = 0.48f;
        public bool startsUnlocked = true;

        public static WeaponData CreateDefault(string id, string displayName, float damage,
            float range, float cooldown, bool startsUnlocked)
        {
            var d = CreateInstance<WeaponData>();
            d.id = id; d.displayName = displayName; d.damage = damage;
            d.range = range; d.cooldown = cooldown; d.startsUnlocked = startsUnlocked;
            return d;
        }
    }
}
