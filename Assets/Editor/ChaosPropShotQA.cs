// Conductor Chaos — visuele controle van de Onboard Chaos-props (QA). Rendert elk model uit Assets/Art/Models/Props/Chaos
// in een losse previewscène (de open scène blijft onaangeroerd) naast een conducteur voor de schaal, op
// spelershoogte en van dichtbij, naar work/ChaosShots/*.png.
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ChaosPropShotQA
{
    private const string Directory = "work/ChaosShots";
    private const string ModelDir = "Assets/Art/Models/Props/Chaos";
    private const string ConductorModel = "Assets/Art/Models/Characters/Conductor/Conductor.fbx";

    [MenuItem("Tools/Conductor Chaos/QA/Chaos-props fotograferen")]
    public static void Run() => Run(null);

    /// <summary>filter: alleen modellen waarvan de naam dit bevat (null = alles).</summary>
    public static void Run(string filter) => Run(filter, ModelDir);

    /// <summary>folder: andere modelmap, bv. Assets/Art/Models/Animals/Goat.</summary>
    public static void Run(string filter, string folder)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var sun = new GameObject("Zon").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sun.color = new Color(1f, .93f, .82f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            SceneManager.MoveGameObjectToScene(sun.gameObject, scene);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.localScale = Vector3.one * 2f;
            var floorMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Environment/Station/M_Stn_Floor.mat");
            if (floorMat) floor.GetComponent<Renderer>().sharedMaterial = floorMat;
            SceneManager.MoveGameObjectToScene(floor, scene);
            var conductorAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ConductorModel);

            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string name = Path.GetFileNameWithoutExtension(path);
                if (filter != null && !name.Contains(filter)) continue;
                var prop = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                SceneManager.MoveGameObjectToScene(prop, scene);
                foreach (var t in prop.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Col_") && t.TryGetComponent<Renderer>(out var r)) r.enabled = false;
                var bounds = new Bounds(prop.transform.position, Vector3.one * .1f);
                foreach (var r in prop.GetComponentsInChildren<Renderer>())
                    if (r.enabled) bounds.Encapsulate(r.bounds);
                GameObject conductor = null;
                if (conductorAsset)
                {
                    conductor = Object.Instantiate(conductorAsset);
                    SceneManager.MoveGameObjectToScene(conductor, scene);
                    conductor.transform.position = new Vector3(bounds.max.x + .55f, 0f, bounds.center.z);
                    conductor.transform.rotation = Quaternion.Euler(0f, 25f, 0f);
                }
                float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z, .35f);
                Vector3 look = bounds.center;
                // spelershoogte (ogen ~1,1 m), schuin van voren, en dichtbij
                Vector3 far = look + new Vector3(.9f, .55f, 1.6f).normalized * (size * 1.6f + 1.4f);
                far.y = Mathf.Max(far.y, 1.1f);
                Shot(scene, far, look + Vector3.right * .25f, $"{Directory}/{name}_speler.png", 1280, 720);
                Vector3 near = look + new Vector3(-.7f, .5f, 1f).normalized * (size * 1.25f + .15f);
                if (conductor) Object.DestroyImmediate(conductor);
                Shot(scene, near, look, $"{Directory}/{name}_dichtbij.png", 960, 960);
                Object.DestroyImmediate(prop);
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
        Debug.Log("CHAOS SHOTS klaar: " + Path.GetFullPath(Directory));
    }

    private static void Shot(Scene scene, Vector3 position, Vector3 target, string path, int w, int h)
    {
        var go = new GameObject("ChaosShotCamera");
        SceneManager.MoveGameObjectToScene(go, scene);
        var camera = go.AddComponent<Camera>();
        camera.scene = scene;
        camera.fieldOfView = 40f;
        camera.nearClipPlane = .02f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.52f, .64f, .9f);
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
        var texture = new RenderTexture(w, h, 24) { antiAliasing = 4 };
        camera.targetTexture = texture;
        camera.Render();
        RenderTexture.active = texture;
        var image = new Texture2D(w, h, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        File.WriteAllBytes(path, image.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        Object.DestroyImmediate(texture);
        Object.DestroyImmediate(image);
        Object.DestroyImmediate(go);
    }
}
