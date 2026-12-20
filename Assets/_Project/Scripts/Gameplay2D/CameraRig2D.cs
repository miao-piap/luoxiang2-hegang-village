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

        // Design framing: 3.1 half-height at 16:9. Landscape only;
        // if a phone still starts portrait (rotation lag / OS lock),
        // widen the ortho view so the design width stays visible
        // instead of cropping to a sliver of building facade.
        const float DesignHalfHeight = 3.1f;
        const float DesignHalfWidth = DesignHalfHeight * 16f / 9f;
        Camera cam;
        int lastW, lastH;

        void Awake()
        {
            cam = GetComponent<Camera>();
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            if (Screen.height > Screen.width)
                Screen.orientation = ScreenOrientation.LandscapeLeft;
            FitFraming();
        }

        void FitFraming()
        {
            if (cam == null || Screen.height <= 0) return;
            lastW = Screen.width; lastH = Screen.height;
            float aspect = (float)Screen.width / Screen.height;
            cam.orthographicSize = Mathf.Max(
                DesignHalfHeight, DesignHalfWidth / aspect);
        }

        void LateUpdate()
        {
            if (Screen.width != lastW || Screen.height != lastH)
                FitFraming();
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
