using Simulation.World;
using UnityEngine;

namespace Simulation.Visuals
{
    /// <summary>Капли дождя над копией среды, пока в ней идёт дождь. Только визуал.</summary>
    [RequireComponent(typeof(SimEnvironment))]
    public class RainVisual : MonoBehaviour
    {
        public Material rainMaterial;
        public float dropsPerSecond = 1800f;

        SimEnvironment env;
        ParticleSystem ps;

        void Start()
        {
            env = GetComponent<SimEnvironment>();
            if (rainMaterial == null) return;
            var go = new GameObject("Rain (visual only)");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 16f, 0f);
            ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.startLifetime = 1.1f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = 0.03f;
            main.startSizeY = 0.6f;
            main.startSizeZ = 0.03f;
            main.maxParticles = 6000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.75f, 0.82f, 0.95f, 0.55f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.8f);
            vel.y = new ParticleSystem.MinMaxCurve(-15f);
            vel.z = new ParticleSystem.MinMaxCurve(0f);

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(env.areaSize.x, 0.1f, env.areaSize.y);

            var emission = ps.emission;
            emission.rateOverTime = dropsPerSecond;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            r.lengthScale = 1.5f;
            r.sharedMaterial = rainMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Update()
        {
            if (ps == null) return;
            if (env.IsRaining && !ps.isEmitting) ps.Play();
            else if (!env.IsRaining && ps.isEmitting) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}
