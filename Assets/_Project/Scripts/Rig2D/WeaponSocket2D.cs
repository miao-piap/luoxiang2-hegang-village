using System;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Rig2D
{
    /// Weapon = separate sprite object parented to the hand bone.
    /// Swap only between unlocked weapons; pickups call Unlock().
    public class WeaponSocket2D : MonoBehaviour
    {
        [Serializable]
        public class WeaponEntry
        {
            public string id;
            public string displayName;
            public Sprite sprite;
            public Vector3 localOffset;
            public float localAngle;
            public float scale = 1f;
            public float damage = 5f;    // BONUS over hero base panel
            public float poiseBonus = 5f;
            public float range = 1.5f;
            public bool unlocked;
        }

        public Vector3 gripLocalPosition; // hand-bone local pos of the grip
        public int sortingOrder = 60;     // boss bell sits at 52, under the fingers (53)
        public List<WeaponEntry> weapons = new List<WeaponEntry>();
        public int currentIndex;
        SpriteRenderer renderer2D;
        public event Action<WeaponEntry> OnChanged;
        /// Fired only when SwapNext/Equip actually changes weapon
        /// (not on unlock-equip): switch sound / HUD pop hook.
        public event Action<WeaponEntry> OnSwitched;
        public WeaponEntry Current => weapons.Count > 0 ? weapons[Mathf.Clamp(currentIndex, 0, weapons.Count - 1)] : null;

        void Awake()
        {
            renderer2D = GetComponent<SpriteRenderer>();
            if (renderer2D == null) renderer2D = gameObject.AddComponent<SpriteRenderer>();
            renderer2D.sortingOrder = sortingOrder;
            Apply();
        }

        public void Apply()
        {
            var w = Current;
            if (w == null || renderer2D == null) return;
            // locked weapons are not owned yet: never show them in hand
            renderer2D.enabled = w.unlocked;
            renderer2D.sprite = w.sprite;
            transform.localPosition = gripLocalPosition + w.localOffset;
            transform.localRotation = Quaternion.Euler(0, 0, w.localAngle);
            transform.localScale = Vector3.one * w.scale;
            OnChanged?.Invoke(w);
        }

        public bool Equip(int index)
        {
            if (index < 0 || index >= weapons.Count || !weapons[index].unlocked) return false;
            bool changed = index != currentIndex;
            currentIndex = index; Apply();
            if (changed) OnSwitched?.Invoke(Current);
            return true;
        }

        public bool EquipById(string id)
        {
            for (int i = 0; i < weapons.Count; i++)
                if (weapons[i].id == id) return Equip(i);
            return false;
        }

        /// Cycle to next unlocked weapon (locked ones are skipped).
        public WeaponEntry SwapNext()
        {
            for (int step = 1; step <= weapons.Count; step++)
            {
                int i = (currentIndex + step) % weapons.Count;
                if (weapons[i].unlocked)
                {
                    bool changed = i != currentIndex;
                    currentIndex = i; Apply();
                    if (changed) OnSwitched?.Invoke(Current);
                    break;
                }
            }
            return Current;
        }

        public bool Unlock(string id, bool equipNow = true)
        {
            for (int i = 0; i < weapons.Count; i++)
            {
                if (weapons[i].id != id) continue;
                bool wasLocked = !weapons[i].unlocked;
                weapons[i].unlocked = true;
                if (equipNow) { currentIndex = i; Apply(); }
                return wasLocked;
            }
            return false;
        }

        public bool IsUnlocked(string id)
        {
            foreach (var w in weapons) if (w.id == id) return w.unlocked;
            return false;
        }
    }
}
