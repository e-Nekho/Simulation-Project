using System.Collections.Generic;
using Simulation.World;
using UnityEngine;

namespace Simulation.Perception
{
    /// <summary>Объект в слоте восприятия: либо виден сейчас, либо известен по памяти (с последним виденным состоянием).</summary>
    public struct PerceivedObject
    {
        public WorldObject obj;
        public float distance;
        public bool visible;
        /// <summary>Состояние на момент, когда объект видели в последний раз (для видимых — текущее).</summary>
        public float normalized;
        public bool hasResource;
        public bool burning;
    }

    /// <summary>
    /// Восприятие и память. Слоты = сначала видимые объекты (по расстоянию), затем объекты,
    /// известные по памяти, — всего до MaxSlots. Состояние объектов по памяти не обновляется
    /// «телепатически»: существо узнаёт, что куст пуст или костёр погас, только придя туда.
    /// Отдельно хранится знание о скрытых свойствах (ядовит / безопасен), полученное осмотром или опытом.
    /// Индекс в Slots совпадает с индексом цели в пространстве действий (ветка «цель»).
    /// </summary>
    public class PerceptionSystem : MonoBehaviour
    {
        public const int MaxSlots = 24;
        /// <summary>Индекс ветки «цель», означающий «без цели / на себя».</summary>
        public const int NoTarget = MaxSlots;

        public float radius = 15f;

        struct Memory
        {
            public float normalized;
            public bool hasResource;
            public bool burning;
        }

        readonly List<PerceivedObject> slots = new List<PerceivedObject>(64);
        readonly List<PerceivedObject> remembered = new List<PerceivedObject>(64);
        readonly Dictionary<WorldObject, Memory> known = new Dictionary<WorldObject, Memory>();
        readonly Dictionary<WorldObject, bool> toxicity = new Dictionary<WorldObject, bool>();
        readonly Dictionary<WorldObjectType, Vector3> lastSeenByType = new Dictionary<WorldObjectType, Vector3>();

        public IReadOnlyList<PerceivedObject> Slots => slots;
        public int KnownCount => known.Count;

        public void Refresh(SimEnvironment env)
        {
            slots.Clear();
            remembered.Clear();
            if (env == null) return;
            var pos = transform.position;
            foreach (var o in env.Objects)
            {
                if (o == null || !o.isActiveAndEnabled || o.gameObject == gameObject) continue;
                float d = o.SurfaceDistance(pos); // до края: у озера — до берега
                if (d <= radius)
                {
                    var m = new Memory { normalized = o.Normalized, hasResource = o.HasResource, burning = o.IsBurning };
                    if (o.type != WorldObjectType.Creature) known[o] = m;
                    slots.Add(new PerceivedObject { obj = o, distance = d, visible = true, normalized = m.normalized, hasResource = m.hasResource, burning = m.burning });
                }
                else if (known.TryGetValue(o, out var mem))
                {
                    remembered.Add(new PerceivedObject { obj = o, distance = d, visible = false, normalized = mem.normalized, hasResource = mem.hasResource, burning = mem.burning });
                }
            }
            slots.Sort((a, b) => a.distance.CompareTo(b.distance));
            remembered.Sort((a, b) => a.distance.CompareTo(b.distance));
            slots.AddRange(remembered);
            if (slots.Count > MaxSlots) slots.RemoveRange(MaxSlots, slots.Count - MaxSlots);

            // Последнее место ближайшего видимого объекта каждого типа (с ресурсом).
            for (int i = slots.Count - 1; i >= 0; i--)
            {
                var p = slots[i];
                if (p.visible && p.hasResource) lastSeenByType[p.obj.type] = p.obj.transform.position;
            }
        }

        public WorldObject GetTarget(int slot) => slot >= 0 && slot < slots.Count ? slots[slot].obj : null;
        public bool IsVisible(int slot) => slot >= 0 && slot < slots.Count && slots[slot].visible;

        /// <summary>Ближайший слот с объектом нужного типа (и ресурсом по известным данным). -1, если нет.</summary>
        public int FindNearest(WorldObjectType type, bool needResource = true)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                var p = slots[i];
                if (p.obj.type == type && (!needResource || p.hasResource)) return i;
            }
            return -1;
        }

        // ---------- Знание о скрытых свойствах ----------

        public void LearnToxicity(WorldObject o, bool toxic)
        {
            if (o != null) toxicity[o] = toxic;
        }

        public bool IsKnownToxic(WorldObject o) => o != null && toxicity.TryGetValue(o, out var t) && t;
        public bool IsKnownSafe(WorldObject o) => o != null && toxicity.TryGetValue(o, out var t) && !t;
        public bool IsToxicityKnown(WorldObject o) => o != null && toxicity.ContainsKey(o);

        // ---------- Память о местах ----------

        public bool TryRecall(WorldObjectType type, out Vector3 position) => lastSeenByType.TryGetValue(type, out position);

        public void Forget(WorldObjectType type) => lastSeenByType.Remove(type);

        public void ClearMemory()
        {
            known.Clear();
            toxicity.Clear();
            lastSeenByType.Clear();
            slots.Clear();
        }
    }
}
