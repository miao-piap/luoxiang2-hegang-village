using UnityEngine;

namespace Luo2.Characters
{
    /// <summary>
    /// Optional standalone villager/enemy brain: patrols around its spawn point,
    /// chases a "Player"-tagged target inside aggro range and attacks in range.
    /// Stats come from EnemyData. TakeDamage/Die are the hooks combat code calls.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public class VillagerBehaviour : MonoBehaviour
    {
        [Tooltip("Enemy data asset (Luo2.Data.EnemyData from the refactor, or the fallback Luo2.Characters.EnemyData). Stats are read by reflection so either type works.")]
        public ScriptableObject data;
        // Fallbacks used when no data asset is assigned.
        public float fallbackMaxHealth = 60f;
        public float fallbackMoveSpeed = 2.2f;
        public float fallbackAggroRange = 9f;
        public float fallbackAttackRange = 1.5f;
        public float fallbackAttackCooldown = 1.1f;

        float Stat(string[] names, float fallback)
        {
            if (data == null) return fallback;
            var type = data.GetType();
            foreach (string n in names)
            {
                var f = type.GetField(n);
                if (f != null && f.FieldType == typeof(float)) return (float)f.GetValue(data);
            }
            return fallback;
        }
        float MaxHealth => Stat(new[] { "maxHealth", "maxHp" }, fallbackMaxHealth);
        float MoveSpeed => Stat(new[] { "moveSpeed" }, fallbackMoveSpeed);
        float AggroRange => Stat(new[] { "aggroRange" }, fallbackAggroRange);
        float AttackRange => Stat(new[] { "attackRange" }, fallbackAttackRange);
        float AttackCooldown => Stat(new[] { "attackCooldown" }, fallbackAttackCooldown);
        public float patrolRadius = 4f;
        public float turnSpeed = 8f;

        CharacterController _cc;
        HeroAnimatorDriver _driver;
        Transform _target;
        Vector3 _home;
        Vector3 _patrolPoint;
        float _health;
        float _attackTimer;
        float _verticalVelocity;
        bool _dead;

        public float Health => _health;
        public bool IsDead => _dead;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _driver = GetComponent<HeroAnimatorDriver>();
            _home = transform.position;
            _patrolPoint = _home;
            _health = MaxHealth;
        }

        void Update()
        {
            if (_dead) return;
            float speed = MoveSpeed;
            float aggro = AggroRange;
            float atkRange = AttackRange;

            if (_target == null)
            {
                var go = GameObject.FindGameObjectWithTag("Player");
                if (go != null) _target = go.transform;
            }

            Vector3 goal;
            float goalSpeed = speed * 0.5f;
            bool chasing = _target != null &&
                           Vector3.Distance(transform.position, _target.position) <= aggro;
            if (chasing)
            {
                goal = _target.position;
                goalSpeed = speed;
                _attackTimer -= Time.deltaTime;
                if (Vector3.Distance(transform.position, _target.position) <= atkRange)
                {
                    FaceTowards(_target.position);
                    if (_attackTimer <= 0f)
                    {
                        _attackTimer = AttackCooldown;
                        if (_driver != null) _driver.PlayAttack();
                    }
                    ApplyGravityOnly();
                    return;
                }
            }
            else
            {
                if (Vector3.Distance(transform.position, _patrolPoint) < 0.4f)
                {
                    Vector2 r = Random.insideUnitCircle * patrolRadius;
                    _patrolPoint = _home + new Vector3(r.x, 0f, r.y);
                }
                goal = _patrolPoint;
            }

            Vector3 to = goal - transform.position; to.y = 0f;
            Vector3 move = to.sqrMagnitude > 0.01f ? to.normalized * goalSpeed : Vector3.zero;
            _verticalVelocity = _cc.isGrounded ? -1f : _verticalVelocity - 20f * Time.deltaTime;
            move.y = _verticalVelocity;
            _cc.Move(move * Time.deltaTime);
            if (to.sqrMagnitude > 0.01f) FaceTowards(goal);
        }

        void ApplyGravityOnly()
        {
            _verticalVelocity = _cc.isGrounded ? -1f : _verticalVelocity - 20f * Time.deltaTime;
            _cc.Move(new Vector3(0f, _verticalVelocity, 0f) * Time.deltaTime);
        }

        void FaceTowards(Vector3 point)
        {
            Vector3 to = point - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.001f) return;
            Quaternion target = Quaternion.LookRotation(to.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, turnSpeed * Time.deltaTime);
        }

        public void TakeDamage(float amount)
        {
            if (_dead) return;
            _health -= amount;
            if (_health <= 0f) Die();
            else if (_driver != null) _driver.PlayHurt();
        }

        public void Die()
        {
            _dead = true;
            if (_driver != null) _driver.SetDead(true);
            if (_cc != null) _cc.enabled = false;
        }
    }
}
