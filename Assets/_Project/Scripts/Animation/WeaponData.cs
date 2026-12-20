using UnityEngine;

namespace Luo2.Characters
{
    /// <summary>Data for one equippable / pickable weapon. Assets live in Assets/_Project/Data/Weapons.</summary>
    [CreateAssetMenu(menuName = "Luo2/Animation/Weapon Data (fallback)", fileName = "Weapon_New")]
    public class WeaponData : ScriptableObject
    {
        public string weaponId = "fist";
        public string displayName = "拳头";
        public string displayNameEn = "Fist";
        [Min(0f)] public float damage = 8f;
        [Min(0f)] public float range = 1.4f;
        [Min(0.05f)] public float attackCooldown = 0.45f;
        [Min(0f)] public float knockback = 2f;
        [Tooltip("World pickup prefab for this weapon (may be null for the default fist).")]
        public GameObject pickupPrefab;
        [Tooltip("Model prefab parented to the RightHand WeaponSocket when equipped.")]
        public GameObject equipPrefab;
    }
}
