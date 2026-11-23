// Скопировано из SCP:FM (Assets/Scripts/Simulation/AI) для курсовой. Развитие оригинала идёт в SCP:FM.
using System;

namespace Simulation.AI
{
    /// <summary>
    /// Scores actions from an agent's normalized inputs and picks one.
    /// Scoring: product of consideration scores with the usual compensation for the number of
    /// considerations (so an action with many factors isn't punished just for having them),
    /// then multiplied by the action weight. Any consideration at 0 vetoes the action.
    /// </summary>
    public static class UtilityReasoner
    {
        public static float Score(UtilityAction action, ReadOnlySpan<float> inputs)
        {
            Consideration[] considerations = action.Considerations;
            int count = considerations.Length;
            if (count == 0)
                return action.Weight;

            float modification = 1f - 1f / count;
            float score = 1f;
            for (int i = 0; i < count; i++)
            {
                Consideration consideration = considerations[i];
                float input = (uint)consideration.Input < (uint)inputs.Length ? inputs[consideration.Input] : 0f;
                float value = consideration.Curve.Evaluate(input);
                float makeUp = (1f - value) * modification;
                value += makeUp * value;
                score *= value;
                if (score <= 0f)
                    return 0f;
            }

            return score * action.Weight;
        }

        /// <summary>
        /// Highest score wins. The current action gets a bonus (<paramref name="inertia"/>, e.g. 0.2 = +20%)
        /// so agents don't flip between two near-equal options every decision.
        /// Returns −1 if every action scores 0.
        /// </summary>
        public static int SelectBest(UtilityActionSet set, ReadOnlySpan<float> inputs, int currentAction, float inertia, out float bestScore)
        {
            int best = -1;
            bestScore = 0f;
            for (int i = 0; i < set.Count; i++)
            {
                float score = Score(set[i], inputs);
                if (i == currentAction)
                    score *= 1f + inertia;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>
        /// Like <see cref="SelectBest"/>, but picks randomly (weighted by score) among actions scoring
        /// at least <paramref name="bandFraction"/> of the best. Adds human-like variety while staying
        /// sensible and deterministic for a given random state.
        /// </summary>
        public static int SelectWeighted(UtilityActionSet set, ReadOnlySpan<float> inputs, int currentAction, float inertia,
            float bandFraction, System.Random random, Span<float> scratchScores, out float chosenScore)
        {
            if (scratchScores.Length < set.Count)
                throw new ArgumentException("Scratch buffer is smaller than the action set.", nameof(scratchScores));

            float bestScore = 0f;
            for (int i = 0; i < set.Count; i++)
            {
                float score = Score(set[i], inputs);
                if (i == currentAction)
                    score *= 1f + inertia;
                scratchScores[i] = score;
                if (score > bestScore)
                    bestScore = score;
            }

            chosenScore = 0f;
            if (bestScore <= 0f)
                return -1;

            float threshold = bestScore * bandFraction;
            float total = 0f;
            for (int i = 0; i < set.Count; i++)
                if (scratchScores[i] >= threshold)
                    total += scratchScores[i];

            float pick = (float)random.NextDouble() * total;
            int last = -1;
            for (int i = 0; i < set.Count; i++)
            {
                float score = scratchScores[i];
                if (score < threshold)
                    continue;
                last = i;
                pick -= score;
                if (pick < 0f)
                {
                    chosenScore = score;
                    return i;
                }
            }

            chosenScore = scratchScores[last];
            return last;
        }
    }
}
