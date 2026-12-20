using System.Collections.Generic;
using UnityEngine;
using Luo2.Rig2D;

namespace Luo2.Gameplay2D
{
    /// Final chapter waves: every one of the 32 catalog kinds fields
    /// here, 3-5 alive at a time, elites last (EnemyCatalog2D.
    /// FinalWaves). Wave members are placed dormant in the scene by
    /// the builder; this director wakes one wave at a time once the
    /// hero crosses the arena gate, and the next when it is down.
    public class FinalWaveDirector2D : MonoBehaviour
    {
        public Transform hero;              // active hero, set by builder
        public float arenaGateX = 86f;
        public VillagerAttack2D[] waveMembers; // all 32, scene order

        readonly List<List<VillagerAttack2D>> waves =
            new List<List<VillagerAttack2D>>();
        int currentWave = -1;
        public int CurrentWave => currentWave;
        public bool AllWavesDown { get; private set; }
        public int WavesTotal => waves.Count;

        void Start()
        {
            var byId = new Dictionary<string, VillagerAttack2D>();
            if (waveMembers != null)
                foreach (var v in waveMembers)
                {
                    var npc = v != null ? v.GetComponent<Npc2D>() : null;
                    if (npc != null && !string.IsNullOrEmpty(npc.enemyId)
                        && !byId.ContainsKey(npc.enemyId))
                        byId[npc.enemyId] = v;
                }
            foreach (var wave in EnemyCatalog2D.FinalWaves)
            {
                var list = new List<VillagerAttack2D>();
                foreach (var id in wave)
                    if (byId.TryGetValue(id, out var v)) list.Add(v);
                    else Debug.LogError(
                        "[FinalWave] missing wave member " + id);
                waves.Add(list);
            }
            Debug.Log($"[FinalWave] {waves.Count} waves, " +
                      $"{byId.Count} kinds staged");
        }

        void Update()
        {
            if (AllWavesDown || hero == null) return;
            if (currentWave < 0)
            {
                if (hero.position.x >= arenaGateX) WakeWave(0);
                return;
            }
            foreach (var v in waves[currentWave])
                if (v != null && !v.IsDown) return;
            if (currentWave + 1 < waves.Count) WakeWave(currentWave + 1);
            else
            {
                AllWavesDown = true;
                Debug.Log("[FinalWave] all 32 kinds down");
            }
        }

        void WakeWave(int index)
        {
            currentWave = index;
            foreach (var v in waves[index])
                if (v != null) v.gameObject.SetActive(true);
            Debug.Log($"[FinalWave] wave {index + 1}/{waves.Count} " +
                      $"({waves[index].Count} kinds)");
        }

        /// Test hook: jump straight to a wave.
        public void ForceWave(int index)
        {
            if (index >= 0 && index < waves.Count) WakeWave(index);
        }
    }
}
