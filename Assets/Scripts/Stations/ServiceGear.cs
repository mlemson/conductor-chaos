// Conductor Chaos — losse spullen op het vertrekperron, gedeeld over het netwerk (server-fysica, NetworkTransform,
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
        private Vector3 localGrip;
        private Quaternion toolFrame = Quaternion.identity;

        internal GearKind Kind => kind;
        internal float Liters => kind == GearKind.Jerrycan ? liters.Value : float.PositiveInfinity;
        internal bool AimsInHand => kind != GearKind.Jerrycan;
        private bool IsFireTool => kind is GearKind.Extinguisher or GearKind.Welder;
        private bool IsHandTool => IsFireTool || kind is GearKind.Mop or GearKind.CoffeePot or GearKind.CatchNet;
        private bool IsSweeper => kind is GearKind.Mop or GearKind.CatchNet;          // schuin naar de vloer, rust erop
        internal bool IsHeldByPlayer => holder;
        internal Vector3 WorkPosition => workPoint ? workPoint.position : transform.position;
        private Vector3 lastMopHead;
        private readonly RaycastHit[] floorProbe = new RaycastHit[12];
        private float nextFoam;
        internal float Charge => charge.Value;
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
            if (spout) spout.Open = false;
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
            hand = null;
            holder = null;
            body.isKinematic = false;
            body.detectCollisions = true;
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            if (holder && holder.TryGetControlHand(body, out var gripHand, out var palm, out _) && gripHand == hand)
            {
                Vector3 aimForward = holder.CabAimForward;
                if (IsSweeper)                                                  // dweilkop/hoepel schuin naar de vloer
                    aimForward = Quaternion.AngleAxis(kind == GearKind.Mop ? 38f : 22f, Vector3.Cross(Vector3.up, aimForward).normalized) * aimForward;
                else if (kind == GearKind.CoffeePot && pouring.Value)          // schenken: kan kantelt naar voren
                    aimForward = Quaternion.AngleAxis(45f, Vector3.Cross(Vector3.up, aimForward).normalized) * aimForward;
                Quaternion aim = Quaternion.LookRotation(aimForward, Vector3.up) * Quaternion.Inverse(toolFrame);
                Quaternion rotation = Quaternion.RotateTowards(body.rotation, aim, 540f * Time.fixedDeltaTime);
                Vector3 position = palm - rotation * Vector3.Scale(localGrip, transform.lossyScale);
                if (hoseStart)
                {
                    Vector3 offset = hoseIn ? transform.InverseTransformPoint(hoseIn.position) : Vector3.zero;
                    Vector3 anchor = rotation * Vector3.Scale(offset, transform.lossyScale);
                    position = hoseStart.position + Vector3.ClampMagnitude(position + anchor - hoseStart.position, HoseLength) - anchor;
                }
                if (IsSweeper && workPoint) RestOnFloor(palm, ref position, ref rotation, kind == GearKind.Mop ? .04f : .32f);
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
                bool pour = holder && liters.Value > 0f && NearbyCup() != null;
                if (pouring.Value != pour) pouring.Value = pour;
                if (pour) liters.Value = Mathf.Max(0f, liters.Value - spout.LitersPerSecond * Time.fixedDeltaTime);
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
            spout.GuidedInlet = !spout.Open ? null : kind == GearKind.CoffeePot ? NearbyCup() : NearbyDieselFiller();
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
            int n = Physics.RaycastNonAlloc(palm, reach / length, floorProbe, length + clearance + .05f, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Vector3 floor = default;
            for (int i = 0; i < n; i++)
            {
                var hit = floorProbe[i];
                if (hit.normal.y < .5f || hit.distance >= nearest || hit.rigidbody == body ||
                    (hit.rigidbody && hit.rigidbody.GetComponentInParent<PlaygroundPlayer>())) continue;
                nearest = hit.distance;
                floor = hit.point;
            }
            if (nearest == float.MaxValue) return;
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

        /// <summary>Kopje recht onder de tuit (een paar cm tot 40 cm lager, hooguit 12 cm opzij).</summary>
        private ILiquidInlet NearbyCup()
        {
            Vector3 outlet = spout.OutletPosition;
            ILiquidInlet nearest = null;
            float best = .12f * .12f;
            foreach (var inlet in LiquidInlets.All)
            {
                if (inlet is not ChaosCoffeeCup cup || !cup || !cup.HatchOpen) continue;
                Vector3 offset = outlet - inlet.Inlet;
                float flat = offset.x * offset.x + offset.z * offset.z;
                if (offset.y < .02f || offset.y > .4f || flat > best) continue;
                best = flat;
                nearest = inlet;
            }
            return nearest;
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

        /// <summary>Server, bij het klaarzetten van een dienst: spullen op het vertrekperron naast de loc.</summary>
        internal static void SpawnAtDeparture(ServiceStation departure, Transform train, bool diesel, bool snow)
        {
            var platform = departure ? departure.Platform : null;
            if (!platform || !train) return;
            Physics.SyncTransforms();
            Vector3 along = platform.size.x >= platform.size.z ? platform.transform.right : platform.transform.forward;
            along = Vector3.ProjectOnPlane(along, Vector3.up).normalized;
            Vector3 edge = platform.ClosestPoint(train.position);
            Vector3 inward = Vector3.ProjectOnPlane(platform.bounds.center - edge, Vector3.up);
            inward = (inward - Vector3.Project(inward, along)).normalized;
            if (inward.sqrMagnitude < .5f) inward = Vector3.Cross(Vector3.up, along);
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
                foreach (float d in new[] { 2.3f, 3.1f })
                    if (TryFloor(platform, edge + inward * 1.4f + towardPlatform * d, out var floor))
                        Spawn(JerrycanResource, floor + Vector3.up * .3f, facingTrack, null);
            }
            if (snow) SpawnPusher(platform, edge + inward * 1.6f, along);
            // Onboard Chaos: gereedschap en koffiekar liggen bij elke dienst klaar, richting het midden van het perron
            // (voorbij de dieselspullen), elk op de eerste vrije plek op de perronvloer.
            Vector3 intoPlatform = Vector3.Dot(platform.bounds.center - edge, along) >= 0f ? along : -along;
            ChaosFire.EnsureOnServer();
            ChaosMess.EnsureOnServer();
            ChaosCoffee.EnsureOnServer();
            var small = new Vector3(.35f, .3f, .35f);
            foreach (var (resource, d) in new[] { (ExtinguisherResource, 4.2f), (WelderResource, 4.9f), (MopResource, 5.8f),
                         (MopBucketResource, 6.6f), (CatchNetResource, 7.5f) })
                if (TryPlatformSpot(platform, edge, inward, intoPlatform, d, 1.1f, small, out var toolFloor))
                    Spawn(resource, toolFloor + Vector3.up * .05f, facingTrack, null);
            if (TryPlatformSpot(platform, edge, inward, intoPlatform, 9f, 1.4f, new Vector3(.62f, .5f, .4f), out var cartFloor))
                SpawnCoffeeCart(cartFloor, Quaternion.LookRotation(along, Vector3.up));
        }

        /// <summary>Eerste vrije plek op de perronvloer: begint `start` m langs het perron (in `into`-richting) en `depth` m
        /// van de rand, schuift dan verder langs het perron en dieper het perron op. Vrij = er staat niets in een doos
        /// met halve maten `half` (op de vloer).</summary>
        private static bool TryPlatformSpot(BoxCollider platform, Vector3 edge, Vector3 inward, Vector3 into, float start,
            float depth, Vector3 half, out Vector3 floor)
        {
            Physics.SyncTransforms();                                           // net gespawnde spullen tellen mee
            var rotation = Quaternion.LookRotation(-inward, Vector3.up);
            foreach (float extraDepth in new[] { 0f, .7f, 1.4f, -.3f })
                for (int k = 0; k < 24; k++)
                {
                    float d = start + (k % 2 == 0 ? k / 2 : -(k + 1) / 2) * .9f;
                    if (!TryFloor(platform, edge + inward * (depth + extraDepth) + into * d, out floor, warn: false)) continue;
                    if (!Physics.CheckBox(floor + Vector3.up * (half.y + .06f), half, rotation, ~0, QueryTriggerInteraction.Ignore))
                        return true;
                }
            floor = default;
            Debug.LogWarning("ServiceGear: geen vrije perronplek gevonden; dit voorwerp blijft weg.", platform);
            return false;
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
            Physics.SyncTransforms();
            Vector3 along = platform.size.x >= platform.size.z ? platform.transform.right : platform.transform.forward;
            along = Vector3.ProjectOnPlane(along, Vector3.up).normalized;
            Vector3 edge = platform.ClosestPoint(train.position);
            Vector3 inward = Vector3.ProjectOnPlane(platform.bounds.center - edge, Vector3.up);
            inward = (inward - Vector3.Project(inward, along)).normalized;
            if (inward.sqrMagnitude < .5f) inward = Vector3.Cross(Vector3.up, along);
            var rotation = Quaternion.LookRotation(-inward, Vector3.up);
            Vector3 into = Vector3.Dot(platform.bounds.center - edge, along) >= 0f ? along : -along;
            if (!TryPlatformSpot(platform, edge, inward, into, 11f, 2.4f, new Vector3(1.05f, .8f, 1.05f), out var floor)) return null;
            var instance = Instantiate(asset, floor + Vector3.up * .03f, rotation);
            instance.GetComponent<NetworkObject>().Spawn(true);
            return instance.GetComponent<Rigidbody>();
        }

        /// <summary>Koffiekar met de kan en drie lege kopjes op het blad (plekken uit het model; FBX spiegelt X).</summary>
        private static void SpawnCoffeeCart(Vector3 floor, Quaternion rotation)
        {
            const float top = .02f + .66f + .008f;                              // kar staat 2 cm hoog; blad op 0,66 m
            Spawn(CoffeeCartResource, floor + Vector3.up * .02f, rotation, null);
            Spawn(CoffeePotResource, floor + rotation * new Vector3(.25f, top, .12f), rotation, null);
            foreach (var spot in new[] { new Vector3(.03f, top, -.12f), new Vector3(.03f, top, .11f), new Vector3(.26f, top, -.12f) })
                Spawn(ChaosCoffeeCup.Resource, floor + rotation * spot, rotation, null);
        }

        private static void SpawnPusher(BoxCollider platform, Vector3 start, Vector3 along)
        {
            var rotation = Quaternion.LookRotation(along, Vector3.up);
            foreach (float offset in PusherPlatformOffsets)
            {
                if (!TryFloor(platform, start + along * offset, out var floor, warn: false)) continue;
                // Leave room for the blade, the handle and the people already waiting on the platform.
                if (Physics.CheckBox(floor + Vector3.up * .68f - along * .15f, new Vector3(.55f, .57f, .65f),
                    rotation, ~0, QueryTriggerInteraction.Ignore)) continue;
                Spawn(PusherResource, floor + Vector3.up * .08f, rotation, null);
                return;
            }
            Debug.LogWarning("ServiceGear: geen vrije plek voor de sneeuwschuiver op het vertrekperron.", platform);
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

        private static void Spawn(string resource, Vector3 position, Quaternion rotation, System.Action<ServiceGear> before)
        {
            var asset = Resources.Load<GameObject>(resource);
            if (!asset || !asset.GetComponent<NetworkObject>())
            {
                Debug.LogWarning($"ServiceGear: Resources/{resource} ontbreekt. Bouw hem met Tools > Conductor Chaos > Service Gear.");
                return;
            }
            var instance = Instantiate(asset, position, rotation);
            if (instance.TryGetComponent<ServiceGear>(out var gear)) before?.Invoke(gear);
            instance.GetComponent<NetworkObject>().Spawn(true);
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
