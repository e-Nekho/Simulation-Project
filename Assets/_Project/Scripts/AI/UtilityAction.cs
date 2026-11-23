// Скопировано из SCP:FM (Assets/Scripts/Simulation/AI) для курсовой. Развитие оригинала идёт в SCP:FM.
using System;
using System.Collections.Generic;

namespace Simulation.AI
{
    /// <summary>One factor of an action's score: which input to read and how to map it.</summary>
    [Serializable]
    public struct Consideration
    {
        /// <summary>Index into the agent's input buffer (see the game's input id table).</summary>
        public int Input;
        public ResponseCurve Curve;

        public Consideration(int input, ResponseCurve curve)
        {
            Input = input;
            Curve = curve;
        }
    }

    /// <summary>Something an agent can choose to do, scored by multiplying its considerations.</summary>
    public sealed class UtilityAction
    {
        public UtilityAction(int id, string name, float weight, Consideration[] considerations)
        {
            Id = id;
            Name = name;
            Weight = weight;
            Considerations = considerations ?? Array.Empty<Consideration>();
        }

        /// <summary>Index inside its <see cref="UtilityActionSet"/>.</summary>
        public int Id { get; }
        public string Name { get; }

        /// <summary>
        /// Priority multiplier applied after the considerations. Use it to rank categories
        /// (e.g. emergencies 3, needs 2, work 1, idle 0.5) instead of tuning every curve.
        /// </summary>
        public float Weight { get; }

        public Consideration[] Considerations { get; }
    }

    /// <summary>The menu of actions available to one kind of agent (staff, D-class, guard, SCP ...).</summary>
    public sealed class UtilityActionSet
    {
        private readonly List<UtilityAction> _actions = new List<UtilityAction>();

        public UtilityActionSet(string name) => Name = name;

        public string Name { get; }
        public IReadOnlyList<UtilityAction> Actions => _actions;
        public int Count => _actions.Count;
        public UtilityAction this[int id] => _actions[id];

        /// <summary>Adds an action and returns its id.</summary>
        public int Add(string name, float weight, params Consideration[] considerations)
        {
            int id = _actions.Count;
            _actions.Add(new UtilityAction(id, name, weight, considerations));
            return id;
        }
    }

    /// <summary>World singleton: all action sets, referenced from agents by index.</summary>
    public sealed class UtilityActionLibrary
    {
        private readonly List<UtilityActionSet> _sets = new List<UtilityActionSet>();

        public int Register(UtilityActionSet set)
        {
            _sets.Add(set ?? throw new ArgumentNullException(nameof(set)));
            return _sets.Count - 1;
        }

        public UtilityActionSet this[int id] => _sets[id];
        public int Count => _sets.Count;
    }
}
