using System.Collections.Generic;
using Simulation.Creatures;
using Simulation.World;
using UnityEngine;

namespace Simulation.Actions
{
    /// <summary>
    /// Пул действий вида. Ищет ActionDefinition по паре «глагол + тип цели».
    /// Если под одну пару подходит несколько действий (например, «есть» из инвентаря:
    /// готовую еду, ягоды или дикие ягоды), выбирается первое выполнимое — порядок в списке
    /// задаёт предпочтение (конкретизация абстрактного действия).
    /// </summary>
    [CreateAssetMenu(menuName = "Simulation/Action Registry", fileName = "ActionRegistry")]
    public class ActionRegistry : ScriptableObject
    {
        public List<ActionDefinition> actions = new List<ActionDefinition>();

        public ActionDefinition Find(VerbType verb, WorldObjectType targetType)
        {
            foreach (var a in actions)
                if (a != null && a.verb == verb && a.targetType == targetType) return a;
            return null;
        }

        /// <summary>Первое выполнимое действие пары; если ни одно не выполнимо — первое подходящее.</summary>
        public ActionDefinition Find(VerbType verb, WorldObjectType targetType, Creature c, WorldObject target, bool targetObserved)
        {
            ActionDefinition first = null;
            foreach (var a in actions)
            {
                if (a == null || a.verb != verb || a.targetType != targetType) continue;
                if (first == null) first = a;
                if (a.CanExecute(c, target, targetObserved)) return a;
            }
            return first;
        }

        public bool HasVerb(VerbType verb)
        {
            foreach (var a in actions)
                if (a != null && a.verb == verb) return true;
            return false;
        }
    }
}
