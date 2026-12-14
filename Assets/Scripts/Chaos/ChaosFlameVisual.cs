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
        private Quaternion[] rotations;
        private Transform sparks;
        private Vector3 sparksOrigin;
        private float size, shown, seed, bulk = 1f, outSince = -1f;
        private bool person;

        public void Configure(Light light) => glow = light;

        private void Awake()
        {
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Flame_Sparks") { sparks = t; sparksOrigin = t.localPosition; }
                else if (t.name.StartsWith("Flame_")) list.Add(t);
            }
            tongues = list.ToArray();
            rest = new Vector3[tongues.Length];
            rotations = new Quaternion[tongues.Length];
            for (int i = 0; i < tongues.Length; i++)
            {
                rest[i] = tongues[i].localScale;
                rotations[i] = tongues[i].localRotation;
            }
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

        private ParticleSystem smoke;
        private Material smokeMaterial;

        // A short, tapered plume above free-standing fires. Mesh particles use
        // the same lit vertex colours as the foam, with no transparent overdraw.
        internal void AddSmoke()
        {
            var shader = Resources.Load<Shader>("AmbientDust");
            if (!shader) return;
            var plume = new GameObject("Rookpluim").transform;
            plume.SetParent(transform, false);
            plume.localPosition = Vector3.up * .32f;
            plume.localRotation = Quaternion.Euler(-90, 0, 0);
            smoke = plume.gameObject.AddComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = smoke.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.65f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.05f, 1.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(.16f, .35f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color32(91, 82, 102, 255), new Color32(158, 134, 133, 255));
            main.maxParticles = 14;
            var shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = .075f;
            var sizeCurve = smoke.sizeOverLifetime;
            sizeCurve.enabled = true;
            sizeCurve.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0, .35f), new Keyframe(.45f, 1.15f), new Keyframe(1, 0)));
            var renderer = smoke.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            smokeMaterial = new Material(shader) { name = "Rook" };
            renderer.sharedMaterial = smokeMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smoke.Play();
        }

        private void OnDestroy()
        {
            if (smokeMaterial) Destroy(smokeMaterial);
        }

        public void GoOut()
        {
            if (smoke) smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            outSince = Time.time;
            size = 0f;
        }

        private void Update()
        {
            shown = Mathf.MoveTowards(shown, size, Time.deltaTime * 1.5f);
            float scale = 1.35f * Mathf.Sqrt(shown);
            // Een brandend lijf: brede, hoge vlam die om het hele middel likt; een groot voorwerp: breder en iets hoger.
            float wide = person ? 2f : bulk, tall = person ? 1.8f : 1.28f * Mathf.Sqrt(bulk);
            transform.localScale = new Vector3(scale * wide, scale * tall, scale * wide);
            float t = Time.time * 9f + seed;
            for (int i = 0; i < tongues.Length; i++)
            {
                float n = Mathf.PerlinNoise(t * .6f + i * 3.1f, seed + i);
                float pulse = Mathf.Sin(t * 1.36f + i * 2.4f);
                float width = 1.18f - .28f * n;
                tongues[i].localScale = Vector3.Scale(rest[i], new Vector3(width, .68f + .74f * n + .15f * pulse, width));
                tongues[i].localRotation = Quaternion.Euler(8f * pulse, 0, (n - .5f) * 32f) * rotations[i];
            }
            if (sparks)
            {
                // Use the kit's embers. Rise, shrink, then restart out of sight inside the flame.
                float rise = Mathf.Repeat(t * .16f, 1f);
                sparks.localPosition = sparksOrigin + new Vector3(.085f * Mathf.Sin(t), .49f * rise, .045f * Mathf.Cos(t));
                sparks.localScale = Vector3.one * (1.42f * Mathf.Sin(rise * Mathf.PI));
            }
            if (glow)
            {
                glow.intensity = shown * (2.6f + 1.4f * Mathf.PerlinNoise(t, seed));
                glow.enabled = shown > .02f;
            }
            if (outSince >= 0f && shown <= .01f && (!smoke || !smoke.IsAlive())) Destroy(gameObject);
        }
    }
}
