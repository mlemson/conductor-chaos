using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ConductorChaos.Nature
{
    // Camera-relative particles and audio. Shared gameplay reads only the level's authored weather.
    internal sealed class WeatherPresentation
    {
        internal sealed class Lighting
        {
            internal readonly Material Sky = RenderSettings.skybox;
            internal readonly Color Fog = RenderSettings.fogColor, SkyAmbient = RenderSettings.ambientSkyColor,
                MiddleAmbient = RenderSettings.ambientEquatorColor, GroundAmbient = RenderSettings.ambientGroundColor;
            internal readonly AmbientMode AmbientMode = RenderSettings.ambientMode;
            internal readonly FogMode FogMode = RenderSettings.fogMode;
            internal readonly bool FogOn = RenderSettings.fog;
            internal readonly float FogStart = RenderSettings.fogStartDistance, FogEnd = RenderSettings.fogEndDistance;
            internal readonly Light Sun;
            internal readonly Quaternion SunRotation;
            internal readonly Color SunColor;
            internal readonly float SunIntensity;

            public Lighting()
            {
                Sun = RenderSettings.sun;
                if (!Sun)
                    foreach (Light light in Object.FindObjectsByType<Light>())
                        if (light.type == LightType.Directional && light.isActiveAndEnabled)
                        {
                            Sun = light;
                            break;
                        }
                SunRotation = Sun ? Sun.transform.rotation : Quaternion.identity;
                SunColor = Sun ? Sun.color : Color.white;
                SunIntensity = Sun ? Sun.intensity : 1f;
            }

            internal void Restore(bool activeScene)
            {
                if (Sun)
                {
                    Sun.transform.rotation = SunRotation;
                    Sun.color = SunColor;
                    Sun.intensity = SunIntensity;
                }
                if (!activeScene) return;
                RenderSettings.skybox = Sky;
                RenderSettings.ambientMode = AmbientMode;
                RenderSettings.ambientSkyColor = SkyAmbient;
                RenderSettings.ambientEquatorColor = MiddleAmbient;
                RenderSettings.ambientGroundColor = GroundAmbient;
                RenderSettings.fog = FogOn;
                RenderSettings.fogMode = FogMode;
                RenderSettings.fogColor = Fog;
                RenderSettings.fogStartDistance = FogStart;
                RenderSettings.fogEndDistance = FogEnd;
            }
        }

        private readonly LevelWeather weather;
        private readonly Lighting baseline;
        private readonly GameObject root;
        private readonly Material sky, rainMaterial, splashMaterial, boltMaterial;
        private readonly List<MeshRenderer> fairWeatherClouds = new();
        private readonly ParticleSystem rain, splashes;
        private readonly AudioSource rainAudio, thunder;
        private readonly AudioClip rainClip, thunderClip;
        private readonly LineRenderer[] bolts;
        private readonly float lightLevel;
        private readonly Color skyAmbient, middleAmbient;
        private float nextCoverCheck, nextSplash, nextCameraCheck;
        private float flash;
        private Camera camera;
        private CameraClearFlags originalClearFlags;
        private Color originalBackground;
        private Skybox cameraSkybox;
        private Material originalCameraSky;
        private bool sheltered, visibleStrike;
        private int lastCycle = -1;
        private const float StormCycle = 29f, FlashLength = .75f;

        internal WeatherPresentation(LevelWeather weather, Lighting baseline)
        {
            this.weather = weather;
            this.baseline = baseline;
            root = new GameObject("Weather · local presentation");
            root.transform.SetParent(weather.transform, false);

            bool storm = weather.IsStorm, wet = weather.IsWet, dusk = weather.Dusk;
            Color top = Tint(storm ? 0x252743 : wet ? 0x506783 : 0x433765);
            Color horizon = Tint(storm ? 0x666E87 : wet ? 0x8E9EAB : 0xF1A484);
            Color ground = Tint(storm ? 0x52596D : wet ? 0x6E8295 : 0x885F83);
            if (dusk && wet)
            {
                horizon = Color.Lerp(horizon, Tint(0xE29A8C), storm ? .31f : .56f);
                top = Color.Lerp(top, Tint(0x433765), .48f);
            }
            Color sunlight = Tint(dusk ? 0xFFD09A : storm ? 0xCFD9FF : 0xDEE9F6);
            skyAmbient = Tint(storm ? 0x666C99 : wet ? 0x8FA2BF : 0xA289B3);
            middleAmbient = Color.Lerp(horizon, ground, .48f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = skyAmbient;
            RenderSettings.ambientEquatorColor = middleAmbient;
            RenderSettings.ambientGroundColor = ground * .64f;
            RenderSettings.fogColor = Color.Lerp(horizon, ground, storm ? .32f : .18f);
            lightLevel = baseline.SunIntensity * (storm ? .44f : wet ? .68f : .90f);
            if (baseline.Sun)
            {
                baseline.Sun.intensity = lightLevel;
                baseline.Sun.color = sunlight;
                if (dusk)
                    baseline.Sun.transform.rotation = Quaternion.Euler(8f, baseline.SunRotation.eulerAngles.y, 0f);
            }

            var skyShader = Resources.Load<Shader>("WeatherSky");
            if (skyShader && skyShader.isSupported)
            {
                sky = new Material(skyShader) { name = "Route weather · sky" };
                sky.SetColor("_Zenith", top);
                sky.SetColor("_Horizon", horizon);
                sky.SetColor("_Below", ground);
                sky.SetColor("_SunTint", sunlight);
                sky.SetVector("_SunDirection", baseline.Sun ? -baseline.Sun.transform.forward : new Vector3(.71f, .14f, .69f));
                sky.SetFloat("_Cloudiness", storm ? .95f : wet ? .68f : .27f);
                sky.SetFloat("_SunDisk", dusk ? (storm ? .25f : 1f) : 0f);
                sky.SetVector("_Drift", new Vector4(weather.Wind.x, weather.Wind.z, storm ? .021f : .009f, 0f));
                RenderSettings.skybox = sky;
            }

            if (!wet) return;
            HideFairWeatherClouds();
            var fxShader = Resources.Load<Shader>("WeatherParticles");
            if (fxShader)
            {
                rainMaterial = NewMaterial(fxShader, "Rain · streaks", 0f);
                splashMaterial = NewMaterial(fxShader, "Rain · spray rings", 1f);
                rain = MakeRain();
                splashes = MakeSplashes();
                if (storm && weather.Lightning)
                {
                    boltMaterial = NewMaterial(fxShader, "Lightning · branches", 2f);
                    bolts = new[] { MakeBolt(1.1f), MakeBolt(.48f), MakeBolt(.32f) };
                }
            }

            rainClip = MakeWeatherSound(false);
            rainAudio = root.AddComponent<AudioSource>();
            rainAudio.clip = rainClip;
            rainAudio.loop = true;
            rainAudio.volume = 0f;
            rainAudio.Play();
            if (storm)
            {
                thunderClip = MakeWeatherSound(true);
                thunder = root.AddComponent<AudioSource>();
                thunder.playOnAwake = false;
            }
        }

        internal void Tick()
        {
            float now = Time.unscaledTime;
            if (now >= nextCameraCheck)
            {
                UseCamera(Camera.main);
                nextCameraCheck = now + .35f;
            }
            if (!camera || !weather.IsWet) return;
            Vector3 eye = camera.transform.position;
            if (now >= nextCoverCheck)
            {
                nextCoverCheck = now + .2f;
                sheltered = Physics.Raycast(eye + Vector3.up * .35f, Vector3.up, 16f, ~0, QueryTriggerInteraction.Ignore);
            }

            var manager = NetworkManager.Singleton;
            double time = manager && manager.IsListening ? manager.ServerTime.Time : Time.timeSinceLevelLoad;
            float gust = weather.IsStorm ? Mathf.SmoothStep(.68f, 1.35f, .5f + .5f * Mathf.Sin((float)(time * .23))) : .8f;
            float strength = gust * weather.RainIntensity * (sheltered ? .095f : 1f);
            if (rain)
            {
                Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
                rain.transform.position = eye + Vector3.up * 9f + forward * 5f - weather.Wind * 4f;
                var emission = rain.emission;
                emission.rateOverTime = (weather.IsStorm ? 1320f : 800f) * strength;
                var velocity = rain.velocityOverLifetime;
                Vector3 drift = weather.Wind * gust * (weather.IsStorm ? 9f : 4f);
                velocity.x = drift.x;
                velocity.z = drift.z;
                if (!sheltered && now >= nextSplash)
                {
                    nextSplash = now + .05f / strength;
                    EmitSplash(eye, forward);
                }
            }
            if (rainAudio) rainAudio.volume = Mathf.Lerp(rainAudio.volume, .20f * strength, Time.unscaledDeltaTime * 3f);
            if (weather.IsStorm) TickThunder(time);
        }

        private void UseCamera(Camera next)
        {
            if (camera == next) return;
            if (camera)
            {
                camera.clearFlags = originalClearFlags;
                camera.backgroundColor = originalBackground;
                if (cameraSkybox) cameraSkybox.material = originalCameraSky;
            }

            camera = next;
            cameraSkybox = null;
            originalCameraSky = null;
            if (!camera) return;
            originalClearFlags = camera.clearFlags;
            originalBackground = camera.backgroundColor;
            camera.clearFlags = sky ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = RenderSettings.fogColor;
            if (sky && camera.TryGetComponent<Skybox>(out var localSky))
            {
                cameraSkybox = localSky;
                originalCameraSky = localSky.material;
                localSky.material = sky;
            }
        }

        private void HideFairWeatherClouds()
        {
            foreach (var sceneRoot in weather.gameObject.scene.GetRootGameObjects())
            {
                if (sceneRoot.name != "PaintedProps") continue;
                var clouds = sceneRoot.transform.Find("Sky");
                if (!clouds) continue;
                foreach (var renderer in clouds.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!renderer.enabled) continue;
                    renderer.enabled = false;
                    fairWeatherClouds.Add(renderer);
                }
            }
        }

        private void TickThunder(double time)
        {
            int cycle = Mathf.FloorToInt((float)(time / StormCycle));
            float start = 8f + Mathf.Repeat(cycle * 6.71f, 13f);
            float elapsed = (float)(time - cycle * StormCycle) - start;
            if (cycle != lastCycle && elapsed >= 0f && elapsed <= .25f)
            {
                lastCycle = cycle;
                visibleStrike = bolts != null && !sheltered;
                if (visibleStrike) PlaceStrike(cycle);
                if (thunder)
                {
                    thunder.clip = thunderClip;
                    thunder.volume = sheltered ? .21f : .44f;
                    thunder.PlayDelayed(1.05f);
                }
            }
            if (bolts == null) return;
            float pulse = lastCycle == cycle && elapsed >= 0f && elapsed <= FlashLength && !sheltered
                ? Mathf.Sin(Mathf.Clamp01(elapsed / FlashLength) * Mathf.PI) : 0f;
            if (pulse == 0f && flash == 0f) return;
            flash = pulse;
            if (sky) sky.SetFloat("_Flash", pulse * .11f);
            if (baseline.Sun) baseline.Sun.intensity = lightLevel + pulse * .27f;
            RenderSettings.ambientSkyColor = Color.Lerp(skyAmbient, Tint(0xBCC8F8), pulse * .25f);
            RenderSettings.ambientEquatorColor = Color.Lerp(middleAmbient, Tint(0xBDC5DF), pulse * .15f);
            float alpha = Mathf.Clamp01(1f - elapsed / .24f) * pulse * 2.1f;
            boltMaterial.SetColor("_Tint", new Color(.84f, .90f, 1f, alpha));
            foreach (var branch in bolts) branch.enabled = visibleStrike && pulse > 0f && alpha > .01f;
        }

        private void PlaceStrike(int seed)
        {
            var random = new System.Random(seed * 107 + 5201);
            Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            Vector3 foot = camera.transform.position + forward * 240f + side * ((float)random.NextDouble() * 156f - 78f);
            Vector3 top = foot + Vector3.up * (camera.transform.forward.y > -.3f ? 88f : 44f);
            Vector3 end = foot - Vector3.up * 38f;
            WriteBolt(bolts[0], random, top, end, 13f);
            WriteBolt(bolts[1], random, bolts[0].GetPosition(2), end + side * 50f + Vector3.up * 28f, 7f);
            WriteBolt(bolts[2], random, bolts[0].GetPosition(4), end - side * 32f + Vector3.up * 16f, 5f);
        }

        private static void WriteBolt(LineRenderer line, System.Random random, Vector3 start, Vector3 end, float jaggedness)
        {
            line.positionCount = 8;
            line.SetPosition(0, start);
            line.SetPosition(7, end);
            for (int i = 1; i < 7; i++)
            {
                Vector3 offset = new((float)random.NextDouble() - .5f, 0f, (float)random.NextDouble() - .5f);
                line.SetPosition(i, Vector3.Lerp(start, end, i / 7f) + offset * jaggedness);
            }
        }

        private ParticleSystem MakeRain()
        {
            var system = Particles("Slanting rain", rainMaterial, ParticleSystemRenderMode.Stretch);
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.68f, 1.16f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(17f, 23f);
            main.startSize = new ParticleSystem.MinMaxCurve(.036f, .071f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.57f, .69f, .87f, .42f), new Color(.82f, .91f, 1f, .66f));
            main.maxParticles = 2400;
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(32f, 32f, .6f);
            shape.rotation = new Vector3(90f, 0f, 0f);
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.velocityScale = .030f;
            renderer.lengthScale = 1.6f;
            renderer.cameraVelocityScale = 0f;
            var emission = system.emission;
            emission.rateOverTime = 0f;
            Snowfall.StopAtSurfaces(system);
            system.Play();
            return system;
        }

        private ParticleSystem MakeSplashes()
        {
            var system = Particles("Platform spray", splashMaterial, ParticleSystemRenderMode.HorizontalBillboard);
            var main = system.main;
            main.startLifetime = .31f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(.18f, .38f);
            main.startColor = new Color(.67f, .82f, .97f, .70f);
            main.maxParticles = 80;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .2f, 1f, 1f));
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(.8f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            system.Play();
            return system;
        }

        private ParticleSystem Particles(string name, Material material, ParticleSystemRenderMode mode)
        {
            var node = new GameObject(name);
            node.transform.SetParent(root.transform, false);
            var system = node.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var renderer = node.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = mode;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }

        private void EmitSplash(Vector3 eye, Vector3 forward)
        {
            Vector2 sample = Random.insideUnitCircle * 11f;
            Vector3 above = eye + forward * 7f + new Vector3(sample.x, 12f, sample.y);
            if (Physics.Raycast(above, Vector3.down, out var hit, 34f, ~0, QueryTriggerInteraction.Ignore) && hit.normal.y > .72f)
                splashes.Emit(new ParticleSystem.EmitParams { position = hit.point + Vector3.up * .024f }, 1);
        }

        private LineRenderer MakeBolt(float width)
        {
            var node = new GameObject("Lightning branch");
            node.transform.SetParent(root.transform, false);
            var line = node.AddComponent<LineRenderer>();
            line.enabled = false;
            line.sharedMaterial = boltMaterial;
            line.startWidth = width;
            line.endWidth = width * .18f;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static Material NewMaterial(Shader shader, string name, float shape)
        {
            var material = new Material(shader) { name = name };
            material.SetFloat("_Shape", shape);
            return material;
        }

        private static Color Tint(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);

        private static AudioClip MakeWeatherSound(bool thunder)
        {
            const int rate = 22050;
            float duration = thunder ? 4.0f : 5.0f;
            var samples = new float[(int)(rate * duration)];
            var random = new System.Random(thunder ? 281 : 713);
            float low = 0f, smoothed = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float time = (float)i / rate;
                float noise = (float)random.NextDouble() * 2f - 1f;
                low = Mathf.Lerp(low, noise, thunder ? .019f : .115f);
                smoothed = Mathf.Lerp(smoothed, low, .053f);
                if (thunder)
                {
                    float envelope = Mathf.Clamp01(time * 12f) * (1f - time / duration) * Mathf.Exp(-time * .64f);
                    samples[i] = Mathf.Clamp((low * 1.9f + smoothed * 2.3f) * envelope, -.8f, .8f);
                }
                else
                {
                    float seam = Mathf.Clamp01(Mathf.Min(time, duration - time) * 30f);
                    samples[i] = (noise * .14f + low * .51f + smoothed * .38f) * seam;
                }
            }
            var clip = AudioClip.Create(thunder ? "Distant thunder" : "Rain bed", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        internal void Close(bool activeScene)
        {
            UseCamera(null);
            foreach (var cloud in fairWeatherClouds)
                if (cloud) cloud.enabled = true;
            baseline.Restore(activeScene);
            root.SetActive(false);
            Object.Destroy(root);
            Object.Destroy(sky);
            Object.Destroy(rainMaterial);
            Object.Destroy(splashMaterial);
            Object.Destroy(boltMaterial);
            Object.Destroy(rainClip);
            Object.Destroy(thunderClip);
        }
    }
}
