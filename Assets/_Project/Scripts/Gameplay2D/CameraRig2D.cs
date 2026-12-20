using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// Side-scroller camera: dead zone + facing lookahead + smooth
    /// exponential follow + level clamp. Shake is added by
    /// DirectionalShake (Feel) on top, this rig owns base position.
    [RequireComponent(typeof(Camera))]
    public class CameraRig2D : MonoBehaviour
    {
        public Transform target;
        public HeroMotor2D targetMotor;
        public float height = 1.7f;
        public float deadZoneX = 1.1f;
        public float lookahead = 1.4f;
        public float followRate = 6f;      // exp smoothing, frame-rate independent
        public float minX = 0f, maxX = 60f;
        public float minY = 1.2f, maxY = 4.5f;

        void LateUpdate()
        {
            if (target == null) return;
            float desiredX = target.position.x +
                (targetMotor != null ? targetMotor.Facing * lookahead : 0f);
            float dx = desiredX - transform.position.x;
            float goalX = Mathf.Abs(dx) <= deadZoneX
                ? transform.position.x
                : desiredX - Mathf.Sign(dx) * deadZoneX;
            float goalY = Mathf.Clamp(Mathf.Max(height, target.position.y + 0.6f), minY, maxY);
            float k = 1f - Mathf.Exp(-followRate * Time.deltaTime);
            var p = transform.position;
            p.x = Mathf.Clamp(Mathf.Lerp(p.x, goalX, k), minX, maxX);
            p.y = Mathf.Lerp(p.y, goalY, k);
            transform.position = p;
        }

        public void SetTarget(Transform t, HeroMotor2D motor)
        {
            target = t; targetMotor = motor;
        }
    }
}
