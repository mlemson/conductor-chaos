// Conductor Chaos — koffiekar (Onboard Chaos OC-10): los, duwbaar voorwerp met een ketel. Bij de kraan vul je de
// koffiekan bij (ServiceGear). Puur een markering; de kar zelf is gewone netwerk-physics.
using UnityEngine;

namespace ConductorChaos.Chaos
{
    /// <summary>Markering op de koffiekar: de kraan van de ketel, waar je de koffiekan bijvult.</summary>
    [DisallowMultipleComponent]
    public sealed class ChaosCoffeeCart : MonoBehaviour
    {
        internal static readonly System.Collections.Generic.List<ChaosCoffeeCart> All = new();
        [SerializeField] private Transform tap;
        internal Vector3 Tap => tap ? tap.position : transform.position;

        public void Configure(Transform urnTap) => tap = urnTap;
        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);
    }
}
