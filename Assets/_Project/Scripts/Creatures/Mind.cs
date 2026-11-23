using System.Collections.Generic;

namespace Simulation.Creatures
{
    /// <summary>
    /// «Мысли» существа для показа человеку: почему выбрано действие.
    /// Заполняется мозгом при каждом решении. На симуляцию не влияет.
    /// </summary>
    public class DecisionTrace
    {
        public struct Option
        {
            public string text;
            public bool chosen;
            public bool rejected;
        }

        public string brain = "-";
        public string time = "";
        public readonly List<string> motives = new List<string>();
        public readonly List<Option> options = new List<Option>();
        public string conclusion = "-";
        public string comparison = "";

        public void Begin(string brainName, string clock)
        {
            brain = brainName;
            time = clock;
            motives.Clear();
            options.Clear();
            conclusion = "-";
            comparison = "";
        }

        public void Motive(string text) => motives.Add(text);
        public void Consider(string text) => options.Add(new Option { text = text });
        public void Reject(string text) => options.Add(new Option { text = text, rejected = true });
        public void Choose(string text) => options.Add(new Option { text = text, chosen = true });
    }

    /// <summary>Журнал событий существа: короткие записи с игровым временем.</summary>
    public class Journal
    {
        public const int Capacity = 40;
        readonly List<string> entries = new List<string>(Capacity);

        public IReadOnlyList<string> Entries => entries;

        public void Add(string time, string text)
        {
            if (entries.Count >= Capacity) entries.RemoveAt(0);
            entries.Add($"{time}  {text}");
        }

        public void Clear() => entries.Clear();
    }

    /// <summary>
    /// Пережитый опыт, из которого существо делает выводы (например, что строить).
    /// Это не знание мира, а память о неудобствах: мёрз, мок, колодец был пуст.
    /// </summary>
    public class Experience
    {
        public float coldHours;          // часы, когда тепло было ниже 0.3
        public float rainOutsideHours;   // часы под дождём без крыши
        public int groundSleeps;         // ночёвки на земле
        public int shelterFull;          // в укрытии не было места
        public int fireFoundOut;         // пришёл к костру — а он погас
        public int wellEmpty;            // пришёл к колодцу — а он пуст
        public int riverTrips;           // ходил пить к реке
        public float lowEnergyHours;     // часы с бодростью ниже 0.3

        public void Clear()
        {
            coldHours = rainOutsideHours = lowEnergyHours = 0f;
            groundSleeps = shelterFull = fireFoundOut = wellEmpty = riverTrips = 0;
        }
    }
}
