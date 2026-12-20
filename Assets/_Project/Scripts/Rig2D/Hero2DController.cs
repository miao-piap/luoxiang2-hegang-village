using UnityEngine;
using UnityEngine.InputSystem;

namespace Luo2.Rig2D
{
    /// Fun-first 2D hero: run/jump/attack, weapon swap (Q), hero swap (Tab).
    /// Animation is skeletal (Animator drives bone rotations) - no sliding.
    [RequireComponent(typeof(Rigidbody2D))]
    public class Hero2DController : MonoBehaviour
    {
        public float moveSpeed = 5.2f;
        public float jumpForce = 11f;
        public Animator animator;
        public WeaponSocket2D weaponSocket;
        public Transform visual;          // flipped for facing
        public Hero2DController partner;  // Tab swaps control
        public bool isActive = true;
        public LayerMask enemyMask = ~0;

        Rigidbody2D rb;
        bool grounded;
        float attackCooldown;
        int facing = 1;
        public int Facing => facing;

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (weaponSocket == null) weaponSocket = GetComponentInChildren<WeaponSocket2D>();
            if (visual == null) visual = transform;
        }

        void Update()
        {
            attackCooldown -= Time.deltaTime;
            var kb = Keyboard.current;
            float x = 0f;
            if (isActive && kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
                if ((kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) && grounded)
                    rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);
                if ((kb.jKey.wasPressedThisFrame || kb.zKey.wasPressedThisFrame) && attackCooldown <= 0f)
                    Attack();
                if (kb.qKey.wasPressedThisFrame && weaponSocket != null)
                {
                    var w = weaponSocket.SwapNext();
                    Debug.Log($"[Rig2D] weapon -> {w?.displayName}");
                }
                if (kb.tabKey.wasPressedThisFrame && partner != null)
                {
                    isActive = false; partner.isActive = true;
                    var cam = Camera.main?.GetComponent<CameraFollow2D>();
                    if (cam != null) cam.target = partner.transform;
                }
            }
            if (x != 0f)
            {
                facing = x > 0 ? 1 : -1;
                visual.localScale = new Vector3(facing, 1, 1);
            }
            rb.linearVelocity = new Vector2(x * moveSpeed, rb.linearVelocity.y);
            if (animator != null)
            {
                animator.SetBool("IsRunning", Mathf.Abs(x) > 0.1f && grounded);
                animator.SetBool("IsGrounded", grounded);
            }
        }

        public void Attack()
        {
            attackCooldown = 0.42f;
            if (animator != null) animator.SetTrigger("Attack");
            var w = weaponSocket != null ? weaponSocket.Current : null;
            float range = w != null ? w.range : 1.4f;
            float dmg = w != null ? w.damage : 10f;
            Vector2 origin = (Vector2)transform.position + new Vector2(facing * 0.7f, 1.0f);
            // strike lands mid-swing
            Invoke(nameof(Strike), 0.16f);
            pendingOrigin = origin; pendingRange = range; pendingDamage = dmg;
        }
        Vector2 pendingOrigin; float pendingRange, pendingDamage;
        void Strike()
        {
            foreach (var hit in Physics2D.OverlapCircleAll(pendingOrigin, pendingRange, enemyMask))
            {
                var npc = hit.GetComponentInParent<Npc2D>();
                if (npc != null) npc.TakeHit(pendingDamage, facing);
            }
        }

        void OnCollisionStay2D(Collision2D c)
        {
            foreach (var p in c.contacts)
                if (p.normal.y > 0.6f) grounded = true;
        }
        void OnCollisionExit2D(Collision2D c) => grounded = false;
    }

    public class CameraFollow2D : MonoBehaviour
    {
        public Transform target;
        public float height = 1.6f;
        void LateUpdate()
        {
            if (target == null) return;
            var p = transform.position;
            p.x = Mathf.Lerp(p.x, target.position.x, 0.12f);
            p.y = height;
            transform.position = p;
        }
    }
}
