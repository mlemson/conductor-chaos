using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ConductorChaos.UI.Depot
{
    // The railway is a self-contained diorama. Static scenery is one mesh, the engine and coach follow
    // the same arc-length table as the sleepers. No physics, AudioListener or gameplay camera changes.
    internal sealed class ModelRailway : MonoBehaviour
    {
        internal const float Tilt = 42f, Centre = 42f;
        const float Width = 1152, Height = 716;
        internal static Vector3 Point(float x, float z) => new(x, 0, z);
        // Elevations are part of the centreline. Flat tangents at each platform keep the train level.
        static readonly Vector3[] Knots = {
            new(-503, 6,-255), new(-413, 6,-255), new(-318, 7,-281), new(-164,22,-202),
            new(-52,30,-213), new(48,46,-288), new(139,52,-298), new(269,61,-308),
            new(411,84,-193), new(447,96,-108), new(342,112,-39), new(364,127,33),
            new(434,135,102), new(350,141,161), new(259,135,147), new(140,113,80),
            new(21,86,66), new(-82,92,139), new(-216,105,192), new(-346,91,170),
            new(-428,65,21), new(-483,60,-13)
        };
        static readonly int[] Stations = { 1, 3, 6, 8, 13, 16, 18, 20 };
        internal static Vector3 Stop(int i) => Knots[Stations[i]];
        internal static Vector2 LabelAt(int i)
        {
            Vector3 p = Stop(i);
            float tilt = Tilt * Mathf.Deg2Rad;
            return new Vector2(Width / 2 + p.x, Height / 2 - p.z * Mathf.Sin(tilt) - (p.y-Centre)*Mathf.Cos(tilt));
        }

        internal sealed class Track
        {
            const int Steps = 32;
            readonly Vector3[] samples = new Vector3[(Knots.Length - 1) * Steps + 1];
            readonly float[] distances = new float[(Knots.Length - 1) * Steps + 1];
            internal float Length => distances[distances.Length - 1];
            internal float Station(int i) => distances[Stations[i] * Steps];

            internal Track()
            {
                samples[0] = Knots[0];
                for (int i = 0; i < Knots.Length - 1; i++)
                {
                    Vector3 a = Knots[Mathf.Max(0, i - 1)], b = Knots[i], c = Knots[i+1], d = Knots[Mathf.Min(i+2, Knots.Length-1)];
                    if (System.Array.IndexOf(Stations,i) >= 0) a.y = c.y;
                    if (System.Array.IndexOf(Stations,i+1) >= 0) d.y = b.y;
                    for (int j = 1; j <= Steps; j++)
                    {
                        int k = i * Steps + j;
                        float t = (float)j / Steps;
                        samples[k] = b + .5f*t*((c-a) + t*((2*a-5*b+4*c-d) + t*(3*(b-c)+d-a)));
                        distances[k] = distances[k-1] + Vector3.Distance(samples[k-1], samples[k]);
                    }
                }
            }

            internal Vector3 At(float s)
            {
                int i = System.Array.BinarySearch(distances, s);
                if (i >= 0) return samples[i];
                i = Mathf.Clamp(~i, 1, samples.Length - 1);
                return Vector3.Lerp(samples[i-1], samples[i], Mathf.InverseLerp(distances[i-1], distances[i], s));
            }
            internal Vector3 Direction(float s) => (At(s+3) - At(s-3)).normalized;
        }

        readonly Track track = new();
        readonly List<Mesh> owned = new();
        Material material;
        RenderTexture target;
        Texture2D shadows;
        Transform scene, engine, coach, mill;
        readonly Transform[] steam = new Transform[4];
        float start, distance, destination, elapsed, duration, clack;
        internal bool Moving => elapsed < duration;

        internal void Build(int station)
        {
            start = distance = track.Station(station) - (station == 0 ? 30 : 105);
            destination = track.Station(station);
            duration = .62f;
            var shader = Resources.Load<Shader>("DepotRailway");
            if (!shader) { Debug.LogError("Missing DepotRailway shader"); return; }
            material = new Material(shader);
            scene = new GameObject("Modelspoorbaan").transform;
            scene.position = new Vector3(0, -8000 + Centre, 0);
            var cam = scene.gameObject.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = Height / 2;
            cam.transform.rotation = Quaternion.Euler(Tilt, 0, 0);
            cam.transform.position -= cam.transform.forward * 1000;
            cam.nearClipPlane = 5;
            cam.farClipPlane = 2000;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = DepotUi.Rail;
            cam.cullingMask = 1 << 5; // UI
            cam.allowHDR = false;
            cam.useOcclusionCulling = false;
            target = new RenderTexture(1728, 1074, 24) { name = "Modelspoorbaan", filterMode = FilterMode.Bilinear };
            cam.aspect = Width / Height;
            cam.targetTexture = target;
            var raw = gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.texture = target;
            var model = new RailwayScenery();
            model.Landscape(track);
            shadows = model.ShadowTexture();
            material.SetTexture("_Relief", shadows);
            Part("Table", model.Finish());
            model.Vehicle(true);
            engine = Part("Loc", model.Finish());
            model.Vehicle(false);
            coach = Part("Wagon", model.Finish());
            model.Sails();
            mill = Part("Molen", model.Finish());
            model.Puff();
            Mesh puff = model.Finish();
            for (int i = 0; i < steam.Length; i++) steam[i] = Part("Stoom", puff);
            Pose();
        }

        Transform Part(string title, Mesh mesh)
        {
            if (!owned.Contains(mesh)) owned.Add(mesh);
            var go = new GameObject(title) { layer = 5 };
            go.transform.SetParent(scene, true);
            go.transform.position = new Vector3(0, -8000, 0);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        internal void Travel(int station)
        {
            float end = track.Station(station);
            if (destination == end) return;
            start = distance;
            destination = end;
            duration = Mathf.Clamp(.58f + Mathf.Abs(end-start) / 795, .72f, 3.65f);
            elapsed = clack = 0;
            ChaosSounds.Play(CartoonFoley.Cue.Toot, .42f);
        }

        void Update()
        {
            if (Moving)
            {
                elapsed = Mathf.Min(duration, elapsed + Time.unscaledDeltaTime);
                float next = Mathf.SmoothStep(start, destination, elapsed / duration);
                clack += Mathf.Abs(next - distance);
                distance = next;
                if (!Moving) ChaosSounds.Play(CartoonFoley.Cue.Arrive, .36f);
                else if (clack >= 92) { clack %= 92; ChaosSounds.Play(CartoonFoley.Cue.Rails, .22f); }
            }
            if (engine) Pose();
        }

        void Pose()
        {
            Vector3 origin = new(0, -8000, 0);
            Place(engine, distance);
            Place(coach, distance - 55);
            mill.position = origin + RailwayScenery.Hub;
            mill.rotation = Quaternion.AngleAxis(Time.unscaledTime * 29, Vector3.forward);
            for (int i = 0; i < steam.Length; i++)
            {
                float t = Mathf.Repeat(Time.unscaledTime * (Moving ? 1.15f : .52f) + i * .25f, 1);
                steam[i].position = engine.TransformPoint(16, 36 + t * 38, 0) - engine.right * t * (Moving ? 52 : 20);
                steam[i].localScale = Vector3.one * (Mathf.Sin(t * Mathf.PI) * 7 + .25f);
            }
            void Place(Transform part, float s)
            {
                // Fit to both axles at a crest. The carriage follows a separate stretch of the rail.
                var front = track.At(s+16);
                var rear = track.At(s-16);
                Vector3 tangent = (front-rear).normalized;
                Vector3 side = Vector3.Cross(tangent,Vector3.up).normalized;
                part.position = origin + (front+rear)*.5f;
                part.rotation = Quaternion.LookRotation(side,Vector3.Cross(side,tangent));
            }
        }

        void OnDisable() { if (scene) scene.gameObject.SetActive(false); }
        void OnEnable() { if (scene) scene.gameObject.SetActive(true); }
        void OnDestroy()
        {
            if (scene) Destroy(scene.gameObject);
            if (target) { target.Release(); Destroy(target); }
            if (shadows) Destroy(shadows);
            if (material) Destroy(material);
            foreach (var mesh in owned) Destroy(mesh);
        }
    }
}
