using Simulation.World;
using UnityEngine;

namespace Simulation.Visuals
{
    /// <summary>Смена дня и ночи по часам среды: положение и цвет солнца, окружающий свет, цвет неба. Только визуал.</summary>
    [RequireComponent(typeof(Light))]
    public class DayNightCycle : MonoBehaviour
    {
        public SimEnvironment environment;
        Gradient sunColor;
        Gradient skyColor;
        public float maxIntensity = 1.2f;
        public float moonIntensity = 0.3f;

        Light sun;
        Camera cam;

        void Awake()
        {
            sun = GetComponent<Light>();
            sunColor = DefaultSun();
            skyColor = DefaultSky();
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        }

        void LateUpdate()
        {
            if (environment == null) environment = FindFirstObjectByType<SimEnvironment>();
            if (environment == null || environment.clock == null) return;
            if (cam == null) { cam = Camera.main; if (cam != null) cam.clearFlags = CameraClearFlags.SolidColor; }

            float t = environment.clock.TimeOfDay;
            float elevation = Mathf.Sin((t - 0.25f) * Mathf.PI * 2f); // 1 в полдень, -1 в полночь
            float day = Mathf.Clamp01(elevation * 1.6f + 0.25f);
            float rain = environment.IsRaining ? 0.55f : 1f;

            transform.rotation = Quaternion.Euler(Mathf.Lerp(8f, 60f, Mathf.Clamp01(elevation)) , (t - 0.25f) * 360f - 90f, 0f);
            sun.color = sunColor.Evaluate(t);
            sun.intensity = Mathf.Lerp(moonIntensity, maxIntensity, day) * rain;
            sun.shadowStrength = Mathf.Lerp(0.3f, 0.85f, day) * rain;

            var sky = skyColor.Evaluate(t);
            if (environment.IsRaining) sky = Color.Lerp(sky, new Color(0.45f, 0.48f, 0.52f) * Mathf.Max(0.25f, day), 0.6f);
            RenderSettings.ambientLight = Color.Lerp(new Color(0.24f, 0.28f, 0.42f), sky * 0.8f, day);
            if (cam != null) cam.backgroundColor = sky;
        }

        static Gradient DefaultSun()
        {
            var g = new Gradient();
            g.SetKeys(new[]
            {
                new GradientColorKey(new Color(0.45f, 0.55f, 0.9f), 0f),
                new GradientColorKey(new Color(1f, 0.6f, 0.35f), 0.27f),
                new GradientColorKey(new Color(1f, 0.96f, 0.88f), 0.4f),
                new GradientColorKey(new Color(1f, 0.96f, 0.88f), 0.65f),
                new GradientColorKey(new Color(1f, 0.55f, 0.3f), 0.78f),
                new GradientColorKey(new Color(0.45f, 0.55f, 0.9f), 0.88f),
            }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        static Gradient DefaultSky()
        {
            var g = new Gradient();
            g.SetKeys(new[]
            {
                new GradientColorKey(new Color(0.03f, 0.04f, 0.10f), 0f),
                new GradientColorKey(new Color(0.85f, 0.55f, 0.40f), 0.26f),
                new GradientColorKey(new Color(0.55f, 0.75f, 0.95f), 0.38f),
                new GradientColorKey(new Color(0.55f, 0.75f, 0.95f), 0.68f),
                new GradientColorKey(new Color(0.90f, 0.50f, 0.35f), 0.79f),
                new GradientColorKey(new Color(0.03f, 0.04f, 0.10f), 0.9f),
            }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }
    }
}
