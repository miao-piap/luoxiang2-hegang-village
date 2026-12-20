using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    /// The ONLY save entry point. Every persistent value in the
    /// game goes through here; nothing else may call PlayerPrefs
    /// (grep must return this file only). Keys are unchanged from
    /// the scattered era so existing saves keep working:
    ///   luo2_lang_zh, luo2_volume, luo2_hint_<HintId>,
    ///   luo2_cp_<id>, luo2_cp_last, luo2_weapon_<id> (new).
    /// Writes flush immediately (PlayerPrefs.Save) - the old
    /// volume write skipped the flush, that inconsistency is
    /// gone. Invalid ids are logged as errors, never silently
    /// dropped.
    public static class SaveService
    {
        // ---------- settings ----------
        public static bool Chinese
        {
            get => PlayerPrefs.GetInt("luo2_lang_zh", 0) == 1;
            set { PlayerPrefs.SetInt("luo2_lang_zh", value ? 1 : 0); Flush(); }
        }

        public static float Volume
        {
            get => PlayerPrefs.GetFloat("luo2_volume", 1f);
            set { PlayerPrefs.SetFloat("luo2_volume", Mathf.Clamp01(value)); Flush(); }
        }

        // ---------- tutorial hints ----------
        public static bool HintLearned(HintId id) =>
            PlayerPrefs.GetInt("luo2_hint_" + id, 0) == 1;

        public static void MarkHintLearned(HintId id)
        {
            PlayerPrefs.SetInt("luo2_hint_" + id, 1);
            Flush();
        }

        public static void ClearHintsForTest()
        {
            foreach (HintId id in System.Enum.GetValues(typeof(HintId)))
                PlayerPrefs.DeleteKey("luo2_hint_" + id);
            Flush();
        }

        // ---------- checkpoints ----------
        public static bool CheckpointActivated(string id) =>
            Valid(id) && PlayerPrefs.GetInt("luo2_cp_" + id, 0) == 1;

        public static string LastCheckpointId =>
            PlayerPrefs.GetString("luo2_cp_last", "");

        /// One call owns both keys (stand bool + last id); the
        /// director used to rewrite luo2_cp_last separately.
        public static void ActivateCheckpoint(string id)
        {
            if (!Valid(id)) return;
            PlayerPrefs.SetInt("luo2_cp_" + id, 1);
            PlayerPrefs.SetString("luo2_cp_last", id);
            Flush();
        }

        /// Re-arm an already-lit stand as the respawn point.
        public static void ArmCheckpoint(string id)
        {
            if (!Valid(id)) return;
            PlayerPrefs.SetString("luo2_cp_last", id);
            Flush();
        }

        public static void ClearCheckpointForTest(string id)
        {
            if (!Valid(id)) return;
            PlayerPrefs.DeleteKey("luo2_cp_" + id);
            Flush();
        }

        public static void ClearLastCheckpointForTest()
        {
            PlayerPrefs.DeleteKey("luo2_cp_last");
            Flush();
        }

        // ---------- weapon unlocks ----------
        // Only ids the player actually earned by pickup are
        // stored, one bool each. A fresh/old save has none, so
        // loading can never grant weapons that were not earned
        // (weapons are never owned at start).
        public static bool WeaponUnlocked(string id) =>
            Valid(id) && PlayerPrefs.GetInt("luo2_weapon_" + id, 0) == 1;

        public static void MarkWeaponUnlocked(string id)
        {
            if (!Valid(id)) return;
            PlayerPrefs.SetInt("luo2_weapon_" + id, 1);
            Flush();
        }

        public static List<string> UnlockedWeaponIds(
            IEnumerable<string> knownIds)
        {
            var result = new List<string>();
            foreach (var id in knownIds)
                if (WeaponUnlocked(id)) result.Add(id);
            return result;
        }

        public static void ClearWeaponsForTest(
            IEnumerable<string> knownIds)
        {
            foreach (var id in knownIds)
                if (Valid(id))
                    PlayerPrefs.DeleteKey("luo2_weapon_" + id);
            Flush();
        }

        static bool Valid(string id)
        {
            if (!string.IsNullOrEmpty(id)) return true;
            Debug.LogError("[Save] empty id refused");
            return false;
        }

        static void Flush() => PlayerPrefs.Save();
    }
}
