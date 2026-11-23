using UnityEngine;

namespace Simulation.Core
{
    /// <summary>
    /// Игровые часы одной копии среды: время суток (0..1) и номер дня.
    /// Тикают в FixedUpdate, синхронно с шагами ML-Agents.
    /// </summary>
    public class SimClock : MonoBehaviour
    {
        [Tooltip("Сколько реальных секунд длится один игровой день")]
        public float secondsPerDay = 180f;

        [Range(0f, 1f)]
        [Tooltip("Время суток в начале эпизода (0 = полночь, 0.5 = полдень)")]
        public float startTimeOfDay = 0.3f;

        public float TimeOfDay { get; private set; }
        public int Day { get; private set; }

        /// <summary>Сколько игровых суток прошло с начала эпизода.</summary>
        public float ElapsedDays => Day + TimeOfDay - startTimeOfDay;

        public bool IsNight => TimeOfDay < 0.25f || TimeOfDay > 0.8f;

        /// <summary>Доля суток, прошедшая за один физический шаг.</summary>
        public float DayFractionPerStep => Time.fixedDeltaTime / Mathf.Max(1f, secondsPerDay);

        public float GameHoursToSeconds(float hours) => hours / 24f * secondsPerDay;

        void Awake() => ResetClock();

        public void ResetClock()
        {
            Day = 0;
            TimeOfDay = startTimeOfDay;
        }

        void FixedUpdate()
        {
            TimeOfDay += DayFractionPerStep;
            while (TimeOfDay >= 1f)
            {
                TimeOfDay -= 1f;
                Day++;
            }
        }
    }
}
