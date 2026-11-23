using Simulation.World;
using UnityEngine;

namespace Simulation.Visuals
{
    public enum VisualMode { Generic, Bush, Tree, Campfire, WaterLevel, BuildSite }

    /// <summary>
    /// Чисто визуальное отображение состояния объекта: ягоды на кусте, крона дерева и пень,
    /// пламя костра, уровень воды, доски на стройке. Плюс случайная внешность (поворот, размер, оттенок),
    /// которая меняется при каждом сбросе эпизода. На симуляцию не влияет.
    /// </summary>
    [RequireComponent(typeof(WorldObject))]
    public class ObjectVisual : MonoBehaviour
    {
        public VisualMode mode = VisualMode.Generic;
        [Tooltip("Узел, который вращается и масштабируется для разнообразия")]
        public Transform variationRoot;
        public bool randomYaw = true;
        public float scaleJitter = 0.15f;
        public float tintJitter = 0.1f;

        [Header("Стадии (ягоды, доски)")]
        public GameObject[] stages = new GameObject[0];

        [Header("Дерево")]
        public Transform[] crowns = new Transform[0];
        public GameObject trunk;
        public GameObject stump;

        [Header("Вода")]
        public Transform water;
        public float waterMinY;
        public float waterMaxY = 0.8f;
        [Tooltip("Вода — столб от дна до уровня (полая бочка), а не диск")]
        public bool waterColumn;
        [Tooltip("Сколько ступеней уровня (по порциям воды). 0 — плавно")]
        public int waterSteps;

        [Header("Костёр")]
        public Transform flame;
        public Light flameLight;

        WorldObject wo;
        Vector3 rootScale = Vector3.one;
        Vector3[] crownScales;
        Vector3 flameScale = Vector3.one;
        float lightIntensity = 2f;
        MaterialPropertyBlock mpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Awake()
        {
            wo = GetComponent<WorldObject>();
            if (variationRoot != null) rootScale = variationRoot.localScale;
            crownScales = new Vector3[crowns.Length];
            for (int i = 0; i < crowns.Length; i++) crownScales[i] = crowns[i] != null ? crowns[i].localScale : Vector3.one;
            if (flame != null) flameScale = flame.localScale;
            if (flameLight != null) lightIntensity = flameLight.intensity;
            wo.WasReset += Vary;
        }

        void OnDestroy()
        {
            if (wo != null) wo.WasReset -= Vary;
        }

        void Start() => Vary();

        void Vary()
        {
            if (variationRoot == null) return;
            var rnd = new System.Random(GetInstanceID() * 7919 + Mathf.RoundToInt(transform.position.x * 31f + transform.position.z * 17f));
            if (randomYaw) variationRoot.localRotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
            float s = 1f + ((float)rnd.NextDouble() * 2f - 1f) * scaleJitter;
            variationRoot.localScale = rootScale * s;

            if (tintJitter <= 0f) return;
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in variationRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterial == null) continue;
                var c = r.sharedMaterial.HasProperty(BaseColor) ? r.sharedMaterial.GetColor(BaseColor) : r.sharedMaterial.color;
                float k = 1f + ((float)rnd.NextDouble() * 2f - 1f) * tintJitter;
                float hueShift = ((float)rnd.NextDouble() * 2f - 1f) * tintJitter * 0.3f;
                Color.RGBToHSV(c, out var h, out var sat, out var v);
                c = Color.HSVToRGB(Mathf.Repeat(h + hueShift, 1f), sat, Mathf.Clamp01(v * k));
                r.GetPropertyBlock(mpb);
                mpb.SetColor(BaseColor, c);
                mpb.SetColor(ColorId, c);
                r.SetPropertyBlock(mpb);
            }
        }

        void Update()
        {
            float n = wo.Normalized;
            switch (mode)
            {
                case VisualMode.Bush:
                    ShowStages(Mathf.RoundToInt(n * stages.Length));
                    break;

                case VisualMode.Tree:
                {
                    bool alive = wo.Amount >= 1f;
                    for (int i = 0; i < crowns.Length; i++)
                    {
                        if (crowns[i] == null) continue;
                        crowns[i].gameObject.SetActive(alive);
                        crowns[i].localScale = crownScales[i] * Mathf.Lerp(0.45f, 1f, n);
                    }
                    if (trunk != null) trunk.SetActive(alive);
                    if (stump != null) stump.SetActive(!alive);
                    break;
                }

                case VisualMode.Campfire:
                    if (flame != null && wo.IsBurning)
                    {
                        float flicker = 1f + 0.12f * Mathf.Sin(Time.time * 13f) + 0.06f * Mathf.Sin(Time.time * 29f);
                        flame.localScale = flameScale * Mathf.Lerp(0.45f, 1.1f, n) * flicker;
                        if (flameLight != null) flameLight.intensity = lightIntensity * Mathf.Lerp(0.5f, 1.2f, n) * flicker;
                    }
                    break;

                case VisualMode.WaterLevel:
                    if (water != null)
                    {
                        float level = waterSteps > 0 ? Mathf.Floor(n * waterSteps + 0.001f) / waterSteps : n;
                        var p = water.localPosition;
                        if (waterColumn)
                        {
                            float h = Mathf.Max(0.01f, (waterMaxY - waterMinY) * level);
                            var sc = water.localScale;
                            sc.y = h * 0.5f; // цилиндр Unity высотой 2 при масштабе 1
                            water.localScale = sc;
                            p.y = waterMinY + h * 0.5f;
                        }
                        else p.y = Mathf.Lerp(waterMinY, waterMaxY, level);
                        water.localPosition = p;
                        water.gameObject.SetActive(level > 0.02f);
                    }
                    break;

                case VisualMode.BuildSite:
                {
                    var site = wo.Construction;
                    bool built = site != null && site.Built;
                    if (variationRoot != null && variationRoot.gameObject.activeSelf == built) variationRoot.gameObject.SetActive(!built);
                    ShowStages(Mathf.CeilToInt(n * stages.Length - 0.001f));
                    break;
                }
            }
        }

        void ShowStages(int count)
        {
            for (int i = 0; i < stages.Length; i++)
                if (stages[i] != null && stages[i].activeSelf != i < count) stages[i].SetActive(i < count);
        }
    }
}
