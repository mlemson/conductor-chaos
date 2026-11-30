// Conductor Chaos — één vlam op het scherm (alleen presentatie, OC-06). Zit op de Fx_Flame-prefab: laat de tongen
// (Flame_*) los van elkaar flakkeren, laat het licht meeflikkeren en dooft zacht uit als de brand weg is.
using UnityEngine;

namespace ConductorChaos.Chaos
{
    public sealed class ChaosFlameVisual : MonoBehaviour
    {
        [SerializeField] private Light glow;

        private Transform[] tongues;
        private Vector3[] rest;
        private float size, shown, seed, bulk = 1f, outSince = -1f;
        private bool person;

        public void Configure(Light light) => glow = light;

        private void Awake()
        {
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Flame_")) list.Add(t);
            tongues = list.ToArray();
            rest = new Vector3[tongues.Length];
            for (int i = 0; i < tongues.Length; i++) rest[i] = tongues[i].localScale;
            seed = Random.value * 100f;
            transform.localScale = Vector3.zero;
        }

        /// <summary>size 0..1; person: een brandend lijf krijgt een bredere vlam om het middel.</summary>
        public void SetSize(float value, bool onPerson)
        {
            size = value;
            person = onPerson;
        }

        /// <summary>Breedte van wat er brandt (1 = koffer, 2 = bank/piano): de vlam wordt breder en iets hoger.</summary>
        public void SetBulk(float value) => bulk = value;

        public void GoOut()
        {
            outSince = Time.time;
            size = 0f;
        }

        private void Update()
        {
            shown = Mathf.MoveTowards(shown, size, Time.deltaTime * 1.5f);
            float scale = shown < .02f ? 0f : Mathf.Lerp(.25f, 1.1f, shown);
            // Een brandend lijf: brede, hoge vlam die om het hele middel likt; een groot voorwerp: breder en iets hoger.
            float wide = person ? 2.3f : bulk, tall = person ? 1.9f : Mathf.Sqrt(bulk);
            transform.localScale = new Vector3(scale * wide, scale * tall, scale * wide);
            float t = Time.time * 9f + seed;
            for (int i = 0; i < tongues.Length; i++)
            {
                float n = Mathf.PerlinNoise(t * .6f + i * 3.1f, seed + i);
                tongues[i].localScale = new Vector3(rest[i].x * (.85f + .3f * n), rest[i].y * (.7f + .6f * n), rest[i].z * (.85f + .3f * n));
            }
            if (glow)
            {
                glow.intensity = shown * (1.6f + .8f * Mathf.PerlinNoise(t, seed));
                glow.enabled = shown > .02f;
            }
            if (outSince >= 0f && shown <= .01f) Destroy(gameObject);
        }
    }
}
