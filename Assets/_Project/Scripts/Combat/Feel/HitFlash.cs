using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Combat.Feel
{
    /// Brief white flash on the victim when a hit lands.
    ///
    /// Works through MaterialPropertyBlocks, so shared/cached materials
    /// (e.g. ToonMaterialFactory) are never modified and other characters
    /// using the same material do not flash along.
    /// - If a material has _FlashAmount, that float is driven 1 -> 0
    ///   (and _FlashColor is set if the shader has one).
    /// - Otherwise it degrades to tinting _BaseColor (URP) or _Color
    ///   (Built-in / LuoToon) toward the flash color. No errors either way.
    /// Attach to the character root; renderers in children are collected
    /// automatically. Call RefreshRenderers() after spawning/swapping
    /// visual parts (new weapon mesh etc.).
    public class HitFlash : MonoBehaviour
    {
        [SerializeField] Color flashColor = Color.white;
        [Tooltip("Collect renderers from children, not just this object.")]
        [SerializeField] bool includeChildren = true;
        [Tooltip("Fraction of the flash held at full white before fading.")]
        [SerializeField, Range(0f, 1f)] float holdFraction = 0.5f;

        enum Mode { None, FlashAmount, TintColor }

        sealed class Entry
        {
            public Renderer Renderer;
            public Mode Mode;
            public string ColorProperty;   // _BaseColor or _Color, TintColor only
            public Color OriginalColor;    // material color, fade target
            public bool HasFlashColor;     // shader also has _FlashColor
            public readonly MaterialPropertyBlock OriginalBlock = new MaterialPropertyBlock();
            public readonly MaterialPropertyBlock WorkBlock = new MaterialPropertyBlock();
        }

        static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");
        static readonly int FlashColorId = Shader.PropertyToID("_FlashColor");

        readonly List<Entry> entries = new List<Entry>();
        bool flashing;
        int version;

        void Awake()
        {
            RefreshRenderers();
        }

        public void RefreshRenderers()
        {
            if (flashing) { RestoreBlocks(); flashing = false; version++; }
            entries.Clear();
            Renderer[] renderers = includeChildren
                ? GetComponentsInChildren<Renderer>(true)
                : GetComponents<Renderer>();
            foreach (Renderer r in renderers)
            {
                Entry entry = BuildEntry(r);
                if (entry.Mode != Mode.None) entries.Add(entry);
            }
        }

        static Entry BuildEntry(Renderer r)
        {
            var entry = new Entry { Renderer = r, Mode = Mode.None };
            Material[] materials = r.sharedMaterials;
            string colorProperty = null;
            foreach (Material m in materials)
            {
                if (m == null) continue;
                if (m.HasProperty(FlashAmountId))
                {
                    entry.Mode = Mode.FlashAmount;
                    entry.HasFlashColor = m.HasProperty(FlashColorId);
                    return entry;
                }
                if (colorProperty == null && m.HasProperty("_BaseColor"))
                {
                    colorProperty = "_BaseColor";
                    entry.OriginalColor = m.GetColor("_BaseColor");
                }
                else if (colorProperty == null && m.HasProperty("_Color"))
                {
                    colorProperty = "_Color";
                    entry.OriginalColor = m.GetColor("_Color");
                }
            }
            if (colorProperty != null)
            {
                entry.Mode = Mode.TintColor;
                entry.ColorProperty = colorProperty;
            }
            return entry;
        }

        public void Play(HitFeelParams feel)
        {
            Play(feel.FlashDuration);
        }

        public void Play(float duration)
        {
            if (duration <= 0f || !gameObject.activeInHierarchy) return;
            if (entries.Count == 0) RefreshRenderers();
            if (!flashing) CaptureBlocks();
            version++;
            StopAllCoroutines();
            StartCoroutine(FlashRoutine(duration, version));
        }

        // Snapshot each renderer's current property block so restore puts
        // back exactly what was there (including other systems' overrides).
        // Skipped on re-trigger mid-flash, which would snapshot the flash.
        void CaptureBlocks()
        {
            foreach (Entry e in entries)
            {
                if (e.Renderer == null) continue;
                e.Renderer.GetPropertyBlock(e.OriginalBlock);
                e.Renderer.GetPropertyBlock(e.WorkBlock);
            }
        }

        IEnumerator FlashRoutine(float duration, int myVersion)
        {
            flashing = true;
            float elapsed = 0f;
            while (elapsed < duration && myVersion == version)
            {
                float p = Mathf.Clamp01(elapsed / duration);
                float amount = p < holdFraction
                    ? 1f
                    : 1f - (p - holdFraction) / Mathf.Max(0.0001f, 1f - holdFraction);
                Apply(amount);
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            if (myVersion == version)
            {
                RestoreBlocks();
                flashing = false;
            }
        }

        void Apply(float amount)
        {
            foreach (Entry e in entries)
            {
                if (e.Renderer == null) continue;
                if (e.Mode == Mode.FlashAmount)
                {
                    e.WorkBlock.SetFloat(FlashAmountId, amount);
                    if (e.HasFlashColor) e.WorkBlock.SetColor(FlashColorId, flashColor);
                }
                else
                {
                    Color tint = Color.Lerp(e.OriginalColor, flashColor, amount);
                    tint.a = e.OriginalColor.a; // never change transparency
                    e.WorkBlock.SetColor(e.ColorProperty, tint);
                }
                e.Renderer.SetPropertyBlock(e.WorkBlock);
            }
        }

        void RestoreBlocks()
        {
            foreach (Entry e in entries)
                if (e.Renderer != null) e.Renderer.SetPropertyBlock(e.OriginalBlock);
        }

        void OnDisable()
        {
            version++;
            if (flashing) RestoreBlocks();
            flashing = false;
        }
    }
}
