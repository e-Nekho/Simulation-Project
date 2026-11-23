using Simulation.Actions;
using Simulation.Creatures;
using Simulation.Perception;
using UnityEngine;

namespace Simulation.Brains
{
    /// <summary>
    /// Мозг на скриптовой политике. Нужен для проверки мира без RL
    /// и как базовая линия: сколько живёт агент без обучения.
    /// </summary>
    [RequireComponent(typeof(Creature))]
    public class ScriptedBrain : MonoBehaviour, IBrain
    {
        public bool respawnOnDeath = true;

        Creature creature;

        void Awake()
        {
            creature = GetComponent<Creature>();
            creature.Init();
            creature.Died += OnDied;
        }

        void Start() => Respawn();

        public void RequestChoice()
        {
            creature.Trace.Begin("Правила (скриптовый мозг)", creature.Clock);
            ScriptedPolicy.Choose(creature, out var verb, out var slot, creature.Trace);
            if (creature.TryExecute(verb, slot) != ActionResult.Started)
                creature.TryExecute(VerbType.Wait, PerceptionSystem.NoTarget);
        }

        void OnDied(Creature c)
        {
            Debug.Log($"[ScriptedBrain] {name} прожил {c.AgeDays:F2} игровых дней");
            if (respawnOnDeath) Respawn();
        }

        void Respawn()
        {
            creature.Environment.ResetEnvironment();
            creature.ResetCreature(creature.Environment.SpawnPoint());
        }
    }
}
