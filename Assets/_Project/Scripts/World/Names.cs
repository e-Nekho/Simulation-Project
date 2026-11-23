namespace Simulation.World
{
    /// <summary>Человекочитаемые русские названия для интерфейса и журнала решений.</summary>
    public static class Ru
    {
        public static string Item(ItemType t)
        {
            switch (t)
            {
                case ItemType.Berries: return "ягоды";
                case ItemType.Water: return "вода";
                case ItemType.Wood: return "дрова";
                case ItemType.CookedFood: return "печёные ягоды";
                case ItemType.WildBerries: return "дикие ягоды";
                default: return "-";
            }
        }

        public static string Upgrade(UpgradeKind k)
        {
            switch (k)
            {
                case UpgradeKind.Walls: return "стены";
                case UpgradeKind.Bed: return "лежанка";
                case UpgradeKind.Extension: return "пристройка";
                case UpgradeKind.FireCanopy: return "навес над костром";
                case UpgradeKind.RainBarrel: return "бочка для дождевой воды";
                default: return "-";
            }
        }

        public static string UpgradeEffect(UpgradeKind k)
        {
            switch (k)
            {
                case UpgradeKind.Walls: return "под крышей ночью почти не холодно";
                case UpgradeKind.Bed: return "сон в укрытии в 1,5 раза быстрее";
                case UpgradeKind.Extension: return "в укрытии на одно место больше";
                case UpgradeKind.FireCanopy: return "дождь не заливает костёр";
                case UpgradeKind.RainBarrel: return "дождь наполняет бочку водой рядом с домом";
                default: return "";
            }
        }

        public static string Type(WorldObjectType t)
        {
            switch (t)
            {
                case WorldObjectType.BerryBush: return "ягодный куст";
                case WorldObjectType.WaterSource: return "река";
                case WorldObjectType.Tree: return "дерево";
                case WorldObjectType.Campfire: return "костёр";
                case WorldObjectType.Creature: return "житель";
                case WorldObjectType.WildBush: return "дикий куст";
                case WorldObjectType.Well: return "колодец";
                case WorldObjectType.Shelter: return "укрытие";
                case WorldObjectType.Thorns: return "терновник";
                case WorldObjectType.BuildSite: return "стройплощадка";
                default: return t.ToString();
            }
        }

        /// <summary>Время суток в формате ЧЧ:ММ.</summary>
        public static string Clock(float timeOfDay)
        {
            float h = timeOfDay * 24f;
            int hh = (int)h % 24;
            int mm = (int)((h - (int)h) * 60f);
            return $"{hh:00}:{mm:00}";
        }
    }
}
