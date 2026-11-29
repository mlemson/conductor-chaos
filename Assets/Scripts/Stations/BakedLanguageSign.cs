using UnityEngine;

namespace ConductorChaos.Stations
{
    [DisallowMultipleComponent]
    public sealed class BakedLanguageSign : MonoBehaviour
    {
        [SerializeField] private string model;
        private MeshRenderer original, english;
        private bool originalVisible;

        public void Configure(string modelName) => model = modelName;

        private void OnEnable()
        {
            original = GetComponentInChildren<MeshRenderer>();
            originalVisible = original && original.enabled;
            GameLanguage.Changed += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            GameLanguage.Changed -= Refresh;
            if (original) original.enabled = originalVisible;
            if (english) english.enabled = false;
        }

        private void Refresh()
        {
            if (!original || !originalVisible) return;
            bool showEnglish = GameLanguage.Current == GameLanguage.Language.English;
            if (showEnglish && !english)
            {
                var asset = Resources.Load<GameObject>("EnglishSigns/" + model);
                if (!asset) return;
                var source = asset.GetComponentInChildren<MeshFilter>();
                if (!source || !source.TryGetComponent<MeshRenderer>(out var materialSource)) return;
                var visual = new GameObject("English sign", typeof(MeshFilter), typeof(MeshRenderer));
                visual.layer = original.gameObject.layer;
                visual.transform.SetParent(original.transform, false);
                visual.GetComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                english = visual.GetComponent<MeshRenderer>();
                english.sharedMaterials = materialSource.sharedMaterials;
                english.shadowCastingMode = original.shadowCastingMode;
                english.receiveShadows = original.receiveShadows;
            }
            original.enabled = !showEnglish;
            if (english) english.enabled = showEnglish;
        }
    }
}
