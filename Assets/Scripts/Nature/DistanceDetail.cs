using System;
using System.Collections.Generic;
using System.Linq;
using ConductorChaos.Track;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ConductorChaos.Nature
{
    internal sealed class DistanceDetail : MonoBehaviour
    {
        private const string Preference = "ChaosUI.DetailDistance";
        private const string PreviousPreference = "ChaosUI.DistanceDetail";
        private const int DefaultDistance = 110;
        private const int Step = 10;
        internal const int MinimumDistance = 40;
        internal const int FullDetail = 260;
        private const float TrackReferenceDistance = 44f;
        private const float TanHalfReferenceFov = .5773503f;
        private readonly List<(LODGroup Group, float ProjectedSize, float[] Distances, LOD[] Lods)> groups = new();
        private readonly List<Mesh> trackMeshes = new();
        private Material trackMaterial;
        internal static int Distance => Mathf.Clamp(PlayerPrefs.GetInt(Preference,
            PlayerPrefs.GetInt(PreviousPreference, 1) == 0 ? FullDetail : DefaultDistance), MinimumDistance, FullDetail);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        internal static int SetSliderValue(float value)
        {
            int distance = Step * Mathf.RoundToInt(Mathf.Lerp(MinimumDistance, FullDetail, value) / Step);
            if (distance == Distance) return distance;

            PlayerPrefs.SetInt(Preference, distance);
            foreach (var detail in FindObjectsByType<DistanceDetail>())
                foreach (var (group, projectedSize, distances, lods) in detail.groups)
                    if (group) ApplyDistance(group, projectedSize, distances, lods, distance);
            return distance;
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!AtmosphericPerspective.IsGameScene(scene) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;
            var roots = scene.GetRootGameObjects();
            var owner = new GameObject("Distance detail");
            SceneManager.MoveGameObjectToScene(owner, scene);
            owner.AddComponent<DistanceDetail>().Build(roots);
        }

        private void Build(GameObject[] roots)
        {
            var shader = Resources.Load<Shader>("ForestDistance");
            if (shader && shader.isSupported) trackMaterial = new Material(shader) { name = "Track distance material" };

            foreach (var root in roots)
            {
                var forest = root.name == "PaintedProps" ? root.transform.Find("Trees") : null;
                if (forest && trackMaterial) forest.gameObject.AddComponent<ForestDistanceDetail>().Build(shader, this);

                foreach (var item in root.GetComponentsInChildren<Transform>())
                {
                    if (IsSmallPlant(item.name))
                    {
                        AddPlant(item);
                        continue;
                    }
                    if (trackMaterial && TrackDistanceMesh.IsSupported(item))
                        AddTrack(item);
                }
            }
        }

        // These are the small, mesh-based plants already used by the campaign and Prop Painter.
        private static bool IsSmallPlant(string name) =>
            name.StartsWith("Grass_Tuft", StringComparison.Ordinal) ||
            name.StartsWith("Flower_", StringComparison.Ordinal) ||
            name.StartsWith("Fern_", StringComparison.Ordinal) ||
            name.StartsWith("Desert_GrassTuft", StringComparison.Ordinal) ||
            name.StartsWith("Desert_Scrub", StringComparison.Ordinal);

        private static bool HasOwnGroup(Transform owner) =>
            owner.GetComponentInParent<LODGroup>() || owner.GetComponentInChildren<LODGroup>();

        private static Renderer[] VisibleMeshes(Transform owner) =>
            owner.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.enabled).ToArray();

        private void AddPlant(Transform owner)
        {
            if (HasOwnGroup(owner)) return;
            var originals = VisibleMeshes(owner);
            if (originals.Length > 0) AddGroup(owner.gameObject, (72f, originals));
        }

        private void AddTrack(Transform owner)
        {
            if (HasOwnGroup(owner)) return;
            var originals = VisibleMeshes(owner);
            if (originals.Length == 0 ||
                !TrackDistanceMesh.TryBuild(owner, originals, out var middle, out var far))
                return;

            AddGroup(owner.gameObject, (TrackReferenceDistance, originals),
                (125f, new Renderer[] { CreateTrackRenderer(owner, "Track LOD 1", middle) }),
                (0f, new Renderer[] { CreateTrackRenderer(owner, "Track LOD 2", far) }));
        }

        private MeshRenderer CreateTrackRenderer(Transform owner, string name, Mesh mesh)
        {
            trackMeshes.Add(mesh);
            var proxy = new GameObject(name) { layer = owner.gameObject.layer };
            proxy.transform.SetParent(owner, false);
            proxy.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = proxy.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = trackMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        internal void AddGroup(GameObject owner, params (float Distance, Renderer[] Renderers)[] levels)
        {
            var group = owner.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.CrossFade;
            group.animateCrossFading = false;
            var lods = new LOD[levels.Length];
            for (int i = 0; i < levels.Length; i++) lods[i] = new LOD(1f / (i + 1), levels[i].Renderers);
            group.SetLODs(lods);
            group.RecalculateBounds();

            float scale = Mathf.Max(Mathf.Abs(owner.transform.lossyScale.x), Mathf.Abs(owner.transform.lossyScale.y),
                Mathf.Abs(owner.transform.lossyScale.z));
            float projectedSize = group.size * scale * QualitySettings.lodBias / (2f * TanHalfReferenceFov);
            var distances = levels.Select(level => level.Distance).ToArray();
            ApplyDistance(group, projectedSize, distances, lods, Distance);
            groups.Add((group, projectedSize, distances, lods));
        }

        private static void ApplyDistance(LODGroup group, float projectedSize, float[] distances, LOD[] lods, int distance)
        {
            if (distance == FullDetail)
            {
                group.ForceLOD(0);
                return;
            }

            // The slider is calibrated to the first track transition. Preserve the relative spacing for other LODs.
            float distanceScale = distance / TrackReferenceDistance;
            float previousHeight = 1f;
            for (int i = 0; i < lods.Length; i++)
            {
                float cutoff = distances[i] * distanceScale;
                float height = cutoff > 0f ? Mathf.Min(Mathf.Min(.95f, previousHeight - .001f), projectedSize / cutoff) : 0f;
                // Convert a fade that starts at 80% of the switch distance to Unity's screen-height range.
                float fadeStart = cutoff > 0f ? Mathf.Min(previousHeight, projectedSize / (.8f * cutoff)) : height;
                lods[i].screenRelativeTransitionHeight = height;
                lods[i].fadeTransitionWidth = Mathf.Clamp01((fadeStart - height) / (previousHeight - height));
                previousHeight = height;
            }
            group.SetLODs(lods);
            group.ForceLOD(-1);
        }

        private void OnDestroy()
        {
            foreach (var mesh in trackMeshes) Destroy(mesh);
            Destroy(trackMaterial);
        }
    }
}
