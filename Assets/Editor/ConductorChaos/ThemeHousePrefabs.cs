// Conductor Chaos — prefabs voor de themahuizen (sneeuw en woestijn) uit ArtSource/Environment/Houses/build_theme_houses.py.
//   Conductor Chaos > Art > Houses > Build House Prefabs   statisch decor met eenvoudige botsboxen (alleen de muren)
//   Conductor Chaos > Art > Houses > Render Review Shots   foto's op spelersafstand naar work/HouseShots (slaat niets op)
// Puur decor: geen NetworkObject, geen gedeelde state.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ConductorChaos.EditorTools
{
    public static class ThemeHousePrefabs
    {
        const string KitJson = "ArtSource/Exports/Environment/Houses/HousesKit.json";
        const string PrefabDir = "Assets/Art/Prefabs/Houses";
        const string ShotDir = "work/HouseShots";

        [Serializable] class Box { public float[] center, size; }
        [Serializable] class House { public string name, fbx; public Box[] colliders; }
        [Serializable] class Kit { public House[] prefabs; }

        [MenuItem("Conductor Chaos/Art/Houses/Build House Prefabs")]
        public static int Build()
        {
            AssetDatabase.Refresh();
            var kit = JsonUtility.FromJson<Kit>(File.ReadAllText(KitJson));
            if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/Art/Prefabs", "Houses");
            int made = 0;
            foreach (var house in kit.prefabs)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(house.fbx);
                if (!model) { Debug.LogWarning($"[Houses] Model ontbreekt: {house.fbx}"); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                try
                {
                    var flags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                                StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI;
                    foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
                    foreach (var c in house.colliders)
                    {
                        var box = go.AddComponent<BoxCollider>();
                        box.center = new Vector3(-c.center[0], c.center[1], c.center[2]);   // FBX-import spiegelt X
                        box.size = new Vector3(c.size[0], c.size[1], c.size[2]);
                    }
                    go.name = house.name;
                    PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{house.name}.prefab");
                    made++;
                }
                finally { Object.DestroyImmediate(go); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Houses] {made} prefabs in {PrefabDir}.");
            return made;
        }

        // Zet elk huis in een tijdelijke extra scène ver onder het level en rendert met het licht en de lucht van de actieve
        // scène: schuin van voren op 14 m en 28 m, van achteren op 14 m en dichtbij op 6,5 m. De actieve scène krijgt geen
        // objecten (alles wordt gemaakt terwijl de tijdelijke scène actief is) en de tijdelijke scène wordt niet opgeslagen.
        [MenuItem("Conductor Chaos/Art/Houses/Render Review Shots")]
        public static void Shots()
        {
            Directory.CreateDirectory(ShotDir);
            var kit = JsonUtility.FromJson<Kit>(File.ReadAllText(KitJson));
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var origin = new Vector3(0f, -3000f, 0f);
                foreach (var house in kit.prefabs)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{house.name}.prefab");
                    if (!prefab) { Debug.LogWarning($"[Houses] Prefab ontbreekt: {house.name} (eerst Build House Prefabs)"); continue; }
                    SceneManager.SetActiveScene(scene);
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                    go.transform.position = origin;
                    var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                    ground.transform.SetPositionAndRotation(origin + Vector3.down * 0.02f, Quaternion.identity);
                    ground.transform.localScale = Vector3.one * 12f;
                    string groundMat = house.name.Contains("Desert") ? "M_Env_DesertSand" : house.name.Contains("Snow") ? "M_Env_Snow" : "M_Env_Grass";
                    ground.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Materials/Environment/{groundMat}.mat");
                    var camera = new GameObject("HouseShotCamera").AddComponent<Camera>();
                    SceneManager.SetActiveScene(previous);
                    var target = origin + Vector3.up * 2.2f;
                    Shot(camera, target + Quaternion.Euler(0f, -32f, 0f) * Vector3.forward * 14f + Vector3.up * 1.2f, target, $"{ShotDir}/{house.name}_front_14m.png");
                    Shot(camera, target + Quaternion.Euler(0f, 28f, 0f) * Vector3.forward * 28f + Vector3.up * 3f, target, $"{ShotDir}/{house.name}_front_28m.png");
                    Shot(camera, target + Quaternion.Euler(0f, 150f, 0f) * Vector3.forward * 14f + Vector3.up * 1.2f, target, $"{ShotDir}/{house.name}_back_14m.png");
                    Shot(camera, target + Quaternion.Euler(0f, -20f, 0f) * Vector3.forward * 6.5f, target + Vector3.up * 0.6f, $"{ShotDir}/{house.name}_close_6m.png");
                    Object.DestroyImmediate(camera.gameObject);
                    Object.DestroyImmediate(go);
                    Object.DestroyImmediate(ground);
                }
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
            Debug.Log($"[Houses] foto's in {ShotDir}.");
        }

        static void Shot(Camera camera, Vector3 position, Vector3 target, string path)
        {
            camera.fieldOfView = 50f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 400f;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            var texture = new RenderTexture(1280, 720, 24);
            camera.targetTexture = texture;
            camera.Render();
            RenderTexture.active = texture;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            File.WriteAllBytes(path, image.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(image);
        }
    }
}
