// Conductor Chaos — visuele controle van de borden langs het spoor (QA). Opent level 2-7, voert de campagne-bake uit
// (zoals bij Play/build) en rendert elk bord van voren op 12 m en 5 m naar work/SignShots/*.png. Slaat niets op.
//   Unity.exe -batchmode -projectPath . -executeMethod SignShotQA.Run -quit -logFile work/SignShots/editor.log
using System.IO;
using System.Linq;
using ConductorChaos.EditorTools;
using ConductorChaos.Stations;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

internal static class SignShotQA
{
    private const string Directory = "work/SignShots";

    [MenuItem("Tools/Conductor Chaos/QA/Borden fotograferen")]
    public static void Run()
    {
        // In een open Editor: eerst je eigen werk bewaren, daarna je scène terugzetten.
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string previous = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
        System.IO.Directory.CreateDirectory(Directory);
        foreach (string scene in new[] { ServiceRun.SecondLevelScene, ServiceRun.ThirdLevelScene, ServiceRun.FourthLevelScene, ServiceRun.FifthLevelScene,
            ServiceRun.SixthLevelScene, ServiceRun.SeventhLevelScene })
        {
            var opened = EditorSceneManager.OpenScene($"Assets/Scenes/{scene}.unity", OpenSceneMode.Single);
            new CampaignLevelBake().OnProcessScene(opened, null);
            new CampaignStopBake().OnProcessScene(opened, null);
            var signs = opened.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .Where(t => t.name.StartsWith("Bochtbord") || t.name.StartsWith("Bord ·") || t.GetComponent<StationSign>() && t.root.name is "Dienstaanvullingen" or "Tussenhaltes" or CampaignLevelBake.SideRoutesName)
                .GroupBy(t => t.name).SelectMany(g => g.Take(2)).ToList();
            int n = 0;
            // Elk bord in de scène (niet alleen de gefotografeerde): staat het vrij van elk spoor?
            var boards = opened.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>())
                .Where(t => t.name.StartsWith("Bochtbord") || t.name.StartsWith("Bord ·") || t.GetComponent<StationSign>() && t.root.name is "Dienstaanvullingen" or "Tussenhaltes" or CampaignLevelBake.SideRoutesName)
                .ToList();
            foreach (var board in boards)
            {
                float gap = CampaignLevelBake.TrackDistance(opened, board.position);
                if (gap < CampaignLevelBake.TrackClearance) Debug.LogWarning($"SIGN OP HET SPOOR {scene}: {board.name} op {gap:F1} m van een spoor ({board.position})");
                var close = boards.FirstOrDefault(other => other != board && (other.position - board.position).sqrMagnitude < 3f * 3f);
                if (close) Debug.LogWarning($"SIGN OVERLAP {scene}: {board.name} en {close.name} ({board.position})");
            }
            foreach (var sign in signs)
            {
                var bounds = new Bounds(sign.position + Vector3.up * 1.4f, Vector3.one * .5f);
                foreach (var r in sign.root == sign ? sign.GetComponentsInChildren<Renderer>() : sign.parent.GetComponentsInChildren<Renderer>())
                    if ((r.bounds.center - sign.position).sqrMagnitude < 9f) bounds.Encapsulate(r.bounds);
                foreach (float distance in new[] { 12f, 5f })
                    Shot(bounds.center + sign.forward * distance + Vector3.up * .4f, bounds.center,
                        $"{Directory}/{scene}_{n:00}_{Safe(sign.name)}_{distance:0}m.png");
                n++;
            }
            Debug.Log($"SIGN SHOTS {scene}: {signs.Count} borden");
            // Tussenhaltes: over het perron vanaf de trap, vanuit de naderende trein en van achteren.
            foreach (var stop in opened.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ServiceStop>()))
            {
                Transform t = stop.transform;
                Vector3 rail = t.position, along = t.forward, right = t.right, up = Vector3.up;
                string name = $"{Directory}/{scene}_halte_{Safe(t.name)}";
                Physics.SyncTransforms();
                foreach (float a in new[] { -8f, -3f, 0f, 3f, 8f })
                    if (Physics.Raycast(rail + along * a + up * 2.6f, right, out var wall, 8f, ~0, QueryTriggerInteraction.Ignore))
                        Debug.Log($"HALTE ZIJ {scene} {t.name} along {a}: {wall.collider.name} ({wall.collider.GetType().Name}) op {wall.distance:F1} m, root {wall.collider.transform.root.name}");
                Shot(rail + right * 3.3f - along * 11f + up * 2.2f, rail + right * 3.3f + along * 4f + up * 1.2f, name + "_perron.png");
                Shot(rail - along * 28f - right * 1f + up * 3f, rail + right * 3f + up * 1f, name + "_nadering.png");
                Shot(rail + right * 16f + along * 2f + up * 4f, rail + right * 3f + up * 1f, name + "_achterkant.png");
                Shot(rail - right * 2.5f + along * 6f + up * 2f, rail + right * 4.8f + along * 6f + up * 1.8f, name + "_naambord.png");
            }
        }
        if (!Application.isBatchMode && !string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        if (!Application.isBatchMode) EditorUtility.RevealInFinder(Directory);
    }

    private static void Shot(Vector3 position, Vector3 target, string path)
    {
        var go = new GameObject("SignShotCamera");
        var camera = go.AddComponent<Camera>();
        camera.fieldOfView = 50f;
        camera.nearClipPlane = .05f;
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
        var texture = new RenderTexture(960, 540, 24);
        camera.targetTexture = texture;
        camera.Render();
        RenderTexture.active = texture;
        var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
        File.WriteAllBytes(path, image.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        Object.DestroyImmediate(texture);
        Object.DestroyImmediate(image);
        Object.DestroyImmediate(go);
    }

    private static string Safe(string name) => new string(name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
}
