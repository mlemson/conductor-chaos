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
        private const string Preference = "ChaosUI.DistanceDetail";
        private const float TanHalfReferenceFov = .5773503f;
        private readonly List<LODGroup> groups = new();
        private readonly List<Mesh> trackMeshes = new();
        private Material trackMaterial;
        internal static bool Enabled => PlayerPrefs.GetInt(Preference, 1) != 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        internal static void SetEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(Preference, enabled ? 1 : 0);
            foreach (var detail in FindObjectsByType<DistanceDetail>())
                foreach (var group in detail.groups)
                    if (group) group.ForceLOD(enabled ? -1 : 0);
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

            AddGroup(owner.gameObject, (44f, originals),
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
            float previousHeight = 1f;
            for (int i = 0; i < lods.Length; i++)
            {
                float distance = levels[i].Distance;
                float height = distance > 0f ? Mathf.Min(.95f, previousHeight - .001f, projectedSize / distance) : 0f;
                // Convert a fade that starts at 80% of the switch distance to Unity's screen-height range.
                float fadeStart = distance > 0f ? Mathf.Min(previousHeight, projectedSize / (.8f * distance)) : height;
                lods[i].screenRelativeTransitionHeight = height;
                lods[i].fadeTransitionWidth = Mathf.Clamp01((fadeStart - height) / (previousHeight - height));
                previousHeight = height;
            }
            group.SetLODs(lods);
            group.ForceLOD(Enabled ? -1 : 0);
            groups.Add(group);
        }

        private void OnDestroy()
        {
            foreach (var mesh in trackMeshes) Destroy(mesh);
            Destroy(trackMaterial);
        }
    }
}
