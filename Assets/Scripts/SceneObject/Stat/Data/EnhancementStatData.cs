using System.Collections.Generic;
using UnityEngine;

public class EnhancementStatData
{
    public class EnhancementStats
    {
        public EnhancementTrigger Trigger;
        public GameObject SpawnPrefab;
        public Trajectory Trajectory;
        public bool IsRanged;
        public bool AimAtOwnerTarget;

        public EnhancementStats(EnhancementData data)
        {
            Trigger = data.Trigger;
            SpawnPrefab = data.SpawnPrefab;
            Trajectory = data.Trajectory;
            IsRanged = data.IsRanged;
            AimAtOwnerTarget = data.AimAtOwnerTarget;
        }
    }

    public readonly List<EnhancementStats> Enhancements = new List<EnhancementStats>();
}
