using System;
using Simulation.Creatures;
using Simulation.World;
using UnityEngine;
using UnityEngine.AI;

namespace Simulation.Actions
{
    /// <summary>
    /// Нижний уровень иерархии: выполняет выбранное действие скриптом.
    /// Идёт к цели по NavMesh, занимает место (если нужно), выполняет действие
    /// фиксированное время или «до заполнения потребности», применяет эффекты.
    /// </summary>
    public class ActionExecutor : MonoBehaviour
    {
        enum Phase { Idle, Moving, Performing }

        [Tooltip("Если за это время (сек) не дошли до цели — действие прерывается")]
        public float maxMoveSeconds = 25f;
        [Tooltip("Спящий просыпается, если голод или жажда опустились ниже")]
        public float wakeUpThreshold = 0.12f;

        Phase phase = Phase.Idle;
        Creature creature;
        NavMeshAgent agent;
        WorldObject target;
        Vector3 destination;
        float timer;
        float gained;
        bool occupying;

        public ActionDefinition Current { get; private set; }
        public WorldObject CurrentTarget => target;
        public bool IsBusy => phase != Phase.Idle;
        public bool IsPerforming => phase == Phase.Performing;
        public bool IsSleeping => phase == Phase.Performing && Current != null && Current.sleeps;
        public bool LastSucceeded { get; private set; } = true;
        /// <summary>Почему последнее действие не удалось (по-русски) или чем закончилось.</summary>
        public string LastOutcome { get; private set; } = "";
        public WorldObject LastTarget { get; private set; }

        /// <summary>Действие завершено: (действие, успех).</summary>
        public event Action<ActionDefinition, bool> Finished;

        void Awake()
        {
            creature = GetComponent<Creature>();
            agent = GetComponent<NavMeshAgent>();
        }

        public void Begin(ActionDefinition def, WorldObject newTarget)
        {
            Current = def;
            target = newTarget;
            timer = 0f;
            gained = 0f;

            if (def.wander)
            {
                destination = creature.Environment.RandomPointNear(transform.position, def.wanderRadius);
                StartMoving();
            }
            else if (target != null)
            {
                destination = target.ApproachPoint(transform.position);
                StartMoving();
            }
            else
            {
                StartPerforming();
            }
        }

        public void Cancel()
        {
            StopAgent();
            ReleaseSlot();
            phase = Phase.Idle;
            Current = null;
            target = null;
        }

        void StartMoving()
        {
            phase = Phase.Moving;
            if (agent != null && agent.isOnNavMesh) agent.SetDestination(destination);
        }

        void StartPerforming()
        {
            StopAgent();
            // Дошли и видим цель вживую: состояние могло измениться, пока шли по памяти.
            if (target != null && !Current.CanExecute(creature, target)) { Finish(false, Current.WhyNot(creature, target)); return; }
            if (Current.occupiesSlot && target != null)
            {
                if (!target.TryOccupy()) { Finish(false, "все места заняты"); return; }
                occupying = true;
            }
            phase = Phase.Performing;
            timer = creature.Environment.clock.GameHoursToSeconds(Current.durationHours);
        }

        void StopAgent()
        {
            if (agent != null && agent.isOnNavMesh) agent.ResetPath();
        }

        void ReleaseSlot()
        {
            if (occupying && target != null) target.Release();
            occupying = false;
        }

        void FixedUpdate()
        {
            if (!creature.IsAlive) return;
            switch (phase)
            {
                case Phase.Moving: TickMoving(); break;
                case Phase.Performing: TickPerforming(); break;
            }
        }

        void TickMoving()
        {
            timer += Time.fixedDeltaTime;
            if (target != null && !target.isActiveAndEnabled) { Finish(false, "цель исчезла"); return; }
            if (timer > maxMoveSeconds) { Finish(false, "не смог дойти вовремя"); return; }

            var flat = destination - transform.position;
            flat.y = 0f;
            float reach = target != null ? Current.interactDistance : Mathf.Max(0.5f, agent != null ? agent.stoppingDistance + 0.2f : 0.5f);
            float dist = target != null ? target.SurfaceDistance(transform.position) : flat.magnitude;
            bool arrived = dist <= reach
                           || (agent != null && agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f && target == null);
            if (arrived) StartPerforming();
        }

        void TickPerforming()
        {
            timer -= Time.fixedDeltaTime;

            if (Current.fillUntilFull)
            {
                float hours = creature.Environment.clock.DayFractionPerStep * 24f;
                float before = creature.Needs.Get(Current.fillNeed);
                creature.Needs.Add(Current.fillNeed, Current.FillRate(creature) * hours);
                gained += creature.Needs.Get(Current.fillNeed) - before;

                bool full = creature.Needs.Get(Current.fillNeed) >= 0.98f;
                bool fireOut = Current.requiresBurning && target != null && !target.IsBurning;
                bool wakeUp = Current.sleeps && (creature.Needs.Get(NeedType.Hunger) < wakeUpThreshold
                                                 || creature.Needs.Get(NeedType.Thirst) < wakeUpThreshold
                                                 || creature.IsPoisoned && creature.Needs.Get(NeedType.Health) < 0.3f);
                if (full || fireOut || wakeUp || timer <= 0f)
                    Finish(gained > 0.01f, full ? "восполнил до конца" : fireOut ? "костёр погас" : wakeUp ? "прервал: голод, жажда или яд" : "время вышло");
                return;
            }

            if (timer > 0f) return;
            string why = Current.WhyNot(creature, target);
            bool ok = Current.ApplyEffects(creature, target);
            Finish(ok, ok ? "получилось" : why ?? "не получилось");
        }

        void Finish(bool success, string outcome)
        {
            var def = Current;
            LastTarget = target;
            LastOutcome = outcome ?? "";
            StopAgent();
            ReleaseSlot();
            phase = Phase.Idle;
            Current = null;
            target = null;
            LastSucceeded = success;
            Finished?.Invoke(def, success);
        }
    }
}
