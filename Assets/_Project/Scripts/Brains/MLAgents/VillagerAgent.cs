using Simulation.Actions;
using Simulation.Creatures;
using Simulation.Perception;
using Simulation.World;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;

namespace Simulation.Brains.MLAgents
{
    /// <summary>
    /// Мозг на ML-Agents. Верхний уровень иерархии: выбирает «глагол» и «цель».
    /// Ветка 0 — глагол (32 значения, неиспользуемые замаскированы).
    /// Ветка 1 — слот цели 0..15 из восприятия или 16 = без цели.
    /// Решение запрашивается вручную, только когда предыдущее действие закончено.
    /// </summary>
    [RequireComponent(typeof(Creature))]
    public class VillagerAgent : Agent, IBrain
    {
        public const int VerbBranchSize = 32;
        public const int TargetBranchSize = PerceptionSystem.MaxSlots + 1;
        // потребности+веса 12, инвентарь 6, успех 1, время 3, память 6, состояние 5 (дождь, яд, терновник, укрытие, у костра), улучшения 5
        public const int VectorObservationSize = Needs.Count * 2 + WorldTypes.ItemTypeCount + 1 + 3 + 6 + 5 + WorldTypes.UpgradeKindCount; // 38
        // тип one-hot 13 + x, z, расстояние, состояние, виден, горит, есть место, известно ядовит, известно безопасен, в терновнике, вид улучшения
        public const int ObjectFeatureSize = WorldTypes.ObjectTypeCount + 11; // 24

        [Header("Награды")]
        public float invalidActionPenalty = 0.01f;
        public float deathPenalty = 1f;
        public float dayBonus = 0.1f;

        [Header("Эпизод")]
        [Tooltip("Эпизод заканчивается через столько игровых дней")]
        public int maxDays = 5;

        Creature creature;
        BehaviorParameters behavior;
        BufferSensorComponent objectSensor;
        float lastWelfare;
        int lastDay;
        readonly float[] objectBuffer = new float[ObjectFeatureSize];

        public override void Initialize()
        {
            creature = GetComponent<Creature>();
            creature.Init();
            objectSensor = GetComponent<BufferSensorComponent>();
            behavior = GetComponent<BehaviorParameters>();
            creature.Died += OnDied;
        }

        public override void OnEpisodeBegin()
        {
            var env = creature.Environment;
            env.ResetEnvironment();
            creature.ResetCreature(env.SpawnPoint());
            lastWelfare = creature.Needs.Welfare();
            lastDay = 0;
        }

        // IBrain: Creature просит решение, когда свободен.
        public void RequestChoice() => RequestDecision();

        public override void CollectObservations(VectorSensor sensor)
        {
            var needs = creature.Needs;
            for (int i = 0; i < Needs.Count; i++) sensor.AddObservation(needs.Get(i));
            for (int i = 0; i < Needs.Count; i++)
            {
                var t = (NeedType)i;
                sensor.AddObservation(needs.IsEnabled(t) ? needs.Weight(t) / 2f : 0f); // «характер»
            }

            var inv = creature.Inventory;
            for (int i = 0; i < WorldTypes.ItemTypeCount; i++)
                sensor.AddObservation(inv.Count((ItemType)i) / (float)Mathf.Max(1, inv.capacity));

            sensor.AddObservation(creature.Executor.LastSucceeded ? 1f : 0f);

            var clock = creature.Environment.clock;
            float angle = clock.TimeOfDay * Mathf.PI * 2f;
            sensor.AddObservation(Mathf.Sin(angle));
            sensor.AddObservation(Mathf.Cos(angle));
            sensor.AddObservation(clock.IsNight ? 1f : 0f);

            AddMemory(sensor, WorldObjectType.BerryBush);
            AddMemory(sensor, WorldObjectType.WaterSource);

            sensor.AddObservation(creature.Environment.IsRaining ? 1f : 0f);
            sensor.AddObservation(creature.IsPoisoned ? 1f : 0f);
            sensor.AddObservation(creature.InHazard ? 1f : 0f);
            sensor.AddObservation(creature.IsSheltered ? 1f : 0f);
            sensor.AddObservation(creature.NearFire ? 1f : 0f);
            for (int u = 1; u <= WorldTypes.UpgradeKindCount; u++)
                sensor.AddObservation(creature.Environment.IsBuilt((UpgradeKind)u) ? 1f : 0f);

            // Объекты вокруг: порядок совпадает со слотами ветки «цель».
            if (objectSensor != null)
            {
                float far = creature.Environment.AreaRadius * 2f;
                var perception = creature.Perception;
                foreach (var p in perception.Slots)
                {
                    int k = WorldTypes.ObjectTypeCount;
                    System.Array.Clear(objectBuffer, 0, objectBuffer.Length);
                    objectBuffer[(int)p.obj.type] = 1f;
                    var local = transform.InverseTransformPoint(p.obj.transform.position);
                    objectBuffer[k + 0] = Mathf.Clamp(local.x / far, -1f, 1f);
                    objectBuffer[k + 1] = Mathf.Clamp(local.z / far, -1f, 1f);
                    objectBuffer[k + 2] = Mathf.Clamp01(p.distance / far);
                    objectBuffer[k + 3] = p.normalized;            // для объектов по памяти — последнее виденное
                    objectBuffer[k + 4] = p.visible ? 1f : 0f;
                    objectBuffer[k + 5] = p.burning ? 1f : 0f;
                    objectBuffer[k + 6] = !p.visible || p.obj.HasFreeSlot ? 1f : 0f;
                    objectBuffer[k + 7] = perception.IsKnownToxic(p.obj) ? 1f : 0f;
                    objectBuffer[k + 8] = perception.IsKnownSafe(p.obj) ? 1f : 0f;
                    objectBuffer[k + 9] = creature.Environment.IsInHazard(p.obj.transform.position) ? 1f : 0f;
                    objectBuffer[k + 10] = p.obj.Construction != null ? (float)p.obj.Construction.kind / WorldTypes.UpgradeKindCount : 0f;
                    objectSensor.AppendObservation(objectBuffer);
                }
            }
        }

        void AddMemory(VectorSensor sensor, WorldObjectType type)
        {
            if (creature.Perception.TryRecall(type, out var pos))
            {
                float scale = creature.Environment.AreaRadius * 2f;
                var local = transform.InverseTransformPoint(pos);
                sensor.AddObservation(1f);
                sensor.AddObservation(Mathf.Clamp(local.x / scale, -1f, 1f));
                sensor.AddObservation(Mathf.Clamp(local.z / scale, -1f, 1f));
            }
            else
            {
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
                sensor.AddObservation(0f);
            }
        }

        public override void WriteDiscreteActionMask(IDiscreteActionMask mask)
        {
            var slots = creature.Perception.Slots;

            // Глаголы: оставляем только те, для которых есть хотя бы одна допустимая цель.
            for (int v = 0; v < VerbBranchSize; v++)
            {
                var verb = (VerbType)v;
                bool any = v == (int)VerbType.Wait; // «ждать» всегда доступно
                if (!any && creature.actions != null && creature.actions.HasVerb(verb))
                {
                    any = creature.CanExecute(verb, PerceptionSystem.NoTarget);
                    for (int s = 0; s < slots.Count && !any; s++) any = creature.CanExecute(verb, s);
                }
                if (!any) mask.SetActionEnabled(0, v, false);
            }

            // Цели: пустые слоты недоступны. Несовместимую пару «глагол + цель» отсекает Creature (со штрафом).
            for (int s = slots.Count; s < PerceptionSystem.MaxSlots; s++)
                mask.SetActionEnabled(1, s, false);
        }

        public override void OnActionReceived(ActionBuffers actions)
        {
            if (!creature.IsAlive) return;
            var verb = (VerbType)actions.DiscreteActions[0];
            int slot = actions.DiscreteActions[1];
            bool heuristic = behavior != null && behavior.IsInHeuristicMode();
            if (!heuristic)
            {
                // Нейросеть не объясняет себя: показываем мотивы, которые она видела, и для сравнения — выбор мозга на правилах.
                var trace = creature.Trace;
                trace.Begin("Нейросеть ML-Agents", creature.Clock);
                ScriptedPolicy.DescribeMotives(creature, trace);
                ScriptedPolicy.Choose(creature, out var refVerb, out var refSlot);
                var refTarget = refSlot == PerceptionSystem.NoTarget ? null : creature.Perception.GetTarget(refSlot);
                var myTarget = slot == PerceptionSystem.NoTarget ? null : creature.Perception.GetTarget(slot);
                trace.Choose($"Сеть выбрала: {verb}{(myTarget != null ? " → " + myTarget.Label : "")}");
                trace.comparison = $"Мозг на правилах выбрал бы: {refVerb}{(refTarget != null ? " → " + refTarget.Label : "")}" +
                                   (refVerb == verb && refSlot == slot ? " (совпадает)" : " (отличается)");
                trace.conclusion = "Обоснование у нейросети неявное: оно в весах сети. Ниже — что она видела и с чем сравнить.";
            }

            if (creature.TryExecute(verb, slot) != ActionResult.Started)
            {
                AddReward(-invalidActionPenalty);
                creature.TryExecute(VerbType.Wait, PerceptionSystem.NoTarget);
            }
        }

        public override void Heuristic(in ActionBuffers actionsOut)
        {
            creature.Trace.Begin("Эвристика: модели нет, решают правила", creature.Clock);
            ScriptedPolicy.Choose(creature, out var verb, out var slot, creature.Trace);
            var d = actionsOut.DiscreteActions;
            d[0] = (int)verb;
            d[1] = slot;
        }

        void FixedUpdate()
        {
            if (creature == null || !creature.IsAlive) return;

            // Награда-гомеостаз: изменение благополучия за шаг.
            float w = creature.Needs.Welfare();
            AddReward(w - lastWelfare);
            lastWelfare = w;

            int day = Mathf.FloorToInt(creature.AgeDays);
            if (day > lastDay)
            {
                lastDay = day;
                AddReward(dayBonus);
                if (day >= maxDays) Finish(survived: true);
            }
        }

        void OnDied(Creature c)
        {
            AddReward(-deathPenalty);
            Finish(survived: false);
        }

        void Finish(bool survived)
        {
            var stats = Academy.Instance.StatsRecorder;
            stats.Add("Villager/DaysSurvived", creature.AgeDays);
            stats.Add("Villager/Survived", survived ? 1f : 0f);
            stats.Add("Villager/Welfare", creature.Needs.Welfare());
            stats.Add("Villager/PoisonEvents", creature.PoisonEvents);
            stats.Add("Villager/HazardHours", creature.HazardHours);
            EndEpisode();
        }
    }
}
