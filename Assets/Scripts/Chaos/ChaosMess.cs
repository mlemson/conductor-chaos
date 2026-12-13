// Conductor Chaos — troep op de vloer (Onboard Chaos OC-09). Eén server-autoritatieve beheerder per scène.
//   * Een vlek (koffie, modder, keutels, roet, schuim, voetafdruk) ligt op een vloer. Is die vloer een netwerkobject
//     (een wagon), dan rijdt de vlek mee; anders ligt hij vast in de wereld.
//   * Wie door een natte vlek loopt heeft minder grip en glijdt door; wie er met vaart overheen rent gaat onderuit.
//     Door modder of koffie gelopen? Dan laat je een paar voetafdrukken achter.
//   * De dweil (ServiceGear) schrobt een vlek weg: hoe meer je heen en weer veegt, hoe sneller.
//   * Bronnen: schuim van de blusser, roet na een uitgebrande brand, en af en toe morst er tijdens de rit iets.
// Clients krijgen alleen de lijst met vlekken en zetten zelf het model neer.
using System;
using System.Collections.Generic;
using ConductorChaos.Playground;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Chaos
{
    [DisallowMultipleComponent, RequireComponent(typeof(NetworkObject))]
    public sealed class ChaosMess : NetworkBehaviour
    {
        public const string Resource = "ChaosMess";
        public enum Kind : byte { Coffee, Mud, Droppings, Soot, Foam, FootprintMud, FootprintCoffee }

        private const int MaxSpots = 48;
        private const float RunSlipSpeed = 2.6f, SlipCooldown = 2.2f, PrintStep = .42f;
        private static readonly float[] Radius = { .3f, .32f, .1f, .3f, .22f, .06f, .06f };
        private static readonly float[] Grip = { .2f, .35f, .55f, 1f, .25f, 1f, 1f };   // 1 = niet glad

        public struct Spot : INetworkSerializable, IEquatable<Spot>
        {
            public ushort Id;
            public NetworkObjectReference Floor;
            public Vector3 Local;          // in de ruimte van de vloer, of wereldpositie zonder vloer
            public byte Kind, Yaw, Amount;
            public bool OnFloor;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Id);
                serializer.SerializeValue(ref Floor);
                serializer.SerializeValue(ref Local);
                serializer.SerializeValue(ref Kind);
                serializer.SerializeValue(ref Yaw);
                serializer.SerializeValue(ref Amount);
                serializer.SerializeValue(ref OnFloor);
            }

            public bool Equals(Spot other) => Id == other.Id && Amount == other.Amount && Local == other.Local &&
                                              Kind == other.Kind && Yaw == other.Yaw;
        }

        private sealed class Walker
        {
            public float NextSlip;
            public int Prints;
            public Kind PrintKind;
            public Vector3 LastPrint;
            public bool LeftFoot;
        }

        [Tooltip("Model per soort (zelfde volgorde als Kind): Mess_CoffeePuddle, _Mud, _GoatDroppings, _Soot, _Foam, _FootprintMud, _FootprintCoffee.")]
        [SerializeField] private GameObject[] models = new GameObject[7];
        [Tooltip("Gemiddeld zoveel seconden tussen twee gemorste plassen tijdens de rit (0 = nooit).")]
        [SerializeField] private Vector2 spillEvery = new(80f, 150f);

        private NetworkList<Spot> spots;
        private readonly Dictionary<ushort, Transform> visuals = new();
        private readonly Dictionary<PlaygroundPlayer, Walker> walkers = new();
        private readonly RaycastHit[] floorHits = new RaycastHit[8];
        private ushort nextId = 1;
        private float nextSpill, nextFade;
        private TrainDrive train;

        internal static ChaosMess Current { get; private set; }

        internal event Action<Kind, Vector3> Scrubbed;
        internal bool HasSpill(Kind kind, Vector3 point)
        {
            for (int i = 0; i < spots.Count; i++)
                if ((Kind)spots[i].Kind == kind && TryPosition(spots[i], out var at) &&
                    (point - at).sqrMagnitude < .25f) return true;
            return false;
        }

        public void Configure(GameObject[] kindModels) => models = kindModels;

        private void Awake() => spots = new NetworkList<Spot>();

        public override void OnNetworkSpawn()
        {
            Current = this;
            spots.OnListChanged += _ => SyncVisuals();
            SyncVisuals();
            nextSpill = Time.time + UnityEngine.Random.Range(spillEvery.x, spillEvery.y);
        }

        public override void OnNetworkDespawn()
        {
            if (Current == this) Current = null;
            foreach (var visual in visuals.Values)
                if (visual) Destroy(visual.gameObject);
            visuals.Clear();
        }

        /// <summary>Server: zorgt dat er een troepbeheerder in deze scène is.</summary>
        internal static ChaosMess EnsureOnServer()
        {
            if (Current && Current.IsSpawned) return Current;
            var nm = NetworkManager.Singleton;
            if (!nm || !nm.IsServer) return null;
            var asset = Resources.Load<GameObject>(Resource);
            if (!asset || !asset.GetComponent<NetworkObject>())
            {
                Debug.LogWarning($"ChaosMess: Resources/{Resource} ontbreekt. Bouw hem met Tools > Conductor Chaos > Service Gear.");
                return null;
            }
            var instance = Instantiate(asset);
            instance.GetComponent<NetworkObject>().Spawn(true);
            return instance.GetComponent<ChaosMess>();
        }

        // ------------------------------------------------------------------ server: morsen en schoonmaken

        /// <summary>Server: troep op de vloer onder `point`. Ligt er al dezelfde soort vlakbij, dan wordt die groter.</summary>
        internal bool ServerSpill(Kind kind, Vector3 point, float amount = 1f, float yaw = -1f)
        {
            if (!IsServer || !TryFloor(point, out var hit)) return false;
            if (kind is not Kind.FootprintMud and not Kind.FootprintCoffee)
                for (int i = 0; i < spots.Count; i++)
                {
                    var near = spots[i];
                    if ((Kind)near.Kind != kind || !TryPosition(near, out Vector3 at) ||
                        (at - hit.point).sqrMagnitude > Radius[(int)kind] * Radius[(int)kind]) continue;
                    near.Amount = (byte)Mathf.Min(255, near.Amount + Mathf.RoundToInt(amount * 255f));
                    spots[i] = near;
                    return true;
                }
            if (spots.Count >= MaxSpots) RemoveOldest();
            var floor = hit.rigidbody ? hit.rigidbody.GetComponentInParent<NetworkObject>() : null;
            bool onFloor = floor && floor.IsSpawned;
            if (onFloor && yaw >= 0f) yaw -= floor.transform.eulerAngles.y;        // richting t.o.v. de wagon
            var spot = new Spot
            {
                Id = nextId++, Kind = (byte)kind, OnFloor = onFloor,
                Amount = (byte)Mathf.Clamp(Mathf.RoundToInt(amount * 255f), 40, 255),
                Yaw = (byte)Mathf.RoundToInt(Mathf.Repeat(yaw < 0f ? UnityEngine.Random.Range(0f, 360f) : yaw, 360f) / 360f * 255f),
                Local = onFloor ? floor.transform.InverseTransformPoint(hit.point) : hit.point,
            };
            if (nextId == 0) nextId = 1;
            if (onFloor) spot.Floor = floor;
            spots.Add(spot);
            return true;
        }

        /// <summary>Server: de dweil schrobt binnen `radius` van `head`; `scrub` = hoeveel vlek (0..1) er af gaat.</summary>
        internal void ServerClean(Vector3 head, float radius, float scrub)
        {
            if (!IsServer) return;
            for (int i = spots.Count - 1; i >= 0; i--)
            {
                var spot = spots[i];
                if (!TryPosition(spot, out Vector3 at) || Mathf.Abs(at.y - head.y) > .3f) continue;
                float reach = radius + Radius[spot.Kind] * Size(spot);
                Vector3 flat = at - head;
                flat.y = 0f;
                if (flat.sqrMagnitude > reach * reach) continue;
                int left = spot.Amount - Mathf.Max(1, Mathf.RoundToInt(scrub * 255f));
                if (left <= 25)
                {
                    spots.RemoveAt(i);
                    Scrubbed?.Invoke((Kind)spot.Kind, at);
                    continue;
                }
                spot.Amount = (byte)left;
                spots[i] = spot;
            }
        }

        private bool TryFloor(Vector3 point, out RaycastHit floor)
        {
            floor = default;
            int n = Physics.RaycastNonAlloc(point + Vector3.up * .6f, Vector3.down, floorHits, 2f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = floorHits[i];
                if (h.normal.y < .7f || h.distance >= best) continue;
                var body = h.rigidbody;
                // Niet op losse spullen of mensen: alleen vaste vloeren en wagons.
                if (body && !body.isKinematic && !TrainDrive.IsTrainBody(body)) continue;
                best = h.distance;
                floor = h;
            }
            return best < float.MaxValue;
        }

        private void RemoveOldest()
        {
            // Eerst de oudste voetafdruk, anders de oudste vlek.
            for (int i = 0; i < spots.Count; i++)
                if ((Kind)spots[i].Kind is Kind.FootprintMud or Kind.FootprintCoffee) { spots.RemoveAt(i); return; }
            spots.RemoveAt(0);
        }

        // ------------------------------------------------------------------ server: uitglijden, voetsporen, morsen

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                if (player && player.IsSpawned) Step(player);
            if (Time.time >= nextFade)
            {
                nextFade = Time.time + 1f;                                   // voetafdrukken vervagen in ~40 s
                for (int i = spots.Count - 1; i >= 0; i--)
                {
                    var spot = spots[i];
                    if ((Kind)spot.Kind is not Kind.FootprintMud and not Kind.FootprintCoffee) continue;
                    if (spot.Amount <= 32) { spots.RemoveAt(i); continue; }
                    spot.Amount -= 6;
                    spots[i] = spot;
                }
            }
            // Morsen uit zichzelf pas vanaf het level waarin de dweil erbij komt.
            if (spillEvery.x > 0f && Time.time >= nextSpill && Stations.ServiceRun.ActiveUnlocks(Stations.ServiceRun.ChaosStep.Mess))
            {
                nextSpill = Time.time + UnityEngine.Random.Range(spillEvery.x, spillEvery.y);
                SpillAboard();
            }
        }

        private void Step(PlaygroundPlayer player)
        {
            if (!walkers.TryGetValue(player, out var walker)) walkers[player] = walker = new Walker { LastPrint = player.transform.position };
            Vector3 feet = player.transform.position;
            Kind? under = null;
            for (int i = 0; i < spots.Count; i++)
            {
                var spot = spots[i];
                if (!TryPosition(spot, out Vector3 at) || Mathf.Abs(at.y - feet.y) > .6f) continue;
                float r = Radius[spot.Kind] * Size(spot);
                Vector3 flat = at - feet;
                flat.y = 0f;
                if (flat.sqrMagnitude > r * r) continue;
                var kind = (Kind)spot.Kind;
                if (Grip[spot.Kind] < 1f && (!under.HasValue || Grip[spot.Kind] < Grip[(int)under.Value])) under = kind;
                if (kind is Kind.Mud or Kind.Coffee)
                {
                    walker.Prints = 6;
                    walker.PrintKind = kind == Kind.Mud ? Kind.FootprintMud : Kind.FootprintCoffee;
                    walker.LastPrint = feet;
                }
            }
            var body = player.GetComponent<Rigidbody>();
            Vector3 velocity = body ? body.linearVelocity - FloorVelocity(feet) : Vector3.zero;
            velocity.y = 0f;
            if (under.HasValue)
            {
                player.ServerSlippery(Grip[(int)under.Value]);
                if (velocity.magnitude > RunSlipSpeed && Time.time >= walker.NextSlip)
                {
                    walker.NextSlip = Time.time + SlipCooldown;
                    player.ServerSlip(velocity.normalized);
                }
                return;
            }
            if (walker.Prints > 0 && (feet - walker.LastPrint).sqrMagnitude > PrintStep * PrintStep && velocity.sqrMagnitude > .04f)
            {
                walker.LeftFoot = !walker.LeftFoot;
                Vector3 side = Vector3.Cross(Vector3.up, velocity.normalized) * (walker.LeftFoot ? -.07f : .07f);
                float yaw = Quaternion.LookRotation(velocity).eulerAngles.y;
                ServerSpill(walker.PrintKind, feet + side, walker.Prints / 6f, yaw);
                walker.LastPrint = feet;
                walker.Prints--;
            }
        }

        private Vector3 FloorVelocity(Vector3 feet)
        {
            if (!TryFloor(feet + Vector3.up * .2f, out var hit) || !hit.rigidbody) return Vector3.zero;
            var support = TrainDrive.FindGuidedSupport(hit.rigidbody);
            return support ? TrainDrive.GuidedBodyVelocity(support, feet) : hit.rigidbody.GetPointVelocity(feet);
        }

        /// <summary>Tijdens de rit morst er af en toe iets in een wagon: een plas koffie of een modderplas.</summary>
        private void SpillAboard()
        {
            if (!train) train = FindAnyObjectByType<TrainDrive>();
            if (!train || !train.LocomotiveBody) return;
            var loco = train.LocomotiveBody;
            if (TrainDrive.GuidedBodyVelocity(loco, loco.position).magnitude < 1f) return;
            var wagons = train.CoupledWagons;
            if (wagons == null || wagons.Count == 0) return;
            var wagon = wagons[UnityEngine.Random.Range(0, wagons.Count)];
            if (!wagon) return;
            var bounds = new Bounds(wagon.position, Vector3.zero);
            foreach (var c in wagon.GetComponentsInChildren<Collider>())
                if (!c.isTrigger) bounds.Encapsulate(c.bounds);
            Vector3 point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(UnityEngine.Random.Range(-.5f, .5f), 0f,
                UnityEngine.Random.Range(-.5f, .5f)));
            ServerSpill(UnityEngine.Random.value < .6f ? Kind.Coffee : Kind.Mud, point);
        }

        private static float Size(Spot spot) => Mathf.Lerp(.45f, 1f, spot.Amount / 255f);

        private static bool TryPosition(Spot spot, out Vector3 position)
        {
            if (!spot.OnFloor) { position = spot.Local; return true; }
            if (spot.Floor.TryGet(out var floor)) { position = floor.transform.TransformPoint(spot.Local); return true; }
            position = default;
            return false;
        }

        // ------------------------------------------------------------------ iedereen: vlekken tonen

        private void SyncVisuals()
        {
            var alive = new HashSet<ushort>();
            for (int i = 0; i < spots.Count; i++)
            {
                var spot = spots[i];
                alive.Add(spot.Id);
                if (!visuals.TryGetValue(spot.Id, out var visual) || !visual)
                {
                    var model = spot.Kind < models.Length ? models[spot.Kind] : null;
                    if (!model) continue;
                    visual = Instantiate(model).transform;
                    foreach (var c in visual.GetComponentsInChildren<Collider>()) Destroy(c);
                    foreach (var r in visual.GetComponentsInChildren<Renderer>())
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    visuals[spot.Id] = visual;
                }
                visual.localScale = Vector3.one * Size(spot);
            }
            var gone = new List<ushort>();
            foreach (var pair in visuals)
                if (!alive.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (ushort id in gone)
            {
                if (visuals[id]) Destroy(visuals[id].gameObject);
                visuals.Remove(id);
            }
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            for (int i = 0; i < spots.Count; i++)
            {
                var spot = spots[i];
                if (!visuals.TryGetValue(spot.Id, out var visual) || !visual || !TryPosition(spot, out Vector3 at)) continue;
                Quaternion yaw = Quaternion.Euler(0f, spot.Yaw / 255f * 360f, 0f);
                Quaternion frame = spot.OnFloor && spot.Floor.TryGet(out var floor) ? floor.transform.rotation : Quaternion.identity;
                visual.SetPositionAndRotation(at, frame * yaw);
            }
        }
    }
}
