using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// One parallax strip. factor = scroll speed vs the world:
    /// 0 = glued to screen (sky), 1 = locked to world (floor the heroes
    /// walk on), >1 = foreground passing in front. Children are tiles
    /// spaced tileWidth apart; the strip wraps by wrapPeriod so it
    /// covers the camera forever without spawning.
    public class ParallaxLayer2D : MonoBehaviour
    {
        [Range(0f, 1.6f)] public float factor = 0.5f;
        public float tileWidth = 10f;
        public float wrapPeriod = 10f;   // = tileWidth, or 2*tileWidth if alternating
        public float baseY;
        Camera cam;

        void Awake()
        {
            cam = Camera.main;
            baseY = transform.position.y;
        }

        void LateUpdate()
        {
            if (cam == null) { cam = Camera.main; if (cam == null) return; }
            float cx = cam.transform.position.x;
            float x = cx - Mathf.Repeat(cx * factor, wrapPeriod);
            transform.position = new Vector3(x, baseY, transform.position.z);
        }
    }
}
