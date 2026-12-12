using System;
using System.Collections.Generic;
using ConductorChaos.Stations;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ConductorChaos.Editor
{
    // Compile-time references include the artwork in players, without copying assets.
    internal sealed class HighlandPropsImport : IPreprocessBuildWithReport
    {
        const string Output = "Assets/Resources/HighlandProps.asset";
        static readonly (string key, string path)[] Sources = {
            ("station", "Assets/Art/Prefabs/Station/Station_Building_Small.prefab"),
            ("snowStation", "Assets/Art/Prefabs/Station/Station_Building_Small_Snow.prefab"),
            ("bench", "Assets/Art/Prefabs/Station/Props/Prop_Bench.prefab"),
            ("lamp", "Assets/Art/Prefabs/Station/Props/Prop_LampPost.prefab"),
            ("planter", "Assets/Art/Prefabs/Station/Props/Prop_Planter.prefab"),
            ("cart", "Assets/Art/Prefabs/Station/Props/Prop_LuggageCart.prefab"),
            ("crate", "Assets/Art/Prefabs/Station/Props/Prop_CrateStack.prefab"),
            ("pine", "Assets/Art/Models/Environment/Trees/Tree_Pine_Medium_01.fbx"),
            ("snowPine", "Assets/Art/Models/Environment/Winter/Tree_Pine_Snow_Medium.fbx"),
            ("bush", "Assets/Art/Models/Environment/Trees/Bush_01.fbx"),
            ("rock", "Assets/Art/Models/Environment/Rocks/Rock_Medium_01.fbx"),
        };
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) => Rebuild();
        [InitializeOnLoadMethod] static void Initialize()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode) Rebuild();
            };
        }
        [MenuItem("Tools/Conductor Chaos/Art/Refresh Highland Props")]
        static void Rebuild()
        {
            var models = new List<HighlandProps.Model>();
            foreach (var source in Sources)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(source.path);
                if (!prefab) throw new BuildFailedException("Missing Highland art: " + source.path);
                var parts = new List<HighlandProps.Part>();
                foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (!filter.sharedMesh || !renderer || !renderer.enabled ||
                        filter.name.StartsWith("COL", StringComparison.OrdinalIgnoreCase)) continue;
                    bool hidden = false;
                    for (var node = filter.transform; node != prefab.transform && node; node = node.parent)
                        if (!node.gameObject.activeSelf) hidden = true;
                    if (hidden) continue;
                    var matrix = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    parts.Add(new HighlandProps.Part {
                        mesh = filter.sharedMesh, materials = renderer.sharedMaterials,
                        position = matrix.GetColumn(3), rotation = matrix.rotation, scale = matrix.lossyScale
                    });
                }
                if (parts.Count == 0) throw new BuildFailedException("No visible Highland art: " + source.path);
                models.Add(new HighlandProps.Model { key = source.key, parts = parts.ToArray() });
            }
            var catalog = AssetDatabase.LoadAssetAtPath<HighlandProps>(Output);
            if (!catalog)
            {
                catalog = ScriptableObject.CreateInstance<HighlandProps>();
                AssetDatabase.CreateAsset(catalog, Output);
            }
            catalog.models = models.ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }
    }
}
