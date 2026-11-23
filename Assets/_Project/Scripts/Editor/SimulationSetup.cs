using System;
using System.Collections.Generic;
using Simulation.Actions;
using Simulation.Brains;
using Simulation.Brains.MLAgents;
using Simulation.Core;
using Simulation.Creatures;
using Simulation.Perception;
using Simulation.UI;
using Simulation.Visuals;
using Simulation.World;
using Unity.AI.Navigation;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Simulation.EditorTools
{
    /// <summary>
    /// Генератор контента: ассеты действий, материалы, префабы и сцены.
    /// Комната 50 x 50 м с зонами, где приходится выбирать, а не только закрывать потребности.
    /// Меню Simulation/… Можно перезапускать: существующие ассеты перезаписываются.
    /// </summary>
    public static class SimulationSetup
    {
        const string Root = "Assets/_Project";
        const string ActionsDir = Root + "/Data/Actions";
        const string MatDir = Root + "/Data/Materials";
        const string PrefabDir = Root + "/Prefabs";
        const string SceneDir = Root + "/Scenes";

        const int TrainingCopies = 16;
        const float CopySpacing = 95f;
        const float AreaSize = 70f;
        const float LakeRadius = 10f;

        // ---------- Действия ----------

        [MenuItem("Simulation/1. Создать ассеты действий", priority = 1)]
        public static ActionRegistry CreateActionAssets()
        {
            var reg = LoadOrCreate<ActionRegistry>(ActionsDir + "/HumanActions.asset");
            reg.actions.Clear();

            // Ожидание и перемещение
            reg.actions.Add(Def("Wait", "отдыхать", VerbType.Wait, WorldObjectType.None, 0.5f, d => { }));
            reg.actions.Add(Def("Rest_Shelter", "переждать в укрытии", VerbType.Wait, WorldObjectType.Shelter, 1f, d => d.requiresTargetResource = false));
            reg.actions.Add(Def("Explore", "разведать окрестности", VerbType.Explore, WorldObjectType.None, 0.05f, d =>
            {
                d.wander = true;
                d.wanderRadius = 14f;
            }));

            // Еда. Порядок «есть из сумки» = предпочтение: печёные ягоды, ягоды, дикие ягоды (риск).
            reg.actions.Add(Def("Eat_CookedFood", "съесть печёные ягоды", VerbType.Eat, WorldObjectType.None, 0.25f, d =>
            {
                d.requiresItem = ItemType.CookedFood;
                d.needDeltas = new[] { new NeedDelta { need = NeedType.Hunger, amount = 0.5f } };
            }));
            reg.actions.Add(Def("Eat_Berries", "съесть ягоды из сумки", VerbType.Eat, WorldObjectType.None, 0.25f, d =>
            {
                d.requiresItem = ItemType.Berries;
                d.needDeltas = new[] { new NeedDelta { need = NeedType.Hunger, amount = 0.35f } };
            }));
            reg.actions.Add(Def("Eat_WildBerries", "съесть сырые дикие ягоды", VerbType.Eat, WorldObjectType.None, 0.25f, d =>
            {
                d.requiresItem = ItemType.WildBerries;
                d.poisonChance = 0.4f;
                d.needDeltas = new[] { new NeedDelta { need = NeedType.Hunger, amount = 0.3f } };
            }));
            reg.actions.Add(Def("Gather_BerryBush", "собрать ягоды", VerbType.Gather, WorldObjectType.BerryBush, 0.5f, d =>
            {
                d.takesFromTarget = 1f;
                d.producesItem = ItemType.Berries;
            }));
            reg.actions.Add(Def("Eat_BerryBush", "поесть ягод с куста", VerbType.Eat, WorldObjectType.BerryBush, 0.5f, d =>
            {
                d.takesFromTarget = 1f;
                d.needDeltas = new[] { new NeedDelta { need = NeedType.Hunger, amount = 0.3f } };
            }));
            reg.actions.Add(Def("Gather_WildBush", "набрать диких ягод", VerbType.Gather, WorldObjectType.WildBush, 0.5f, d =>
            {
                d.takesFromTarget = 1f;
                d.producesItem = ItemType.WildBerries;
            }));
            reg.actions.Add(Def("Eat_WildBush", "поесть с дикого куста", VerbType.Eat, WorldObjectType.WildBush, 0.5f, d =>
            {
                d.takesFromTarget = 1f;
                d.usesTargetToxicity = true;
                d.needDeltas = new[] { new NeedDelta { need = NeedType.Hunger, amount = 0.3f } };
            }));
            reg.actions.Add(Def("Inspect_WildBush", "осмотреть дикий куст", VerbType.Inspect, WorldObjectType.WildBush, 0.3f, d =>
            {
                d.requiresTargetResource = false;
                d.revealsTarget = true;
            }));

            // Вода: близкий скудный колодец, далёкая бесконечная река, бочка (если построена).
            reg.actions.Add(Def("Drink_WaterSource", "попить из реки", VerbType.Drink, WorldObjectType.WaterSource, 0.25f, d =>
            {
                d.interactDistance = 2.5f;
                d.needDeltas = new[] { new NeedDelta { need = NeedType.Thirst, amount = 0.6f } };
            }));
            reg.actions.Add(Def("Drink_Well", "попить из колодца", VerbType.Drink, WorldObjectType.Well, 0.25f, d =>
            {
                d.takesFromTarget = 1f;
                d.needDeltas = new[] { new NeedDelta { need = NeedType.Thirst, amount = 0.6f } };
            }));

            // Дрова, костёр, стройка.
            reg.actions.Add(Def("Chop_Tree", "нарубить дров", VerbType.Chop, WorldObjectType.Tree, 1f, d =>
            {
                d.takesFromTarget = 1f;
                d.producesItem = ItemType.Wood;
                d.needDeltas = new[] { new NeedDelta { need = NeedType.Energy, amount = -0.05f } };
            }));
            reg.actions.Add(Def("AddFuel_Campfire", "подбросить дров в костёр", VerbType.AddFuel, WorldObjectType.Campfire, 0.1f, d =>
            {
                d.interactDistance = 2.5f;
                d.requiresTargetResource = false;
                d.requiresItem = ItemType.Wood;
                d.addsFuelHours = 3f;
            }));
            reg.actions.Add(Def("Cook_Campfire", "испечь дикие ягоды", VerbType.Cook, WorldObjectType.Campfire, 0.5f, d =>
            {
                d.interactDistance = 2.5f;
                d.requiresTargetResource = false;
                d.requiresBurning = true;
                d.requiresItem = ItemType.WildBerries;
                d.producesItem = ItemType.CookedFood;
            }));
            reg.actions.Add(Def("WarmUp_Campfire", "греться у костра", VerbType.WarmUp, WorldObjectType.Campfire, 2f, d =>
            {
                d.interactDistance = 2.5f;
                d.requiresTargetResource = false;
                d.requiresBurning = true;
                d.fillUntilFull = true;
                d.fillNeed = NeedType.Warmth;
                d.fillPerHour = 0.35f;
            }));
            reg.actions.Add(Def("Build_BuildSite", "строить", VerbType.Build, WorldObjectType.BuildSite, 1f, d =>
            {
                d.interactDistance = 2.2f;
                d.requiresItem = ItemType.Wood;
                d.buildProgress = 1f;
                d.needDeltas = new[] { new NeedDelta { need = NeedType.Energy, amount = -0.04f } };
            }));

            // Сон: в укрытии (места, тепло, быстрее, с лежанкой ещё быстрее) или на земле.
            reg.actions.Add(Def("Sleep_Shelter", "спать в укрытии", VerbType.Sleep, WorldObjectType.Shelter, 9f, d =>
            {
                d.requiresTargetResource = false;
                d.occupiesSlot = true;
                d.sleeps = true;
                d.fillUntilFull = true;
                d.fillNeed = NeedType.Energy;
                d.fillPerHour = 0.15f;
                d.boostedBy = UpgradeKind.Bed;
                d.boostMultiplier = 1.5f;
            }));
            reg.actions.Add(Def("Sleep_Ground", "спать на земле", VerbType.Sleep, WorldObjectType.None, 9f, d =>
            {
                d.sleeps = true;
                d.fillUntilFull = true;
                d.fillNeed = NeedType.Energy;
                d.fillPerHour = 0.09f;
            }));

            EditorUtility.SetDirty(reg);
            AssetDatabase.SaveAssets();
            return reg;
        }

        static ActionDefinition Def(string name, string ru, VerbType verb, WorldObjectType target, float hours, Action<ActionDefinition> setup)
        {
            var d = LoadOrCreate<ActionDefinition>($"{ActionsDir}/{name}.asset");
            d.displayName = ru;
            d.verb = verb;
            d.targetType = target;
            d.durationHours = hours;
            d.interactDistance = 2f;
            d.wander = false;
            d.wanderRadius = 12f;
            d.occupiesSlot = false;
            d.sleeps = false;
            d.fillUntilFull = false;
            d.fillNeed = NeedType.Energy;
            d.fillPerHour = 0.15f;
            d.boostedBy = UpgradeKind.None;
            d.boostMultiplier = 1.5f;
            d.requiresItem = ItemType.None;
            d.requiresItemCount = 1;
            d.requiresTargetResource = true;
            d.requiresBurning = false;
            d.needDeltas = Array.Empty<NeedDelta>();
            d.takesFromTarget = 0f;
            d.consumesRequiredItem = true;
            d.producesItem = ItemType.None;
            d.producesCount = 1;
            d.addsFuelHours = 0f;
            d.buildProgress = 0f;
            d.poisonChance = 0f;
            d.usesTargetToxicity = false;
            d.poisonHours = 6f;
            d.revealsTarget = false;
            setup(d);
            EditorUtility.SetDirty(d);
            return d;
        }

        // ---------- Планировка комнаты ----------

        // Зоны комнаты (локально в среде 50 x 50 м):
        //   центр — колодец, костёр, укрытие и стройплощадки улучшений (точка появления);
        //   восток — река (бесконечная вода, далеко);
        //   север — терновник с богатыми кустами внутри;
        //   юг — дикие кусты (часть ядовита);
        //   запад — лес (у каждого дерева свой конечный запас дров);
        //   юго-запад от центра — пара бедных безопасных кустов.
        static readonly Vector3 SafeBushRegion = new Vector3(-9f, 0f, -7f);
        static readonly Vector3 ThornsCenter = new Vector3(2f, 0f, 24f);
        static readonly Vector3 WildRegion = new Vector3(2f, 0f, -25f);
        static readonly Vector3 ForestRegion = new Vector3(-25f, 0f, 0f);
        static readonly Vector3 WellPos = new Vector3(0f, 0f, -4f);
        static readonly Vector3 CampfirePos = new Vector3(4f, 0f, 1f);
        static readonly Vector3 ShelterPos = new Vector3(-5f, 0f, 3f);
        static readonly Vector3 LakePos = new Vector3(22f, 0f, 2f);

        struct RoomPrefabs
        {
            public GameObject bush, richBush, wild, tree, lake, well, campfire, shelter, thorns, site, barrel;
        }

        // ---------- Префабы ----------

        [MenuItem("Simulation/2. Создать префабы", priority = 2)]
        public static void CreatePrefabs()
        {
            var reg = CreateActionAssets();

            var p = new RoomPrefabs
            {
                bush = BuildBush("BerryBush", 1.0f, 8, Mat("Leaf", new Color(0.22f, 0.5f, 0.2f)), Mat("BerryRed", new Color(0.85f, 0.12f, 0.15f)), WorldObjectType.BerryBush,
                    o => { o.maxAmount = 3f; o.regrowPerDay = 1f; Region(o, SafeBushRegion, new Vector2(10f, 8f)); }),
                richBush = BuildBush("BerryBush_Rich", 1.35f, 12, Mat("LeafRich", new Color(0.18f, 0.58f, 0.22f)), Mat("BerryRed", new Color(0.85f, 0.12f, 0.15f)), WorldObjectType.BerryBush,
                    o => { o.maxAmount = 8f; o.regrowPerDay = 5f; Region(o, ThornsCenter, new Vector2(7f, 7f)); }),
                wild = BuildBush("WildBush", 0.95f, 9, Mat("LeafWild", new Color(0.24f, 0.36f, 0.3f)), Mat("BerryWild", new Color(0.35f, 0.2f, 0.55f)), WorldObjectType.WildBush,
                    o => { o.maxAmount = 5f; o.regrowPerDay = 2f; o.toxicChance = 0.4f; Region(o, WildRegion, new Vector2(40f, 10f)); }),
                tree = BuildTree(),
                lake = BuildLake(),
                well = BuildWell(),
                campfire = BuildCampfire(),
                shelter = BuildShelter(),
                thorns = BuildThorns(),
                site = BuildSite(),
                barrel = BuildBarrel(),
            };

            var villager = BuildVillagerPrefab("Villager", reg, scripted: false);
            var villagerScripted = BuildVillagerPrefab("Villager_Scripted", reg, scripted: true);

            BuildVillagePrefab("Village", p, villager, decorDensity: 0f);
            BuildVillagePrefab("Village_Demo", p, villager, decorDensity: 1f);
            BuildVillagePrefab("Village_Scripted", p, villagerScripted, decorDensity: 0.5f);
            AssetDatabase.SaveAssets();
        }

        static GameObject BuildBush(string name, float size, int berries, Material leaf, Material berry, WorldObjectType type, Action<WorldObject> setup)
        {
            var rnd = new System.Random(name.GetHashCode());
            var blobs = new List<(Vector3 c, Vector3 r)>();
            return BuildPrefab(name, type, look =>
            {
                for (int i = 0; i < 3; i++)
                {
                    float s = size * (0.75f + (float)rnd.NextDouble() * 0.35f);
                    var scale = new Vector3(s, s * 0.85f, s);
                    var off = new Vector3(((float)rnd.NextDouble() - 0.5f) * size * 0.6f, scale.y * 0.5f, ((float)rnd.NextDouble() - 0.5f) * size * 0.6f);
                    Part(look, PrimitiveType.Sphere, off, scale, leaf);
                    blobs.Add((off, scale * 0.5f));
                }
            }, (o, look, vis) =>
            {
                setup(o);
                vis.mode = VisualMode.Bush;
                // Ягоды сидят на поверхности листвы: точка на эллипсоиде одного из комков,
                // в верхней и боковой части, чуть утоплены, и не внутри соседнего комка.
                var stages = new List<GameObject>();
                int guard = 0;
                while (stages.Count < berries && guard++ < berries * 30)
                {
                    var (c, r) = blobs[rnd.Next(blobs.Count)];
                    float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    float y = Mathf.Lerp(-0.15f, 0.85f, (float)rnd.NextDouble());
                    float h = Mathf.Sqrt(1f - y * y);
                    var dir = new Vector3(Mathf.Cos(a) * h, y, Mathf.Sin(a) * h);
                    var pos = c + Vector3.Scale(dir, r) * 0.97f;
                    bool hidden = false;
                    foreach (var (c2, r2) in blobs)
                    {
                        if (c2 == c) continue;
                        var q = pos - c2;
                        if ((q.x * q.x) / (r2.x * r2.x) + (q.y * q.y) / (r2.y * r2.y) + (q.z * q.z) / (r2.z * r2.z) < 0.92f) { hidden = true; break; }
                    }
                    if (hidden) continue;
                    var b = Part(look, PrimitiveType.Sphere, pos, Vector3.one * 0.13f * Mathf.Max(1f, size), berry);
                    b.name = "Berry";
                    stages.Add(b);
                }
                vis.stages = stages.ToArray();
            });
        }

        static GameObject BuildTree()
        {
            var bark = Mat("Bark", new Color(0.36f, 0.25f, 0.15f));
            var crown = Mat("Crown", new Color(0.13f, 0.38f, 0.16f));
            return BuildPrefab("Tree", WorldObjectType.Tree, look => { }, (o, look, vis) =>
            {
                o.amountRange = new Vector2(2f, 5f);
                o.maxAmount = 4f;
                o.regrowPerDay = 0f; // лес не отрастает: запас каждого дерева конечен
                Region(o, ForestRegion, new Vector2(14f, 60f));
                vis.mode = VisualMode.Tree;
                vis.trunk = Part(look, PrimitiveType.Cylinder, new Vector3(0f, 1.6f, 0f), new Vector3(0.38f, 1.6f, 0.38f), bark);
                vis.trunk.name = "Trunk";
                vis.crowns = new[]
                {
                    Part(look, PrimitiveType.Sphere, new Vector3(0f, 3.6f, 0f), new Vector3(2.4f, 2.2f, 2.4f), crown).transform,
                    Part(look, PrimitiveType.Sphere, new Vector3(0.5f, 4.5f, 0.2f), new Vector3(1.8f, 1.7f, 1.8f), crown).transform,
                    Part(look, PrimitiveType.Sphere, new Vector3(-0.4f, 4.2f, -0.4f), new Vector3(1.6f, 1.5f, 1.6f), crown).transform,
                };
                vis.stump = Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f), new Vector3(0.45f, 0.2f, 0.45f), bark);
                vis.stump.name = "Stump";
                vis.stump.SetActive(false);
            });
        }

        static GameObject BuildLake()
        {
            var rnd = new System.Random(5);
            var mud = Mat("Mud", new Color(0.3f, 0.27f, 0.2f));
            var water = Mat("Water", new Color(0.18f, 0.42f, 0.75f));
            var deep = Mat("WaterDeep", new Color(0.12f, 0.3f, 0.6f));
            return BuildPrefab("Lake", WorldObjectType.WaterSource, look =>
            {
                // Неровный берег: несколько перекрывающихся «капель» вокруг главного круга.
                Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(LakeRadius * 2f + 2.4f, 0.02f, LakeRadius * 2f + 2.4f), mud);
                Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(LakeRadius * 2f, 0.03f, LakeRadius * 2f), water);
                for (int i = 0; i < 7; i++)
                {
                    float a = i / 7f * Mathf.PI * 2f + (float)rnd.NextDouble() * 0.5f;
                    float r = LakeRadius * (0.55f + (float)rnd.NextDouble() * 0.25f);
                    float s = LakeRadius * (0.7f + (float)rnd.NextDouble() * 0.35f);
                    var c = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    Part(look, PrimitiveType.Cylinder, c + Vector3.up * 0.021f, new Vector3(s + 2.2f, 0.02f, s * 1.1f + 2.2f), mud);
                    Part(look, PrimitiveType.Cylinder, c + Vector3.up * 0.051f, new Vector3(s, 0.03f, s * 1.1f), water);
                }
                Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(LakeRadius * 1.1f, 0.03f, LakeRadius * 1.25f), deep);
            }, (o, look, vis) =>
            {
                o.infinite = true; o.maxAmount = 1f; o.regrowPerDay = 0f; o.randomizeOnReset = false;
                o.interactionRadius = LakeRadius;
                o.displayName = "Озеро";
                vis.randomYaw = false;
                vis.scaleJitter = 0f;
                vis.tintJitter = 0.03f;
                // Вода не проходима: NavMesh вырезается, к воде подходят с берега.
                var obstacle = o.gameObject.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Capsule;
                obstacle.radius = LakeRadius;
                obstacle.height = 2f;
                obstacle.center = Vector3.up;
                obstacle.carving = true;
                obstacle.carveOnlyStationary = true;
            });
        }

        /// <summary>Полое кольцо из блоков (сруб колодца, клёпки бочки).</summary>
        static void Ring(Transform parent, int count, float radius, float y, float height, float thickness, float blockWidth, Material mat, System.Random rnd = null, float jitter = 0f)
        {
            for (int i = 0; i < count; i++)
            {
                float a = (i + (i % 2) * 0.5f * (rnd != null ? 1f : 0f)) / count * Mathf.PI * 2f;
                float j = rnd != null ? ((float)rnd.NextDouble() - 0.5f) * jitter : 0f;
                var b = Part(parent, PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius),
                    new Vector3(thickness, height * (1f + j), blockWidth), mat);
                b.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
            }
        }

        static GameObject BuildWell()
        {
            var stone = Mat("Stone", new Color(0.55f, 0.55f, 0.58f));
            var stone2 = Mat("StoneDark", new Color(0.4f, 0.4f, 0.42f));
            var shaft = Mat("WellShaft", new Color(0.07f, 0.07f, 0.08f));
            var wood = Mat("Planks", new Color(0.5f, 0.36f, 0.22f));
            var roof = Mat("RoofWood", new Color(0.42f, 0.24f, 0.16f));
            var rnd = new System.Random(3);
            return BuildPrefab("Well", WorldObjectType.Well, look =>
            {
                // Полый сруб из трёх рядов камней со смещением, внутри — тёмная шахта, уходящая вниз.
                for (int row = 0; row < 3; row++)
                    Ring(look, 14, 0.82f, 0.16f + row * 0.3f, 0.3f, 0.28f, 0.42f, row % 2 == 0 ? stone : stone2, rnd, 0.15f);
                Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.01f, 0f), new Vector3(1.4f, 0.01f, 1.4f), shaft);           // «дно» шахты
                var inner = new GameObject("Shaft").transform;
                inner.SetParent(look, false);
                Ring(inner, 18, 0.66f, 0.45f, 0.9f, 0.04f, 0.26f, shaft);                                                        // тёмные стенки изнутри
                // Ворот с крышей.
                foreach (var x in new[] { -0.95f, 0.95f })
                    Part(look, PrimitiveType.Cube, new Vector3(x, 1.25f, 0f), new Vector3(0.12f, 2.1f, 0.12f), wood);
                Part(look, PrimitiveType.Cylinder, new Vector3(0f, 1.45f, 0f), new Vector3(0.14f, 0.95f, 0.14f), wood).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Part(look, PrimitiveType.Cube, new Vector3(0f, 2.45f, -0.5f), new Vector3(2.3f, 0.08f, 1.2f), roof).transform.localRotation = Quaternion.Euler(-35f, 0f, 0f);
                Part(look, PrimitiveType.Cube, new Vector3(0f, 2.45f, 0.5f), new Vector3(2.3f, 0.08f, 1.2f), roof).transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
                Part(look, PrimitiveType.Cube, new Vector3(0.3f, 1.0f, 0f), new Vector3(0.01f, 0.9f, 0.01f), Mat("Rope", new Color(0.85f, 0.8f, 0.6f)));
                Part(look, PrimitiveType.Cylinder, new Vector3(0.3f, 0.5f, 0f), new Vector3(0.22f, 0.12f, 0.22f), wood);
            }, (o, look, vis) =>
            {
                o.maxAmount = 2f; o.regrowPerDay = 2f; o.randomizeOnReset = false;
                o.displayName = "Колодец";
                vis.mode = VisualMode.WaterLevel;
                vis.randomYaw = false;
                vis.scaleJitter = 0f;
                // Вода глубоко внизу шахты: полный колодец — на две трети высоты сруба, пустой — дна не видно.
                vis.water = Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.3f, 0f), new Vector3(1.3f, 0.01f, 1.3f), Mat("WaterDeep", new Color(0.12f, 0.3f, 0.6f))).transform;
                vis.waterMinY = 0.02f;
                vis.waterMaxY = 0.32f; // даже полный колодец — вода заметно ниже сруба
                vis.waterSteps = 4;
            });
        }

        static GameObject BuildBarrel()
        {
            var wood = Mat("BarrelWood", new Color(0.45f, 0.3f, 0.17f));
            var hoop = Mat("Hoop", new Color(0.2f, 0.2f, 0.22f));
            var inside = Mat("BarrelInside", new Color(0.22f, 0.14f, 0.08f));
            return BuildPrefab("RainBarrel", WorldObjectType.Well, look =>
            {
                // Полая бочка: клёпки по кругу, дно, обручи. Сверху видно, сколько набралось воды.
                Ring(look, 16, 0.45f, 0.6f, 1.2f, 0.06f, 0.19f, wood);
                Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(0.88f, 0.04f, 0.88f), inside);
                foreach (var y in new[] { 0.22f, 0.6f, 1.0f })
                    Ring(look, 16, 0.485f, y, 0.06f, 0.015f, 0.2f, hoop);
                // Отметки уровней внутри (по порциям воды).
                foreach (var y in new[] { 0.42f, 0.76f, 1.1f })
                    Ring(look, 16, 0.41f, y, 0.015f, 0.01f, 0.17f, inside);
                // Жёлоб с крыши укрытия.
                Part(look, PrimitiveType.Cube, new Vector3(-0.4f, 1.9f, -0.6f), new Vector3(0.14f, 0.06f, 1.6f), wood).transform.localRotation = Quaternion.Euler(-30f, 0f, 0f);
            }, (o, look, vis) =>
            {
                o.maxAmount = 3f; o.regrowPerDay = 8f; o.regrowOnlyInRain = true; o.startEmpty = true; o.randomizeOnReset = false;
                o.displayName = "Бочка с дождевой водой";
                vis.mode = VisualMode.WaterLevel;
                vis.randomYaw = false;
                vis.scaleJitter = 0f;
                vis.water = Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.1f, 0f), new Vector3(0.8f, 0.05f, 0.8f), Mat("Water", new Color(0.18f, 0.42f, 0.75f))).transform;
                vis.waterColumn = true;
                vis.waterSteps = 3;
                vis.waterMinY = 0.08f;
                vis.waterMaxY = 1.1f;
            });
        }

        static GameObject BuildCampfire()
        {
            var stone = Mat("Stone", new Color(0.55f, 0.55f, 0.58f));
            var bark = Mat("Bark", new Color(0.36f, 0.25f, 0.15f));
            var wood = Mat("Planks", new Color(0.5f, 0.36f, 0.22f));
            return BuildPrefab("Campfire", WorldObjectType.Campfire, look =>
            {
                for (int i = 0; i < 9; i++)
                {
                    float a = i / 9f * Mathf.PI * 2f;
                    Part(look, PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * 0.75f, 0.1f, Mathf.Sin(a) * 0.75f), new Vector3(0.35f, 0.22f, 0.3f), stone);
                }
                Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(1.2f, 0.03f, 1.2f), Mat("Ash", new Color(0.18f, 0.16f, 0.15f)));
                for (int i = 0; i < 3; i++)
                    Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.15f, 0f), new Vector3(0.14f, 0.5f, 0.14f), bark).transform.localRotation = Quaternion.Euler(80f, i * 60f, 0f);
            }, (o, look, vis) =>
            {
                o.infinite = true; o.maxAmount = 1f; o.regrowPerDay = 0f; o.randomizeOnReset = false;
                o.maxFuelHours = 8f; o.startFuelHours = 4f; o.effectRadius = 5f; o.effectPerDay = 2.5f;
                o.rainProofUpgrade = UpgradeKind.FireCanopy;
                o.displayName = "Костёр";

                var flame = new GameObject("Flame");
                flame.transform.SetParent(o.transform, false);
                flame.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                Part(flame.transform, PrimitiveType.Sphere, new Vector3(0f, 0.25f, 0f), new Vector3(0.7f, 0.95f, 0.7f), Mat("Flame", new Color(1f, 0.45f, 0.08f)));
                Part(flame.transform, PrimitiveType.Sphere, new Vector3(0f, 0.2f, 0f), new Vector3(0.42f, 0.6f, 0.42f), Mat("FlameCore", new Color(1f, 0.85f, 0.3f)));
                var light = flame.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.6f, 0.25f);
                light.range = 9f;
                light.intensity = 2.5f;
                light.shadows = LightShadows.None;
                o.activeVisual = flame;
                vis.mode = VisualMode.Campfire;
                vis.flame = flame.transform;
                vis.flameLight = light;
                vis.scaleJitter = 0.05f;

                var canopy = new GameObject("Up_Canopy");
                canopy.transform.SetParent(o.transform, false);
                foreach (var x in new[] { -1.3f, 1.3f })
                foreach (var z in new[] { -1.3f, 1.3f })
                    Part(canopy.transform, PrimitiveType.Cube, new Vector3(x, 1.4f, z), new Vector3(0.12f, 2.8f, 0.12f), wood);
                Part(canopy.transform, PrimitiveType.Cube, new Vector3(0f, 2.9f, 0f), new Vector3(3.0f, 0.1f, 3.0f), wood).transform.localRotation = Quaternion.Euler(0f, 0f, 8f);
                canopy.SetActive(false);
                var toggle = o.gameObject.AddComponent<UpgradeToggle>();
                toggle.entries = new[] { new UpgradeToggle.Entry { kind = UpgradeKind.FireCanopy, part = canopy } };
            });
        }

        static GameObject BuildShelter()
        {
            var wood = Mat("Planks", new Color(0.5f, 0.36f, 0.22f));
            var dark = Mat("PlanksDark", new Color(0.38f, 0.26f, 0.15f));
            var roof = Mat("Thatch", new Color(0.62f, 0.52f, 0.3f));
            var straw = Mat("Straw", new Color(0.82f, 0.72f, 0.4f));
            return BuildPrefab("Shelter", WorldObjectType.Shelter, look =>
            {
                Part(look, PrimitiveType.Cube, new Vector3(0f, 0.08f, 0f), new Vector3(4.2f, 0.15f, 4.2f), dark);
                foreach (var x in new[] { -1.95f, 1.95f })
                foreach (var z in new[] { -1.95f, 1.95f })
                    Part(look, PrimitiveType.Cube, new Vector3(x, 1.2f, z), new Vector3(0.18f, 2.4f, 0.18f), wood);
                Part(look, PrimitiveType.Cube, new Vector3(-1.1f, 2.85f, 0f), new Vector3(2.6f, 0.12f, 4.8f), roof).transform.localRotation = Quaternion.Euler(0f, 0f, 30f);
                Part(look, PrimitiveType.Cube, new Vector3(1.1f, 2.85f, 0f), new Vector3(2.6f, 0.12f, 4.8f), roof).transform.localRotation = Quaternion.Euler(0f, 0f, -30f);
            }, (o, look, vis) =>
            {
                o.infinite = true; o.maxAmount = 1f; o.regrowPerDay = 0f; o.randomizeOnReset = false;
                o.capacity = 2; o.capacityUpgrade = UpgradeKind.Extension; o.effectRadius = 3f;
                o.displayName = "Укрытие";
                vis.randomYaw = false;
                vis.scaleJitter = 0f;
                vis.tintJitter = 0.05f;

                var walls = new GameObject("Up_Walls");
                walls.transform.SetParent(o.transform, false);
                Part(walls.transform, PrimitiveType.Cube, new Vector3(0f, 1.2f, 2.0f), new Vector3(4.0f, 2.4f, 0.12f), wood);
                Part(walls.transform, PrimitiveType.Cube, new Vector3(-2.0f, 1.2f, 0f), new Vector3(0.12f, 2.4f, 4.0f), wood);
                Part(walls.transform, PrimitiveType.Cube, new Vector3(2.0f, 1.2f, 0f), new Vector3(0.12f, 2.4f, 4.0f), wood);
                Part(walls.transform, PrimitiveType.Cube, new Vector3(-1.3f, 1.2f, -2.0f), new Vector3(1.4f, 2.4f, 0.12f), wood);
                Part(walls.transform, PrimitiveType.Cube, new Vector3(1.3f, 1.2f, -2.0f), new Vector3(1.4f, 2.4f, 0.12f), wood);
                walls.SetActive(false);

                var bed = new GameObject("Up_Bed");
                bed.transform.SetParent(o.transform, false);
                Part(bed.transform, PrimitiveType.Cube, new Vector3(1.0f, 0.3f, 0.8f), new Vector3(1.2f, 0.3f, 2.2f), dark);
                Part(bed.transform, PrimitiveType.Cube, new Vector3(1.0f, 0.5f, 0.8f), new Vector3(1.05f, 0.15f, 2.0f), straw);
                bed.SetActive(false);

                var ext = new GameObject("Up_Extension");
                ext.transform.SetParent(o.transform, false);
                Part(ext.transform, PrimitiveType.Cube, new Vector3(-3.3f, 0.08f, 0f), new Vector3(2.6f, 0.15f, 4.0f), dark);
                foreach (var z in new[] { -1.9f, 1.9f })
                    Part(ext.transform, PrimitiveType.Cube, new Vector3(-4.5f, 0.8f, z), new Vector3(0.16f, 1.6f, 0.16f), wood);
                Part(ext.transform, PrimitiveType.Cube, new Vector3(-3.3f, 2.0f, 0f), new Vector3(2.9f, 0.1f, 4.4f), roof).transform.localRotation = Quaternion.Euler(0f, 0f, 22f);
                ext.SetActive(false);

                var toggle = o.gameObject.AddComponent<UpgradeToggle>();
                toggle.entries = new[]
                {
                    new UpgradeToggle.Entry { kind = UpgradeKind.Walls, part = walls },
                    new UpgradeToggle.Entry { kind = UpgradeKind.Bed, part = bed },
                    new UpgradeToggle.Entry { kind = UpgradeKind.Extension, part = ext },
                };
            });
        }

        static GameObject BuildThorns()
        {
            var vine = Mat("ThornVine", new Color(0.3f, 0.22f, 0.13f));
            var vineGreen = Mat("ThornVineGreen", new Color(0.24f, 0.3f, 0.14f));
            var spike = Mat("ThornSpike", new Color(0.82f, 0.76f, 0.58f));
            var leaf = Mat("ThornLeafGreen", new Color(0.17f, 0.32f, 0.12f));
            var berry = Mat("ThornBerry", new Color(0.25f, 0.08f, 0.2f));
            var rnd = new System.Random(11);
            return BuildPrefab("Thorns", WorldObjectType.Thorns, look =>
            {
                // Терновые лозы: длинные стебли стелются по земле и выгибаются дугами,
                // переплетаются, на каждом отрезке — шипы, изредка листья и ягоды тёрна.
                const float R = 6.5f;
                for (int v = 0; v < 26; v++)
                {
                    float a0 = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    var p = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * R * Mathf.Sqrt((float)rnd.NextDouble()) * 0.9f;
                    float heading = (float)rnd.NextDouble() * 360f;
                    int segs = 10 + rnd.Next(8);
                    float arch = 0.25f + (float)rnd.NextDouble() * 0.7f;
                    float phase = (float)rnd.NextDouble() * 6f;
                    var mat = v % 3 == 0 ? vineGreen : vine;
                    Vector3 prev = p + Vector3.up * 0.05f;
                    for (int s = 1; s <= segs; s++)
                    {
                        heading += ((float)rnd.NextDouble() - 0.5f) * 50f;
                        var flat = Quaternion.Euler(0f, heading, 0f) * Vector3.forward * 0.42f;
                        p += flat;
                        if (p.magnitude > R) { p -= flat * 2f; heading += 150f; }
                        float y = 0.05f + Mathf.Abs(Mathf.Sin(s * 0.55f + phase)) * arch;
                        var cur = new Vector3(p.x, y, p.z);
                        var mid = (prev + cur) * 0.5f;
                        var dir = cur - prev;
                        var seg = Part(look, PrimitiveType.Cylinder, mid, new Vector3(0.06f, dir.magnitude * 0.5f, 0.06f), mat);
                        seg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
                        // Шипы: по два на отрезок, торчат в стороны.
                        for (int k = 0; k < 2; k++)
                        {
                            var side = Quaternion.AngleAxis(((float)rnd.NextDouble() * 360f), dir.normalized) * Vector3.Cross(dir.normalized, Vector3.up).normalized;
                            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
                            var tip = Part(look, PrimitiveType.Cube, mid + side * 0.06f + dir * ((float)rnd.NextDouble() - 0.5f) * 0.6f, new Vector3(0.018f, 0.018f, 0.14f), spike);
                            tip.transform.localRotation = Quaternion.LookRotation(side + dir.normalized * 0.4f);
                        }
                        if (rnd.NextDouble() < 0.18)
                            Part(look, PrimitiveType.Sphere, cur + Vector3.up * 0.05f, new Vector3(0.22f, 0.05f, 0.14f), leaf).transform.localRotation = Quaternion.Euler(0f, heading + 40f, 20f);
                        if (rnd.NextDouble() < 0.06)
                            Part(look, PrimitiveType.Sphere, cur - Vector3.up * 0.06f, Vector3.one * 0.09f, berry);
                        prev = cur;
                    }
                }
                CombineLook(look, "Thorns");
            }, (o, look, vis) =>
            {
                o.infinite = true; o.maxAmount = 1f; o.regrowPerDay = 0f; o.randomizeOnReset = false;
                o.effectRadius = 6.5f; o.effectPerDay = 2.0f;
                o.displayName = "Терновник";
                vis.randomYaw = false;
                vis.scaleJitter = 0f;
                vis.tintJitter = 0f;
            });
        }

        static GameObject BuildSite()
        {
            var stake = Mat("Stake", new Color(0.6f, 0.47f, 0.3f));
            var rope = Mat("Rope", new Color(0.85f, 0.8f, 0.6f));
            var plank = Mat("Planks", new Color(0.5f, 0.36f, 0.22f));
            var plankLight = Mat("PlanksLight", new Color(0.66f, 0.5f, 0.32f));
            var bark = Mat("Bark", new Color(0.36f, 0.25f, 0.15f));
            var iron = Mat("Iron", new Color(0.35f, 0.36f, 0.38f));
            var dirt = Mat("SiteDirt", new Color(0.45f, 0.36f, 0.24f));
            return BuildPrefab("BuildSite", WorldObjectType.BuildSite, look =>
            {
                // Разметка: колышки по углам и верёвка, утоптанная земля.
                Part(look, PrimitiveType.Cylinder, new Vector3(0f, 0.01f, 0f), new Vector3(2.8f, 0.01f, 2.8f), dirt);
                foreach (var x in new[] { -1.1f, 1.1f })
                foreach (var z in new[] { -1.1f, 1.1f })
                    Part(look, PrimitiveType.Cube, new Vector3(x, 0.3f, z), new Vector3(0.06f, 0.6f, 0.06f), stake);
                Part(look, PrimitiveType.Cube, new Vector3(0f, 0.5f, -1.1f), new Vector3(2.2f, 0.015f, 0.015f), rope);
                Part(look, PrimitiveType.Cube, new Vector3(0f, 0.5f, 1.1f), new Vector3(2.2f, 0.015f, 0.015f), rope);
                Part(look, PrimitiveType.Cube, new Vector3(-1.1f, 0.5f, 0f), new Vector3(0.015f, 0.015f, 2.2f), rope);
                Part(look, PrimitiveType.Cube, new Vector3(1.1f, 0.5f, 0f), new Vector3(0.015f, 0.015f, 2.2f), rope);

                // Козлы для распила с доской на них.
                foreach (var z in new[] { -0.35f, 0.35f })
                {
                    Part(look, PrimitiveType.Cube, new Vector3(1.75f, 0.32f, z), new Vector3(0.06f, 0.7f, 0.06f), plank).transform.localRotation = Quaternion.Euler(0f, 0f, 20f);
                    Part(look, PrimitiveType.Cube, new Vector3(1.95f, 0.32f, z), new Vector3(0.06f, 0.7f, 0.06f), plank).transform.localRotation = Quaternion.Euler(0f, 0f, -20f);
                }
                Part(look, PrimitiveType.Cube, new Vector3(1.85f, 0.64f, 0f), new Vector3(0.1f, 0.08f, 0.9f), plank);
                Part(look, PrimitiveType.Cube, new Vector3(1.85f, 0.71f, 0.05f), new Vector3(0.24f, 0.04f, 1.3f), plankLight);

                // Колода с воткнутым топором.
                Part(look, PrimitiveType.Cylinder, new Vector3(-1.75f, 0.22f, -1.4f), new Vector3(0.45f, 0.22f, 0.45f), bark);
                var axe = Part(look, PrimitiveType.Cube, new Vector3(-1.7f, 0.68f, -1.4f), new Vector3(0.04f, 0.6f, 0.04f), stake);
                axe.transform.localRotation = Quaternion.Euler(0f, 0f, -25f);
                Part(look, PrimitiveType.Cube, new Vector3(-1.79f, 0.45f, -1.4f), new Vector3(0.18f, 0.1f, 0.03f), iron).transform.localRotation = Quaternion.Euler(0f, 0f, -25f);

                // Куча брёвен и стружка.
                for (int i = 0; i < 3; i++)
                    Part(look, PrimitiveType.Cylinder, new Vector3(-1.8f + i * 0.02f, 0.13f + (i == 2 ? 0.2f : 0f), 0.6f + (i == 2 ? 0.12f : i * 0.25f)), new Vector3(0.24f, 0.55f, 0.24f), bark)
                        .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Part(look, PrimitiveType.Sphere, new Vector3(1.6f, 0.02f, -0.9f), new Vector3(0.7f, 0.04f, 0.5f), plankLight);

                // Табличка.
                Part(look, PrimitiveType.Cube, new Vector3(1.3f, 0.6f, -1.45f), new Vector3(0.06f, 1.2f, 0.06f), stake);
                Part(look, PrimitiveType.Cube, new Vector3(1.3f, 1.12f, -1.43f), new Vector3(0.55f, 0.32f, 0.04f), plankLight);
            }, (o, look, vis) =>
            {
                o.infinite = true; o.maxAmount = 1f; o.regrowPerDay = 0f; o.randomizeOnReset = false;
                o.gameObject.AddComponent<Construction>();
                vis.mode = VisualMode.BuildSite;
                vis.randomYaw = false;
                vis.scaleJitter = 0f;

                // Стадии по мере принесённых дров: штабель досок «колодцем» (слои крест-накрест),
                // затем стойки каркаса по углам, затем обвязка.
                var stages = new List<GameObject>();
                for (int layer = 0; layer < 3; layer++)
                {
                    var l = new GameObject($"Stack_{layer}");
                    l.transform.SetParent(look, false);
                    bool alongX = layer % 2 == 0;
                    for (int k = 0; k < 3; k++)
                    {
                        float off = (k - 1) * 0.3f;
                        var pos = new Vector3(alongX ? -0.45f : -0.45f + off, 0.05f + layer * 0.09f, alongX ? -0.4f + off : -0.4f);
                        Part(l.transform, PrimitiveType.Cube, pos, alongX ? new Vector3(1.0f, 0.08f, 0.2f) : new Vector3(0.2f, 0.08f, 1.0f), k == 1 ? plankLight : plank);
                    }
                    stages.Add(l);
                }
                var posts = new GameObject("Posts");
                posts.transform.SetParent(look, false);
                foreach (var x in new[] { -0.85f, 0.85f })
                foreach (var z in new[] { 0.85f })
                    Part(posts.transform, PrimitiveType.Cube, new Vector3(x, 0.75f, z), new Vector3(0.12f, 1.5f, 0.12f), plank);
                stages.Add(posts);
                var posts2 = new GameObject("Posts2");
                posts2.transform.SetParent(look, false);
                foreach (var x in new[] { -0.85f, 0.85f })
                    Part(posts2.transform, PrimitiveType.Cube, new Vector3(x, 0.75f, -0.85f), new Vector3(0.12f, 1.5f, 0.12f), plank);
                stages.Add(posts2);
                var beams = new GameObject("Beams");
                beams.transform.SetParent(look, false);
                Part(beams.transform, PrimitiveType.Cube, new Vector3(0f, 1.48f, 0.85f), new Vector3(1.85f, 0.1f, 0.1f), plankLight);
                Part(beams.transform, PrimitiveType.Cube, new Vector3(-0.85f, 1.48f, 0f), new Vector3(0.1f, 0.1f, 1.85f), plankLight);
                Part(beams.transform, PrimitiveType.Cube, new Vector3(0.3f, 0.8f, 0.85f), new Vector3(1.4f, 0.08f, 0.06f), plank).transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
                stages.Add(beams);
                vis.stages = stages.ToArray();
            });
        }

        /// <summary>
        /// Сливает части внешности в один меш на материал и сохраняет меши ассетами:
        /// сотни деталей (лозы, шипы) превращаются в несколько объектов.
        /// </summary>
        static void CombineLook(Transform look, string assetName)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var toWorld = look.worldToLocalMatrix;
            foreach (var mf in look.GetComponentsInChildren<MeshFilter>())
            {
                var mat = mf.GetComponent<Renderer>().sharedMaterial;
                if (!groups.TryGetValue(mat, out var list)) groups[mat] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mf.sharedMesh, transform = toWorld * mf.transform.localToWorldMatrix });
            }
            for (int i = look.childCount - 1; i >= 0; i--) Object.DestroyImmediate(look.GetChild(i).gameObject);

            string dir = Root + "/Data/Meshes";
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Root + "/Data", "Meshes");
            foreach (var kv in groups)
            {
                string path = $"{dir}/{assetName}_{kv.Key.name}.asset";
                AssetDatabase.DeleteAsset(path);
                var mesh = new Mesh { name = $"{assetName}_{kv.Key.name}", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, path);
                var go = new GameObject(mesh.name);
                go.transform.SetParent(look, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = kv.Key;
            }
        }

        static void Region(WorldObject o, Vector3 center, Vector2 size)
        {
            o.randomizeOnReset = true;
            o.regionCenter = center;
            o.regionSize = size;
        }

        static GameObject Part(Transform parent, PrimitiveType prim, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(prim);
            go.name = "Visual";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>Объект мира: корень с WorldObject и ObjectVisual, внешний вид — под узлом Look.</summary>
        static GameObject BuildPrefab(string name, WorldObjectType type, Action<Transform> look, Action<WorldObject, Transform, ObjectVisual> setup)
        {
            var root = new GameObject(name);
            var lookRoot = new GameObject("Look").transform;
            lookRoot.SetParent(root.transform, false);
            look(lookRoot);
            var wo = root.AddComponent<WorldObject>();
            wo.type = type;
            wo.infinite = false;
            wo.randomizeOnReset = true;
            var vis = root.AddComponent<ObjectVisual>();
            vis.variationRoot = lookRoot;
            setup(wo, lookRoot, vis);
            return SavePrefab(root, name);
        }

        static GameObject BuildVillagerPrefab(string name, ActionRegistry reg, bool scripted)
        {
            var root = new GameObject(name);
            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);
            var cloth = Mat(scripted ? "VillagerScripted" : "Villager", scripted ? new Color(0.45f, 0.5f, 0.62f) : new Color(0.85f, 0.45f, 0.22f));
            var skin = Mat("Skin", new Color(0.93f, 0.76f, 0.6f));
            var hair = Mat("Hair", new Color(0.25f, 0.17f, 0.1f));
            var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "Torso";
            capsule.transform.SetParent(body, false);
            capsule.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            capsule.transform.localScale = new Vector3(0.75f, 0.85f, 0.6f);
            capsule.GetComponent<Renderer>().sharedMaterial = cloth;
            Part(body, PrimitiveType.Sphere, new Vector3(0f, 1.95f, 0f), Vector3.one * 0.5f, skin);
            Part(body, PrimitiveType.Sphere, new Vector3(0f, 2.08f, -0.04f), new Vector3(0.52f, 0.3f, 0.52f), hair);
            Part(body, PrimitiveType.Sphere, new Vector3(0.1f, 1.98f, 0.23f), Vector3.one * 0.07f, Mat("Dark", new Color(0.1f, 0.1f, 0.1f)));
            Part(body, PrimitiveType.Sphere, new Vector3(-0.1f, 1.98f, 0.23f), Vector3.one * 0.07f, Mat("Dark", new Color(0.1f, 0.1f, 0.1f)));
            var wood = Part(body, PrimitiveType.Cylinder, new Vector3(0f, 1.1f, 0.38f), new Vector3(0.16f, 0.4f, 0.16f), Mat("Bark", new Color(0.36f, 0.25f, 0.15f)));
            wood.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            wood.name = "CarriedWood";
            wood.SetActive(false);
            var basket = Part(body, PrimitiveType.Cylinder, new Vector3(0.42f, 0.8f, 0f), new Vector3(0.3f, 0.14f, 0.3f), Mat("Straw", new Color(0.82f, 0.72f, 0.4f)));
            basket.name = "Basket";
            basket.SetActive(false);

            var nav = root.AddComponent<NavMeshAgent>();
            nav.speed = 3.5f;
            nav.angularSpeed = 360f;
            nav.acceleration = 12f;
            nav.stoppingDistance = 1.2f;
            nav.radius = 0.4f;
            nav.height = 2f;
            nav.enabled = false; // включается в Creature.ResetCreature после постройки NavMesh

            root.AddComponent<Needs>();
            root.AddComponent<Inventory>();
            root.AddComponent<PerceptionSystem>();
            root.AddComponent<ActionExecutor>();
            var creature = root.AddComponent<Creature>();
            creature.actions = reg;
            creature.displayName = scripted ? "Житель (правила)" : "Житель";
            var vv = root.AddComponent<VillagerVisual>();
            vv.body = body;
            vv.carriedWood = wood;
            vv.carriedFood = basket;

            if (scripted)
            {
                root.AddComponent<ScriptedBrain>();
            }
            else
            {
                var bp = root.AddComponent<BehaviorParameters>();
                bp.BehaviorName = "Villager";
                bp.BrainParameters.VectorObservationSize = VillagerAgent.VectorObservationSize;
                bp.BrainParameters.NumStackedVectorObservations = 1;
                bp.BrainParameters.ActionSpec = ActionSpec.MakeDiscrete(VillagerAgent.VerbBranchSize, VillagerAgent.TargetBranchSize);
                bp.BehaviorType = BehaviorType.Default; // без модели и тренера — работает Heuristic (скриптовая политика)

                var buffer = root.AddComponent<BufferSensorComponent>();
                buffer.SensorName = "NearbyObjects";
                buffer.ObservableSize = VillagerAgent.ObjectFeatureSize;
                buffer.MaxNumObservables = PerceptionSystem.MaxSlots;

                var agent = root.AddComponent<VillagerAgent>();
                agent.MaxStep = 0; // эпизод заканчивает сам агент (смерть или maxDays)
            }

            return SavePrefab(root, name);
        }

        static GameObject BuildVillagePrefab(string name, RoomPrefabs p, GameObject villager, float decorDensity)
        {
            var root = new GameObject(name);
            var env = root.AddComponent<SimEnvironment>();
            env.clock = root.AddComponent<SimClock>();
            env.areaSize = new Vector2(AreaSize, AreaSize);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(root.transform, false);
            ground.transform.localScale = new Vector3(AreaSize / 10f, 1f, AreaSize / 10f);
            ground.GetComponent<Renderer>().sharedMaterial = Mat("Ground", new Color(0.42f, 0.55f, 0.25f));
            var surface = ground.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
            env.surface = surface;

            var rng = new System.Random(1);
            Func<Vector3, Vector2, Vector3> rnd = (c, s) =>
                c + new Vector3((float)(rng.NextDouble() - 0.5) * s.x, 0f, (float)(rng.NextDouble() - 0.5) * s.y);

            var objects = new GameObject("Objects").transform;
            objects.SetParent(root.transform, false);
            for (int i = 0; i < 2; i++) Place(p.bush, objects, rnd(SafeBushRegion, new Vector2(10f, 8f)), $"BerryBush_{i}", $"Ягодный куст {i + 1}");
            Place(p.thorns, objects, ThornsCenter, "Thorns", "Терновник");
            for (int i = 0; i < 3; i++) Place(p.richBush, objects, rnd(ThornsCenter, new Vector2(7f, 7f)), $"BerryBush_Rich_{i}", $"Богатый куст {i + 1} (в терновнике)");
            for (int i = 0; i < 6; i++) Place(p.wild, objects, rnd(WildRegion, new Vector2(40f, 10f)), $"WildBush_{i}", $"Дикий куст {i + 1}");
            for (int i = 0; i < 20; i++) Place(p.tree, objects, rnd(ForestRegion, new Vector2(14f, 60f)), $"Tree_{i}", $"Дерево {i + 1}");
            Place(p.lake, objects, LakePos, "Lake", "Озеро");
            Place(p.well, objects, WellPos, "Well", "Колодец");
            Place(p.campfire, objects, CampfirePos, "Campfire", "Костёр");
            Place(p.shelter, objects, ShelterPos, "Shelter", "Укрытие");

            // Стройплощадки улучшений: что строить и когда — решает житель.
            var walls = Site(p.site, objects, ShelterPos + new Vector3(0f, 0f, -3.8f), UpgradeKind.Walls, 4, null);
            Site(p.site, objects, ShelterPos + new Vector3(-3.0f, 0f, -3.0f), UpgradeKind.Bed, 2, null);
            Site(p.site, objects, ShelterPos + new Vector3(-4.6f, 0f, 1.4f), UpgradeKind.Extension, 3, walls);
            Site(p.site, objects, CampfirePos + new Vector3(2.6f, 0f, 1.8f), UpgradeKind.FireCanopy, 2, null);
            var barrelSite = Site(p.site, objects, ShelterPos + new Vector3(3.0f, 0f, 2.8f), UpgradeKind.RainBarrel, 3, null);
            var barrel = Place(p.barrel, objects, ShelterPos + new Vector3(3.0f, 0f, 2.8f), "RainBarrel", "Бочка с дождевой водой");
            barrel.SetActive(false);
            barrelSite.enableWhenBuilt = new[] { barrel };

            Place(villager, root.transform, Vector3.zero, "Villager_0");

            if (decorDensity > 0f)
            {
                var gen = root.AddComponent<SceneryGenerator>();
                gen.density = decorDensity;
                gen.ground = ground.GetComponent<Renderer>();
                gen.grassMats = new[] { Mat("Grass1", new Color(0.30f, 0.52f, 0.18f)), Mat("Grass2", new Color(0.42f, 0.60f, 0.22f)), Mat("Grass3", new Color(0.52f, 0.62f, 0.26f)) };
                gen.flowerMats = new[] { Mat("FlowerYellow", new Color(0.98f, 0.85f, 0.25f)), Mat("FlowerWhite", new Color(0.95f, 0.95f, 0.92f)), Mat("FlowerBlue", new Color(0.45f, 0.55f, 0.95f)), Mat("FlowerPink", new Color(0.95f, 0.55f, 0.75f)) };
                gen.rockMats = new[] { Mat("Stone", new Color(0.55f, 0.55f, 0.58f)), Mat("StoneDark", new Color(0.4f, 0.4f, 0.42f)) };
                gen.leafMats = new[] { Mat("Crown", new Color(0.13f, 0.38f, 0.16f)), Mat("CrownDark", new Color(0.1f, 0.3f, 0.14f)), Mat("CrownLight", new Color(0.22f, 0.45f, 0.18f)) };
                gen.barkMat = Mat("Bark", new Color(0.36f, 0.25f, 0.15f));
                gen.reedMat = Mat("Reed", new Color(0.55f, 0.6f, 0.3f));
                gen.mushroomMat = Mat("Mushroom", new Color(0.8f, 0.2f, 0.15f));
                gen.outerGroundMat = Mat("OuterGround", new Color(0.27f, 0.4f, 0.17f));

                var rain = root.AddComponent<RainVisual>();
                rain.rainMaterial = RainMat();
            }

            return SavePrefab(root, name);
        }

        static Construction Site(GameObject prefab, Transform parent, Vector3 pos, UpgradeKind kind, int wood, Construction prerequisite)
        {
            var go = Place(prefab, parent, pos, $"Site_{kind}", $"Стройка: {Ru.Upgrade(kind)}");
            var c = go.GetComponent<Construction>();
            c.kind = kind;
            c.woodRequired = wood;
            c.prerequisite = prerequisite;
            return c;
        }

        static GameObject Place(GameObject prefab, Transform parent, Vector3 localPos, string name, string label = null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.localPosition = localPos;
            go.name = name;
            var wo = go.GetComponent<WorldObject>();
            if (wo != null && label != null) wo.displayName = label;
            return go;
        }

        static Material RainMat()
        {
            string path = $"{MatDir}/Rain.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            var c = new Color(0.75f, 0.82f, 0.95f, 0.5f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------- Сцены ----------

        [MenuItem("Simulation/3. Собрать сцены (Training, Demo, Baseline)", priority = 3)]
        public static void BuildScenes()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CreatePrefabs();

            var village = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Village.prefab");
            var villageDemo = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Village_Demo.prefab");
            var villageScripted = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Village_Scripted.prefab");

            BuildGridScene("Training", village, TrainingCopies, observer: false);
            BuildGridScene("Baseline", villageScripted, TrainingCopies, observer: true);
            BuildGridScene("Demo", villageDemo, 1, observer: true);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene($"{SceneDir}/Demo.unity", true),
                new EditorBuildSettingsScene($"{SceneDir}/Training.unity", true),
                new EditorBuildSettingsScene($"{SceneDir}/Baseline.unity", true),
            };

            EditorSceneManager.OpenScene($"{SceneDir}/Demo.unity");
            Debug.Log("[SimulationSetup] Ассеты, префабы и сцены собраны: комната с терновником, стройкой, декором и экраном наблюдателя.");
        }

        static void BuildGridScene(string sceneName, GameObject villagePrefab, int copies, bool observer)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            int side = Mathf.CeilToInt(Mathf.Sqrt(copies));
            for (int i = 0; i < copies; i++)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(villagePrefab, scene);
                go.transform.position = new Vector3((i % side) * CopySpacing, 0f, (i / side) * CopySpacing);
                go.name = copies == 1 ? "Village" : $"Village_{i:00}";
            }

            var cam = Camera.main;
            if (cam != null)
            {
                float span = (side - 1) * CopySpacing;
                var center = new Vector3(span * 0.5f, 0f, span * 0.5f);
                float dist = copies == 1 ? 62f : span * 1.1f + 70f;
                cam.transform.position = center + new Vector3(0f, dist * 0.75f, -dist * 0.66f);
                cam.transform.LookAt(center);
                cam.farClipPlane = 1500f;
                if (observer) cam.gameObject.AddComponent<CameraRig>();
            }

            if (observer)
            {
                new GameObject("ObserverHUD").AddComponent<NeedsOverlay>();
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) l.gameObject.AddComponent<DayNightCycle>();
            }

            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{sceneName}.unity");
        }

        // ---------- Утилиты ----------

        static Material Mat(string name, Color color)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", name.StartsWith("Water") ? 0.85f : 0.12f);
            m.color = color;
            EditorUtility.SetDirty(m);
            return m;
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null)
            {
                a = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(a, path);
            }
            return a;
        }

        static GameObject SavePrefab(GameObject root, string name)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }
    }
}
