using UnityEngine;

namespace Luo2.Characters
{
    /// <summary>Data for one enemy / villager type. Assets live in Assets/_Project/Data/Enemies.</summary>
    [CreateAssetMenu(menuName = "Luo2/Animation/Enemy Data (fallback)", fileName = "Enemy_New")]
    public class EnemyData : ScriptableObject
    {
        public string enemyId = "villager";
        public string displayName = "村民";
        public string displayNameEn = "Villager";
        [Min(1f)] public float maxHealth = 60f;
        [Min(0f)] public float moveSpeed = 2.2f;
        [Min(0f)] public float attackDamage = 6f;
        [Min(0f)] public float attackRange = 1.5f;
        [Min(0.1f)] public float attackCooldown = 1.1f;
        [Min(0f)] public float aggroRange = 9f;
        public WeaponData weapon;
        public GameObject prefab;
    }
}
