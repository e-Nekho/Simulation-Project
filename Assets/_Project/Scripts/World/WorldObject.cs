using UnityEngine;

namespace Simulation.World
{
    /// <summary>
    /// Любой объект, который агент может увидеть и выбрать целью действия:
    /// куст, вода, дерево, костёр, укрытие, опасная зона и т.д.
    /// Состояние объекта (ресурс, топливо, места, скрытая ядовитость) создаёт ситуации выбора.
    /// </summary>
    public class WorldObject : MonoBehaviour
    {
        public WorldObjectType type = WorldObjectType.BerryBush;
        [Tooltip("Название для интерфейса и журнала решений")]
        public string displayName;

        [Header("Ресурс")]
        [Tooltip("Ресурс не истощается (например, река)")]
        public bool infinite;
        public float maxAmount = 5f;
        [Tooltip("Сколько единиц восстанавливается за игровой день")]
        public float regrowPerDay = 3f;
        [Tooltip("Если задан (y > 0), запас при сбросе выбирается случайно в этом диапазоне (целые единицы)")]
        public Vector2 amountRange;
        [Tooltip("Ресурс пополняется только во время дождя (бочка)")]
        public bool regrowOnlyInRain;
        [Tooltip("Начинать эпизод с пустым запасом")]
        public bool startEmpty;

        [Header("Расстановка")]
        [Tooltip("Переставлять ли объект в случайную точку при сбросе эпизода")]
        public bool randomizeOnReset = true;
        [Tooltip("Центр области случайной расстановки (локально в среде)")]
        public Vector3 regionCenter;
        [Tooltip("Размер области (X, Z). Ноль = вся среда")]
        public Vector2 regionSize;

        [Header("Скрытые свойства")]
        [Tooltip("Вероятность, что объект окажется ядовитым (пересчитывается при сбросе)")]
        [Range(0f, 1f)] public float toxicChance;

        [Header("Топливо (костёр)")]
        [Tooltip("0 = объект без топлива")]
        public float maxFuelHours;
        public float startFuelHours;
        [Tooltip("Визуал, который виден только пока горит")]
        public GameObject activeVisual;
        [Tooltip("Улучшение, после которого дождь не ускоряет прогорание")]
        public UpgradeKind rainProofUpgrade = UpgradeKind.None;

        [Header("Область действия")]
        [Tooltip("Радиус влияния: тепло костра, крыша укрытия, опасность зоны")]
        public float effectRadius;
        [Tooltip("Сила влияния за игровой день: тепло (костёр) или урон здоровью (опасная зона)")]
        public float effectPerDay;

        [Header("Размер")]
        [Tooltip("Радиус самого объекта (озеро): действовать можно с берега, а не из центра")]
        public float interactionRadius;

        [Header("Места")]
        [Tooltip("Сколько существ могут одновременно использовать объект. 0 = без ограничения")]
        public int capacity;
        [Tooltip("Улучшение, которое добавляет одно место")]
        public UpgradeKind capacityUpgrade = UpgradeKind.None;

        public float Amount { get; private set; }
        public float FuelHours { get; private set; }
        public bool IsToxic { get; private set; }
        public int Occupants { get; private set; }
        public SimEnvironment Environment { get; private set; }
        public Construction Construction { get; private set; }

        /// <summary>Сброс состояния (для визуала: новая случайная внешность после перестановки).</summary>
        public event System.Action WasReset;

        public string Label => string.IsNullOrEmpty(displayName) ? name : displayName;
        public int Capacity => capacity <= 0 ? 0
            : capacity + (capacityUpgrade != UpgradeKind.None && Environment != null && Environment.IsBuilt(capacityUpgrade) ? 1 : 0);

        public bool HasFuel => maxFuelHours > 0f;
        public bool IsBurning => HasFuel && FuelHours > 0f;
        public bool HasResource => Construction != null ? Construction.CanBuild : infinite || Amount >= 1f;
        public bool HasFreeSlot => capacity <= 0 || Occupants < Capacity;

        /// <summary>Нормированное состояние для наблюдений: топливо у костра, иначе ресурс.</summary>
        public float Normalized => Construction != null ? Construction.Normalized
            : HasFuel ? FuelHours / maxFuelHours
            : infinite ? 1f : (maxAmount > 0f ? Amount / maxAmount : 0f);

        void OnEnable()
        {
            Environment = GetComponentInParent<SimEnvironment>();
            Construction = GetComponent<Construction>();
            if (Environment != null) Environment.Register(this);
            ResetObject();
        }

        void OnDisable()
        {
            if (Environment != null) Environment.Unregister(this);
        }

        public void ResetObject()
        {
            if (amountRange.y > 0f) maxAmount = Mathf.Round(Random.Range(amountRange.x, amountRange.y));
            Amount = startEmpty ? 0f : maxAmount;
            FuelHours = startFuelHours;
            Occupants = 0;
            IsToxic = toxicChance > 0f && Random.value < toxicChance;
            if (Construction != null) Construction.ResetBuild();
            UpdateVisual();
            WasReset?.Invoke();
        }

        public bool TryTake(float amount)
        {
            if (infinite) return true;
            if (Amount < amount) return false;
            Amount -= amount;
            return true;
        }

        public void AddFuel(float hours) => FuelHours = Mathf.Min(maxFuelHours, FuelHours + hours);

        public bool TryOccupy()
        {
            if (!HasFreeSlot) return false;
            Occupants++;
            return true;
        }

        public void Release() => Occupants = Mathf.Max(0, Occupants - 1);

        /// <summary>Расстояние до края объекта (для озера — до берега).</summary>
        public float SurfaceDistance(Vector3 from)
        {
            var d = from - transform.position;
            d.y = 0f;
            return Mathf.Max(0f, d.magnitude - interactionRadius);
        }

        /// <summary>Куда идти, чтобы подойти к объекту: для больших объектов — ближайшая точка берега.</summary>
        public Vector3 ApproachPoint(Vector3 from)
        {
            if (interactionRadius <= 0f) return transform.position;
            var d = from - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude < 0.01f) d = Vector3.forward;
            return transform.position + d.normalized * (interactionRadius + 0.8f);
        }

        public bool Contains(Vector3 position)
        {
            var d = position - transform.position;
            d.y = 0f;
            return d.sqrMagnitude <= effectRadius * effectRadius;
        }

        void FixedUpdate()
        {
            if (Environment == null || Environment.clock == null) return;
            float dayStep = Environment.clock.DayFractionPerStep;

            if (HasFuel && FuelHours > 0f)
            {
                // Под дождём костёр прогорает вдвое быстрее.
                bool rainProof = rainProofUpgrade != UpgradeKind.None && Environment.IsBuilt(rainProofUpgrade);
                float burn = dayStep * 24f * (Environment.IsRaining && !rainProof ? 2f : 1f);
                FuelHours = Mathf.Max(0f, FuelHours - burn);
                if (FuelHours <= 0f) UpdateVisual();
            }

            if (!infinite && Amount < maxAmount && (!regrowOnlyInRain || Environment.IsRaining))
                Amount = Mathf.Min(maxAmount, Amount + regrowPerDay * dayStep);
        }

        void UpdateVisual()
        {
            if (activeVisual != null && activeVisual.activeSelf != IsBurning) activeVisual.SetActive(IsBurning);
        }

        void LateUpdate() => UpdateVisual();
    }
}
