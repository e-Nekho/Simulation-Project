namespace Simulation.Brains
{
    /// <summary>
    /// Решающий модуль существа. Creature вызывает RequestChoice(), когда свободен;
    /// мозг (сразу или позже) отвечает вызовом Creature.TryExecute(verb, slot).
    /// Реализации: ScriptedBrain (базовая линия), VillagerAgent (ML-Agents),
    /// в курсовой 2 — Utility AI / GOAP / собственная сеть.
    /// </summary>
    public interface IBrain
    {
        void RequestChoice();
    }
}
