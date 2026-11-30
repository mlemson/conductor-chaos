// Conductor Chaos — een kopje koffie (Onboard Chaos OC-10): los voorwerp dat je met je hand draagt.
//   * De koffiekan schenkt erin zolang zijn tuit erboven hangt (ILiquidInlet: de straal buigt vanzelf naar de rand).
//   * Kantelen of een harde klap en de koffie gaat over de vloer (ChaosMess: koffieplas).
//   * Een volle kop vlak bij een reiziger die koffie besteld heeft: hij pakt hem aan (ChaosCoffee) en de kop verdwijnt.
// De server beslist over de vulling; iedereen ziet de koffie in de kop (knoop Coffee in het model).
using ConductorChaos.Yard;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Chaos
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class ChaosCoffeeCup : NetworkBehaviour, ILiquidInlet
    {
        public const string Resource = "ChaosProp_CoffeeCup";
        private const float CupLiters = .2f, SpillTilt = .55f, SpillImpact = 2.6f;

        private readonly NetworkVariable<byte> fill = new();
        private Transform coffee;
        private Vector3 coffeeFull;
        private Rigidbody body;
        private float nextServeCheck;

        internal float Fill => fill.Value / 100f;
        public bool HatchOpen => IsSpawned && Vector3.Dot(transform.up, Vector3.up) > .8f && fill.Value < 100;
        public Vector3 Inlet => transform.TransformPoint(coffeeFull + Vector3.up * .012f);
        public float InletRadius => .05f;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Coffee") coffee = t;
            if (coffee) coffeeFull = transform.InverseTransformPoint(coffee.position);
        }

        private void OnEnable() => LiquidInlets.All.Add(this);
        private void OnDisable() => LiquidInlets.All.Remove(this);

        public void Pour(float liters, LiquidKind what)
        {
            if (!IsServer || what != LiquidKind.Coffee) return;
            fill.Value = (byte)Mathf.Min(100, fill.Value + Mathf.CeilToInt(liters / CupLiters * 100f));
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || fill.Value == 0) return;
            if (Vector3.Dot(transform.up, Vector3.up) < SpillTilt) Spill();
            else if (fill.Value >= 60 && Time.time >= nextServeCheck)
            {
                nextServeCheck = Time.time + .2f;
                if (ChaosCoffee.Current && ChaosCoffee.Current.ServerTryServe(transform.position))
                    NetworkObject.Despawn(true);
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (IsServer && fill.Value > 0 && collision.relativeVelocity.magnitude > SpillImpact) Spill();
        }

        private void Spill()
        {
            ChaosMess.EnsureOnServer()?.ServerSpill(ChaosMess.Kind.Coffee, transform.position, .25f + .45f * Fill);
            fill.Value = 0;
        }

        private void Update()
        {
            if (!coffee) return;
            float f = IsSpawned ? fill.Value / 100f : 0f;
            coffee.gameObject.SetActive(f > .02f);
            // De koffiespiegel zakt mee in de kop (de kop wordt naar onderen smaller: iets kleiner als hij laag staat).
            coffee.position = transform.TransformPoint(coffeeFull + Vector3.down * (1f - f) * .05f);
            coffee.localScale = Vector3.one * Mathf.Lerp(.78f, 1f, f);
        }
    }
}
