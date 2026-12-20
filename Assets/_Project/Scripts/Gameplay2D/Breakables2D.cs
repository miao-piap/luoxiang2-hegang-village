using System;
using System.Collections.Generic;
using UnityEngine;

namespace Luo2.Gameplay2D
{
    public enum BreakableKind
    {
        WineJar, WoodBarrel, WaterBarrier, HayBale,
        Cardboard, WoodCrate, WaterJar, GrainSacks
    }

    public enum CollectibleKind { CopperKey, GoblinFlyer, AwakeBellShard }

    public enum BreakableState { Intact, Cracked, Broken }

    /// Cached hero motors for walk-over pickup checks (scene
    /// reload leaves fake-null entries, refreshed on demand).
    static class HeroFinder2D
    {
        static HeroMotor2D[] motors;
        public static HeroMotor2D[] Motors
        {
            get
            {
                if (motors == null || motors.Length == 0
                    || motors[0] == null)
                    motors = UnityEngine.Object.FindObjectsByType
                        <HeroMotor2D>(FindObjectsSortMode.None);
                return motors;
            }
        }
    }

}
