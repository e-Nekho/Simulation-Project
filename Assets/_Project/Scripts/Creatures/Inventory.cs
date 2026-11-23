using Simulation.World;
using UnityEngine;

namespace Simulation.Creatures
{
    /// <summary>Простой инвентарь: количество предметов каждого типа, общий лимит слотов.</summary>
    public class Inventory : MonoBehaviour
    {
        public int capacity = 4;

        readonly int[] counts = new int[WorldTypes.ItemTypeCount];

        public int Total { get; private set; }

        public int Count(ItemType t) => counts[(int)t];
        public bool Has(ItemType t, int n = 1) => t == ItemType.None || counts[(int)t] >= n;
        public bool CanAdd(int n) => Total + n <= capacity;

        public bool TryAdd(ItemType t, int n = 1)
        {
            if (t == ItemType.None || !CanAdd(n)) return false;
            counts[(int)t] += n;
            Total += n;
            return true;
        }

        public bool TryRemove(ItemType t, int n = 1)
        {
            if (t == ItemType.None) return true;
            if (!Has(t, n)) return false;
            counts[(int)t] -= n;
            Total -= n;
            return true;
        }

        public void Clear()
        {
            for (int i = 0; i < counts.Length; i++) counts[i] = 0;
            Total = 0;
        }
    }
}
