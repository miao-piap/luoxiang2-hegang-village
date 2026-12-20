using UnityEngine;

namespace Luo2.Characters
{
    /// <summary>
    /// Optional standalone player movement on a CharacterController, using the
    /// legacy Input axes (works without the Input System package; the matching
    /// Input Actions asset is Assets/_Project/Input/PlayerInput.inputactions).
    /// Disable/remove this component if another controller drives the hero —
    /// HeroAnimatorDriver still picks Speed up from the CharacterController.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public class PlayerMotor : MonoBehaviour
    {
        public float moveSpeed = 5f;
        public float turnSpeed = 12f;
        public float gravity = -20f;
        public float jumpSpeed = 7f;
        [Tooltip("Movement is relative to this transform's facing (usually the camera). Null = world axes.")]
        public Transform moveReference;

        CharacterController _cc;
        HeroAnimatorDriver _driver;
        float _verticalVelocity;

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _driver = GetComponent<HeroAnimatorDriver>();
            if (moveReference == null && Camera.main != null) moveReference = Camera.main.transform;
        }

        void Update()
        {
            if (_driver != null && _driver.IsDead) return;

            Vector2 input = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            input = Vector2.ClampMagnitude(input, 1f);

            Vector3 forward = Vector3.forward, right = Vector3.right;
            if (moveReference != null)
            {
                forward = moveReference.forward; forward.y = 0f; forward.Normalize();
                right = moveReference.right; right.y = 0f; right.Normalize();
            }
            Vector3 move = (right * input.x + forward * input.y) * moveSpeed;

            if (_cc.isGrounded)
            {
                _verticalVelocity = -1f;
                if (Input.GetButtonDown("Jump")) _verticalVelocity = jumpSpeed;
            }
            else _verticalVelocity += gravity * Time.deltaTime;
            move.y = _verticalVelocity;

            _cc.Move(move * Time.deltaTime);

            Vector3 flat = move; flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f)
            {
                Quaternion target = Quaternion.LookRotation(flat.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, target, turnSpeed * Time.deltaTime);
            }

            if (_driver != null && (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.J)))
                _driver.PlayAttack();
        }
    }
}
