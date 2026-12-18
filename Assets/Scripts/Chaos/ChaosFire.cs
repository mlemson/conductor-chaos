// Conductor Chaos — vuur (Onboard Chaos OC-06). Eén server-autoritatieve beheerder per scène houdt bij wat er brandt.
//   * Een brand hangt aan een netwerkobject: een los voorwerp (koffer, piano, plant...), een reiziger, een dier of een
//     speler. Zonder object (bv. een kortsluiting) hangt hij op een vaste plek in de wereld.
//   * Vuur groeit in een paar seconden; een volle brand springt af en toe over op iets brandbaars vlakbij (hooguit
//     MaxFires tegelijk). Voorwerpen branden uit na een tijdje, mensen en dieren na een paar seconden.
//   * Restauratiewagon (#276): tijdens de rit vliegt het broodrooster op de bar één keer in brand (Kind.Fixture: een
//     brand op een vast punt in een wagon, rijdt mee en kan overslaan op wie of wat er vlakbij staat).
//   * Een brandende speler raakt kort de controle kwijt (rent in paniek); een brandende reiziger of dier die los staat
//     springt alle kanten op. Blussen (brandblusser) koelt het vuur af; de lasbrander warmt dingen op tot ze vlam vatten.
// Clients krijgen alleen de lijst met branden en tonen zelf de vlammen (Fx_Flame met licht, ChaosFlameVisual).
using System;
using System.Collections.Generic;
using ConductorChaos.Animals;
using ConductorChaos.Playground;
using ConductorChaos.Stations;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Chaos
{
    [DisallowMultipleComponent, RequireComponent(typeof(NetworkObject))]
    public sealed class ChaosFire : NetworkBehaviour
    {
        public const string Resource = "ChaosFire";
        private const int MaxFires = 8;
        // Langzaam verspreiden (keuze gebruiker): pas na een volle brand, en dan ongeveer eens per 8-10 s.
        private const float GrowSeconds = 3.5f, SpreadRadius = 1.1f, SpreadEvery = 4.5f, SpreadChance = .35f;
        private const float ObjectBurnSeconds = 28f, PersonBurnSeconds = 9f, IgniteHeatSeconds = .7f;

        public enum Kind : byte { Object, Passenger, Player, Animal, Spot, Fixture }

        public struct Fire : INetworkSerializable, IEquatable<Fire>
        {
            public ushort Id;
            public NetworkObjectReference Target;
            public Vector3 Local;          // in de ruimte van het doel, of wereldpositie bij Kind.Spot
            public byte Kind;
            public byte Size;              // 0..255 = hoe groot de vlam is

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Id);
                serializer.SerializeValue(ref Target);
                serializer.SerializeValue(ref Local);
                serializer.SerializeValue(ref Kind);
                serializer.SerializeValue(ref Size);
            }

            public bool Equals(Fire other) => Id == other.Id && Size == other.Size && Kind == other.Kind &&
                                              Local == other.Local && Target.Equals(other.Target);
        }

        private sealed class Burning
        {
            public float Heat, Age, NextSpread, NextPanic;
            public Rigidbody Body;
        }

        [Tooltip("Vlam die elke client op een brand zet (Fx_Flame + ChaosFlameVisual + licht).")]
        [SerializeField] private GameObject flameVisual;

        private NetworkList<Fire> fires;
        private readonly Dictionary<ushort, Burning> server = new();
        private readonly Dictionary<ulong, float> heating = new();
        private readonly Dictionary<ushort, ChaosFlameVisual> visuals = new();
        private readonly Collider[] nearby = new Collider[32];
        private ushort nextId = 1;
        private float toasterAt;
        private bool toasterDone;

        internal static ChaosFire Current { get; private set; }
        internal int Count => fires?.Count ?? 0;
        /// <summary>Server: zoveel branden zijn deze dienst geblust (niet uitgebrand), voor de beloning (#278).</summary>
        internal event System.Action<Vector3> SpotExtinguished;
        internal bool HasSpot(Vector3 point)
        {
            for (int i = 0; i < fires.Count; i++)
                if ((Kind)fires[i].Kind == Kind.Spot && (fires[i].Local - point).sqrMagnitude < .25f) return true;
            return false;
        }

        internal int Extinguished { get; private set; }

        public void Configure(GameObject flame) => flameVisual = flame;

        private void Awake() => fires = new NetworkList<Fire>();

        public override void OnNetworkSpawn()
        {
            Current = this;
            toasterAt = Time.time + UnityEngine.Random.Range(80f, 170f);
            fires.OnListChanged += OnFiresChanged;
            SyncVisuals();
        }

        private void OnFiresChanged(NetworkListEvent<Fire> change)
        {
            SyncVisuals();
            if (change.Type == NetworkListEvent<Fire>.EventType.Add && TryPosition(change.Value, out var point))
                ChaosSounds.Play(CartoonFoley.Cue.Ignite, .42f, point);
        }

        public override void OnNetworkDespawn()
        {
            fires.OnListChanged -= OnFiresChanged;
            if (Current == this) Current = null;
            foreach (var visual in visuals.Values)
                if (visual) Destroy(visual.gameObject);
            visuals.Clear();
        }

        /// <summary>Server: zorgt dat er een vuurbeheerder in deze scène is (gereedschap en incidenten roepen dit aan).</summary>
        internal static ChaosFire EnsureOnServer()
        {
            if (Current && Current.IsSpawned) return Current;
            var nm = NetworkManager.Singleton;
            if (!nm || !nm.IsServer) return null;
            var asset = Resources.Load<GameObject>(Resource);
            if (!asset || !asset.GetComponent<NetworkObject>())
            {
                Debug.LogWarning($"ChaosFire: Resources/{Resource} ontbreekt. Bouw hem met Tools > Conductor Chaos > Chaos-props (prefabs).");
                return null;
            }
            var instance = Instantiate(asset);
            instance.GetComponent<NetworkObject>().Spawn(true);
            return instance.GetComponent<ChaosFire>();
        }

        // ------------------------------------------------------------------ server: aansteken, opwarmen, blussen

        /// <summary>Server: is dit iets dat vlam kan vatten? Gereedschap, de trein en heel zware dingen niet.</summary>
        internal static bool IsBurnable(Collider collider, out NetworkObject target, out Kind kind)
        {
            target = null;
            kind = Kind.Object;
            if (!collider) return false;
            var body = collider.attachedRigidbody;
            if (collider.GetComponentInParent<PlaygroundPlayer>() is { } player) { target = player.NetworkObject; kind = Kind.Player; }
            else if (collider.GetComponentInParent<PlaygroundPassenger>() is { } passenger) { target = passenger.NetworkObject; kind = Kind.Passenger; }
            else if (collider.GetComponentInParent<PlaygroundAnimal>() is { } animal) { target = animal.NetworkObject; kind = Kind.Animal; }
            else
            {
                if (!body || body.mass > 300f || collider.GetComponentInParent<TrainDrive>() ||
                    collider.GetComponentInParent<ServiceGear>() || collider.GetComponentInParent<RepairWrench>() ||
                    collider.GetComponentInParent<TicketPunch>()) return false;
                target = body.GetComponentInParent<NetworkObject>();
            }
            return target && target.IsSpawned;
        }

        /// <summary>Server: steek `collider` aan op `point` (of verhoog de brand als hij al brandt).</summary>
        internal bool ServerIgnite(Collider collider, Vector3 point)
        {
            if (!IsServer || !IsBurnable(collider, out var target, out var kind)) return false;
            for (int i = 0; i < fires.Count; i++)
                if (fires[i].Target.TryGet(out var existing) && existing == target)
                {
                    server[fires[i].Id].Heat = 1f;
                    return true;
                }
            if (fires.Count >= MaxFires) return false;
            Vector3 local = kind is Kind.Object ? target.transform.InverseTransformPoint(point)
                : target.transform.InverseTransformPoint(target.transform.position + Vector3.up * .55f);
            Add(new Fire { Target = target, Local = local, Kind = (byte)kind }, collider.attachedRigidbody);
            return true;
        }

        /// <summary>Server: brand op een vast punt van een voertuig (broodrooster, kortsluiting): rijdt mee met de wagon.</summary>
        internal bool ServerIgniteFixture(NetworkObject vehicle, Vector3 point)
        {
            if (!IsServer || !vehicle || !vehicle.IsSpawned || fires.Count >= MaxFires) return false;
            Add(new Fire { Target = vehicle, Local = vehicle.transform.InverseTransformPoint(point), Kind = (byte)Kind.Fixture }, null);
            return true;
        }

        /// <summary>Server: het broodrooster in de restauratiewagon, alleen tijdens de rit. true = gelukt (of geen wagon).</summary>
        private bool TryToasterFire()
        {
            foreach (var wagon in FindObjectsByType<ServiceFreightWagon>(FindObjectsInactive.Exclude))
            {
                if (wagon.Kind != Depot.WagonKind.DiningCar || !wagon.IsSpawned) continue;
                var body = wagon.Body;
                if (!body || TrainDrive.GuidedBodyVelocity(body, body.position).magnitude < 1f) return false;
                foreach (var t in wagon.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Bar_Toaster") return ServerIgniteFixture(wagon.NetworkObject, t.position);
            }
            return true;
        }

        /// <summary>Server: een losse brand op een vaste plek (kortsluiting, brandende olie...).</summary>
        internal void ServerIgniteSpot(Vector3 point)
        {
            if (IsServer && fires.Count < MaxFires) Add(new Fire { Local = point, Kind = (byte)Kind.Spot }, null);
        }

        private void Add(Fire fire, Rigidbody body)
        {
            fire.Id = nextId++;
            if (nextId == 0) nextId = 1;
            fire.Size = 40;
            server[fire.Id] = new Burning { Heat = .3f, NextSpread = Time.time + SpreadEvery, Body = body };
            fires.Add(fire);
        }

        /// <summary>Server: hitte van een vlam (lasbrander) rond `point`. Brandbare dingen die lang genoeg in de vlam
        /// zitten, vatten vlam; wat al brandt wordt heter.</summary>
        internal void ServerHeat(Vector3 point, float radius, float dt)
        {
            if (!IsServer) return;
            int n = Physics.OverlapSphereNonAlloc(point, radius, nearby, ~0, QueryTriggerInteraction.Ignore);
            var touched = new HashSet<ulong>();
            for (int i = 0; i < n; i++)
            {
                if (!IsBurnable(nearby[i], out var target, out _) || !touched.Add(target.NetworkObjectId)) continue;
                heating.TryGetValue(target.NetworkObjectId, out float seconds);
                seconds += dt;
                heating[target.NetworkObjectId] = seconds;
                if (seconds >= IgniteHeatSeconds && ServerIgnite(nearby[i], nearby[i].ClosestPoint(point)))
                    heating.Remove(target.NetworkObjectId);
            }
        }

        /// <summary>Server: blussen in een kegel (`angle` graden) vanaf `origin` over `range` meter.</summary>
        internal void ServerCool(Vector3 origin, Vector3 direction, float range, float angle, float amount)
        {
            if (!IsServer) return;
            float cos = Mathf.Cos(angle * Mathf.Deg2Rad);
            for (int i = fires.Count - 1; i >= 0; i--)
            {
                if (!TryPosition(fires[i], out Vector3 at)) continue;
                Vector3 to = at - origin;
                float d = to.magnitude;
                if (d > range + .3f || (d > .25f && Vector3.Dot(to / d, direction) < cos)) continue;
                server[fires[i].Id].Heat -= amount;
            }
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            float dt = Time.fixedDeltaTime;
            if (!toasterDone && Time.time >= toasterAt)
            {
                toasterAt = Time.time + 15f;                                   // trein staat stil: zo nog eens
                toasterDone = TryToasterFire();
            }
            for (int i = fires.Count - 1; i >= 0; i--)
            {
                var fire = fires[i];
                var state = server[fire.Id];
                bool hasTarget = fire.Target.TryGet(out var target);
                if ((Kind)fire.Kind != Kind.Spot && !hasTarget) { Remove(i); continue; }
                bool person = (Kind)fire.Kind is Kind.Player or Kind.Passenger or Kind.Animal;
                state.Age += dt;
                state.Heat = Mathf.Min(1f, state.Heat + dt / GrowSeconds);
                if (state.Heat <= 0f)
                {
                    Extinguished++;
                    if ((Kind)fire.Kind == Kind.Spot) SpotExtinguished?.Invoke(fire.Local);
                    Remove(i);
                    continue;
                }
                if (state.Age > (person ? PersonBurnSeconds : ObjectBurnSeconds))
                {
                    // Uitgebrand: voorwerpen en vaste plekken laten een roetvlek achter (ChaosMess).
                    if (!person && TryPosition(fire, out Vector3 burnt)) ChaosMess.EnsureOnServer()?.ServerSpill(ChaosMess.Kind.Soot, burnt);
                    Remove(i);
                    continue;
                }
                byte size = (byte)Mathf.RoundToInt(Mathf.Clamp01(state.Heat) * 255f);
                if (Mathf.Abs(size - fire.Size) > 12) { fire.Size = size; fires[i] = fire; }
                if (person && hasTarget) Panic(target, (Kind)fire.Kind, state);
                if (state.Heat > .95f && Time.time >= state.NextSpread)
                {
                    state.NextSpread = Time.time + SpreadEvery * UnityEngine.Random.Range(.8f, 1.3f);
                    if (UnityEngine.Random.value < SpreadChance && TryPosition(fire, out Vector3 at)) Spread(at, target);
                }
            }
        }

        private void Spread(Vector3 at, NetworkObject source)
        {
            int n = Physics.OverlapSphereNonAlloc(at, SpreadRadius, nearby, ~0, QueryTriggerInteraction.Ignore);
            int start = UnityEngine.Random.Range(0, Mathf.Max(1, n));
            for (int k = 0; k < n; k++)
            {
                var candidate = nearby[(start + k) % n];
                if (!IsBurnable(candidate, out var target, out _) || target == source || IsBurning(target)) continue;
                ServerIgnite(candidate, candidate.ClosestPoint(at));
                return;
            }
        }

        private void Panic(NetworkObject target, Kind kind, Burning state)
        {
            if (Time.time < state.NextPanic) return;
            state.NextPanic = Time.time + .6f;
            if (kind == Kind.Player && target.TryGetComponent<PlaygroundPlayer>(out var player))
            {
                player.ServerPanic(1.2f);
                return;
            }
            if (kind == Kind.Passenger && target.TryGetComponent<PlaygroundPassenger>(out var passenger) &&
                (passenger.IsWalkingInCoach || passenger.IsHeld())) return;

            // Outside the coach, a loose traveller or animal can still startle physically.
            var body = kind == Kind.Passenger ? target.GetComponent<Rigidbody>() :
                state.Body ? state.Body : target.GetComponent<Rigidbody>();
            if (!body || body.isKinematic) return;
            Vector2 run = UnityEngine.Random.insideUnitCircle.normalized * 2.4f;
            body.AddForce(new Vector3(run.x, 1.4f, run.y), ForceMode.VelocityChange);
        }

        private void Remove(int index)
        {
            server.Remove(fires[index].Id);
            fires.RemoveAt(index);
        }

        internal bool IsBurning(NetworkObject target)
        {
            for (int i = 0; i < fires.Count; i++)
                if (fires[i].Target.TryGet(out var existing) && existing == target) return true;
            return false;
        }

        private static bool TryPosition(Fire fire, out Vector3 position)
        {
            if ((Kind)fire.Kind == Kind.Spot) { position = fire.Local; return true; }
            if (fire.Target.TryGet(out var target)) { position = target.transform.TransformPoint(fire.Local); return true; }
            position = default;
            return false;
        }

        // ------------------------------------------------------------------ iedereen: vlammen tonen

        private void SyncVisuals()
        {
            if (!flameVisual) return;
            var alive = new HashSet<ushort>();
            for (int i = 0; i < fires.Count; i++)
            {
                var fire = fires[i];
                alive.Add(fire.Id);
                if (!visuals.TryGetValue(fire.Id, out var visual) || !visual)
                {
                    visual = Instantiate(flameVisual).GetComponent<ChaosFlameVisual>();
                    visual.SetBulk((Kind)fire.Kind switch
                    {
                        Kind.Spot => 1.85f,
                        Kind.Fixture => .8f,
                        _ => fire.Target.TryGet(out var target) ? Bulk(target) : 1f
                    });
                    if ((Kind)fire.Kind == Kind.Spot) visual.AddSmoke();
                    visuals[fire.Id] = visual;
                }
                visual.SetSize(fire.Size / 255f, (Kind)fire.Kind is Kind.Player or Kind.Passenger or Kind.Animal);
            }
            var gone = new List<ushort>();
            foreach (var pair in visuals)
                if (!alive.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (ushort id in gone)
            {
                if (visuals[id]) visuals[id].GoOut();
                visuals.Remove(id);
            }
        }

        /// <summary>Hoe groot de vlam moet zijn: een koffer krijgt een vlammetje, een bank of piano een flinke brand.</summary>
        private static float Bulk(NetworkObject target)
        {
            var renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return 1f;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers)
                if (r is MeshRenderer or SkinnedMeshRenderer) bounds.Encapsulate(r.bounds);
            float horizontal = Mathf.Max(bounds.size.x, bounds.size.z);
            return Mathf.Clamp(horizontal / .45f, .8f, 2.4f);
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            for (int i = 0; i < fires.Count; i++)
                if (visuals.TryGetValue(fires[i].Id, out var visual) && visual && TryPosition(fires[i], out Vector3 at))
                    visual.transform.position = at;
        }
    }
}
