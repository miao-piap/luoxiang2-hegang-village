using UnityEngine;

namespace Luo2.Data
{
    /// Enemy tuning. Assets live in Assets/_Project/ScriptableObjects/Enemies.
    [CreateAssetMenu(menuName = "Luo2/Data/Enemy Data", fileName = "Enemy_")]
    public class EnemyData : ScriptableObject
    {
        public string id = "villager";
        public string displayName = "Villager";
        public float maxHp = 55f;
        public float hpPerIndex = 6f;           // later villagers are tougher
        public float damage = 8f;
        public float moveSpeed = 2.4f;
        public float enragedSpeed = 3.4f;       // below 35% HP
        public float aggroRange = 13f;
        public float attackRange = 1.45f;
        public float attackCooldown = 1.15f;

        public static EnemyData CreateDefaultVillager()
        {
            var d = CreateInstance<EnemyData>();
            d.id = "villager"; d.displayName = "Villager";
            return d;
        }
    }
}
