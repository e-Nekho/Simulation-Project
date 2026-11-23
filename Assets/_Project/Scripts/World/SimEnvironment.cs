using System.Collections.Generic;
using Simulation.Core;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Simulation.World
{
    /// <summary>
    /// Корень одной копии среды (одна «деревня»). На сцене обучения таких копий много.
    /// Хранит объекты, часы и погоду, считает влияние окружения (холод, укрытие, костёр, опасность)
    /// и умеет сбрасывать эпизод.
    /// </summary>
    public class SimEnvironment : MonoBehaviour
    {
        public SimClock clock;
        public NavMeshSurface surface;

        [Tooltip("Размер игровой области (локальные X и Z), м")]
        public Vector2 areaSize = new Vector2(50f, 50f);

        [Tooltip("Область появления существ (локально): центр и размер")]
        public Vector3 spawnCenter = Vector3.zero;
        public Vector2 spawnSize = new Vector2(10f, 10f);

        [Header("Погода")]
        [Tooltip("Сколько раз в среднем за игровой день начинается дождь")]
        public float rainStartsPerDay = 0.6f;
        public Vector2 rainHours = new Vector2(2f, 6f);

        [Header("Тепло (изменение за игровой день)")]
        public float sunWarmthPerDay = 0.3f;
        public float nightColdPerDay = 1.2f;
        public float rainColdPerDay = 0.8f;
        [Tooltip("Множитель потери тепла под крышей укрытия")]
        public float shelterColdMultiplier = 0.35f;
        [Tooltip("То же, когда построены стены")]
        public float walledShelterColdMultiplier = 0.12f;

        [Header("Терновник")]
        [Tooltip("Во сколько раз терновник опаснее ночью (плохо видно, куда ступаешь)")]
        public float hazardNightMultiplier = 2f;
        [Tooltip("Множитель скорости движения сквозь терновник")]
        public float thornsSpeedMultiplier = 0.45f;

        readonly List<WorldObject> objects = new List<WorldObject>();

        public IReadOnlyList<WorldObject> Objects => objects;
        public float AreaRadius => Mathf.Max(areaSize.x, areaSize.y) * 0.5f;
        public bool IsRaining => rainLeftHours > 0f;

        float rainLeftHours;
        bool ready;

        void Awake() => EnsureReady();

        /// <summary>Идемпотентная инициализация (порядок Awake между объектами не гарантирован).</summary>
        public void EnsureReady()
        {
            if (ready) return;
            ready = true;
            if (clock == null) clock = GetComponentInChildren<SimClock>();
            if (surface == null) surface = GetComponentInChildren<NavMeshSurface>();
            // NavMesh строится при запуске: так копии среды можно свободно расставлять и дублировать.
            if (surface != null && surface.navMeshData == null) surface.BuildNavMesh();
        }

        public void Register(WorldObject o)
        {
            if (!objects.Contains(o)) objects.Add(o);
        }

        public void Unregister(WorldObject o) => objects.Remove(o);

        /// <summary>Сброс среды в начале эпизода: часы, погода, ресурсы, случайная расстановка в своих зонах.</summary>
        public void ResetEnvironment()
        {
            if (clock != null) clock.ResetClock();
            rainLeftHours = 0f;
            // Копия списка: сброс стройки выключает бочку, и она уходит из objects.
            foreach (var o in objects.ToArray())
            {
                if (o == null || o.type == WorldObjectType.Creature) continue;
                if (o.randomizeOnReset)
                    o.transform.position = o.regionSize == Vector2.zero ? RandomPoint() : RandomPointInRegion(o.regionCenter, o.regionSize);
                o.ResetObject();
            }
        }

        void FixedUpdate()
        {
            if (clock == null) return;
            float dayStep = clock.DayFractionPerStep;
            if (rainLeftHours > 0f) rainLeftHours = Mathf.Max(0f, rainLeftHours - dayStep * 24f);
            else if (Random.value < rainStartsPerDay * dayStep) rainLeftHours = Random.Range(rainHours.x, rainHours.y);
        }

        // ---------- Влияние окружения ----------

        public bool IsSheltered(Vector3 pos)
        {
            foreach (var o in objects)
                if (o != null && o.type == WorldObjectType.Shelter && o.Contains(pos)) return true;
            return false;
        }

        public bool IsNearFire(Vector3 pos)
        {
            foreach (var o in objects)
                if (o != null && o.type == WorldObjectType.Campfire && o.IsBurning && o.Contains(pos)) return true;
            return false;
        }

        /// <summary>Изменение тепла за игровой день в точке: солнце/ночь, дождь, крыша, костёр.</summary>
        public float WarmthRatePerDay(Vector3 pos)
        {
            bool sheltered = IsSheltered(pos);
            float rate = clock != null && clock.IsNight ? -nightColdPerDay : sunWarmthPerDay;
            if (IsRaining && !sheltered) rate -= rainColdPerDay;
            if (rate < 0f && sheltered) rate *= IsBuilt(UpgradeKind.Walls) ? walledShelterColdMultiplier : shelterColdMultiplier;
            foreach (var o in objects)
                if (o != null && o.type == WorldObjectType.Campfire && o.IsBurning && o.Contains(pos)) rate += o.effectPerDay;
            return rate;
        }

        /// <summary>Построено ли улучшение жилища в этой копии среды.</summary>
        public bool IsBuilt(UpgradeKind kind)
        {
            if (kind == UpgradeKind.None) return false;
            foreach (var o in objects)
                if (o != null && o.Construction != null && o.Construction.kind == kind && o.Construction.Built) return true;
            return false;
        }

        /// <summary>Урон здоровью за игровой день от терновника в точке. Ранит только при движении.</summary>
        public float HazardDamagePerDay(Vector3 pos, bool moving = true)
        {
            if (!moving) return 0f;
            float dmg = 0f;
            foreach (var o in objects)
                if (o != null && o.type == WorldObjectType.Thorns && o.Contains(pos)) dmg += o.effectPerDay;
            if (dmg > 0f && clock != null && clock.IsNight) dmg *= hazardNightMultiplier;
            return dmg;
        }

        public bool IsInHazard(Vector3 pos)
        {
            foreach (var o in objects)
                if (o != null && o.type == WorldObjectType.Thorns && o.Contains(pos)) return true;
            return false;
        }

        // ---------- Точки ----------

        /// <summary>Случайная точка на NavMesh внутри области среды.</summary>
        public Vector3 RandomPoint() => RandomPointInRegion(Vector3.zero, areaSize * 0.9f);

        /// <summary>Точка появления существа (в безопасном центре).</summary>
        public Vector3 SpawnPoint() => RandomPointInRegion(spawnCenter, spawnSize);

        public Vector3 RandomPointInRegion(Vector3 localCenter, Vector2 size)
        {
            for (int i = 0; i < 30; i++)
            {
                var local = localCenter + new Vector3(Random.Range(-0.5f, 0.5f) * size.x, 0f, Random.Range(-0.5f, 0.5f) * size.y);
                local.x = Mathf.Clamp(local.x, -areaSize.x * 0.46f, areaSize.x * 0.46f);
                local.z = Mathf.Clamp(local.z, -areaSize.y * 0.46f, areaSize.y * 0.46f);
                if (NavMesh.SamplePosition(transform.TransformPoint(local), out var hit, 2f, NavMesh.AllAreas))
                    return hit.position;
            }
            return transform.TransformPoint(localCenter);
        }

        /// <summary>Случайная точка на NavMesh рядом с заданной (для «исследовать»).</summary>
        public Vector3 RandomPointNear(Vector3 center, float radius)
        {
            for (int i = 0; i < 30; i++)
            {
                var offset = Random.insideUnitCircle * radius;
                var p = center + new Vector3(offset.x, 0f, offset.y);
                var local = transform.InverseTransformPoint(p);
                if (Mathf.Abs(local.x) > areaSize.x * 0.48f || Mathf.Abs(local.z) > areaSize.y * 0.48f) continue;
                if (NavMesh.SamplePosition(p, out var hit, 2f, NavMesh.AllAreas))
                    return hit.position;
            }
            return RandomPoint();
        }
    }
}
