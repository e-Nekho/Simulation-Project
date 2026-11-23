using System;
using Simulation.World;
using UnityEngine;

namespace Simulation.Visuals
{
    /// <summary>Показывает части модели (стены, лежанку, навес), когда построено соответствующее улучшение.</summary>
    public class UpgradeToggle : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public UpgradeKind kind;
            public GameObject part;
        }

        public Entry[] entries = new Entry[0];

        SimEnvironment env;

        void Start() => env = GetComponentInParent<SimEnvironment>();

        void Update()
        {
            if (env == null) return;
            foreach (var e in entries)
            {
                if (e.part == null) continue;
                bool built = env.IsBuilt(e.kind);
                if (e.part.activeSelf != built) e.part.SetActive(built);
            }
        }
    }
}
