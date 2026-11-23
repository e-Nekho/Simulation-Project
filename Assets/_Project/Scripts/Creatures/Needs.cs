using System;
using UnityEngine;

namespace Simulation.Creatures
{
    /// <summary>Потребности. Порядок важен: используется в наблюдениях (размер зарезервирован на 6).</summary>
    public enum NeedType
    {
        Hunger = 0,   // сытость
        Thirst = 1,   // напоённость (отдельно от голода)
        Energy = 2,   // бодрость (сон)
        Health = 3,   // здоровье
        Warmth = 4,   // тепло (меняется от среды: ночь, дождь, костёр, укрытие)
        Social = 5,   // общение
    }

    [Serializable]
    public class NeedSettings
    {
        public NeedType type;
        public bool enabled = true;
        [Tooltip("На сколько падает за игровой день (1 = с полного до нуля за сутки)")]
        public float decayPerDay = 1f;
        [Tooltip("Вес в функции благополучия (награде)")]
        public float weight = 1f;
        [Range(0f, 1f)] public float startValue = 0.8f;

        public NeedSettings(NeedType type, bool enabled, float decayPerDay, float weight)
        {
            this.type = type;
            this.enabled = enabled;
            this.decayPerDay = decayPerDay;
            this.weight = weight;
        }
    }

    /// <summary>
    /// Потребности существа: значение 1 = полностью удовлетворена, 0 = критично.
    /// Здоровье падает от голода, жажды, холода и истощения на нуле, а также от внешнего урона
    /// (яд, опасная зона). Медленно восстанавливается, когда всё в норме.
    /// Во сне голод и жажда тратятся медленнее (как в SCP:FM, ×0.3), бодрость не падает.
    /// </summary>
    public class Needs : MonoBehaviour
    {
        public const int Count = 6;

        public NeedSettings[] settings =
        {
            new NeedSettings(NeedType.Hunger, true, 1.0f, 1.0f),
            new NeedSettings(NeedType.Thirst, true, 1.5f, 1.2f),
            new NeedSettings(NeedType.Energy, true, 1.0f, 0.8f),
            new NeedSettings(NeedType.Health, true, 0f, 1.5f),
            new NeedSettings(NeedType.Warmth, true, 0f, 0.8f), // скорость задаёт среда
            new NeedSettings(NeedType.Social, false, 0.3f, 0.4f),
        };

        [Tooltip("Потеря здоровья в день, пока голод или жажда на нуле")]
        public float starvationDamagePerDay = 3f;
        [Tooltip("Потеря здоровья в день, пока тепло на нуле (переохлаждение)")]
        public float coldDamagePerDay = 1.5f;
        [Tooltip("Потеря здоровья в день, пока бодрость на нуле (истощение)")]
        public float exhaustionDamagePerDay = 0.5f;
        [Tooltip("Восстановление здоровья в день, когда все потребности выше 0.5")]
        public float healthRegenPerDay = 0.5f;
        [Tooltip("Множитель расхода голода и жажды во сне")]
        public float sleepDecayMultiplier = 0.3f;

        readonly float[] values = new float[Count];

        public float Get(NeedType t) => values[(int)t];
        public float Get(int i) => values[i];
        public bool IsEnabled(NeedType t) => Settings(t).enabled;
        public float Weight(NeedType t) => Settings(t).weight;
        public bool IsDead => values[(int)NeedType.Health] <= 0f;

        NeedSettings Settings(NeedType t)
        {
            foreach (var s in settings) if (s.type == t) return s;
            return null;
        }

        void Awake() => ResetNeeds();

        public void ResetNeeds()
        {
            for (int i = 0; i < Count; i++) values[i] = 1f;
            foreach (var s in settings)
            {
                if (!s.enabled) continue;
                values[(int)s.type] = s.type == NeedType.Health
                    ? 1f
                    : Mathf.Clamp01(s.startValue + UnityEngine.Random.Range(-0.3f, 0.15f));
            }
        }

        public void Add(NeedType t, float delta)
        {
            if (!IsEnabled(t)) return;
            values[(int)t] = Mathf.Clamp01(values[(int)t] + delta);
        }

        /// <summary>
        /// Шаг симуляции. dayFraction — доля игровых суток за шаг.
        /// externalDamagePerDay — урон здоровью от яда и опасных зон, он же блокирует восстановление.
        /// </summary>
        public void Tick(float dayFraction, bool sleeping = false, float externalDamagePerDay = 0f)
        {
            bool comfortable = externalDamagePerDay <= 0f;
            float damage = externalDamagePerDay;
            foreach (var s in settings)
            {
                if (!s.enabled || s.type == NeedType.Health) continue;
                int i = (int)s.type;
                float decay = s.decayPerDay;
                if (sleeping)
                {
                    if (s.type == NeedType.Energy) decay = 0f;
                    else decay *= sleepDecayMultiplier;
                }
                values[i] = Mathf.Clamp01(values[i] - decay * dayFraction);

                if (values[i] <= 0f)
                {
                    if (s.type == NeedType.Hunger || s.type == NeedType.Thirst) damage += starvationDamagePerDay;
                    else if (s.type == NeedType.Warmth) damage += coldDamagePerDay;
                    else if (s.type == NeedType.Energy) damage += exhaustionDamagePerDay;
                }
                if (values[i] < 0.5f) comfortable = false;
            }

            int h = (int)NeedType.Health;
            if (damage > 0f) values[h] = Mathf.Clamp01(values[h] - damage * dayFraction);
            else if (comfortable) values[h] = Mathf.Clamp01(values[h] + healthRegenPerDay * dayFraction);
        }

        /// <summary>Благополучие W = -Σ w_i (1 - n_i)^2. Награда = изменение W.</summary>
        public float Welfare()
        {
            float w = 0f;
            foreach (var s in settings)
            {
                if (!s.enabled) continue;
                float deficit = 1f - values[(int)s.type];
                w -= s.weight * deficit * deficit;
            }
            return w;
        }
    }
}
