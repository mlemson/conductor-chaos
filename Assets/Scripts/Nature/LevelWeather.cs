using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ConductorChaos.Nature
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Conductor Chaos/Level Weather")]
    public sealed class LevelWeather : MonoBehaviour
    {
        public enum Precipitation { Clear, Rain, Thunderstorm }

        [SerializeField] private Precipitation precipitation;
        [Tooltip("Low orange light and a violet sky. Can be combined with rain or a storm.")]
        [SerializeField] private bool dusk;
        [Tooltip("Wet rails reduce acceleration and increase braking distance.")]
        [SerializeField] private bool wetRails = true;
        [Tooltip("Shows isolated bolts and gentle light pulses during a thunderstorm.")]
        [SerializeField] private bool lightning = true;
        [Tooltip("Horizontal world direction of the wind (X, Z).")]
        [SerializeField] private Vector2 windDirection = new(0.85f, -0.5f);
        [SerializeField, Range(.25f, 1.5f)] private float rainIntensity = 1f;

        private static LevelWeather selected;
        private WeatherPresentation presentation;
        private WeatherPresentation.Lighting originalLighting;
#if UNITY_EDITOR
        private bool previewChanged;

        private void OnValidate() => previewChanged = true;
#endif

        internal static LevelWeather Active => selected && selected.isActiveAndEnabled &&
            selected.gameObject.scene == SceneManager.GetActiveScene() ? selected : null;
        internal bool IsWet => precipitation != Precipitation.Clear;
        internal bool IsStorm => precipitation == Precipitation.Thunderstorm;
        internal bool Dusk => dusk;
        internal bool Lightning => lightning;
        internal bool AffectsRails => IsWet && wetRails;
        internal float RainIntensity => Mathf.Clamp(rainIntensity, .25f, 1.5f);
        internal Vector3 Wind => new Vector3(windDirection.x, 0f, windDirection.y).normalized;
        internal bool AddsVisibilityFog => IsWet;

        internal static float RailResponse(float speed, float target, bool training)
        {
            var weather = Active;
            if (training || !weather || !weather.AffectsRails) return 1f;
            bool braking = Mathf.Abs(speed) > .05f &&
                (speed * target <= 0f || Mathf.Abs(target) < Mathf.Abs(speed));
            return weather.IsStorm ? (braking ? .66f : .75f) : (braking ? .82f : .88f);
        }

        internal void FogDistances(int viewDistance)
        {
            RenderSettings.fogStartDistance = IsStorm ? 22f : 38f;
            RenderSettings.fogEndDistance = Mathf.Min(viewDistance * 1.12f, IsStorm ? 360f : 640f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.activeSceneChanged -= SelectForScene;
            SceneManager.activeSceneChanged += SelectForScene;
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
            SelectForScene(default, SceneManager.GetActiveScene());
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene == SceneManager.GetActiveScene()) SelectForScene(default, scene);
        }

        private static void SelectForScene(Scene previous, Scene current)
        {
            if (selected && selected.gameObject.scene == current) return;
            var previousWeather = selected;
            selected = null;
            if (previousWeather) previousWeather.ClosePresentation();
            if (!current.IsValid() || !current.isLoaded) return;
            foreach (var custom in FindObjectsByType<LevelWeather>(FindObjectsInactive.Include))
                if (custom.gameObject.scene == current)
                {
                    selected = custom;
                    break;
                }
            // An explicit scene component (even disabled) takes precedence over the shipped level preset.
            var preset = selected ? null : Resources.Load<GameObject>("Weather/" + current.name);
            if (preset && preset.TryGetComponent<LevelWeather>(out var settings))
            {
                selected = Instantiate(settings);
                selected.name = "Level Weather · " + current.name;
            }
            if (Active) selected.OpenPresentation();
        }

        private void OnEnable()
        {
            if (Active == this) OpenPresentation();
        }

        private void OnDisable()
        {
            if (selected == this) ClosePresentation();
        }

        private void LateUpdate()
        {
#if UNITY_EDITOR
            if (previewChanged)
            {
                previewChanged = false;
                if (Active == this)
                {
                    ClosePresentation(false);
                    OpenPresentation();
                    AtmosphericPerspective.Apply();
                }
            }
#endif
            presentation?.Tick();
        }

        private void OpenPresentation()
        {
            if (presentation != null || (!IsWet && !dusk) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            originalLighting ??= new WeatherPresentation.Lighting();
            presentation = new WeatherPresentation(this, originalLighting);
            AtmosphericPerspective.Apply();
        }

        private void ClosePresentation(bool reapplyPerspective = true)
        {
            if (presentation == null) return;
            bool sameScene = gameObject.scene == SceneManager.GetActiveScene();
            presentation.Close(sameScene);
            presentation = null;
            if (sameScene)
            {
                originalLighting = null;
                if (reapplyPerspective) AtmosphericPerspective.Apply();
            }
        }
    }
}
