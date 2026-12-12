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
            ("bench", "Assets/Art/Prefabs/Station/Props/Prop_Bench.prefab"),
            ("lamp", "Assets/Art/Prefabs/Station/Props/Prop_LampPost.prefab"),
            ("planter", "Assets/Art/Prefabs/Station/Props/Prop_Planter.prefab"),
            ("cart", "Assets/Art/Prefabs/Station/Props/Prop_LuggageCart.prefab"),
            ("crate", "Assets/Art/Prefabs/Station/Props/Prop_CrateStack.prefab"),
            ("pine", "Assets/Art/Models/Environment/Trees/Tree_Pine_Medium_01.fbx"),
            ("snowPine", "Assets/Art/Models/Environment/Winter/Tree_Pine_Snow_Medium.fbx"),
            ("bush", "Assets/Art/Models/Environment/Trees/Bush_01.fbx"),
            ("rock", "Assets/Art/Models/Environment/Rocks/Rock_Medium_01.fbx"),
            ("harbour", "Assets/Art/Prefabs/Station/Station_Building_Large.prefab"),
            ("forest", "Assets/Art/Prefabs/Station/Station_Building_Green.prefab"),
            ("ridge", "Assets/Art/Prefabs/Station/Station_Building.prefab"),
            ("summit", "Assets/Art/Prefabs/Station/Station_Building_Green_Snow.prefab"),
            ("shelter", "Assets/Art/Prefabs/Station/Props/Prop_Shelter.prefab"),
            ("winterShelter", "Assets/Art/Prefabs/Station/Props/Prop_Shelter_Snow.prefab"),
            ("timetable", "Assets/Art/Prefabs/Station/Props/Prop_Timetable.prefab"),
            ("booth", "Assets/Art/Prefabs/Station/Props/Prop_TicketBooth.prefab"),
            ("barrels", "Assets/Art/Prefabs/Station/Props/Prop_CargoBarrels.prefab"),
            ("pipes", "Assets/Art/Prefabs/Station/Props/Prop_CargoPipes.prefab"),
            ("tower", "Assets/Art/Prefabs/Station/Yard/Yard_WaterTower.prefab"),
            ("sacks", "Assets/Art/Prefabs/Station/Farm/Farm_GrainSacks.prefab"),
            ("wheelbarrow", "Assets/Art/Prefabs/Station/Farm/Farm_Wheelbarrow_Grain.prefab"),
            ("crane", "Assets/Art/Prefabs/Station/Yard/Yard_Crane.prefab"),
            ("bin", "Assets/Art/Prefabs/Station/Props/Prop_TrashBin.prefab"),
            ("oak", "Assets/Art/Models/Environment/Trees/Tree_Oak_01.fbx"),
            ("birch", "Assets/Art/Models/Environment/Trees/Tree_Birch_01.fbx"),
            ("willow", "Assets/Art/Models/Environment/Trees/Tree_Willow_01.fbx"),
            ("fir", "Assets/Art/Models/Environment/Trees/Tree_Pine_Large_01.fbx"),
            ("frostFir", "Assets/Art/Models/Environment/Winter/Tree_Pine_Snow_Large.fbx"),
            ("snowRock", "Assets/Art/Models/Environment/Winter/Rock_Snow_Large.fbx"),
            ("drift", "Assets/Art/Models/Environment/Winter/Snow_Drift_01.fbx"),
            ("flowers", "Assets/Art/Models/Environment/Plants/Flower_Patch_01.fbx"),
            ("blossom", "Assets/Art/Models/Environment/Trees/Bush_Blossom_01.fbx"),
            ("log", "Assets/Art/Models/Environment/Wood/Log_Fallen_01.fbx"),
            ("cabin", "Assets/Art/Models/Environment/Winter/Cabin_01.fbx"),
            ("ruin", "Assets/Art/Models/Environment/Ruins/Ruin_Tower_01.fbx"),
            ("mill", "Assets/Art/Models/Environment/Desert/Windmill_01.fbx"),
            ("hoist", "Assets/Art/Models/Environment/Desert/Mine_Crane_01.fbx"),
            ("ore", "Assets/Art/Models/Environment/Desert/MineCart_Gold_01.fbx"),
            ("cactus", "Assets/Art/Models/Environment/Desert/Cactus_Saguaro_01.fbx"),
            ("agave", "Assets/Art/Models/Environment/Desert/Desert_Agave_01.fbx"),
            ("boulder", "Assets/Art/Models/Environment/Desert/Rock_Desert_Boulder_01.fbx"),
            ("spire", "Assets/Art/Models/Environment/Desert/Hoodoo_02.fbx"),
            ("boat", "Assets/Art/Models/Environment/Water/Rowboat_01.fbx"),
            ("jetty", "Assets/Art/Models/Environment/Water/Jetty_01.fbx"),
            ("reeds", "Assets/Art/Models/Environment/Water/Reeds_01.fbx"),
            ("granite", "Assets/Art/Models/Environment/Rocks/Rock_Large_01.fbx"),
            ("church", "Assets/Art/Models/Environment/Village/Church_01.fbx"),
            ("cottage", "Assets/Art/Models/Environment/Village/House_Cottage_01.fbx"),
            ("house", "Assets/Art/Models/Environment/Village/House_Cottage_02.fbx"),
            ("fort", "Assets/Art/Models/Environment/Ruins/Ruin_Castle_Hill_01.fbx"),
            ("abbey", "Assets/Art/Models/Environment/Landmarks/Abbey_Ruin_01.fbx"),
            ("arch", "Assets/Art/Models/Environment/Desert/Rock_Arch_01.fbx"),
            ("balloon", "Assets/Art/Models/Environment/Sky/Balloon_01.fbx"),
            ("balloonBlue", "Assets/Art/Models/Environment/Sky/Balloon_02.fbx"),
            ("castle", "Assets/Art/Models/Environment/Landmarks/Castle_01.fbx"),
            ("watermill", "Assets/Art/Models/Environment/Farm/Watermill_01.fbx"),
            ("hay", "Assets/Art/Models/Environment/Farm/Haystacks_01.fbx"),
            ("barn", "Assets/Art/Prefabs/Station/Farm/Farm_Barn.prefab"),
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
            catalog.stationSign = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Art/Prefabs/Station/Props/Prop_StationSign.prefab");
            if (!catalog.stationSign || !catalog.stationSign.GetComponentInChildren<StationSign>())
                throw new BuildFailedException("Missing Highland station sign or lettering");
            catalog.models = models.ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }
    }
}
