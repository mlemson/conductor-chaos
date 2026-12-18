// Conductor Chaos — schuimstraal uit de brandblusser (OC-07): witte bolletjes die uit de spuithoorn schieten, uitdijen
// en neerdalen. Puur cosmetisch en lokaal; de server beslist wat er geblust wordt (ChaosFire.ServerCool).
using System.Collections.Generic;
using UnityEngine;

namespace ConductorChaos.Chaos
{
    [DisallowMultipleComponent]
    public sealed class ChaosSpray : MonoBehaviour
    {
        private ParticleSystem particles;
        private Material material;
        private bool on;
        private AudioSource jet;

        private void Start()
        {
            Shader shader = Resources.Load<Shader>("AmbientDust");
            if (!shader) { enabled = false; return; }
            material = new Material(shader) { name = "Bluskuim" };
            particles = gameObject.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.4f, .54f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 9.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(.065f, .115f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color32(236, 233, 245, 255), new Color32(255, 255, 255, 255));
            main.gravityModifier = .28f;
            main.maxParticles = 160;
            var emission = particles.emission;
            emission.rateOverTime = 148f;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 13f;
            shape.radius = .03f;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, .6f), new Keyframe(.4f, 2.4f), new Keyframe(.82f, 2.9f), new Keyframe(1f, 0f)));
            var drag = particles.limitVelocityOverLifetime;
            drag.enabled = true;
            // The visible jet should reach the same three metres as the server cone.
            drag.drag = 1.2f;
            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color });
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (on) particles.Play();
        }

        public void SetOn(bool value)
        {
            if (on == value) return;
            on = value;
            if (on)
            {
                if (!jet) jet = ChaosSounds.CreateSpraySource(gameObject);
                if (jet) jet.Play();
            }
            else if (jet) jet.Stop();
            if (!particles) return;
            if (on) particles.Play();
            else particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private void OnDestroy()
        {
            if (jet) Destroy(jet);
            if (material) Destroy(material);
        }
    }
}
