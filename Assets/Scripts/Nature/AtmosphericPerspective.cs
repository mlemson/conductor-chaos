using ConductorChaos.Stations;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ConductorChaos.Nature
{
    internal static class AtmosphericPerspective
    {
        private const string FogKey = "ChaosUI.AtmosphericFog";
        private const string ViewDistanceKey = "ChaosUI.ViewDistance";
        internal const int MinimumViewDistance = 400;
        internal const int MaximumViewDistance = 2200;
        internal static int ViewDistance => Mathf.Clamp(PlayerPrefs.GetInt(ViewDistanceKey, 1500), MinimumViewDistance, MaximumViewDistance);
        internal static bool Enabled => PlayerPrefs.GetInt(FogKey, 1) != 0;

        internal static bool IsGameScene(Scene scene) => scene.name == "TrainPlayground" || ServiceRun.IsServiceScene(scene.name);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            SceneManager.activeSceneChanged -= SceneChanged;
            SceneManager.activeSceneChanged += SceneChanged;
            Apply();
        }

        private static void SceneChanged(Scene previous, Scene current) => Apply();

        internal static void SetEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(FogKey, enabled ? 1 : 0);
            Apply();
        }

        internal static void SetViewDistance(int distance)
        {
            PlayerPrefs.SetInt(ViewDistanceKey, distance);
            Apply();
        }

        internal static void Apply()
        {
            bool gameScene = IsGameScene(SceneManager.GetActiveScene());
            int distance = ViewDistance;
            if (gameScene)
            {
                Camera camera = Camera.main;
                if (camera) camera.farClipPlane = distance;
            }

            // Retain the level's fog colour and mode. UnderwaterView overrides these only during its camera pass.
            var weather = LevelWeather.Active;
            if (weather && weather.AddsVisibilityFog)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                weather.FogDistances(distance);
                return;
            }
            if (!gameScene) return;
            RenderSettings.fog = Enabled;
            if (RenderSettings.fogMode != FogMode.Linear) return;
            RenderSettings.fogStartDistance = Mathf.Clamp(distance * .085f, 55f, 140f);
            // Keep silhouettes visible at the far clip plane instead of blending them fully into the sky.
            RenderSettings.fogEndDistance = distance * 1.12f;
        }
    }
}
