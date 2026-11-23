using System.Collections;
using System.Collections.Generic;
using Simulation.World;
using UnityEngine;

namespace Simulation.Visuals
{
    /// <summary>
    /// Процедурное оформление копии среды: текстура земли с тропами, трава, цветы, камни, камыши у реки,
    /// поваленные брёвна и грибы в лесу, лес по краю поляны, внешняя земля до горизонта.
    /// Декор объединяется в несколько мешей (по одному на материал), без коллайдеров
    /// и вне NavMesh — на симуляцию не влияет.
    /// </summary>
    [RequireComponent(typeof(SimEnvironment))]
    public class SceneryGenerator : MonoBehaviour
    {
        public int seed = 7;
        [Range(0f, 2f)] public float density = 1f;
        public Renderer ground;
        public int textureSize = 384;

        [Header("Материалы")]
        public Material[] grassMats = new Material[0];
        public Material[] flowerMats = new Material[0];
        public Material[] rockMats = new Material[0];
        public Material[] leafMats = new Material[0];
        public Material barkMat;
        public Material reedMat;
        public Material mushroomMat;
        public Material outerGroundMat;

        [Header("Цвета земли")]
        public Color grassDark = new Color(0.30f, 0.45f, 0.18f);
        public Color grassLight = new Color(0.46f, 0.60f, 0.26f);
        public Color dirt = new Color(0.52f, 0.42f, 0.28f);
        public Color mud = new Color(0.33f, 0.30f, 0.22f);
        public Color thornsGround = new Color(0.36f, 0.33f, 0.22f);

        SimEnvironment env;
        System.Random rng;
        Mesh cube, sphere, cylinder;
        readonly Dictionary<Material, List<CombineInstance>> batches = new Dictionary<Material, List<CombineInstance>>();
        readonly List<(Vector3 a, Vector3 b, float w)> paths = new List<(Vector3, Vector3, float)>();
        readonly List<(Vector3 c, float r)> blocked = new List<(Vector3, float)>();
        Vector3 center;
        float half;

        IEnumerator Start()
        {
            // Ждём кадр: к этому времени эпизод сброшен и объекты расставлены.
            yield return null;
            Generate();
        }

        public void Generate()
        {
            env = GetComponent<SimEnvironment>();
            rng = new System.Random(seed);
            half = Mathf.Min(env.areaSize.x, env.areaSize.y) * 0.5f;
            center = transform.position;
            CachePrimitiveMeshes();
            CollectLayout();
            PaintGround();

            var root = new GameObject("Scenery (visual only)").transform;
            root.SetParent(transform, false);

            ScatterFlowers();
            ScatterRocks();
            DecorateRiver();
            DecorateForest();
            DenseForestFill();
            BorderForest();
            OuterGround(root);
            Flush(root);
        }

        // ---------- Планировка ----------

        void CollectLayout()
        {
            Vector3 home = center;
            Vector3 forest = Vector3.zero, wild = Vector3.zero;
            int nf = 0, nw = 0;
            foreach (var o in env.Objects)
            {
                if (o == null) continue;
                var p = o.transform.position;
                blocked.Add((p, o.type == WorldObjectType.Thorns ? o.effectRadius : o.type == WorldObjectType.Shelter ? 3.5f
                    : o.interactionRadius > 0f ? o.interactionRadius + 1.5f : 1.6f));
                if (o.type == WorldObjectType.Shelter) home = p;
                if (o.type == WorldObjectType.Tree) { forest += p; nf++; }
                if (o.type == WorldObjectType.WildBush) { wild += p; nw++; }
            }
            foreach (var o in env.Objects)
            {
                if (o == null) continue;
                if (o.type == WorldObjectType.WaterSource) paths.Add((home, o.ApproachPoint(home), 1.3f));
                if (o.type == WorldObjectType.Well || o.type == WorldObjectType.Campfire) paths.Add((home, o.transform.position, 1.1f));
            }
            if (nf > 0) paths.Add((home, forest / nf, 1.2f));
            if (nw > 0) paths.Add((home, wild / nw, 1.0f));
        }

        float PathDistance(Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var (a, b, w) in paths)
            {
                var ab = b - a; ab.y = 0f;
                var ap = p - a; ap.y = 0f;
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(0.01f, ab.sqrMagnitude));
                // Тропа слегка петляет.
                var q = a + ab * t + new Vector3(Mathf.Sin(t * 9f + a.x) * 0.8f, 0f, Mathf.Cos(t * 7f + a.z) * 0.8f);
                var d = p - q; d.y = 0f;
                best = Mathf.Min(best, d.magnitude / w);
            }
            return best;
        }

        bool IsFree(Vector3 p, float extra = 0f)
        {
            foreach (var (c, r) in blocked)
            {
                var d = p - c; d.y = 0f;
                if (d.magnitude < r + extra) return false;
            }
            return PathDistance(p) > 1.4f;
        }

        Vector3 RandomInArea(float margin = 1f)
        {
            float x = Rnd(-half + margin, half - margin);
            float z = Rnd(-half + margin, half - margin);
            return center + new Vector3(x, 0f, z);
        }

        // ---------- Земля ----------

        void PaintGround()
        {
            if (ground == null) return;
            var mesh = ground.GetComponent<MeshFilter>().sharedMesh;
            // Узнаём, как UV плоскости ложатся на локальные координаты.
            Vector3 p00 = Vector3.zero, p11 = Vector3.zero;
            var verts = mesh.vertices;
            var uvs = mesh.uv;
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < uvs.Length; i++)
            {
                float s = uvs[i].x + uvs[i].y;
                if (s < min) { min = s; p00 = verts[i]; }
                if (s > max) { max = s; p11 = verts[i]; }
            }

            var tex = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[textureSize * textureSize];
            float ox = (float)rng.NextDouble() * 100f, oz = (float)rng.NextDouble() * 100f;
            for (int y = 0; y < textureSize; y++)
            for (int x = 0; x < textureSize; x++)
            {
                float u = (x + 0.5f) / textureSize, v = (y + 0.5f) / textureSize;
                var local = new Vector3(Mathf.Lerp(p00.x, p11.x, u), 0f, Mathf.Lerp(p00.z, p11.z, v));
                var world = ground.transform.TransformPoint(local);
                float n1 = Mathf.PerlinNoise(world.x * 0.08f + ox, world.z * 0.08f + oz);
                float n2 = Mathf.PerlinNoise(world.x * 0.35f + oz, world.z * 0.35f + ox);
                var c = Color.Lerp(grassDark, grassLight, n1 * 0.75f + n2 * 0.25f);

                float path = PathDistance(world);
                if (path < 1.6f) c = Color.Lerp(dirt, c, Mathf.SmoothStep(0f, 1f, (path - 0.6f) / 1.0f) + n2 * 0.15f);

                foreach (var o in env.Objects)
                {
                    if (o == null) continue;
                    var d = world - o.transform.position; d.y = 0f;
                    float dist = d.magnitude;
                    float wr = o.interactionRadius > 0f ? o.interactionRadius : 2.5f;
                    if (o.type == WorldObjectType.WaterSource && dist < wr + 3f) c = Color.Lerp(mud, c, Mathf.Clamp01((dist - wr) / 3f));
                    else if (o.type == WorldObjectType.Thorns && dist < o.effectRadius + 1f) c = Color.Lerp(thornsGround, c, Mathf.Clamp01((dist - o.effectRadius + 1f) / 2f) * 0.8f);
                    else if ((o.type == WorldObjectType.Shelter || o.type == WorldObjectType.Campfire) && dist < 4f) c = Color.Lerp(dirt, c, Mathf.Clamp01((dist - 1.5f) / 2.5f));
                }
                px[y * textureSize + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply(true);

            var mat = ground.material; // экземпляр для этой копии среды
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            mat.color = Color.white;
        }

        // ---------- Растительность и камни ----------

        void ScatterFlowers()
        {
            if (flowerMats.Length == 0 || grassMats.Length == 0) return;
            int count = Mathf.RoundToInt(110 * density);
            for (int i = 0; i < count; i++)
            {
                var p = RandomInArea();
                if (!IsFree(p)) continue;
                var mat = Pick(flowerMats);
                int n = 1 + rng.Next(4);
                for (int k = 0; k < n; k++)
                {
                    var q = p + new Vector3(Rnd(-0.4f, 0.4f), 0f, Rnd(-0.4f, 0.4f));
                    float h = Rnd(0.25f, 0.45f);
                    Add(cube, grassMats[0], q + Vector3.up * h * 0.5f, Quaternion.identity, new Vector3(0.03f, h, 0.03f));
                    Add(sphere, mat, q + Vector3.up * h, Quaternion.identity, Vector3.one * Rnd(0.1f, 0.16f));
                }
            }
        }

        void ScatterRocks()
        {
            if (rockMats.Length == 0) return;
            int count = Mathf.RoundToInt(30 * density);
            for (int i = 0; i < count; i++)
            {
                var p = RandomInArea();
                if (!IsFree(p, 0.5f)) continue;
                float s = Rnd(0.25f, 0.9f);
                Add(sphere, Pick(rockMats), p + Vector3.up * s * 0.15f, Quaternion.Euler(Rnd(0, 30), Rnd(0, 360), Rnd(0, 30)),
                    new Vector3(s * Rnd(1f, 1.6f), s * Rnd(0.45f, 0.75f), s * Rnd(0.9f, 1.4f)));
            }
        }

        void DecorateRiver()
        {
            foreach (var o in env.Objects)
            {
                if (o == null || o.type != WorldObjectType.WaterSource) continue;
                var c = o.transform.position;
                float R = o.interactionRadius > 0f ? o.interactionRadius : 2.5f;
                int pebbles = Mathf.RoundToInt(R * 6f * density);
                for (int i = 0; i < pebbles && rockMats.Length > 0; i++)
                {
                    float a = Rnd(0f, Mathf.PI * 2f);
                    float rr = R * Rnd(1.0f, 1.18f);
                    var p = c + new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr);
                    float s = Rnd(0.15f, 0.4f);
                    Add(sphere, Pick(rockMats), p + Vector3.up * 0.05f, Quaternion.Euler(0, Rnd(0, 360), 0), new Vector3(s * 1.3f, s * 0.5f, s));
                }
                if (reedMat == null) continue;
                int reeds = Mathf.RoundToInt(R * 4f * density);
                for (int i = 0; i < reeds; i++)
                {
                    float a = Rnd(0f, Mathf.PI * 2f);
                    float rr = R * Rnd(0.85f, 1.02f);
                    var p = c + new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr);
                    for (int k = 0; k < 4; k++)
                    {
                        float h = Rnd(0.8f, 1.5f);
                        var q = p + new Vector3(Rnd(-0.15f, 0.15f), 0f, Rnd(-0.15f, 0.15f));
                        Add(cube, reedMat, q + Vector3.up * h * 0.5f, Quaternion.Euler(Rnd(-8, 8), Rnd(0, 360), Rnd(-8, 8)), new Vector3(0.04f, h, 0.04f));
                    }
                }
            }
        }

        void DecorateForest()
        {
            foreach (var o in env.Objects)
            {
                if (o == null || o.type != WorldObjectType.Tree) continue;
                var c = o.transform.position;
                if (mushroomMat != null && rng.NextDouble() < 0.6)
                    for (int i = 0; i < 3; i++)
                    {
                        var p = c + new Vector3(Rnd(-1.6f, 1.6f), 0f, Rnd(-1.6f, 1.6f));
                        Add(cylinder, barkMat, p + Vector3.up * 0.08f, Quaternion.identity, new Vector3(0.05f, 0.08f, 0.05f));
                        Add(sphere, mushroomMat, p + Vector3.up * 0.17f, Quaternion.identity, new Vector3(0.2f, 0.09f, 0.2f));
                    }
                if (barkMat != null && rng.NextDouble() < 0.35)
                {
                    var p = c + new Vector3(Rnd(-3f, 3f), 0f, Rnd(-3f, 3f));
                    if (IsFree(p, 0.5f))
                        Add(cylinder, barkMat, p + Vector3.up * 0.2f, Quaternion.Euler(90f, Rnd(0, 360), 0f), new Vector3(0.35f, Rnd(0.8f, 1.4f), 0.35f));
                }
            }
        }

        // Декоративный подлесок между рабочими деревьями: лес выглядит гуще,
        // но число деревьев, дающих древесину, не меняется (ресурс ограничен).
        void DenseForestFill()
        {
            if (barkMat == null || leafMats.Length == 0) return;
            Vector3 min = new Vector3(float.MaxValue, 0f, float.MaxValue), max = new Vector3(float.MinValue, 0f, float.MinValue);
            int n = 0;
            foreach (var o in env.Objects)
            {
                if (o == null || o.type != WorldObjectType.Tree) continue;
                var p = o.transform.position;
                min = Vector3.Min(min, p); max = Vector3.Max(max, p); n++;
            }
            if (n < 2) return;
            min -= new Vector3(3f, 0f, 3f); max += new Vector3(3f, 0f, 3f);
            float area = (max.x - min.x) * (max.z - min.z);
            int count = Mathf.RoundToInt(area / 9f * Mathf.Clamp(density, 0.3f, 1.5f));
            for (int i = 0; i < count; i++)
            {
                var p = new Vector3(Rnd(min.x, max.x), 0f, Rnd(min.z, max.z));
                if (!IsFree(p, 1.6f)) continue;
                if (rng.NextDouble() < 0.35)
                {
                    // кустарник подлеска
                    var leafB = Pick(leafMats);
                    float sb = Rnd(0.8f, 1.4f);
                    Add(sphere, leafB, p + Vector3.up * sb * 0.35f, Quaternion.identity, new Vector3(sb, sb * 0.7f, sb));
                    continue;
                }
                float h = Rnd(2.2f, 4.2f);
                Add(cylinder, barkMat, p + Vector3.up * h * 0.5f, Quaternion.identity, new Vector3(0.3f, h * 0.5f, 0.3f));
                var leaf = Pick(leafMats);
                int crowns = 2 + rng.Next(2);
                for (int k = 0; k < crowns; k++)
                {
                    float s = Rnd(1.6f, 2.8f);
                    Add(sphere, leaf, p + new Vector3(Rnd(-0.5f, 0.5f), h + Rnd(0f, 1.2f), Rnd(-0.5f, 0.5f)), Quaternion.identity, new Vector3(s, s * Rnd(0.8f, 1.1f), s));
                }
            }
        }

        void BorderForest()
        {
            if (barkMat == null || leafMats.Length == 0) return;
            float perimeter = 8f * half;
            int count = Mathf.RoundToInt(perimeter / 1.3f * Mathf.Clamp(density, 0.3f, 1.5f));
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count * 4f;
                int side = (int)t;
                float f = (t - side) * 2f - 1f;
                float depth = half + Rnd(1.5f, 14f);
                Vector3 local = side switch
                {
                    0 => new Vector3(f * half, 0f, depth),
                    1 => new Vector3(depth, 0f, -f * half),
                    2 => new Vector3(-f * half, 0f, -depth),
                    _ => new Vector3(-depth, 0f, f * half),
                };
                var p = center + local;
                float h = Rnd(2.5f, 4.5f);
                Add(cylinder, barkMat, p + Vector3.up * h * 0.5f, Quaternion.identity, new Vector3(0.45f, h * 0.5f, 0.45f));
                var leaf = Pick(leafMats);
                int crowns = 2 + rng.Next(2);
                for (int k = 0; k < crowns; k++)
                {
                    float s = Rnd(2.2f, 3.4f);
                    Add(sphere, leaf, p + new Vector3(Rnd(-0.6f, 0.6f), h + Rnd(0f, 1.4f), Rnd(-0.6f, 0.6f)), Quaternion.identity, new Vector3(s, s * Rnd(0.8f, 1.1f), s));
                }
            }
        }

        void OuterGround(Transform root)
        {
            if (outerGroundMat == null) return;
            var outer = GameObject.CreatePrimitive(PrimitiveType.Plane);
            outer.name = "OuterGround";
            Destroy(outer.GetComponent<Collider>());
            outer.transform.SetParent(root, false);
            outer.transform.position = center - Vector3.up * 0.02f;
            outer.transform.localScale = new Vector3(18f, 1f, 18f);
            outer.GetComponent<Renderer>().sharedMaterial = outerGroundMat;
        }

        // ---------- Сборка ----------

        void CachePrimitiveMeshes()
        {
            if (cube != null) return;
            cube = PrimitiveMesh(PrimitiveType.Cube);
            sphere = PrimitiveMesh(PrimitiveType.Sphere);
            cylinder = PrimitiveMesh(PrimitiveType.Cylinder);
        }

        static Mesh PrimitiveMesh(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            Destroy(go);
            return m;
        }

        void Add(Mesh mesh, Material mat, Vector3 worldPos, Quaternion rot, Vector3 scale)
        {
            if (mat == null) return;
            if (!batches.TryGetValue(mat, out var list)) batches[mat] = list = new List<CombineInstance>();
            var local = Matrix4x4.TRS(transform.InverseTransformPoint(worldPos), Quaternion.Inverse(transform.rotation) * rot, scale);
            list.Add(new CombineInstance { mesh = mesh, transform = local });
        }

        void Flush(Transform root)
        {
            foreach (var kv in batches)
            {
                var go = new GameObject($"Decor_{kv.Key.name}");
                go.transform.SetParent(root, false);
                go.transform.position = transform.position;
                go.transform.rotation = transform.rotation;
                var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = go.name };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = kv.Key;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            batches.Clear();
        }

        float Rnd(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        Material Pick(Material[] mats) => mats[rng.Next(mats.Length)];
    }
}
