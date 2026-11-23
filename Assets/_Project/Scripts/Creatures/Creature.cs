using System;
using Simulation.Actions;
using Simulation.Brains;
using Simulation.Perception;
using Simulation.World;
using UnityEngine;
using UnityEngine.AI;

namespace Simulation.Creatures
{
    public enum ActionResult { Started, InvalidVerb, InvalidTarget, Dead }

    /// <summary>
    /// Существо (пока — человек). Общая основа для людей и животных:
    /// потребности, инвентарь, восприятие, исполнитель действий и подключаемый мозг (IBrain).
    /// Дополнительно хранит журнал, опыт и «мысли» последнего решения — для показа комиссии.
    /// </summary>
    [RequireComponent(typeof(Needs), typeof(Inventory), typeof(NavMeshAgent))]
    [RequireComponent(typeof(PerceptionSystem), typeof(ActionExecutor))]
    public class Creature : MonoBehaviour
    {
        [Tooltip("Пул действий, доступных этому виду")]
        public ActionRegistry actions;

        [Tooltip("Имя для интерфейса")]
        public string displayName = "Житель";

        [Tooltip("Урон здоровью в день, пока действует яд")]
        public float poisonDamagePerDay = 1.5f;
        [Tooltip("Дополнительный расход жажды в день при отравлении")]
        public float poisonThirstPerDay = 0.75f;

        public Needs Needs { get; private set; }
        public Inventory Inventory { get; private set; }
        public PerceptionSystem Perception { get; private set; }
        public ActionExecutor Executor { get; private set; }
        public NavMeshAgent NavAgent { get; private set; }
        public SimEnvironment Environment { get; private set; }
        public IBrain Brain { get; private set; }

        public bool IsAlive { get; private set; }
        public float BornAtDays { get; private set; }

        /// <summary>Сколько игровых часов ещё действует яд.</summary>
        public float PoisonHours { get; private set; }
        public bool IsPoisoned => PoisonHours > 0f;
        public bool IsSleeping => Executor != null && Executor.IsSleeping;
        public bool InHazard { get; private set; }
        public bool IsSheltered { get; private set; }
        public bool NearFire { get; private set; }
        public bool IsMoving { get; private set; }

        /// <summary>Сколько раз существо отравилось с начала жизни (для статистики).</summary>
        public int PoisonEvents { get; private set; }
        /// <summary>Сколько игровых часов существо провело в терновнике.</summary>
        public float HazardHours { get; private set; }

        /// <summary>Последнее выбранное действие (для UI и логов).</summary>
        public string LastDecision { get; private set; } = "-";

        public DecisionTrace Trace { get; } = new DecisionTrace();
        public Journal Journal { get; } = new Journal();
        public Experience Experience { get; } = new Experience();

        public event Action<Creature> Died;

        bool awaitingDecision;
        bool initialized;
        float baseSpeed;
        bool wasInHazard;
        bool wasRaining;

        void Awake() => Init();

        /// <summary>Идемпотентная инициализация: её может вызвать мозг раньше Awake существа.</summary>
        public void Init()
        {
            if (initialized) return;
            initialized = true;
            Needs = GetComponent<Needs>();
            Inventory = GetComponent<Inventory>();
            Perception = GetComponent<PerceptionSystem>();
            Executor = GetComponent<ActionExecutor>();
            NavAgent = GetComponent<NavMeshAgent>();
            Environment = GetComponentInParent<SimEnvironment>();
            Brain = GetComponent<IBrain>();
            baseSpeed = NavAgent.speed;
            Executor.Finished += OnActionFinished;
            if (Environment != null) Environment.EnsureReady();
        }

        public string Clock => Environment != null && Environment.clock != null
            ? $"д{Environment.clock.Day + 1} {Ru.Clock(Environment.clock.TimeOfDay)}" : "";

        /// <summary>Записать событие в журнал.</summary>
        public void Remember(string text) => Journal.Add(Clock, text);

        /// <summary>Возродить существо в точке (вызывается мозгом/средой в начале эпизода).</summary>
        public void ResetCreature(Vector3 position)
        {
            Executor.Cancel();
            NavAgent.enabled = false;
            transform.position = position;
            NavAgent.enabled = true;
            if (NavAgent.isOnNavMesh) NavAgent.Warp(position);
            NavAgent.speed = baseSpeed;
            Needs.ResetNeeds();
            Inventory.Clear();
            Perception.ClearMemory();
            Experience.Clear();
            Journal.Clear();
            awaitingDecision = false;
            PoisonHours = 0f;
            PoisonEvents = 0;
            HazardHours = 0f;
            wasInHazard = false;
            IsAlive = true;
            BornAtDays = Environment != null && Environment.clock != null ? Environment.clock.ElapsedDays : 0f;
            LastDecision = "-";
            Remember("Появился в центре поляны. Ничего, кроме видимого вокруг, не знает.");
        }

        public void Poison(float hours, string reason)
        {
            PoisonHours = Mathf.Max(PoisonHours, hours);
            PoisonEvents++;
            Remember($"Отравился: {reason}. Плохо ещё {hours:0} ч.");
        }

        public float AgeDays => Environment != null && Environment.clock != null ? Environment.clock.ElapsedDays - BornAtDays : 0f;

        void FixedUpdate()
        {
            if (!IsAlive || Environment == null) return;

            float dayStep = Environment.clock.DayFractionPerStep;
            float hours = dayStep * 24f;
            var pos = transform.position;
            InHazard = Environment.IsInHazard(pos);
            IsSheltered = Environment.IsSheltered(pos);
            NearFire = Environment.IsNearFire(pos);
            IsMoving = NavAgent.enabled && NavAgent.velocity.sqrMagnitude > 0.2f;

            // Терновник замедляет и ранит, пока сквозь него идёшь.
            NavAgent.speed = InHazard ? baseSpeed * Environment.thornsSpeedMultiplier : baseSpeed;
            if (InHazard && !wasInHazard) Remember("Зашёл в терновник: колется и идти тяжело.");
            wasInHazard = InHazard;

            float damage = Environment.HazardDamagePerDay(pos, IsMoving);
            if (InHazard) HazardHours += hours;
            if (IsPoisoned)
            {
                damage += poisonDamagePerDay;
                Needs.Add(NeedType.Thirst, -poisonThirstPerDay * dayStep);
                PoisonHours = Mathf.Max(0f, PoisonHours - hours);
                if (PoisonHours <= 0f) Remember("Яд отпустил.");
            }
            Needs.Add(NeedType.Warmth, Environment.WarmthRatePerDay(pos) * dayStep);
            Needs.Tick(dayStep, IsSleeping, damage);

            // Опыт неудобств — из него потом рождаются решения «что построить».
            if (Needs.Get(NeedType.Warmth) < 0.3f) Experience.coldHours += hours;
            if (Needs.Get(NeedType.Energy) < 0.3f) Experience.lowEnergyHours += hours;
            if (Environment.IsRaining && !IsSheltered) Experience.rainOutsideHours += hours;
            if (Environment.IsRaining && !wasRaining) Remember(IsSheltered ? "Начался дождь, а я под крышей." : "Начался дождь, я под открытым небом.");
            wasRaining = Environment.IsRaining;

            if (Needs.IsDead)
            {
                IsAlive = false;
                Executor.Cancel();
                LastDecision = "умер";
                Remember($"Умер. {CauseOfDeath()}");
                Died?.Invoke(this);
                return;
            }

            if (!Executor.IsBusy && !awaitingDecision && Brain != null)
            {
                awaitingDecision = true;
                Perception.Refresh(Environment);
                Brain.RequestChoice();
            }
        }

        string CauseOfDeath()
        {
            if (Needs.Get(NeedType.Thirst) <= 0f) return "Причина: жажда.";
            if (Needs.Get(NeedType.Hunger) <= 0f) return "Причина: голод.";
            if (Needs.IsEnabled(NeedType.Warmth) && Needs.Get(NeedType.Warmth) <= 0f) return "Причина: переохлаждение.";
            if (IsPoisoned) return "Причина: отравление.";
            if (InHazard) return "Причина: раны от терновника.";
            return "Причина: истощение.";
        }

        void OnActionFinished(ActionDefinition def, bool success)
        {
            if (def == null) return;
            var target = Executor.LastTarget;
            var t = def.targetType;
            if (!success)
            {
                if (Executor.LastOutcome == "все места заняты") Experience.shelterFull++;
                if (t == WorldObjectType.Campfire && Executor.LastOutcome == "костёр погас") Experience.fireFoundOut++;
                if (t == WorldObjectType.Well && target != null && !target.HasResource) Experience.wellEmpty++;
                if (def.verb != VerbType.Wait && def.verb != VerbType.Explore)
                    Remember($"Не вышло «{def.DisplayName}»{(target != null ? $" ({target.Label})" : "")}: {Executor.LastOutcome}.");
                return;
            }
            if (t == WorldObjectType.WaterSource && def.verb == VerbType.Drink) Experience.riverTrips++;
            if (def.verb == VerbType.Sleep && t == WorldObjectType.None) Experience.groundSleeps++;
        }

        /// <summary>
        /// Точка входа для любого мозга: «глагол + слот цели».
        /// slot = PerceptionSystem.NoTarget означает действие без цели.
        /// </summary>
        public ActionResult TryExecute(VerbType verb, int slot)
        {
            awaitingDecision = false;
            if (!IsAlive) return ActionResult.Dead;

            var target = slot == PerceptionSystem.NoTarget ? null : Perception.GetTarget(slot);
            var targetType = target != null ? target.type : WorldObjectType.None;
            if (slot != PerceptionSystem.NoTarget && target == null) return ActionResult.InvalidTarget;

            bool observed = slot == PerceptionSystem.NoTarget || Perception.IsVisible(slot);
            var def = actions != null ? actions.Find(verb, targetType, this, target, observed) : null;
            if (def == null) return ActionResult.InvalidVerb;
            if (!def.CanExecute(this, target, observed)) return ActionResult.InvalidTarget;

            LastDecision = target != null
                ? $"{def.DisplayName}: {target.Label}{(observed ? "" : " (иду по памяти)")}"
                : def.DisplayName;
            if (verb != VerbType.Wait || target != null) Remember($"Решил: {LastDecision}.");
            Executor.Begin(def, target);
            return ActionResult.Started;
        }

        /// <summary>Проверка без выполнения: подходит ли пара «глагол + слот» (для маски действий).</summary>
        public bool CanExecute(VerbType verb, int slot)
        {
            var target = slot == PerceptionSystem.NoTarget ? null : Perception.GetTarget(slot);
            if (slot != PerceptionSystem.NoTarget && target == null) return false;
            bool observed = slot == PerceptionSystem.NoTarget || Perception.IsVisible(slot);
            var def = actions != null ? actions.Find(verb, target != null ? target.type : WorldObjectType.None, this, target, observed) : null;
            return def != null && def.CanExecute(this, target, observed);
        }
    }
}
