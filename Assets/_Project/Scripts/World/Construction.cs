using UnityEngine;

namespace Simulation.World
{
    /// <summary>
    /// Стройплощадка улучшения жилища (умный объект типа BuildSite).
    /// Существо само решает, какое улучшение строить, и носит сюда дрова: каждое действие «строить»
    /// добавляет одну единицу. Некоторые улучшения требуют готового другого (пристройка — после стен).
    /// Эффект улучшения читают среда и объекты через SimEnvironment.IsBuilt — сама площадка ничего не меняет.
    /// </summary>
    [RequireComponent(typeof(WorldObject))]
    public class Construction : MonoBehaviour
    {
        public UpgradeKind kind = UpgradeKind.Walls;
        [Tooltip("Сколько дров нужно принести")]
        public int woodRequired = 3;
        [Tooltip("Что должно быть построено раньше")]
        public Construction prerequisite;
        [Tooltip("Объекты, которые появляются после постройки (например, бочка)")]
        public GameObject[] enableWhenBuilt = new GameObject[0];

        public float Progress { get; private set; }
        public bool Built => Progress >= woodRequired;
        public bool Unlocked => prerequisite == null || prerequisite.Built;
        public bool CanBuild => !Built && Unlocked;
        public float Normalized => woodRequired > 0 ? Mathf.Clamp01(Progress / woodRequired) : 1f;
        public int WoodLeft => Mathf.Max(0, Mathf.CeilToInt(woodRequired - Progress));

        public void ResetBuild()
        {
            Progress = 0f;
            Apply();
        }

        /// <summary>Добавить вклад. true — если именно этим вкладом стройка завершена.</summary>
        public bool AddProgress(float amount)
        {
            if (!CanBuild) return false;
            Progress = Mathf.Min(woodRequired, Progress + amount);
            if (Built) { Apply(); return true; }
            return false;
        }

        void Apply()
        {
            foreach (var go in enableWhenBuilt)
                if (go != null && go.activeSelf != Built) go.SetActive(Built);
        }
    }
}
