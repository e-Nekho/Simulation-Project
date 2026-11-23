using System;
using System.Collections.Generic;
using Simulation.Actions;
using Simulation.Creatures;
using Simulation.Perception;
using Simulation.World;

namespace Simulation.Brains
{
    /// <summary>
    /// Ручная политика для базовой линии и Heuristic() у ML-агента.
    /// Закрывает самую острую потребность, но учитывает ситуацию: обходит терновник ночью,
    /// не ест непроверенные дикие ягоды без нужды, поддерживает костёр, запасает еду и дрова,
    /// ищет укрытие ночью и решает, какое улучшение жилища построить, исходя из пережитого опыта.
    /// Каждый шаг рассуждения записывается в DecisionTrace человеческим языком.
    /// </summary>
    public static class ScriptedPolicy
    {
        const float Comfort = 0.6f;
        const float DayHazardPenalty = 12f;   // «лишние метры» за проход по терновнику днём
        const float NightHazardPenalty = 1000f;

        struct Choice
        {
            public VerbType verb;
            public int slot;
            public float cost;
            public string label;
            public static Choice None => new Choice { slot = -1, cost = float.MaxValue };
            public bool Valid => slot >= 0;
        }

        static readonly string[] NeedNames = { "сытость", "вода", "бодрость", "здоровье", "тепло", "общение" };

        public static void Choose(Creature c, out VerbType verb, out int slot, DecisionTrace trace = null)
        {
            var n = c.Needs;
            bool night = c.Environment.clock.IsNight;
            DescribeMotives(c, trace);

            var urgent = new List<(NeedType need, float value)>(4);
            if (n.Get(NeedType.Thirst) < Comfort) urgent.Add((NeedType.Thirst, n.Get(NeedType.Thirst)));
            if (n.Get(NeedType.Hunger) < Comfort) urgent.Add((NeedType.Hunger, n.Get(NeedType.Hunger)));
            if (n.IsEnabled(NeedType.Warmth) && n.Get(NeedType.Warmth) < (night ? 0.6f : 0.4f)) urgent.Add((NeedType.Warmth, n.Get(NeedType.Warmth)));
            if (n.IsEnabled(NeedType.Energy) && n.Get(NeedType.Energy) < (night ? 0.6f : 0.25f)) urgent.Add((NeedType.Energy, n.Get(NeedType.Energy)));
            urgent.Sort((a, b) => a.value.CompareTo(b.value));

            foreach (var u in urgent)
            {
                var ch = Satisfy(c, u.need, u.value, trace);
                if (ch.Valid) { Done(trace, ch, out verb, out slot); return; }
                trace?.Reject($"Закрыть «{NeedNames[(int)u.need]}» сейчас нечем — подумаю о другом.");
            }
            if (urgent.Count == 0) trace?.Motive(trace.motives.Count == 0 ? "Срочных нужд нет — можно заняться хозяйством." : "Пока терпимо: бросать всё ради этого рано — займусь хозяйством.");

            var other = MaintainFire(c, night, trace);
            if (!other.Valid) other = BuildHome(c, night, trace);
            if (!other.Valid) other = StockFood(c, night, trace);
            if (!other.Valid)
            {
                other = Best(c, VerbType.Inspect, WorldObjectType.WildBush, trace, p => p.visible && !c.Perception.IsToxicityKnown(p.obj));
                if (other.Valid) Why(trace, "Рядом дикий куст, про который я не знаю, съедобен ли он. Осмотрю заранее, пока не голоден.");
            }
            if (other.Valid) { Done(trace, other, out verb, out slot); return; }

            bool knowsAll = Knows(c, WorldObjectType.WaterSource) && Knows(c, WorldObjectType.Tree) && Knows(c, WorldObjectType.WildBush);
            if (!knowsAll && !night)
            {
                Why(trace, "Ещё не знаю, где река, лес или дикие кусты. Пока светло и нужды не горят — разведаю окрестности.");
                Done(trace, Self(VerbType.Explore, "разведка"), out verb, out slot);
                return;
            }
            var rest = Best(c, VerbType.Wait, WorldObjectType.Shelter, trace);
            if (night && rest.Valid && !c.IsSheltered)
            {
                Why(trace, "Ночь. Делать нечего, а под крышей теплее — пережду в укрытии.");
                Done(trace, rest, out verb, out slot);
                return;
            }

            Why(trace, "Все нужды в порядке, дел нет — отдыхаю.");
            Done(trace, Self(VerbType.Wait, "отдых"), out verb, out slot);
        }

        /// <summary>Мотивы для журнала: какие потребности тянут и насколько сильно.</summary>
        public static void DescribeMotives(Creature c, DecisionTrace trace)
        {
            if (trace == null) return;
            var n = c.Needs;
            for (int i = 0; i < Needs.Count; i++)
            {
                var t = (NeedType)i;
                if (!n.IsEnabled(t)) continue;
                float v = n.Get(t);
                if (v >= 0.6f) continue;
                string level = v < 0.2f ? "критично" : v < 0.4f ? "сильно" : "заметно";
                trace.Motive($"{Cap(NeedNames[i])} {v:0.00} — {level} не хватает");
            }
            if (c.IsPoisoned) trace.Motive($"Отравлен, ещё {c.PoisonHours:0.0} ч — жажда растёт быстрее");
            if (c.Environment.clock.IsNight) trace.Motive("Ночь: холодно, в терновнике опаснее");
            if (c.Environment.IsRaining) trace.Motive(c.IsSheltered ? "Дождь, но я под крышей" : "Идёт дождь — мокну и мёрзну");
            if (c.InHazard) trace.Motive("Стою в терновнике — надо выбираться");
        }

        static Choice Satisfy(Creature c, NeedType need, float value, DecisionTrace trace)
        {
            var inv = c.Inventory;
            string what = NeedNames[(int)need];
            trace?.Consider($"Главное сейчас — {what} ({value:0.00}). Варианты:");
            switch (need)
            {
                case NeedType.Thirst:
                {
                    var well = Best(c, VerbType.Drink, WorldObjectType.Well, trace);
                    var river = Best(c, VerbType.Drink, WorldObjectType.WaterSource, trace);
                    var ch = Cheaper(well, river);
                    if (ch.Valid)
                        Why(trace, well.Valid && river.Valid
                            ? $"Пить хочется. «{well.label}» ({well.cost:0} м) против реки ({river.cost:0} м) — выбираю то, что ближе: {ch.label}."
                            : $"Пить хочется. Знаю только один источник воды — {ch.label}.");
                    return ch;
                }

                case NeedType.Hunger:
                {
                    bool desperate = value < 0.15f;
                    if (inv.Has(ItemType.CookedFood) || inv.Has(ItemType.Berries))
                    {
                        Why(trace, $"Голоден, а в сумке есть {(inv.Has(ItemType.CookedFood) ? "печёные ягоды" : "ягоды")} — ем свои запасы, никуда не идя.");
                        return Self(VerbType.Eat, "еда из сумки");
                    }
                    if (inv.Has(ItemType.WildBerries))
                    {
                        var cook = Best(c, VerbType.Cook, WorldObjectType.Campfire, trace);
                        if (cook.Valid) { Why(trace, "Есть дикие ягоды, но сырыми они могут отравить. Костёр горит — сначала испеку."); return cook; }
                        if (desperate) { Why(trace, "Голод критический, костра нет — рискну съесть дикие ягоды сырыми."); return Self(VerbType.Eat, "сырые дикие ягоды"); }
                        trace?.Reject("Сырые дикие ягоды — 40% шанс отравиться, пока не настолько голоден.");
                    }
                    var bush = Best(c, VerbType.Eat, WorldObjectType.BerryBush, trace);
                    var wild = Best(c, VerbType.Eat, WorldObjectType.WildBush, trace,
                        p => c.Perception.IsKnownSafe(p.obj) || desperate && !c.Perception.IsKnownToxic(p.obj));
                    var eat = Cheaper(bush, wild);
                    if (eat.Valid)
                    {
                        Why(trace, eat.slot == wild.slot && wild.Valid && !c.Perception.IsKnownSafe(c.Perception.GetTarget(wild.slot))
                            ? $"Голод критический — ем с непроверенного куста «{eat.label}», другого выхода нет."
                            : $"Голоден. Ближайшая безопасная еда — «{eat.label}».");
                        return eat;
                    }
                    var inspect = Best(c, VerbType.Inspect, WorldObjectType.WildBush, trace, p => !c.Perception.IsToxicityKnown(p.obj));
                    if (inspect.Valid) Why(trace, "Безопасной еды не видно. Осмотрю дикий куст — вдруг он съедобный.");
                    return inspect;
                }

                case NeedType.Energy:
                {
                    var shelter = Best(c, VerbType.Sleep, WorldObjectType.Shelter, trace);
                    if (shelter.Valid)
                    {
                        Why(trace, c.Environment.IsBuilt(UpgradeKind.Bed)
                            ? "Устал. В укрытии есть лежанка — высплюсь быстрее и в тепле."
                            : "Устал. В укрытии спать теплее и быстрее, чем на земле.");
                        return shelter;
                    }
                    if (!c.CanExecute(VerbType.Sleep, PerceptionSystem.NoTarget)) return Choice.None;
                    Why(trace, "Устал, а в укрытие не попасть — посплю прямо на земле, хоть это и хуже.");
                    return Self(VerbType.Sleep, "сон на земле");
                }

                case NeedType.Warmth:
                {
                    var warm = Best(c, VerbType.WarmUp, WorldObjectType.Campfire, trace);
                    if (warm.Valid) { Why(trace, "Замёрз. Костёр горит — иду греться."); return warm; }
                    var fuel = Best(c, VerbType.AddFuel, WorldObjectType.Campfire, trace);
                    if (fuel.Valid) { Why(trace, "Замёрз, костёр еле тлеет или погас, но у меня есть дрова — подброшу."); return fuel; }
                    if (c.IsSheltered) { trace?.Reject("Я уже под крышей — в поход за дровами идти холоднее, чем остаться."); return Choice.None; }
                    var rest = Best(c, VerbType.Wait, WorldObjectType.Shelter, trace);
                    if (rest.Valid) { Why(trace, "Замёрз, огня нет. Под крышей холод слабее — пережду там."); return rest; }
                    var chop = Best(c, VerbType.Chop, WorldObjectType.Tree, trace);
                    if (chop.Valid) Why(trace, "Замёрз, костёр без дров — пойду нарублю.");
                    return chop;
                }
            }
            return Choice.None;
        }

        static Choice MaintainFire(Creature c, bool night, DecisionTrace trace)
        {
            int fire = c.Perception.FindNearest(WorldObjectType.Campfire, needResource: false);
            if (fire < 0) return Choice.None;
            var p = c.Perception.Slots[fire];
            // Днём солнце греет, и жечь дрова зря незачем: огонь нужен к ночи, для готовки или если замёрз.
            bool evening = night || c.Environment.clock.TimeOfDay > 0.68f;
            bool cold = c.Needs.Get(NeedType.Warmth) < 0.5f;
            bool toCook = c.Inventory.Has(ItemType.WildBerries);
            if (p.normalized < 0.4f && (evening || cold || toCook))
            {
                var fuel = Best(c, VerbType.AddFuel, WorldObjectType.Campfire, trace);
                if (fuel.Valid)
                {
                    string why = evening ? "скоро ночь, без огня будет холодно" : cold ? "я замёрз" : "надо испечь дикие ягоды";
                    Why(trace, $"Костёр {(p.burning ? $"прогорает (≈{p.normalized * p.obj.maxFuelHours:0} ч)" : "погас")}, а {why}. Подброшу дров.");
                    return fuel;
                }
            }
            else if (p.normalized < 0.4f && !evening)
                trace?.Reject("Костёр прогорает, но сейчас день и солнце греет — дрова поберегу для ночи и стройки.");
            if (!night && c.Inventory.Count(ItemType.Wood) < 2 && c.Needs.Get(NeedType.Energy) > 0.3f)
            {
                var chop = Best(c, VerbType.Chop, WorldObjectType.Tree, trace);
                if (chop.Valid) Why(trace, "Дров меньше двух. Днём нарублю запас для костра на ночь.");
                return chop;
            }
            return Choice.None;
        }

        /// <summary>
        /// Что построить: каждое улучшение оценивается по пережитому опыту.
        /// Мёрз — нужны стены; спал на земле или мало высыпался — лежанка; не хватало мест — пристройка;
        /// костёр гас под дождём — навес; колодец бывал пуст и приходилось ходить к реке — бочка.
        /// </summary>
        static Choice BuildHome(Creature c, bool night, DecisionTrace trace)
        {
            if (night) return Choice.None;
            var e = c.Experience;
            var slots = c.Perception.Slots;
            int bestSlot = -1;
            float bestScore = 0f;
            string bestWhy = "";
            for (int i = 0; i < slots.Count; i++)
            {
                var o = slots[i].obj;
                if (o.Construction == null || !slots[i].hasResource) continue;
                string why;
                float score = ProjectScore(o.Construction.kind, e, out why);
                if (score <= 0f) continue;
                score /= 1f + o.Construction.WoodLeft * 0.3f; // почти достроенное важнее
                if (score > bestScore) { bestScore = score; bestSlot = i; bestWhy = why; }
            }
            if (bestSlot < 0) return Choice.None;

            var site = slots[bestSlot].obj;
            int wood = c.Inventory.Count(ItemType.Wood);
            if (wood >= 2 && c.CanExecute(VerbType.Build, bestSlot))
            {
                Why(trace, $"Думаю о доме: {bestWhy} Поэтому строю {Ru.Upgrade(site.Construction.kind)} " +
                           $"(осталось {site.Construction.WoodLeft} дров). Одно полено оставляю для костра.");
                return new Choice { verb = VerbType.Build, slot = bestSlot, cost = slots[bestSlot].distance, label = site.Label };
            }
            if (c.Inventory.Total < c.Inventory.capacity && c.Needs.Get(NeedType.Energy) > 0.35f)
            {
                var chop = Best(c, VerbType.Chop, WorldObjectType.Tree, trace);
                if (chop.Valid)
                {
                    Why(trace, $"Хочу построить {Ru.Upgrade(site.Construction.kind)}: {bestWhy} Для этого нужны дрова — иду рубить.");
                    return chop;
                }
                trace?.Reject("Хотел бы строить, но не знаю деревьев с дровами — лес вырублен или не найден.");
            }
            return Choice.None;
        }

        static float ProjectScore(UpgradeKind kind, Experience e, out string why)
        {
            switch (kind)
            {
                case UpgradeKind.Walls:
                    why = $"мёрз уже {e.coldHours:0.0} ч и {e.rainOutsideHours:0.0} ч мок под дождём.";
                    return e.coldHours * 1.0f + e.rainOutsideHours * 0.3f;
                case UpgradeKind.Bed:
                    why = $"спал на земле {e.groundSleeps} раз, вымотанным был {e.lowEnergyHours:0.0} ч.";
                    return e.groundSleeps * 2f + e.lowEnergyHours * 0.5f;
                case UpgradeKind.Extension:
                    why = $"в укрытии {e.shelterFull} раз не хватило места.";
                    return e.shelterFull * 3f;
                case UpgradeKind.FireCanopy:
                    why = $"приходил к погасшему костру {e.fireFoundOut} раз, дождь гасит его быстрее.";
                    return e.fireFoundOut * 2.5f;
                case UpgradeKind.RainBarrel:
                    why = $"колодец был пуст {e.wellEmpty} раз, к реке ходил {e.riverTrips} раз.";
                    return e.wellEmpty * 2f + e.riverTrips * 0.7f;
            }
            why = "";
            return 0f;
        }

        static Choice StockFood(Creature c, bool night, DecisionTrace trace)
        {
            var inv = c.Inventory;
            if (inv.Count(ItemType.Berries) + inv.Count(ItemType.CookedFood) >= 2) return Choice.None;
            if (inv.Has(ItemType.WildBerries))
            {
                var cook = Best(c, VerbType.Cook, WorldObjectType.Campfire, trace);
                if (cook.Valid) { Why(trace, "В сумке сырые дикие ягоды. Пока костёр горит — испеку, печёные безопасны и сытнее."); return cook; }
            }
            var safe = Best(c, VerbType.Gather, WorldObjectType.BerryBush, trace);
            if (safe.Valid) { Why(trace, $"Запасов еды мало. Соберу безопасные ягоды с «{safe.label}» впрок."); return safe; }
            if (!night && inv.Count(ItemType.WildBerries) < 2)
            {
                var wild = Best(c, VerbType.Gather, WorldObjectType.WildBush, trace);
                if (wild.Valid) Why(trace, "Безопасные кусты пусты. Наберу диких ягод — испеку их на костре, сырыми есть опасно.");
                return wild;
            }
            return Choice.None;
        }

        // ---------- Помощники ----------

        static void Done(DecisionTrace trace, Choice ch, out VerbType verb, out int slot)
        {
            verb = ch.verb;
            slot = ch.slot;
            trace?.Choose($"Выбор: {ch.label}");
        }

        static void Why(DecisionTrace trace, string text)
        {
            if (trace != null) trace.conclusion = text;
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        static Choice Self(VerbType v, string label) => new Choice { verb = v, slot = PerceptionSystem.NoTarget, cost = 0f, label = label };

        static Choice Cheaper(Choice a, Choice b) => a.cost <= b.cost ? a : b;

        static bool Knows(Creature c, WorldObjectType type) => c.Perception.FindNearest(type, needResource: false) >= 0;

        /// <summary>
        /// Лучшая цель для глагола: ближайшая по «стоимости» = расстояние + штраф за терновник.
        /// В trace попадают пара лучших вариантов и пара отвергнутых с причинами.
        /// </summary>
        static Choice Best(Creature c, VerbType verb, WorldObjectType type, DecisionTrace trace, Func<PerceivedObject, bool> filter = null)
        {
            var best = Choice.None;
            var def = c.actions != null ? c.actions.Find(verb, type) : null;
            if (def == null) return best;
            bool night = c.Environment.clock.IsNight;
            var slots = c.Perception.Slots;
            int shownOk = 0, shownBad = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                var p = slots[i];
                if (p.obj.type != type) continue;
                string where = p.visible ? $"{p.distance:0} м" : $"{p.distance:0} м, по памяти";
                string reject = null;
                if (def.requiresTargetResource && !p.hasResource) reject = p.visible ? "пусто" : "в прошлый раз было пусто";
                else if (def.requiresBurning && !p.burning) reject = "костёр не горит";
                else if (filter != null && !filter(p))
                    reject = c.Perception.IsKnownToxic(p.obj) ? "помню, что ядовит" : "не уверен, что безопасно";
                else if (!c.CanExecute(verb, i)) reject = def.WhyNot(c, p.obj) ?? "нельзя";

                float cost = p.distance;
                bool thorns = c.Environment.IsInHazard(p.obj.transform.position);
                if (reject == null && thorns)
                {
                    if (night) reject = "в терновнике, а сейчас ночь — слишком опасно";
                    else cost += DayHazardPenalty;
                }

                if (reject != null)
                {
                    if (trace != null && shownBad++ < 2) trace.Reject($"{p.obj.Label} ({where}) — {reject}");
                    continue;
                }
                if (trace != null && shownOk++ < 2)
                    trace.Consider($"{p.obj.Label} ({where}{(thorns ? ", через терновник" : "")})");
                if (cost < best.cost) best = new Choice { verb = verb, slot = i, cost = cost, label = p.obj.Label };
            }
            return best;
        }
    }
}
