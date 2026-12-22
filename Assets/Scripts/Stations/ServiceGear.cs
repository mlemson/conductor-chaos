// Conductor Chaos — losse spullen aan boord en bij het station (server-fysica, NetworkTransform,
// net als de moersleutel; je pakt ze met je handen). De prefabs bouwt Tools > Conductor Chaos > Service Gear (ServiceGearPrefabs).
//   Jerrycan        20 liter diesel. Houd hem vast met de tuit boven de gele vuldop van de diesel: dan loopt hij leeg in de tank.
//   Pompslang       spuitmond aan een dieselpomp op het perron. Vasthouden bij de vuldop = tanken.
//   Sneeuwschuiver  breed blad: duwt lage obstakels van het spoor terwijl je hem vasthoudt.
//   Brandblusser    (Onboard Chaos OC-07) vasthouden en met de andere hand knijpen = schuim spuiten: blust vuur
//                   (ChaosFire), duwt lichte spullen weg en duwt jou een beetje terug. Beperkte vulling.
//   Lasbrander      (OC-08) zelfde trigger = vlam aan: last kapotte onderdelen dicht (RepairPoint-bout, stoomleiding)
//                   en steekt alles wat brandbaar is aan, ook mensen, per ongeluk of expres.
//   Dweil           (OC-09) vasthouden; de kop wijst schuin naar de vloer. Heen en weer vegen over een vlek
//                   (ChaosMess) schrobt hem weg. De emmer ernaast is een los duwbaar voorwerp.
//   Koffiekan       (OC-10) vasthouden; hangt de tuit boven een kopje (ChaosCoffeeCup), dan kantelt hij en schenkt.
//                   Bijvullen: houd hem bij de kraan van de koffiekar.
//   Vangnet         (OC-11) vasthouden; de hoepel schept laag over de vloer. Haal hem over de geit (ChaosGoat) en hij
//                   zit erin en gaat mee tot je het net loslaat.
using ConductorChaos.Chaos;
using ConductorChaos.Playground;
using ConductorChaos.Track;
using ConductorChaos.Yard;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Stations
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class ServiceGear : NetworkBehaviour
    {
        public enum GearKind : byte { Jerrycan, FuelNozzle, SnowPusher, Extinguisher, Welder, Mop, CoffeePot, CatchNet }

        public const string JerrycanResource = "ServiceGear_Jerrycan";
        public const string NozzleResource = "ServiceGear_FuelNozzle";
        public const string PusherResource = "ServiceGear_SnowPusher";
        public const string ExtinguisherResource = "ServiceGear_Extinguisher";
        public const string WelderResource = "ServiceGear_Welder";
        public const string MopResource = "ServiceGear_Mop";
        public const string MopBucketResource = "ChaosProp_MopBucket";        // los voorwerp, geen ServiceGear
        public const string CoffeePotResource = "ServiceGear_CoffeePot";
        public const string CoffeeCartResource = "ChaosProp_CoffeeCart";      // los voorwerp, geen ServiceGear
        public const string CatchNetResource = "ServiceGear_CatchNet";
        public static readonly string[] ResourceNames = { JerrycanResource, NozzleResource, PusherResource, ExtinguisherResource, WelderResource, MopResource,
            CoffeePotResource, CatchNetResource };
        private const float PotLiters = .8f;                                   // vier kopjes

        // Absurd grote bagage (Onboard Chaos OC-12): één stuk per dienst op het vertrekperron. Boven ~112 kg (twee
        // handgrepen van ~550 N) krijgt één speler het niet getild: piano en bank zijn voor twee man; de piano rolt.
        public const string LuggagePrefix = "ChaosLuggage_";
        public static readonly (string Name, float Mass)[] BigLuggage =
        {
            ("Piano", 150f), ("Sofa", 120f), ("Clock", 60f), ("Armchair", 45f), ("Carpet", 25f), ("Plant", 18f),
            ("BassCase", 15f), ("Surfboard", 7f), ("Birdcage", 4f), ("Flamingo", 2.5f)
        };

        private const float JerrycanLiters = 20f, HoseLength = 12f;
        private const float PushAcceleration = 22f, MaxPushSpeed = 2.7f;
        private const float ExtinguisherSeconds = 18f, SprayRange = 3.2f, SprayAngle = 26f, WeldEvery = .5f;
        private static readonly float[] PusherPlatformOffsets = { 5.5f, -5.5f, 3.5f, -3.5f, 7.5f, -7.5f, 1.5f, -1.5f, 0f };

        [SerializeField] private GearKind kind;
        [Tooltip("Jerrycan en spuitmond: de straal diesel.")]
        [SerializeField] private LiquidSource spout;
        [Tooltip("Spuitmond: waar de slang vastzit.")]
        [SerializeField] private Transform hoseIn;
        [Tooltip("Spuitmond: model van de pomp die op het perron komt te staan.")]
        [SerializeField] private GameObject pumpModel;
        [SerializeField] private Material hoseMaterial;
        [Tooltip("Blusser en lasbrander: waar het schuim/de vlam uitkomt (Nozzle / Flame in het model).")]
        [SerializeField] private Transform workPoint;
        [Tooltip("Lasbrander: de vlam (ChaosFlameVisual) op de brander.")]
        [SerializeField] private ChaosFlameVisual torchFlame;

        private readonly NetworkVariable<float> liters = new(JerrycanLiters);
        private readonly NetworkVariable<bool> pouring = new();
        private readonly NetworkVariable<NetworkObjectReference> coffeeTarget = new();
        private readonly NetworkVariable<Vector3> pumpPosition = new();
        private readonly NetworkVariable<Quaternion> pumpRotation = new(Quaternion.identity);
        private readonly NetworkVariable<bool> firing = new();
        private readonly NetworkVariable<float> charge = new(1f);
        private ChaosSpray spray;
        private float nextWeld;
        private readonly Collider[] toolHits = new Collider[24];

        private Rigidbody body;
        private GameObject pump;
        private BoxCollider pusherBlade;
        private Collider[] bladeHits;
        private Transform hoseStart, hand;
        private PlaygroundPlayer holder;
        private Vector3 localGrip, localSpout;
        private Quaternion toolFrame = Quaternion.identity;

        internal GearKind Kind => kind;
        internal float Liters => kind == GearKind.Jerrycan ? liters.Value : float.PositiveInfinity;
        internal bool AimsInHand => kind != GearKind.Jerrycan;
        internal bool IsExtinguisher => kind == GearKind.Extinguisher;
        private bool IsFireTool => kind is GearKind.Extinguisher or GearKind.Welder;
        private bool IsHandTool => IsFireTool || kind is GearKind.Mop or GearKind.CoffeePot or GearKind.CatchNet;
        private bool IsSweeper => kind is GearKind.Mop or GearKind.CatchNet;          // schuin naar de vloer, rust erop
        internal bool IsHeldByPlayer => holder;
        internal Vector3 WorkPosition => workPoint ? workPoint.position : transform.position;
        private Vector3 lastMopHead;
        internal const float HoopClearance = .32f;
        private readonly RaycastHit[] floorProbe = new RaycastHit[12];
        private float nextFoam;
        internal float Charge => charge.Value;
        internal Vector3 GripAnchor => localGrip;
        internal Rigidbody Body => body;

        /// <summary>Door de prefabbouwer.</summary>
        public void Configure(GearKind gear, LiquidSource source, Transform hose, GameObject pumpAsset, Material hoseLook)
        {
            kind = gear;
            spout = source;
            hoseIn = hose;
            pumpModel = pumpAsset;
            hoseMaterial = hoseLook;
        }

        /// <summary>Door de prefabbouwer: koffiekan met tuit en straal.</summary>
        public void ConfigurePot(Transform spoutPoint, LiquidSource stream)
        {
            kind = GearKind.CoffeePot;
            workPoint = spoutPoint;
            spout = stream;
        }

        /// <summary>Door de prefabbouwer: brandblusser of lasbrander.</summary>
        public void ConfigureFireTool(GearKind gear, Transform work, ChaosFlameVisual flame)
        {
            kind = gear;
            workPoint = work;
            torchFlame = flame;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (spout)
            {
                spout.Open = false;
                if (kind == GearKind.CoffeePot)
                {
                    spout.VisualOnly = true;
                    localSpout = transform.InverseTransformPoint(spout.OutletPosition);
                }
            }
            if (!AimsInHand) return;
            if (kind == GearKind.SnowPusher)
            {
                body.mass = 1.2f;
                pusherBlade = transform.Find("Blad")?.GetComponent<BoxCollider>();
                bladeHits = new Collider[24];
                var grip = transform.Find("Greep");
                if (grip) localGrip = grip.localPosition;
                if (pusherBlade)
                    toolFrame = Quaternion.LookRotation(pusherBlade.transform.localPosition - localGrip, Vector3.up);
            }
            else if (IsHandTool)
            {
                // Blusser en brander rechtop in de hand (model kijkt naar +Z); de dweil wijst met zijn kop vooruit.
                var grip = RepairPoint.FindDeep(transform, "Grip");
                if (grip) localGrip = transform.InverseTransformPoint(grip.position);
                if (IsSweeper && workPoint)
                    toolFrame = Quaternion.LookRotation(transform.InverseTransformPoint(workPoint.position) - localGrip, Vector3.up);
                if (kind == GearKind.Extinguisher && workPoint) spray = workPoint.gameObject.AddComponent<ChaosSpray>();
            }
            else if (spout)
            {
                Vector3 outlet = transform.InverseTransformPoint(spout.OutletPosition);
                if (outlet.sqrMagnitude > .001f) toolFrame = Quaternion.LookRotation(outlet, Vector3.up);
            }
            var gripCollider = gameObject.AddComponent<SphereCollider>();
            gripCollider.center = localGrip;
            gripCollider.radius = kind == GearKind.SnowPusher ? .16f : .13f;
        }

        public override void OnNetworkSpawn()
        {
            if (!IsServer && TryGetComponent<Unity.Netcode.Components.NetworkTransform>(out var sync))
                TrainDrive.AlignInterpolation(sync);
            if (kind == GearKind.FuelNozzle) BuildPump();
            if (kind == GearKind.CoffeePot && IsServer) liters.Value = PotLiters;
        }

        public override void OnNetworkDespawn()
        {
            if (hand) Release(hand);
            if (pump) Destroy(pump);
        }

        /// <summary>Iedereen zet de (niet-netwerk) pomp zelf neer op de plek die de server meegaf.</summary>
        private void BuildPump()
        {
            if (!pumpModel || pump) return;
            pump = Instantiate(pumpModel, pumpPosition.Value, pumpRotation.Value);
            pump.name = "Dieselpomp";
            var bounds = Depot.DepotVehicles.LocalBounds(pump.transform);
            var box = pump.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            hoseStart = Find(pump.transform, "Point_ReelHose");
            if (!hoseStart) hoseStart = Find(pump.transform, "Point_HoseOut");
            if (!hoseStart) hoseStart = pump.transform;
            pump.AddComponent<HoseLine>().Setup(hoseStart, hoseIn ? hoseIn : transform, body, HoseLength, hoseMaterial);
        }

        internal bool TryHold(PlaygroundPlayer player, Transform gripHand)
        {
            if (!AimsInHand || !IsServer || !IsSpawned || !player || hand) return false;
            holder = player;
            hand = gripHand;
            // Held tools follow the hand. The blade overlap applies a capped push without a kinematic impact.
            body.detectCollisions = false;
            body.isKinematic = true;
            return true;
        }

        internal void Release(Transform gripHand)
        {
            if (hand != gripHand) return;
            Vector3 velocity = holder ? holder.CarryVelocity : Vector3.zero;
            hand = null;
            holder = null;
            body.isKinematic = false;
            body.detectCollisions = true;
            body.linearVelocity = velocity; // keep riding along when dropped in a moving train
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            ChaosCoffeeCup cup = null;
            if (holder && holder.TryGetControlHand(body, out var gripHand, out var palm, out _) && gripHand == hand)
            {
                Vector3 aimForward = holder.CabAimForward;
                if (IsSweeper)                                                  // dweilkop/hoepel schuin naar de vloer
                    aimForward = Quaternion.AngleAxis(kind == GearKind.Mop ? 38f : 22f, Vector3.Cross(Vector3.up, aimForward).normalized) * aimForward;
                Quaternion aim = Quaternion.LookRotation(aimForward, Vector3.up) * Quaternion.Inverse(toolFrame);
                if (kind == GearKind.CoffeePot && liters.Value > 0f)
                {
                    // Aim from the untilted spout: tilting the pot must not move it out of its own pour zone.
                    Vector3 offset = Vector3.Scale(localSpout - localGrip, transform.lossyScale);
                    Vector3 neutralTip = palm + aim * offset;
                    cup = NearbyCup(neutralTip);
                    if (cup && !cup.HatchOpen) cup = null;
                    if (cup)
                    {
                        float clearance = neutralTip.y - cup.Inlet.y - .025f;
                        Vector3 right = Vector3.Cross(Vector3.up, aimForward).normalized;
                        aim = Quaternion.AngleAxis(35f * Mathf.Clamp01(clearance / .22f), right) * aim;
                    }
                }
                Quaternion rotation = Quaternion.RotateTowards(body.rotation, aim, 540f * Time.fixedDeltaTime);
                Vector3 position = palm - rotation * Vector3.Scale(localGrip, transform.lossyScale);
                if (hoseStart)
                {
                    Vector3 offset = hoseIn ? transform.InverseTransformPoint(hoseIn.position) : Vector3.zero;
                    Vector3 anchor = rotation * Vector3.Scale(offset, transform.lossyScale);
                    position = hoseStart.position + Vector3.ClampMagnitude(position + anchor - hoseStart.position, HoseLength) - anchor;
                }
                if (IsSweeper && workPoint) RestOnFloor(palm, ref position, ref rotation, kind == GearKind.Mop ? .04f : HoopClearance);
                body.MovePosition(position);
                body.MoveRotation(rotation);
                if (pusherBlade) PushTrackObstacles(holder.transform.position, position, rotation);
            }
            else if (hand) Release(hand);

            if (IsFireTool)
            {
                FireToolTick();
                return;
            }
            if (kind == GearKind.Mop)
            {
                MopTick();
                return;
            }
            if (kind == GearKind.CatchNet)
            {
                if (holder && workPoint)
                    foreach (var goat in ChaosGoat.All)
                        if (goat && goat.ServerTryNet(this, workPoint.position)) break;
                return;
            }
            if (kind == GearKind.SnowPusher)
                return;
            if (!spout) return;
            if (kind == GearKind.CoffeePot)
            {
                SetCoffeeTarget(cup);
                if (cup)
                {
                    float offer = Mathf.Min(liters.Value, Mathf.Max(.18f, spout.LitersPerSecond) * Time.fixedDeltaTime);
                    liters.Value = Mathf.Max(0f, liters.Value - cup.ServerReceive(offer));
                }
                else if (holder && liters.Value < PotLiters && NearCartTap())
                    liters.Value = Mathf.Min(PotLiters, liters.Value + PotLiters * .5f * Time.fixedDeltaTime);
                return;
            }
            bool held = kind == GearKind.Jerrycan ? liters.Value > 0f && FindHolder() : holder;
            bool open = held && NearbyDieselFiller() != null;
            if (pouring.Value != open) pouring.Value = open;
            if (open && kind == GearKind.Jerrycan)
                liters.Value = Mathf.Max(0f, liters.Value - spout.LitersPerSecond * Time.fixedDeltaTime);
        }

        private void Update()
        {
            if (IsFireTool)
            {
                bool on = IsSpawned && firing.Value;
                if (spray) spray.SetOn(on);
                if (torchFlame) torchFlame.SetSize(on ? 1f : 0f, false);
                return;
            }
            if (!spout) return;
            spout.Open = IsSpawned && pouring.Value;
            spout.GuidedInlet = !spout.Open ? null : kind == GearKind.CoffeePot ? GetCoffeeTarget() : NearbyDieselFiller();
        }

        private void PushTrackObstacles(Vector3 holderPosition, Vector3 position, Quaternion rotation)
        {
            var blade = pusherBlade.transform;
            Vector3 localCenter = transform.InverseTransformPoint(blade.TransformPoint(pusherBlade.center));
            Vector3 center = position + rotation * Vector3.Scale(localCenter, transform.lossyScale);
            Vector3 away = Vector3.ProjectOnPlane(center - holderPosition, Vector3.up);
            if (away.sqrMagnitude < .01f) return;
            away.Normalize();
            // Low piles can sit just below or beside the thin solid blade even when it visibly meets the snow.
            Vector3 half = Vector3.Scale(pusherBlade.size * .5f, blade.lossyScale) + new Vector3(.10f, .13f, .18f);
            int count = Physics.OverlapBoxNonAlloc(center, half, bladeHits, rotation * blade.localRotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var obstacle = bladeHits[i].attachedRigidbody;
                if (!obstacle || obstacle.isKinematic || !obstacle.TryGetComponent<LowTrackObstacle>(out _)) continue;
                float velocityGain = MaxPushSpeed - Vector3.Dot(obstacle.linearVelocity, away);
                if (velocityGain > 0f)
                    obstacle.AddForce(away * Mathf.Min(velocityGain, PushAcceleration * Time.fixedDeltaTime), ForceMode.VelocityChange);
            }
        }

        /// <summary>Server: blusser spuit of lasbrander brandt zolang de houder met zijn andere hand knijpt.</summary>
        private void FireToolTick()
        {
            float dt = Time.fixedDeltaTime;
            bool pressing = false;
            bool held = holder && holder.TryGetToolTrigger(body, out pressing);
            bool on = held && pressing && (kind == GearKind.Welder || charge.Value > 0f);
            if (firing.Value != on) firing.Value = on;
            if (!on || !workPoint) return;
            var fire = ChaosFire.EnsureOnServer();
            Vector3 tip = workPoint.position, direction = transform.forward;
            if (kind == GearKind.Extinguisher)
            {
                charge.Value = Mathf.Max(0f, charge.Value - dt / ExtinguisherSeconds);
                if (fire) fire.ServerCool(tip, direction, SprayRange, SprayAngle, dt * .9f);
                if (Time.time >= nextFoam && Physics.Raycast(tip, direction, out var wet, SprayRange, ~0, QueryTriggerInteraction.Ignore) &&
                    wet.normal.y > .6f)
                {
                    nextFoam = Time.time + .4f;                                 // schuim blijft op de vloer liggen
                    ChaosMess.EnsureOnServer()?.ServerSpill(ChaosMess.Kind.Foam, wet.point, .3f);
                }
                Blow(tip, direction);
                if (holder.TryGetComponent<Rigidbody>(out var holderBody))
                    holderBody.AddForce(Vector3.ProjectOnPlane(-direction, Vector3.up) * 4f, ForceMode.Acceleration);
                return;
            }
            Vector3 hot = tip + direction * .1f;
            if (fire) fire.ServerHeat(hot, .15f, dt);
            if (Time.time < nextWeld) return;
            int n = Physics.OverlapSphereNonAlloc(hot, .16f, toolHits, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var point = toolHits[i].GetComponentInParent<RepairPoint>();
                if (point && point.IsBroken && toolHits[i] == point.BoltCollider)
                {
                    point.ServerHit(point.MinImpactSpeed + .5f);
                    nextWeld = Time.time + WeldEvery;
                }
                else if (toolHits[i].GetComponentInParent<TrainDrive>() is { } train)
                    train.TryRepairSteamPipe(toolHits[i], 2f);
            }
        }

        /// <summary>Server: vastgehouden gereedschap botst niet; de dweilkop mag dus niet door de vloer zakken. Raakt de
        /// lijn van greep naar kop de vloer, dan buigt de dweil daar af en rust de kop er net boven.</summary>
        private void RestOnFloor(Vector3 palm, ref Vector3 position, ref Quaternion rotation, float clearance)
        {
            Vector3 head = position + rotation * Vector3.Scale(transform.InverseTransformPoint(workPoint.position), transform.lossyScale);
            Vector3 reach = head - palm;
            float length = reach.magnitude;
            if (length < .05f) return;
            // A ray along the shaft misses the floor as soon as the hoop is lifted by
            // its clearance. Probe straight down so the next step sees the same surface.
            Vector3 probe = new Vector3(head.x, palm.y + .05f, head.z);
            int n = Physics.RaycastNonAlloc(probe, Vector3.down, floorProbe, length + clearance + .1f, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Vector3 floor = default;
            for (int i = 0; i < n; i++)
            {
                var hit = floorProbe[i];
                if (hit.normal.y < .5f || hit.distance >= nearest) continue;
                // The animal, held props and other players must never become the floor.
                if (hit.rigidbody && !TrainDrive.IsTrainBody(hit.rigidbody)) continue;
                nearest = hit.distance;
                floor = hit.point;
            }
            if (nearest == float.MaxValue || head.y >= floor.y + clearance) return;
            // Zelfde richting, maar zo schuin dat de kop over de hele steellengte net boven de vloer uitkomt.
            float drop = Mathf.Clamp(palm.y - (floor.y + clearance), 0f, length);
            Vector3 flat = Vector3.ProjectOnPlane(reach, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = transform.forward;
            Vector3 bent = flat.normalized * Mathf.Sqrt(length * length - drop * drop) + Vector3.down * drop;
            rotation = Quaternion.FromToRotation(reach, bent) * rotation;
            position = palm - rotation * Vector3.Scale(localGrip, transform.lossyScale);
        }

        /// <summary>Server: zolang de dweil wordt vastgehouden en de kop over de vloer beweegt, schrobt hij vlekken weg.</summary>
        private void MopTick()
        {
            if (!workPoint) return;
            Vector3 head = workPoint.position;
            float speed = (head - lastMopHead).magnitude / Time.fixedDeltaTime;
            lastMopHead = head;
            if (!holder || speed < .35f || speed > 20f) return;
            ChaosMess.EnsureOnServer()?.ServerClean(head, .18f, Time.fixedDeltaTime * .45f * Mathf.Min(speed / 1.5f, 1.5f));
        }

        /// <summary>Server: het schuim duwt lichte losse spullen in de straal weg.</summary>
        private void Blow(Vector3 tip, Vector3 direction)
        {
            float cos = Mathf.Cos(SprayAngle * Mathf.Deg2Rad);
            int n = Physics.OverlapSphereNonAlloc(tip + direction * SprayRange * .5f, SprayRange * .5f, toolHits, ~0,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var other = toolHits[i].attachedRigidbody;
                if (!other || other == body || other.isKinematic || other.mass > 25f || other.GetComponentInParent<PlaygroundPlayer>() == holder) continue;
                Vector3 to = other.worldCenterOfMass - tip;
                if (Vector3.Dot(to.normalized, direction) < cos) continue;
                other.AddForce(direction * 7f, ForceMode.Acceleration);
            }
        }

        private PlaygroundPlayer FindHolder()
        {
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                if (player && player.TryGetControlHand(body, out _, out _, out _)) return player;
            return null;
        }

        private ChaosCoffeeCup NearbyCup(Vector3 neutralTip)
        {
            var current = GetCoffeeTarget();
            ChaosCoffeeCup nearest = current && CanReachCup(current, neutralTip, .29f) ? current : null;
            float best = nearest ? Vector3.ProjectOnPlane(neutralTip - nearest.Inlet, Vector3.up).sqrMagnitude - .0015f :
                .25f * .25f;
            foreach (var inlet in LiquidInlets.All)
            {
                if (inlet is not ChaosCoffeeCup cup || !cup || cup == nearest || !CanReachCup(cup, neutralTip, .25f)) continue;
                float distance = Vector3.ProjectOnPlane(neutralTip - cup.Inlet, Vector3.up).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = cup;
            }
            return nearest;
        }

        private static bool CanReachCup(ChaosCoffeeCup cup, Vector3 tip, float reach)
        {
            Vector3 offset = tip - cup.Inlet;
            // A full cup under the spout should still block automatic selection of a neighboring cup.
            return cup.Upright && offset.y >= .045f && offset.y <= .65f &&
                offset.x * offset.x + offset.z * offset.z <= reach * reach &&
                !Physics.Linecast(tip, cup.Inlet + Vector3.up * .025f, ~0, QueryTriggerInteraction.Ignore);
        }

        private ChaosCoffeeCup GetCoffeeTarget() =>
            coffeeTarget.Value.TryGet(out var target, NetworkManager) && target.TryGetComponent<ChaosCoffeeCup>(out var cup) ? cup : null;

        private void SetCoffeeTarget(ChaosCoffeeCup cup)
        {
            NetworkObjectReference target = cup ? new NetworkObjectReference(cup.NetworkObject) : default;
            if (!coffeeTarget.Value.Equals(target)) coffeeTarget.Value = target;
            if (pouring.Value != (cup != null)) pouring.Value = cup;
        }

        private bool NearCartTap()
        {
            foreach (var cart in ChaosCoffeeCart.All)
                if (cart && (cart.Tap - body.worldCenterOfMass).sqrMagnitude < .4f * .4f) return true;
            return false;
        }

        private ILiquidInlet NearbyDieselFiller()
        {
            Vector3 outlet = spout.OutletPosition;
            ILiquidInlet nearest = null;
            float maxDistanceSquared = .65f * .65f;
            foreach (var inlet in LiquidInlets.All)
            {
                if (inlet is not TrainDrive.DieselFiller filler || !filler || !filler.HatchOpen) continue;
                Vector3 offset = outlet - inlet.Inlet;
                if (offset.y < -.10f || offset.y > .9f || offset.sqrMagnitude > maxDistanceSquared) continue;
                maxDistanceSquared = offset.sqrMagnitude;
                nearest = inlet;
            }
            return nearest;
        }

        // ------------------------------------------------------------------ neerzetten (server)

        /// <summary>Server: tank- en sneeuwgereedschap langs het spoor. Rollend materieel en bagage krijgen eigen plekken.</summary>
        internal static void SpawnAtDeparture(ServiceStation departure, TrainDrive train, bool diesel, bool snow)
        {
            var platform = departure ? departure.Platform : null;
            if (!platform || !train) return;
            Physics.SyncTransforms();
            StationAxes(platform, train.transform, out var along, out var edge, out var inward);
            var facingTrack = Quaternion.LookRotation(-inward, Vector3.up);

            if (diesel)
            {
                Vector3 towardPlatform = Vector3.Dot(platform.bounds.center - edge, along) >= 0f ? along : -along;
                if ((TryFloor(platform, edge + inward * 2.1f, out var pumpFloor, warn: false) ||
                     TryFloor(platform, edge + inward * 1.45f, out pumpFloor)) &&
                    (TryFloor(platform, edge + inward * .7f + towardPlatform * 1.15f, out var nozzleFloor, warn: false) ||
                     TryFloor(platform, edge + inward * .7f + towardPlatform * 1.65f, out nozzleFloor)))
                    Spawn(NozzleResource, nozzleFloor + Vector3.up * .25f, facingTrack, gear =>
                    {
                        gear.pumpPosition.Value = pumpFloor;
                        gear.pumpRotation.Value = facingTrack;
                    });
                if (TryFloor(platform, edge + inward * 1.5f + towardPlatform * 2.45f, out var floor))
                    Spawn(JerrycanResource, floor + Vector3.up * .3f, facingTrack, null);
            }
            if (snow && !SpawnPusher(platform, edge + inward * 1.6f, along) &&
                TryStationStorage(platform, along, inward, 5.4f, new Vector3(.52f, .57f, .66f), out var snowFloor))
                Spawn(PusherResource, snowFloor + Vector3.up * .08f, Quaternion.LookRotation(along), null);
            string scene = platform.gameObject.scene.name;
            bool mess = ServiceRun.Unlocks(scene, ServiceRun.ChaosStep.Mess);
            bool fire = ServiceRun.Unlocks(scene, ServiceRun.ChaosStep.Fire);
            bool goat = ServiceRun.Unlocks(scene, ServiceRun.ChaosStep.Goat);
            if (fire) ChaosFire.EnsureOnServer();
            if (mess) ChaosMess.EnsureOnServer();
            var coach = train.ServiceCoachBody;
            Rigidbody freight = null, dining = null;
            foreach (var wagon in train.CoupledWagons)
                if (wagon && wagon.TryGetComponent<ServiceFreightWagon>(out var car) && car.Kind == Depot.WagonKind.DiningCar)
                    dining = wagon;
            foreach (var wagon in train.CoupledWagons)
                if (wagon && wagon.TryGetComponent<ServiceFreightWagon>(out var bay) &&
                    bay.Kind is Depot.WagonKind.Cargo or Depot.WagonKind.Flatbed)
                {
                    freight = wagon;
                    break;
                }
            // Een gekozen restauratiewagon brengt altijd koffie mee; anders pas vanaf level 3.
            bool coffee = dining || ServiceRun.Unlocks(scene, ServiceRun.ChaosStep.Coffee);
            if (coffee) ChaosCoffee.EnsureOnServer();
            if (dining)
            {
                // Restauratiewagon (#276): de koffiekar staat hier, en op elk tafeltje een half vol kopje.
                var cartSize = new Vector3(.57f, .52f, .28f);
                if (TryOnboardSpot(dining, cartSize, dining.rotation, out var diningFloor))
                    SpawnCoffeeCart(diningFloor, dining.rotation, dining);
                foreach (var t in dining.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith("Table_", System.StringComparison.Ordinal)) continue;
                    var cup = Spawn(ChaosCoffeeCup.Resource, t.position + Vector3.up * .01f, dining.rotation, null);
                    if (!cup) continue;
                    cup.GetComponent<ChaosCoffeeCup>().Pour(.1f, LiquidKind.Coffee);
                    Stow(cup, dining);
                    ChaosCoffee.Current?.ServerRegisterTableCup(cup.GetComponent<Rigidbody>());
                }
            }
            else if (coach && coffee)
            {
                var cartSize = new Vector3(.57f, .52f, .28f);
                if (TryOnboardSpot(coach, cartSize, coach.rotation, out var cartFloor))
                    SpawnCoffeeCart(cartFloor, coach.rotation, coach);
                else if (freight && TryOnboardSpot(freight, cartSize, freight.rotation, out cartFloor))
                    SpawnCoffeeCart(cartFloor, freight.rotation, freight);
                else if (TryStationStorage(platform, along, inward, -2f, cartSize, out cartFloor))
                    SpawnCoffeeCart(cartFloor, Quaternion.LookRotation(-inward), null);
            }

            if (fire) StowTool(ExtinguisherResource, coach ? coach : freight, -1f, new Vector3(.17f, .3f, .19f));
            if (goat) StowTool(CatchNetResource, freight ? freight : coach, 1f, new Vector3(.23f, .22f, .64f), alongWagon: true);
            if (mess)
            {
                StowTool(MopResource, freight, 2f, new Vector3(.21f, .39f, .45f), alongWagon: true);
                StowTool(MopBucketResource, freight, 2.6f, new Vector3(.24f, .23f, .24f));
            }
            if (fire) StowTool(WelderResource, null, 4f, new Vector3(.25f, .27f, .25f));

            void StowTool(string resource, Rigidbody wagon, float alongStation, Vector3 half, bool alongWagon = false)
            {
                Quaternion rotation = wagon && alongWagon ? wagon.rotation * Quaternion.Euler(0f, 90f, 0f) :
                    wagon ? wagon.rotation : facingTrack;
                if (wagon && TryOnboardSpot(wagon, half, rotation, out var floor))
                    Stow(Spawn(resource, floor + Vector3.up * .04f, rotation, null), wagon);
                else if (TryStationStorage(platform, along, inward, alongStation, half, out floor))
                    Spawn(resource, floor + Vector3.up * .04f, facingTrack, null);
                else Debug.LogWarning($"ServiceGear: geen bereikbare plek voor {resource}.", platform);
            }
        }

        private static void StationAxes(BoxCollider platform, Transform train, out Vector3 along, out Vector3 edge, out Vector3 inward)
        {
            along = platform.size.x >= platform.size.z ? platform.transform.right : platform.transform.forward;
            along = Vector3.ProjectOnPlane(along, Vector3.up).normalized;
            edge = platform.ClosestPoint(train.position);
            inward = Vector3.ProjectOnPlane(platform.bounds.center - edge, Vector3.up);
            inward = (inward - Vector3.Project(inward, along)).normalized;
            if (inward.sqrMagnitude < .5f) inward = Vector3.Cross(Vector3.up, along);
        }

        private static bool TryOnboardSpot(Rigidbody wagon, Vector3 half, Quaternion rotation, out Vector3 floor)
        {
            Physics.SyncTransforms();
            var frame = wagon.transform;
            // End bays and the wall opposite a side door keep the aisle and vestibule clear.
            foreach (float x in new[] { -.44f, -2.65f, 2.65f, .42f, -1.75f, 1.75f, 3f, -3f })
                foreach (float z in new[] { -.54f, -2.08f, -.42f, -2.20f })
                {
                    Vector3 probe = frame.TransformPoint(x, .80f, z);
                    if (!Physics.Raycast(probe, -frame.up, out var hit, .75f, ~0, QueryTriggerInteraction.Ignore) ||
                        hit.rigidbody != wagon || Vector3.Dot(hit.normal, frame.up) < .85f ||
                        frame.InverseTransformPoint(hit.point).y > .24f) continue;
                    if (!Physics.CheckBox(hit.point + frame.up * (half.y + .055f), half, rotation, ~0, QueryTriggerInteraction.Ignore))
                    {
                        floor = hit.point;
                        return true;
                    }
                }
            floor = default;
            return false;
        }

        private static bool TryStationStorage(BoxCollider platform, Vector3 along, Vector3 inward, float start,
            Vector3 half, out Vector3 floor)
        {
            Physics.SyncTransforms();
            var rotation = Quaternion.LookRotation(-inward);
            Vector3 center = platform.bounds.center;
            Vector3 extent = platform.bounds.extents;
            float halfWidth = Mathf.Abs(inward.x) * extent.x + Mathf.Abs(inward.z) * extent.z;
            Vector3 back = center + inward * halfWidth;
            for (int pass = 0; pass < 2; pass++)
                foreach (float depth in new[] { .2f, .8f, -.38f, -.85f, -1.25f })
                    for (int i = 0; i < 19; i++)
                    {
                        float distance = start + (i % 2 == 0 ? i / 2 : -(i + 1) / 2) * 1.05f;
                        Vector3 point = back + inward * depth + along * distance;
                        if (!TryFloor(platform, point - inward * (depth + .75f), out var approach, warn: false) ||
                            !Physics.Raycast(new Vector3(point.x, approach.y + .65f, point.z), Vector3.down, out var hit, 1.35f,
                                ~0, QueryTriggerInteraction.Ignore) || hit.rigidbody || hit.normal.y < .85f ||
                            Mathf.Abs(hit.point.y - approach.y) > .42f ||
                            Physics.Linecast(approach + Vector3.up * .34f, hit.point + Vector3.up * .34f, ~0, QueryTriggerInteraction.Ignore) ||
                            (pass == 0 && !Physics.Raycast(hit.point + Vector3.up * .2f, Vector3.up, 4f, ~0, QueryTriggerInteraction.Ignore)) ||
                            Physics.CheckBox(hit.point + Vector3.up * (half.y + .05f), half, rotation, ~0, QueryTriggerInteraction.Ignore))
                            continue;
                        floor = hit.point;
                        return true;
                    }
            floor = default;
            return false;
        }

        private sealed class StowedProp : MonoBehaviour
        {
            private Rigidbody body;
            private Rigidbody support;
            private Vector3 localPosition;
            private Quaternion localRotation;
            private bool securedToTrain;
            private Rigidbody carrier;
            private MountedContacts trayContacts;

            internal void Mount(Rigidbody vehicle, Rigidbody wagon)
            {
                body = GetComponent<Rigidbody>();
                support = vehicle;
                securedToTrain = TrainDrive.IsTrainBody(vehicle);
                carrier = securedToTrain ? vehicle : wagon;
                // Cups and pot follow a pushable trolley. They must not push their own
                // support back as it moves underneath their kinematic targets.
                if (!securedToTrain && vehicle.TryGetComponent<ChaosCoffeeCart>(out _))
                {
                    trayContacts = new MountedContacts();
                    trayContacts.IgnoreMountedBody(vehicle, body);
                }
                localPosition = vehicle.transform.InverseTransformPoint(body.position);
                localRotation = Quaternion.Inverse(vehicle.rotation) * body.rotation;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
            }

            private void FixedUpdate()
            {
                // A tray on a trolley is nested cargo. Free its contents too when
                // the car derails so they cannot keep pushing the falling coach.
                if (!support || (carrier && !carrier.isKinematic))
                {
                    Release();
                    return;
                }
                Vector3 position = support.transform.TransformPoint(localPosition);
                body.MovePosition(position + SupportVelocity(position) * Time.fixedDeltaTime);
                body.MoveRotation(support.rotation * localRotation);
            }

            internal void Release()
            {
                enabled = false;
                trayContacts?.Restore();
                body.isKinematic = false;
                body.linearVelocity = support ? SupportVelocity(body.position) : Vector3.zero;
                Destroy(this);
            }

            private Vector3 SupportVelocity(Vector3 point) => securedToTrain
                ? TrainDrive.GuidedBodyVelocity(support, point) : support.GetPointVelocity(point);
        }

        private static void Stow(GameObject prop, Rigidbody support, Rigidbody carrier = null)
        {
            if (prop && support) prop.AddComponent<StowedProp>().Mount(support, carrier);
        }

        internal static bool IsStowed(Rigidbody prop) => prop && prop.TryGetComponent<StowedProp>(out var stowed) && stowed.enabled;

        internal static void Unstow(Rigidbody prop)
        {
            if (prop.TryGetComponent<StowedProp>(out var stowed) && stowed.enabled) stowed.Release();
        }

        /// <summary>Server: één willekeurig stuk grote bagage op een vrije plek op het vertrekperron (null = geen plek).</summary>
        internal static Rigidbody SpawnBigLuggage(ServiceStation departure, Transform train)
        {
            var platform = departure ? departure.Platform : null;
            if (!platform || !train) return null;
            var pick = BigLuggage[Random.Range(0, BigLuggage.Length)];
            var asset = Resources.Load<GameObject>(LuggagePrefix + pick.Name);
            if (!asset || !asset.GetComponent<NetworkObject>())
            {
                Debug.LogWarning($"ServiceGear: Resources/{LuggagePrefix}{pick.Name} ontbreekt (Tools > Conductor Chaos > Service Gear).");
                return null;
            }
            StationAxes(platform, train, out var along, out _, out var inward);
            var rotation = Quaternion.LookRotation(-inward, Vector3.up);
            Bounds bounds = Depot.DepotVehicles.LocalBounds(asset.transform);
            Vector3 half = Vector3.Max(bounds.extents + Vector3.one * .08f, new Vector3(.27f, .25f, .27f));
            if (!TryStationStorage(platform, along, inward, -4f, half, out var floor)) return null;
            var instance = Instantiate(asset, floor + Vector3.up * .03f, rotation);
            instance.GetComponent<NetworkObject>().Spawn(true);
            return instance.GetComponent<Rigidbody>();
        }

        /// <summary>Koffiekar met de kan en drie lege kopjes op het blad (plekken uit het model; FBX spiegelt X).</summary>
        internal static void SpawnCoffeeCart(Vector3 floor, Quaternion rotation, Rigidbody support,
            System.Action<GameObject> register = null, Vector3? potPosition = null)
        {
            const float top = .02f + .66f + .008f; // Wheel clearance and countertop height.
            var cart = Spawn(CoffeeCartResource, floor + Vector3.up * .02f, rotation, null);
            if (!cart) return;
            register?.Invoke(cart);
            Stow(cart, support);
            var cartBody = cart.GetComponent<Rigidbody>();
            if (potPosition.HasValue)
            {
                var pot = Spawn(CoffeePotResource, potPosition.Value, rotation, null);
                if (pot) register?.Invoke(pot);
            }
            else Place(CoffeePotResource, new Vector3(.25f, top, .12f));
            foreach (var spot in new[] { new Vector3(.03f, top, -.12f), new Vector3(.03f, top, .11f), new Vector3(.26f, top, -.12f) })
                Place(ChaosCoffeeCup.Resource, spot);

            void Place(string resource, Vector3 spot)
            {
                var item = Spawn(resource, floor + rotation * spot, rotation, null);
                if (item) register?.Invoke(item);
                Stow(item, cartBody, support);
            }
        }

        private static bool SpawnPusher(BoxCollider platform, Vector3 start, Vector3 along)
        {
            var rotation = Quaternion.LookRotation(along, Vector3.up);
            foreach (float offset in PusherPlatformOffsets)
            {
                if (!TryFloor(platform, start + along * offset, out var floor, warn: false)) continue;
                // Leave room for the blade, the handle and the people already waiting on the platform.
                if (Physics.CheckBox(floor + Vector3.up * .68f - along * .15f, new Vector3(.55f, .57f, .65f),
                    rotation, ~0, QueryTriggerInteraction.Ignore)) continue;
                Spawn(PusherResource, floor + Vector3.up * .08f, rotation, null);
                return true;
            }
            return false;
        }

        private static bool TryFloor(BoxCollider platform, Vector3 point, out Vector3 floor, bool warn = true)
        {
            floor = default;
            if (!Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore) ||
                hit.rigidbody || hit.normal.y < .8f || !ServiceStation.Contains(platform, hit.point + Vector3.up * .3f))
            {
                if (warn) Debug.LogWarning($"ServiceGear: geen vrije perronvloer bij {point}; dit voorwerp blijft weg.", platform);
                return false;
            }
            floor = hit.point;
            return true;
        }

        internal static GameObject Spawn(string resource, Vector3 position, Quaternion rotation, System.Action<ServiceGear> before)
        {
            var asset = Resources.Load<GameObject>(resource);
            if (!asset || !asset.GetComponent<NetworkObject>())
            {
                Debug.LogWarning($"ServiceGear: Resources/{resource} ontbreekt. Bouw hem met Tools > Conductor Chaos > Service Gear.");
                return null;
            }
            var instance = Instantiate(asset, position, rotation);
            if (instance.TryGetComponent<ServiceGear>(out var gear)) before?.Invoke(gear);
            instance.GetComponent<NetworkObject>().Spawn(true);
            return instance;
        }

        private static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var hit = Find(child, name);
                if (hit) return hit;
            }
            return null;
        }
    }
}
