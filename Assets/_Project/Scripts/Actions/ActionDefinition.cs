using System;
using Simulation.Creatures;
using Simulation.World;
using UnityEngine;

namespace Simulation.Actions
{
    /// <summary>
    /// Глагол — первая ветка пространства действий. Порядок важен (индекс выхода сети).
    /// Ветка зарезервирована на 32 значения: новые глаголы добавляются в конец.
    /// </summary>
    public enum VerbType
    {
        Wait = 0,
        Explore = 1,
        Gather = 2,
        Eat = 3,
        Drink = 4,
        Sleep = 5,
        Chop = 6,
        Cook = 7,
        WarmUp = 8,
        Store = 9,
        Take = 10,
        Talk = 11,
        Give = 12,
        Inspect = 13,  // осмотреть объект: узнать скрытое свойство (ядовитость)
        AddFuel = 14,  // подбросить дров в костёр
        Build = 15,    // отнести дрова на стройплощадку улучшения
    }

    [Serializable]
    public struct NeedDelta
    {
        public NeedType need;
        public float amount;
    }

    /// <summary>
    /// Одно конкретное действие = пара «глагол + тип цели» и его правила.
    /// Действия — это данные: новое действие добавляется ассетом, без изменения кода и сети.
    /// Поля соответствуют будущим ActionOffer умных объектов (см. документ по расширению действий).
    /// </summary>
    [CreateAssetMenu(menuName = "Simulation/Action Definition", fileName = "Action")]
    public class ActionDefinition : ScriptableObject
    {
        public VerbType verb;
        [Tooltip("None = действие без цели (на себя / из инвентаря)")]
        public WorldObjectType targetType = WorldObjectType.None;
        [Tooltip("Как действие называется в интерфейсе: «попить из колодца»")]
        public string displayName;

        [Header("Исполнение")]
        [Tooltip("Длительность действия в игровых часах (для «до заполнения» — максимум)")]
        public float durationHours = 0.5f;
        [Tooltip("На каком расстоянии от цели можно выполнять действие")]
        public float interactDistance = 2f;
        [Tooltip("Идти в случайную точку рядом (для «исследовать»)")]
        public bool wander;
        public float wanderRadius = 12f;
        [Tooltip("Занимает место у цели (укрытие на 2 места и т.п.)")]
        public bool occupiesSlot;
        [Tooltip("Существо спит: голод и жажда тратятся медленнее, бодрость не падает")]
        public bool sleeps;

        [Header("Заполнение потребности (как в SCP:FM: до полного)")]
        public bool fillUntilFull;
        public NeedType fillNeed = NeedType.Energy;
        [Tooltip("Сколько потребности восстанавливается за игровой час")]
        public float fillPerHour = 0.15f;
        [Tooltip("Улучшение жилища, которое ускоряет заполнение")]
        public UpgradeKind boostedBy = UpgradeKind.None;
        public float boostMultiplier = 1.5f;

        [Header("Условия")]
        public ItemType requiresItem = ItemType.None;
        public int requiresItemCount = 1;
        [Tooltip("Цель должна иметь ресурс (куст не пустой)")]
        public bool requiresTargetResource = true;
        [Tooltip("Цель должна гореть (костёр с топливом)")]
        public bool requiresBurning;

        [Header("Эффекты")]
        public NeedDelta[] needDeltas = Array.Empty<NeedDelta>();
        [Tooltip("Сколько ресурса забирается у цели")]
        public float takesFromTarget;
        public bool consumesRequiredItem = true;
        public ItemType producesItem = ItemType.None;
        public int producesCount = 1;
        [Tooltip("Сколько часов топлива добавляется цели")]
        public float addsFuelHours;
        [Tooltip("Сколько вносит в стройку улучшения")]
        public float buildProgress;

        [Header("Риск и знание")]
        [Tooltip("Вероятность отравления (например, сырые дикие ягоды)")]
        [Range(0f, 1f)] public float poisonChance;
        [Tooltip("Отравляет, если цель ядовита; существо запоминает, ядовита ли цель")]
        public bool usesTargetToxicity;
        [Tooltip("Отравление длится столько игровых часов")]
        public float poisonHours = 6f;
        [Tooltip("Действие раскрывает скрытое свойство цели (осмотр)")]
        public bool revealsTarget;

        public string DisplayName => !string.IsNullOrEmpty(displayName) ? displayName : string.IsNullOrEmpty(name) ? verb.ToString() : name;

        public float FillRate(Creature c) =>
            fillPerHour * (boostedBy != UpgradeKind.None && c.Environment != null && c.Environment.IsBuilt(boostedBy) ? boostMultiplier : 1f);

        /// <summary>Почему действие сейчас нельзя выполнить с этой целью (для журнала). null — можно.</summary>
        public string WhyNot(Creature c, WorldObject target)
        {
            if (targetType != WorldObjectType.None && target != null)
            {
                if (requiresTargetResource && !target.HasResource)
                    return target.Construction != null ? (target.Construction.Built ? "уже построено" : "сначала нужно построить другое") : "там ничего не осталось";
                if (requiresBurning && !target.IsBurning) return "костёр погас";
                if (occupiesSlot && !target.HasFreeSlot) return "все места заняты";
                if (addsFuelHours > 0f && target.FuelHours > target.maxFuelHours - 0.5f) return "костёр и так полон дров";
            }
            if (requiresItem != ItemType.None && !c.Inventory.Has(requiresItem, requiresItemCount)) return $"нет: {Ru.Item(requiresItem)}";
            if (producesItem != ItemType.None && c.Inventory.Total + producesCount > c.Inventory.capacity) return "некуда положить";
            return CanExecute(c, target) ? null : "условия не выполнены";
        }

        /// <summary>
        /// Можно ли выполнить действие. targetObserved = false, когда цель известна только по памяти:
        /// тогда её текущее состояние (ресурс, огонь) не проверяется — существо узнает его, когда дойдёт.
        /// </summary>
        public bool CanExecute(Creature c, WorldObject target, bool targetObserved = true)
        {
            if (targetType != WorldObjectType.None)
            {
                if (target == null || target.type != targetType) return false;
                if (targetObserved)
                {
                    if (requiresTargetResource && !target.HasResource) return false;
                    if (requiresBurning && !target.IsBurning) return false;
                    if (occupiesSlot && !target.HasFreeSlot) return false;
                    if (addsFuelHours > 0f && target.FuelHours > target.maxFuelHours - 0.5f) return false;
                }
            }
            if (requiresItem != ItemType.None && !c.Inventory.Has(requiresItem, requiresItemCount)) return false;
            if (producesItem != ItemType.None)
            {
                int freed = consumesRequiredItem && requiresItem != ItemType.None ? requiresItemCount : 0;
                if (c.Inventory.Total - freed + producesCount > c.Inventory.capacity) return false;
            }
            if (fillUntilFull && c.Needs.Get(fillNeed) >= 0.95f) return false;
            return true;
        }

        /// <summary>Применить эффекты по завершении действия. false — если условия уже не выполняются.</summary>
        public bool ApplyEffects(Creature c, WorldObject target)
        {
            if (!CanExecute(c, target)) return false;
            if (target != null && takesFromTarget > 0f && !target.TryTake(takesFromTarget)) return false;
            if (requiresItem != ItemType.None && consumesRequiredItem) c.Inventory.TryRemove(requiresItem, requiresItemCount);
            if (producesItem != ItemType.None) c.Inventory.TryAdd(producesItem, producesCount);
            if (target != null && addsFuelHours > 0f) target.AddFuel(addsFuelHours);
            if (target != null && buildProgress > 0f && target.Construction != null)
            {
                var site = target.Construction;
                if (site.AddProgress(buildProgress))
                    c.Remember($"Достроил: {Ru.Upgrade(site.kind)}. Теперь {Ru.UpgradeEffect(site.kind)}.");
                else
                    c.Remember($"Отнёс дрова на стройку «{Ru.Upgrade(site.kind)}»: {site.Progress:0}/{site.woodRequired}.");
            }
            foreach (var d in needDeltas) c.Needs.Add(d.need, d.amount);

            if (target != null && revealsTarget) c.Perception.LearnToxicity(target, target.IsToxic);
            if (target != null && usesTargetToxicity)
            {
                c.Perception.LearnToxicity(target, target.IsToxic);
                if (target.IsToxic) c.Poison(poisonHours, $"ягоды с куста «{target.Label}» оказались ядовитыми");
            }
            if (poisonChance > 0f && UnityEngine.Random.value < poisonChance) c.Poison(poisonHours, "среди сырых диких ягод попались ядовитые");
            if (target != null && revealsTarget)
                c.Remember(target.IsToxic ? $"Осмотрел «{target.Label}»: ядовит, есть нельзя." : $"Осмотрел «{target.Label}»: съедобен.");
            return true;
        }
    }
}
