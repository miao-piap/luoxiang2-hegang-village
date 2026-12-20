using UnityEngine;
using UnityEngine.Events;

namespace Luo2.Characters
{
    /// <summary>
    /// Floating, spinning weapon pickup. Picked up when a collider tagged
    /// "Player" enters the trigger; gameplay code listens to onPickedUp
    /// (or polls TryPickup) and equips <see cref="weapon"/>.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [DisallowMultipleComponent]
    public class WeaponPickup : MonoBehaviour
    {
        [Tooltip("Weapon data asset (Luo2.Data.WeaponData from the refactor, or the fallback Luo2.Characters.WeaponData).")]
        public ScriptableObject weapon;
        public string weaponId = "hammer";
        public string pickerTag = "Player";
        public float bobHeight = 0.12f;
        public float bobSpeed = 2.2f;
        public float spinSpeed = 90f;
        [Tooltip("Destroy the pickup after it is taken (otherwise it just deactivates).")]
        public bool destroyOnPickup;
        public UnityEvent<ScriptableObject> onPickedUp;

        Vector3 _basePos;
        bool _taken;

        void Awake()
        {
            _basePos = transform.position;
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        void Update()
        {
            if (_taken) return;
            Vector3 p = _basePos;
            p.y += Mathf.Sin(Time.time * bobSpeed) * bobHeight;
            transform.position = p;
            transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
        }

        void OnTriggerEnter(Collider other)
        {
            if (other.CompareTag(pickerTag)) TryPickup();
        }

        public bool TryPickup()
        {
            if (_taken) return false;
            _taken = true;
            onPickedUp?.Invoke(weapon);
            if (destroyOnPickup) Destroy(gameObject);
            else gameObject.SetActive(false);
            return true;
        }

        public void ResetPickup()
        {
            _taken = false;
            transform.position = _basePos;
            gameObject.SetActive(true);
        }
    }
}
