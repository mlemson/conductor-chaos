using System.Collections.Generic;
using System.Linq;
using ConductorChaos.Track;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ConductorChaos.EditorTools
{
    internal static class ExistingTrackTerrain
    {
        const string Menu = "Conductor Chaos/Art/Track/";
        const string RepairName = "Vrijmaken van geselecteerde rails";
        const string TrackPrefabs = "Assets/Art/Prefabs/Track/";
        // The rail top is 15 cm above the sleepers. Expose some of the sleeper sides as well.
        const float BuriedClearance = .15f, RepairedClearance = .25f;
        const float HalfWidth = 1.75f, Shoulder = 1.5f, SampleSpacing = .5f;

        [MenuItem(Menu + "Controleer bestaande rails")]
        static void CheckScene()
        {
            var scene = SceneManager.GetActiveScene();
            var findings = FindBuried(scene.GetRootGameObjects(), TerrainsIn(scene)).Select(track => track.Object).ToArray();
            Selection.objects = findings;
            Debug.Log(findings.Length == 0
                ? $"{scene.name}: geen ingegraven rails op Unity Terrain gevonden."
                : $"{scene.name}: {findings.Length} ingegraven railstukken geselecteerd in de Hierarchy.");
        }

        [MenuItem(Menu + RepairName, true)]
        static bool CanRepairSelection() => !EditorApplication.isPlayingOrWillChangePlaymode && Selection.gameObjects.Length > 0;

        [MenuItem(Menu + RepairName)]
        static void RepairSelection()
        {
            var scene = SceneManager.GetActiveScene();
            int repaired = Repair(scene, Selection.gameObjects.Where(go => go.scene == scene));
            Debug.Log($"{scene.name}: terrein aangepast onder {repaired} geselecteerde railstukken.");
        }

        static Terrain[] TerrainsIn(Scene scene) => Terrain.activeTerrains
            .Where(terrain => terrain.gameObject.scene == scene && terrain.terrainData != null).ToArray();

        static IEnumerable<(GameObject Object, Vector3[] Points, bool[] Buried)> FindBuried(
            IEnumerable<GameObject> roots, Terrain[] terrains)
        {
            foreach (var transform in roots.SelectMany(root => root.GetComponentsInChildren<Transform>()).Distinct())
            {
                var instance = transform.gameObject;
                var piece = instance.GetComponent<TrackPiece>();
                if (!piece && PrefabUtility.IsAnyPrefabInstanceRoot(instance) &&
                    PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(instance).StartsWith(TrackPrefabs))
                {
                    // Old scenery instances can have a removed TrackPiece override.
                    var prefab = PrefabUtility.GetCorrespondingObjectFromSource(instance);
                    if (prefab) piece = prefab.GetComponent<TrackPiece>();
                }
                if (!piece || !piece.HasSockets || piece.name.Contains("Bridge") ||
                    piece.name.Contains("Ramp") || piece.name.Contains("Hill"))
                    continue;

                int steps = Mathf.Max(1, Mathf.CeilToInt(piece.Length / SampleSpacing));
                var points = new Vector3[steps + 1];
                var buried = new bool[steps + 1];
                for (int i = 0; i <= steps; i++)
                {
                    piece.Evaluate(i / (float)steps, out var point, out var direction);
                    if (piece.transform != transform)
                    {
                        point = transform.TransformPoint(piece.transform.InverseTransformPoint(point));
                        direction = transform.TransformDirection(piece.transform.InverseTransformDirection(direction));
                    }
                    points[i] = point;
                    var side = Vector3.Cross(transform.up, direction).normalized;
                    buried[i] = BuriedAt(point, terrains) ||
                                BuriedAt(point + side * 1.5f, terrains) ||
                                BuriedAt(point - side * 1.5f, terrains);
                }

                if (buried.Contains(true)) yield return (instance, points, buried);
            }
        }

        static bool BuriedAt(Vector3 point, Terrain[] terrains)
        {
            foreach (var terrain in terrains)
            {
                var local = point - terrain.transform.position;
                var data = terrain.terrainData;
                if (local.x < 0f || local.z < 0f || local.x > data.size.x || local.z > data.size.z) continue;
                int x = Mathf.Min(data.holesResolution - 1, (int)(local.x / data.size.x * data.holesResolution));
                int z = Mathf.Min(data.holesResolution - 1, (int)(local.z / data.size.z * data.holesResolution));
                if (!data.IsHole(x, z) && terrain.SampleHeight(point) > local.y - BuriedClearance + .01f)
                    return true;
            }
            return false;
        }

        internal static int Repair(Scene scene, IEnumerable<GameObject> roots)
        {
            var allTerrains = Terrain.activeTerrains;
            var terrains = TerrainsIn(scene);
            var cuts = new Dictionary<Terrain, Dictionary<Vector2Int, float>>();
            int repaired = 0;
            foreach (var (instance, points, buried) in FindBuried(roots, terrains))
            {
                bool changed = false;
                foreach (var terrain in terrains)
                {
                    if (allTerrains.Count(other => other.terrainData == terrain.terrainData) > 1)
                        continue;
                    if (!cuts.TryGetValue(terrain, out var heights))
                        cuts.Add(terrain, heights = new Dictionary<Vector2Int, float>());
                    for (int i = 1; i < points.Length; i++)
                        if (buried[i - 1] || buried[i])
                            changed |= CutSegment(terrain, points[i - 1], points[i], heights);
                }
                if (changed) repaired++;
                else Debug.LogWarning($"Kon terrein onder '{instance.name}' niet veilig verlagen.", instance);
            }

            if (repaired == 0) return 0;
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(RepairName);
            foreach (var (terrain, heights) in cuts)
            {
                if (heights.Count == 0) continue;
                var data = terrain.terrainData;
                int left = heights.Keys.Min(point => point.x), bottom = heights.Keys.Min(point => point.y);
                int right = heights.Keys.Max(point => point.x), top = heights.Keys.Max(point => point.y);
                var patch = data.GetHeights(left, bottom, right - left + 1, top - bottom + 1);
                foreach (var (point, height) in heights)
                    patch[point.y - bottom, point.x - left] = height;
                Undo.RegisterCompleteObjectUndo(data, RepairName);
                data.SetHeights(left, bottom, patch);
                EditorUtility.SetDirty(data);
            }
            return repaired;
        }

        static bool CutSegment(Terrain terrain, Vector3 start, Vector3 end, Dictionary<Vector2Int, float> heights)
        {
            var data = terrain.terrainData;
            var cell = data.heightmapScale;
            var a = start - terrain.transform.position;
            var b = end - terrain.transform.position;
            var delta = new Vector2(b.x - a.x, b.z - a.z);
            // Include the heightmap samples Unity interpolates under the edges of the sleepers.
            float flatWidth = HalfWidth + Mathf.Max(cell.x, cell.z);
            float radius = flatWidth + Shoulder;
            int last = data.heightmapResolution - 1;
            int left = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, b.x) - radius) / cell.x));
            int right = Mathf.Min(last, Mathf.FloorToInt((Mathf.Max(a.x, b.x) + radius) / cell.x));
            int bottom = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, b.z) - radius) / cell.z));
            int top = Mathf.Min(last, Mathf.FloorToInt((Mathf.Max(a.z, b.z) + radius) / cell.z));
            bool changed = false;
            for (int z = bottom; z <= top; z++)
                for (int x = left; x <= right; x++)
                {
                    var offset = new Vector2(x * cell.x - a.x, z * cell.z - a.z);
                    float t = delta.sqrMagnitude > .0001f ? Mathf.Clamp01(Vector2.Dot(offset, delta) / delta.sqrMagnitude) : 0f;
                    float distance = (offset - t * delta).magnitude;
                    if (distance >= radius) continue;

                    float original = data.GetHeight(x, z);
                    float target = Mathf.Max(0f, Mathf.Lerp(a.y, b.y, t) - RepairedClearance);
                    if (original - target < .01f) continue;
                    float blend = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flatWidth, radius, distance));
                    float height = Mathf.Lerp(original, target, blend) / data.size.y;
                    var point = new Vector2Int(x, z);
                    if (!heights.TryGetValue(point, out float previous) || height < previous)
                        heights[point] = height;
                    changed = true;
                }
            return changed;
        }
    }
}
