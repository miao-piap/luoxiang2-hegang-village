using UnityEngine;
using UnityEngine.UI;

namespace Luo2.Gameplay2D
{
    /// Runtime-built canvases (touch layer, flow screens) are
    /// shown/hidden with SetActive. Their graphics can sit at
    /// depth -1 after being shown: they render fine, but
    /// GraphicRaycaster skips depth -1 graphics, so every tap
    /// misses (autotest: btnDepth=-1, direct Image.Raycast true,
    /// raycaster hits none, three resolutions). Marking the
    /// graphics dirty and forcing one canvas update when a
    /// layer is shown assigns real depths before the first tap.
    public static class CanvasDepth2D
    {
        public static void Refresh(GameObject root)
        {
            if (root == null) return;
            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
                g.SetAllDirty();
            Canvas.ForceUpdateCanvases();
        }
    }
}
