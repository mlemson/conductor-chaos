using ConductorChaos.Nature;
using UnityEngine;
using UnityEngine.Rendering;
using static ConductorChaos.Stations.HighlandRoute;

namespace ConductorChaos.Stations
{
    // Local presentation only: every peer blends clear, rain and sunset from its own camera position along
    // the Bergland loop. Fixed per stretch, so no network state. Disabling it restores the scene lighting.
    internal sealed class HighlandWeather : MonoBehaviour
    {
        // Main-line knots: rain from Dennenbeek to Arendskam, sunset from Wolkenpas to Koperklif and Spiegelmeer.
        static float Rain(float k) => Ramp(k, 10, 12.5f, 18, 20);
        static float Dusk(float k) => Ramp(k, 19, 21, 27, 30);

        // Palette: Omgeving sky/mountain/cloud_snow, gold_trim, skin, haze_purple, metal, cloth_dark.
        static readonly Color DuskSun = Hex(0xFCCF53), DuskTop = Hex(0x5D6EAC), DuskHorizon = Hex(0xEFB27C),
            DuskBottom = Hex(0xB297B8), DuskFog = Hex(0xD1B29E), DuskAmbient = Hex(0x8187B4);
        static readonly Color RainSun = Hex(0xC7D0F0), RainTop = Hex(0x8187B4), RainHorizon = Hex(0xC2CAEA),
            RainBottom = Hex(0x878EBC), RainFog = Color.Lerp(Hex(0xC2CAEA), Hex(0x878EBC), .5f), RainAmbient = Hex(0x8E8796);
        static readonly Vector3 Wind = new Vector3(.85f, 0, -.5f).normalized;
        static readonly int GlobalTint = Shader.PropertyToID("_HighlandWeather");

        WeatherPresentation.Lighting baseline;
        Skybox skybox;
        Material clearSky, sky, rainMaterial;
        ParticleSystem rain;
        Color top, horizon, bottom, sunGlowColor;
        float sunGlow, rainWeight, duskWeight, nextSample = -1, targetRain, targetDusk;
        Vector3 lastEye;
        bool snap, sheltered;

        void OnEnable()
        {
            AtmosphericPerspective.Apply(); // capture the player's view-distance fog, not the scene's authored values
            baseline = new WeatherPresentation.Lighting();
            snap = true;
            nextSample = -1;
            var camera = Camera.main;
            var props = Resources.Load<HighlandProps>("HighlandProps");
            // HighlandScenery put the gradient sky on the camera; tint a copy and give the original back on exit.
            if (camera && props && props.sky && camera.TryGetComponent(out skybox) && skybox.material == props.sky)
            {
                clearSky = props.sky;
                sky = new Material(clearSky) { name = "Bergland weather sky" };
                top = clearSky.GetColor("_Top");
                horizon = clearSky.GetColor("_Horizon");
                bottom = clearSky.GetColor("_Bottom");
                sunGlowColor = clearSky.GetColor("_SunColor");
                sunGlow = clearSky.GetFloat("_SunGlow");
                skybox.material = sky;
            }
            var shader = Resources.Load<Shader>("WeatherParticles");
            if (rain) rain.Play();
            else if (shader) rain = MakeRain(rainMaterial = new Material(shader) { name = "Bergland rain" });
        }

        void OnDisable()
        {
            if (skybox && sky && skybox.material == sky) skybox.material = clearSky;
            if (sky) Destroy(sky);
            sky = null;
            Shader.SetGlobalVector(GlobalTint, Vector4.zero);
            baseline?.Restore(true);
            baseline = null;
            if (rain) rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            AtmosphericPerspective.Apply();
        }

        void OnDestroy()
        {
            if (rainMaterial) Destroy(rainMaterial);
        }

        void LateUpdate()
        {
            var camera = Camera.main;
            if (!camera || baseline == null) return;
            Vector3 eye = camera.transform.position;
            if (Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + .25f;
                float knot = Knot(eye - Offset);
                targetRain = Rain(knot);
                targetDusk = Dusk(knot);
                sheltered = Physics.Raycast(eye + Vector3.up * .35f, Vector3.up, 16f, ~0, QueryTriggerInteraction.Ignore);
            }
            float blend = snap ? 1 : 1 - Mathf.Exp(-Time.unscaledDeltaTime * 1.2f);
            rainWeight = Mathf.Lerp(rainWeight, targetRain, blend);
            duskWeight = Mathf.Lerp(duskWeight, targetDusk, blend);
            float r = rainWeight, d = duskWeight;

            Color Mix(Color clear, Color dusk, Color wet) => Color.Lerp(Color.Lerp(clear, dusk, d), wet, r);
            if (baseline.Sun)
            {
                var sun = baseline.Sun;
                var low = Quaternion.Euler(12, baseline.SunRotation.eulerAngles.y, 0);
                sun.transform.rotation = Quaternion.Slerp(baseline.SunRotation, low, d);
                sun.color = Mix(baseline.SunColor, DuskSun, RainSun);
                sun.intensity = baseline.SunIntensity * Mathf.Lerp(Mathf.Lerp(1, .85f, d), .42f, r);
            }
            RenderSettings.ambientSkyColor = Mix(baseline.SkyAmbient, DuskAmbient, RainAmbient);
            RenderSettings.fogColor = Mix(baseline.Fog, DuskFog, RainFog);
            // shortcut: clear fog distances are captured on entry; a view-distance change mid-ride applies after leaving.
            RenderSettings.fogStartDistance = Mathf.Lerp(Mathf.Lerp(baseline.FogStart, baseline.FogStart * .8f, d), 30, r);
            RenderSettings.fogEndDistance = Mathf.Lerp(Mathf.Lerp(baseline.FogEnd, baseline.FogEnd * .8f, d),
                Mathf.Min(baseline.FogEnd, 420), r);
            // Highland.shader bakes its light; tint those facets with the weather (alpha 0 = untouched).
            Color tint = Color.Lerp(Color.Lerp(Color.white, new Color(1, .84f, .76f), d), new Color(.66f, .69f, .80f), r);
            Shader.SetGlobalVector(GlobalTint, new Vector4(tint.r, tint.g, tint.b, 1));
            if (sky)
            {
                sky.SetColor("_Top", Mix(top, DuskTop, RainTop));
                sky.SetColor("_Horizon", Mix(horizon, DuskHorizon, RainHorizon));
                sky.SetColor("_Bottom", Mix(bottom, DuskBottom, RainBottom));
                sky.SetColor("_SunColor", Mix(sunGlowColor, DuskSun, RainSun));
                sky.SetFloat("_SunGlow", Mathf.Lerp(Mathf.Lerp(sunGlow, .9f, d), 0, r));
            }
            if (rain)
            {
                // Lead the emitter by the camera's own motion so a moving train stays under the shower.
                Vector3 velocity = snap ? Vector3.zero : (eye - lastEye) / Mathf.Max(Time.deltaTime, .001f);
                rain.transform.position = eye + Vector3.up * 9 + Vector3.ClampMagnitude(velocity, 30) * .6f - Wind * 4;
                var emission = rain.emission;
                emission.rateOverTime = r < .03f || sheltered ? 0 : 900 * r;
            }
            lastEye = eye;
            snap = false;
        }

        // Nearest point on any line, as a main-line knot. A branch maps onto the knots it bypasses.
        static float Knot(Vector3 local)
        {
            float best = float.MaxValue, knot = 0;
            for (int line = 0; line < Lines.Length; line++)
            {
                var path = Lines[line];
                for (int i = 0; i < path.Length; i += 4)
                {
                    float dx = path[i].x - local.x, dz = path[i].z - local.z;
                    if (dx * dx + dz * dz >= best) continue;
                    best = dx * dx + dz * dz;
                    float t = (float)i / (path.Length - 1);
                    knot = line == 0 ? (float)i / Samples :
                        line == 1 ? Mathf.Lerp(FirstFork, FirstMerge, t) : Mathf.Lerp(SecondFork, SecondMerge, t);
                }
            }
            return knot;
        }

        static float Ramp(float k, float a, float b, float c, float d) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, k)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(c, d, k)));

        static Color Hex(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);

        // Same streaks as the campaign rain (WeatherPresentation), without its LevelWeather dependency.
        ParticleSystem MakeRain(Material material)
        {
            var node = new GameObject("Bergland rain");
            node.transform.SetParent(transform, false);
            var system = node.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.68f, 1.16f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(17f, 23f);
            main.startSize = new ParticleSystem.MinMaxCurve(.036f, .071f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.57f, .69f, .87f, .42f), new Color(.82f, .91f, 1f, .66f));
            main.maxParticles = 2400;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(36f, 36f, .6f);
            shape.rotation = new Vector3(90f, 0f, 0f);
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = Wind.x * 4;
            velocity.y = 0;
            velocity.z = Wind.z * 4;
            var emission = system.emission;
            emission.rateOverTime = 0f;
            var renderer = node.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.sharedMaterial = material;
            renderer.velocityScale = .030f;
            renderer.lengthScale = 1.6f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Snowfall.StopAtSurfaces(system);
            system.Play();
            return system;
        }
    }
}
