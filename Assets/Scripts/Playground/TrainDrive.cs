using System.Collections.Generic;
using ConductorChaos.Stations;
using ConductorChaos.Track;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace ConductorChaos.Playground
{
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(Rigidbody))]
    public sealed class TrainDrive : NetworkBehaviour
    {
        [SerializeField] private TrackPiece firstTrack;
        [SerializeField] private float startDistance;
        [SerializeField] private float maximumSpeed = 6f;
        [SerializeField] private float acceleration = 2f;
        [SerializeField, Min(1f)] private float secondsPerFuelUnit = 35f;
        [SerializeField] private Rigidbody[] availableWagons = System.Array.Empty<Rigidbody>();
        private readonly NetworkVariable<bool> powered = new(false);
        private readonly NetworkVariable<bool> buttonDown = new(false);
        private readonly NetworkVariable<float> throttle = new(0f);
        private readonly NetworkVariable<bool> snowPlow = new();
        private GameObject snowPlowModel;

        internal void InstallSnowPlow(bool installed)
        {
            if (IsServer) snowPlow.Value = installed;
        }
        private readonly NetworkVariable<float> displayedSpeed = new(0f);
        private readonly NetworkVariable<float> steamHeat = new();
        private readonly NetworkVariable<bool> steamPipeBroken = new();
        private readonly NetworkVariable<byte> steamRepairHits = new();
        private const int RequiredSteamHits = 4;
        private SphereCollider steamValve;
        private SteamPipeRepair steamPipe;
        private float nextSteamHit, coalSurge, visibleFlame;
        internal bool SteamPipeBroken => steamPipeBroken.Value;
        internal bool InRedZone => steamValve && steamHeat.Value >= .70f;
        internal float HeatFraction => steamHeat.Value;
        private readonly NetworkVariable<float> doorAngle = new(0f);
        private readonly NetworkVariable<Vector4> wagonDoorOffsets = new(Vector4.zero);
        private NetworkList<byte> endDoorsOpen;
        private readonly List<EndDoor> endDoors = new();
        private const float EndDoorTravel = 0.46f;
        private const float FuelCapacity = 3f;
        private const float StartingFuel = FuelCapacity * 0.5f;
        private readonly NetworkVariable<float> fuel = new(StartingFuel);
        // Depot: de diesel heeft een tank die leegraakt. Bijvullen door diesel (jerrycan of pompslang) in een gele vuldop
        // op de zijkant te gieten; de rode knop (Button_Alarm) is het waarschuwingslampje.
        private const float DieselBurnFactor = 2.5f, DieselLitersPerUnit = 40f;    // volle tank = 120 liter
        private bool dieselTank;
        private Transform dieselLamp;
        private Light dieselLampLight;
        private readonly List<GameObject> dieselFillers = new();
        // Microfoon op het diesel-bureau: wie hem vastpakt roept om (TrainAnnouncer). ulong.MaxValue = niemand.
        private const ulong NoMicHolder = ulong.MaxValue;
        private readonly NetworkVariable<ulong> micHolder = new(NoMicHolder);
        private SphereCollider micCollider;
        private Transform micHand;
        private static readonly List<TrainDrive> microphones = new();
        internal static bool MicrophoneHeldBy(ulong client)
        {
            foreach (var train in microphones)
                if (train && train.IsSpawned && train.micHolder.Value == client) return true;
            return false;
        }
        // Relative to the locomotive, so a resting shovel costs nothing while driving and never trails behind on clients.
        private readonly NetworkVariable<Vector3> shovelPosition = new();
        private readonly NetworkVariable<Quaternion> shovelRotation = new(Quaternion.identity);
        [SerializeField] private bool startWithCoupledWagons;
        private bool awaitingConsist, invalidConsist;
        private bool tiltLever;
        private Transform stopButton, generatedStartButton;
        private Vector3 startButtonRest;
        private Quaternion speedNeedleRest;
        private const float LeverTilt = 42f; // zichtbaar ruime slag van de rijhendel (vol gas / vol achteruit)
        private Rigidbody body;
        private TrackPiece track;
        private HighlandWorld highlands;
        private float distance, speed;
        private Transform lever;
        private Transform leverParent;
        private Transform leverPivot;
        private Rigidbody leverBody;
        private PlaygroundPlayer[] players = System.Array.Empty<PlaygroundPlayer>();
        private float nextPlayerScan;
        private Transform leverHand;
        // Trekhendel (cabine v3): schuift langs de verticale as van de loc door de sleuf in de lessenaar.
        // Boven = vooruit, midden = neutraal, onder = achteruit. Moet gelijk zijn aan LEVER_TRAVEL in build_locomotive.py.
        private const float LeverTravel = 0.19f;
        private float leverOffset, leverGripPitch, leverGripOffset;
        private Vector3 leverRestPosition, leverSlideAxis;
        private Vector3 leverPosition, leverScale;
        private Collider[] leverColliders;
        private bool[] leverColliderEnabled;
        private readonly Collider[] buttonContacts = new Collider[16];
        private float nextButtonPress;
        private Transform startButton;
        private Renderer startButtonRenderer;
        private MaterialPropertyBlock buttonOriginalProperties, buttonProperties;
        private Light startButtonLight;
        private bool? buttonLit;
        private Transform speedNeedle, heatNeedle, cabLamp;
        private float displayedHeat;
        private Light cabLampLight;
        private Transform fireboxDoor, fireboxLatch, doorHand;
        private Rigidbody doorBody;
        private SphereCollider latchCollider;
        private Quaternion doorRest;
        private Vector3 previousDoorHand;
        private float doorOpeningSign;
        private Transform shovel, shovelLoad, coalScoopPoint, fireboxFeedPoint, fireboxFlame;
        private Transform shovelParent;
        private Rigidbody shovelBody;
        private Pose shownShovel;
        private SphereCollider shovelGrip;
        private BoxCollider shovelBlade, addedCoalBinCollider;
        private readonly BoxCollider[] shovelRims = new BoxCollider[3];
        private Collider[] originalShovelColliders;
        private bool[] originalShovelColliderStates;
        private Transform coalBin, smokeOrigin;
        // Waar de schepkolen liggen: sinds cabine v3 de 'CoalStock' op de kolenwagen (oudere modellen: 'CoalBin' in de loc).
        // De thuisposities van de brokken staan in de ruimte van dat voertuig.
        private Transform coalSource;
        private Rigidbody coalSourceBody;
        private MeshFilter cabin;
        private TrainSteamEffects steamEffects;
        private readonly List<Rigidbody> coalBodies = new();
        private readonly List<Rigidbody> looseCoal = new();
        private readonly List<Vector3> coalHomes = new();
        private readonly List<Quaternion> coalHomeRotations = new();
        private readonly List<float> coalRespawnTimes = new();
        // Losse kolen in de tenderbak: brokken die stil liggen 'slapen' (kinematisch, als kind van de wagen), zodat ze
        // vast meerijden. Scheppen of een brok grijpen schakelt de gewone fysica weer in.
        private readonly List<bool> coalAsleep = new();
        private readonly List<Pose> coalRestPoses = new();
        private readonly List<float> coalCalmTime = new();
        private readonly List<float> coalRadius = new();
        private readonly Dictionary<Rigidbody, int> coalIndex = new();
        private Bounds coalBinLocal;
        // Kolenposes zijn relatief aan het voertuig met de kolen (coalSource): stil liggende kolen veranderen dan niet.
        private NetworkList<CoalPose> coalPoses;
        private static readonly Dictionary<Rigidbody, TrainDrive> GrippableCoal = new();
        private readonly Dictionary<Rigidbody, (Pose From, Pose To)> guidedMotion = new();
        private static readonly Dictionary<Rigidbody, TrainDrive> ControlOwners = new();
        private readonly WagonDoorPanel[] wagonDoors = new WagonDoorPanel[4];   // 0/1: platform side, 2/3: far side (DoorLeaf_*_Far)
        private const float WagonDoorTravel = 0.56f;
        private const float WagonDoorLeadIn = 0.08f;
        private const float WagonDoorInset = 0.05f;
        private const float WagonDoorPanelGrip = 0.65f;

        private sealed class WagonDoorPanel
        {
            public Transform Leaf, Hand;
            public Rigidbody Body;
            public BoxCollider Panel;
            public CapsuleCollider OutsideHandle, InsideHandle;
            public Collider[] OriginalColliders;
            public bool[] OriginalEnabled;
            public Vector3 RestPosition;
            public float PreviousHandX;
            public bool OpensNegative;
            public float Inward = -1f;
        }

        internal sealed class EndDoor
        {
            public Rigidbody Vehicle;
            public GameObject Root;
            public Transform Left, Right;
            public Vector3 LeftRest, RightRest;
            public Vector3 Slide;
            public bool Automatic;
            public float Opening, HoldUntil;
            public float NextManualPush;

            public bool HasPlayerNear(Vector3 playerPosition)
            {
                Transform frame = Left.parent;
                Vector3 offset = frame.InverseTransformPoint(playerPosition) - (LeftRest + RightRest) * .5f;
                Vector3 across = Slide.normalized;
                Vector3 through = Vector3.Cross(Vector3.up, across);
                return Mathf.Abs(Vector3.Dot(offset, through)) <= (Automatic ? 2f : 1.65f) &&
                    Mathf.Abs(Vector3.Dot(offset, across)) <= .85f && offset.y >= -.45f && offset.y <= 2f;
            }

            public bool HasNearbyPlayer()
            {
                foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                    if (player && player.IsSpawned && player.gameObject.scene == Root.scene && HasPlayerNear(player.transform.position))
                        return true;
                return false;
            }

            public bool ShouldOpen(bool nearby)
            {
                if (nearby) HoldUntil = Time.time + 0.65f;
                return nearby || Time.time < HoldUntil;
            }

            public void Apply(float opening)
            {
                Opening = opening;
                Left.localPosition = LeftRest + Slide * opening;
                Right.localPosition = RightRest - Slide * opening;
            }
        }

        // Positie/rotatie relatief aan het voertuig waar de kolen bij horen (coalSource), niet in wereldruimte.
        private struct CoalPose : INetworkSerializable, System.IEquatable<CoalPose>
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public bool Visible;
            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Position);
                serializer.SerializeValue(ref Rotation);
                serializer.SerializeValue(ref Visible);
            }
            public bool Equals(CoalPose other) => Visible == other.Visible && Position == other.Position && Rotation == other.Rotation;
        }

        internal static void ConfigureMotionPresentation(Rigidbody vehicle, bool authoritative)
        {
            vehicle.interpolation = authoritative ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            if (!vehicle.TryGetComponent<NetworkTransform>(out var sync)) return;
            sync.UseUnreliableDeltas = true;
            AlignInterpolation(sync);
        }

        // Interpolate passengers, cargo and the crew on the same timeline as their carriage.
        internal static void AlignInterpolation(NetworkTransform sync)
        {
            sync.PositionInterpolationType = NetworkTransform.InterpolationTypes.LegacyLerp;
            sync.RotationInterpolationType = NetworkTransform.InterpolationTypes.LegacyLerp;
            sync.PositionLerpSmoothing = sync.RotationLerpSmoothing = true;
            sync.PositionMaxInterpolationTime = sync.RotationMaxInterpolationTime = .065f;
        }

        private void Awake()
        {
            coalPoses = new NetworkList<CoalPose>();
            endDoorsOpen = new NetworkList<byte>();
            // Depot (#239): de gekozen loc vervangt het stoommodel vóór het spawnen, op host en clients gelijk.
            Depot.DepotVehicles.ApplyLocomotive(this, availableWagons);
            TrainBreakdowns.PrepareDoors(gameObject);
            TrainRunningGear.AttachVehicle(transform);
            foreach (var wagon in availableWagons)
                if (wagon)
                {
                    TrainBreakdowns.PrepareDoors(wagon.gameObject);
                    TrainRunningGear.AttachVehicle(wagon.transform);
                }
        }

        internal void SetDepotPerformance(float topSpeed, float accelerationRate)
        {
            maximumSpeed = Mathf.Max(1f, topSpeed);
            acceleration = Mathf.Max(.1f, accelerationRate);
        }

        /// <summary>De gekoppelde wagons in volgorde vanaf de loc (voor de HUD).</summary>
        internal IReadOnlyList<Rigidbody> CoupledWagons => coupledWagons;
        internal Rigidbody LocomotiveBody => body;
        internal bool ServiceCoachVisible => serviceCoach && serviceCoachVisible.Value;
        internal Rigidbody ServiceCoachBody => ServiceCoachVisible ? serviceCoach : null;
        // Loose stoking tools are replicated by this train instead of individual NetworkObjects.
        internal bool TryGetCarryPart(Rigidbody item, out int part)
        {
            if (item == shovelBody) { part = -1; return true; }
            if (coalIndex.TryGetValue(item, out int index)) { part = index + 1; return true; }
            part = 0;
            return false;
        }

        internal Rigidbody CarryPart(int part) => part == -1 ? shovelBody :
            part > 0 && part <= coalBodies.Count ? coalBodies[part - 1] : null;

        internal static bool IsCoalBody(Rigidbody target) => target && GrippableCoal.ContainsKey(target);

        // Locomotieven en wagons van alle treinen (issue #214: een wissel is bezet zolang er een op staat).
        private static readonly HashSet<Rigidbody> TrainBodies = new();
        internal static bool IsTrainBody(Rigidbody target) => target && TrainBodies.Contains(target);

        internal static void WakeGrippedCoal(Rigidbody target)
        {
            if (target && GrippableCoal.TryGetValue(target, out var train)) train.WakeCoal(train.coalIndex[target]);
        }

        internal static Rigidbody FindGuidedSupport(Rigidbody surface)
        {
            if (!surface || !surface.isKinematic) return null;
            var owner = GrippableCoal.TryGetValue(surface, out var coalOwner) ? coalOwner : FindControlOwner(surface);
            return owner ? owner.GuidedSupport(surface) : null;
        }

        internal static Vector3 GuidedBodyVelocity(Rigidbody surface, Vector3 point)
        {
            var owner = FindControlOwner(surface);
            return owner && surface ? owner.GuidedPointVelocity(surface, point) : Vector3.zero;
        }

        internal Rigidbody GuidedSupport(Rigidbody surface)
        {
            if (!surface || !surface.isKinematic) return null;
            if (coalIndex.ContainsKey(surface)) surface = coalSourceBody;
            return surface && surface.isKinematic && couplers.ContainsKey(surface) ? surface : null;
        }

        internal Vector3 GuidedPointVelocity(Rigidbody vehicle, Vector3 point)
        {
            if (!vehicle.isKinematic) return vehicle.GetPointVelocity(point);
            if (!guidedMotion.TryGetValue(vehicle, out var motion)) return Vector3.zero;
            Vector3 local = Quaternion.Inverse(motion.From.rotation) * (point - motion.From.position);
            Vector3 velocity = (motion.To.position + motion.To.rotation * local - point) / Time.fixedDeltaTime;
            // A wagon can snap onto its rail pose when it couples.
            return Vector3.ClampMagnitude(velocity, TopSpeed + 3f);
        }

        private void MoveGuidedBody(Rigidbody vehicle, Vector3 position, Quaternion rotation)
        {
            guidedMotion[vehicle] = (new Pose(vehicle.position, vehicle.rotation), new Pose(position, rotation));
            vehicle.MovePosition(position);
            vehicle.MoveRotation(rotation);
        }
        internal static TrainDrive FindControlOwner(Rigidbody target) =>
            target && ControlOwners.TryGetValue(target, out var owner) ? owner : target ? target.GetComponentInParent<TrainDrive>() : null;

        internal bool TryGetCabin(Vector3 playerPosition, float margin, out Transform frame)
        {
            frame = null;
            if (!IsSpawned || !cabin || !cabin.sharedMesh) return false;
            Bounds bounds = cabin.sharedMesh.bounds;
            bounds.Expand(margin * 2f);
            if (!bounds.Contains(cabin.transform.InverseTransformPoint(playerPosition + transform.up * 0.15f))) return false;
            frame = cabin.transform;
            return true;
        }

        internal Vector3 ClampCabinEye(Vector3 eye)
        {
            Bounds bounds = cabin.sharedMesh.bounds;
            Vector3 margin = new Vector3(0.24f, 0.12f, 0.24f);
            Vector3 min = bounds.min + margin;
            Vector3 max = bounds.max - margin;
            return new Vector3(Mathf.Clamp(eye.x, min.x, max.x), Mathf.Clamp(eye.y, min.y, max.y),
                Mathf.Clamp(eye.z, min.z, max.z));
        }
        internal bool TryFindRecoveryPoint(System.Predicate<Vector3> hasRoom, out Vector3 point, out Vector3 velocity)
        {
            point = velocity = Vector3.zero;
            if (!IsSpawned || !body) return false;
            Rigidbody support = body;
            if (!FindRecoveryFloor(body, hasRoom, out point))
            {
                support = null;
                foreach (var wagon in coupledWagons)
                    if (wagon && FindRecoveryFloor(wagon, hasRoom, out point))
                    {
                        support = wagon;
                        break;
                    }
            }
            if (!support) return false;
            velocity = GuidedPointVelocity(support, point);
            return true;
        }

        private bool FindRecoveryFloor(Rigidbody vehicle, System.Predicate<Vector3> hasRoom, out Vector3 point)
        {
            Transform frame = vehicle.transform;
            Vector3 center = vehicle == body && cabin && cabin.sharedMesh
                ? cabin.transform.TransformPoint(cabin.sharedMesh.bounds.center)
                : frame.TransformPoint(0f, 0f, couplers.TryGetValue(vehicle, out var coupling) ? coupling.Center : railCenterOffset);
            for (int i = 0; i < 9; i++)
            {
                float offset = i == 0 ? 0f : (i % 2 == 0 ? -1f : 1f) * ((i + 1) / 2) * .55f;
                Vector3 origin = center + frame.right * offset + Vector3.up * 3f;
                float highest = float.NegativeInfinity;
                point = default;
                foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
                {
                    float height = frame.InverseTransformPoint(hit.point).y;
                    if (hit.rigidbody != vehicle || hit.normal.y < .7f || height < -.2f || height > .9f ||
                        height <= highest || !hasRoom(hit.point)) continue;
                    point = hit.point;
                    highest = height;
                }
                if (float.IsFinite(highest)) return true;
            }
            point = default;
            return false;
        }
        private Transform shovelHand;
        private bool shovelHeld;
        private Vector3 previousShovelHand, shovelReleaseVelocity;
        private Collider[] shovelHolderColliders;
        private Vector3 shovelRestPosition;
        private Quaternion shovelRestRotation, shovelBladeRotation;
        private Vector3 shovelStartPosition;
        private Quaternion shovelStartRotation;
        private Light firelight;
        private bool canStoke;
        internal bool HasCoalFurnace => IsSpawned && canStoke;
        internal bool HasDieselTank => IsSpawned && dieselTank;
        /// <summary>Server: diesel die in een vuldop is gegoten.</summary>
        internal void AddDiesel(float liters)
        {
            if (IsServer && dieselTank) fuel.Value = Mathf.Min(FuelCapacity, fuel.Value + liters / DieselLitersPerUnit);
        }
        /// <summary>Vanuit DepotVehicles in Awake, vóór het spawnen, op host en clients gelijk.</summary>
        internal void EnableDieselTank() => dieselTank = true;
        internal float FuelFraction => fuel.Value / FuelCapacity;
        internal bool ServicePowerOn => powered.Value;
        internal float ServiceSpeed => displayedSpeed.Value;
        private float TopSpeed => steamValve ? maximumSpeed * 1.55f : maximumSpeed;
        internal string SteamWarning => !steamValve ? null : steamPipeBroken.Value
            ? GameLanguage.Text("Storing: stoomleiding")
            : null;
        private bool SteamRepairReady => ServiceSpeed < .22f && Mathf.Abs(throttle.Value) < .08f && steamHeat.Value <= .45f;
        internal Vector3 ServiceRailPosition => transform.TransformPoint(0f, -TrackPiece.RailToTrainPivot, railCenterOffset);
        internal bool ServiceDerailed => derailed;
        internal bool DoorsClosedOn(Rigidbody vehicle)
        {
            if (vehicle == serviceCoach && !ServiceDoorsClosed) return false;
            for (int i = 0; i < endDoors.Count; i++)
                if (endDoors[i].Vehicle == vehicle && endDoors[i].Opening > .08f) return false;
            return !vehicle.TryGetComponent<TrainBreakdowns>(out var variants) || variants.DoorsClosed;
        }

        internal bool ServiceDoorsClosed
        {
            get
            {
                if (!serviceCoachVisible.Value) return true;
                Vector4 offsets = wagonDoorOffsets.Value;
                for (int i = 0; i < wagonDoors.Length; i++)
                    if (wagonDoors[i] != null && !WagonDoorIsClosed(offsets[i])) return false;
                return true;
            }
        }
        internal bool ServiceDoorOpened
        {
            get
            {
                Vector4 offsets = wagonDoorOffsets.Value;
                for (int i = 0; i < wagonDoors.Length; i++)
                    if (Mathf.Abs(offsets[i]) >= .38f) return true;
                return false;
            }
        }
        internal bool IsServiceDoorOpen(Transform doorway)
        {
            if (!serviceCoachVisible.Value) return false;
            Vector4 offsets = wagonDoorOffsets.Value;
            float nearest = float.PositiveInfinity;
            float clearance = 0f;
            var wagon = doorway.GetComponentInParent<Rigidbody>();
            if (!wagon) return false;
            for (int i = 0; i < wagonDoors.Length; i += 2)
            {
                var left = wagonDoors[i];
                var right = wagonDoors[i + 1];
                if (left == null || right == null || left.Body == null || right.Body == null) continue;
                if (left.Leaf.parent.GetComponentInParent<Rigidbody>() != wagon ||
                    right.Leaf.parent.GetComponentInParent<Rigidbody>() != wagon) continue;
                Vector3 center = (left.Leaf.parent.TransformPoint(left.RestPosition) +
                    right.Leaf.parent.TransformPoint(right.RestPosition)) * .5f;
                float distance = (doorway.position - center).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                clearance = Mathf.Abs(WagonDoorDisplacement(offsets[i]).x) +
                    Mathf.Abs(WagonDoorDisplacement(offsets[i + 1]).x);
            }
            return clearance >= .38f;
        }
        private Quaternion leverRest;
        private float railCenterOffset, rearwardRailSign;
        private const float CouplingRange = 1.05f;
        private readonly Dictionary<TrackPiece, TrackPiece> previous = new();
        private readonly Dictionary<TrackPiece, TrackPiece> following = new();
        private CampaignShortcut campaignShortcut;
        private bool usedShortcut;
        private TrackPiece[] railPieces = System.Array.Empty<TrackPiece>();
        private readonly RaycastHit[] railObstacleHits = new RaycastHit[32];
        private readonly Collider[] lowRailObstacleHits = new Collider[32];
        private readonly Dictionary<Rigidbody, LooseWagon> looseWagons = new();
        private readonly List<Rigidbody> coupledWagons = new();
        // Server: onderhoudspunten van loc en wagons, één keer per seconde opnieuw verzameld (het depot wisselt modellen).
        private readonly List<RepairPoint> breakdownPoints = new();
        private float breakdownScanAt, breakdownFactor = 1f;
        private readonly NetworkVariable<bool> serviceCoachVisible = new(true);
        private Rigidbody serviceCoach;
        private readonly List<Renderer> hiddenCoachRenderers = new();
        private readonly List<Collider> hiddenCoachColliders = new();
        private readonly Dictionary<Rigidbody, float> couplingGaps = new();
        private readonly Dictionary<Rigidbody, CouplerLayout> couplers = new();
        private readonly HashSet<Rigidbody> reversedWagons = new();
        private readonly List<MeshCollider> derailColliders = new();
        private readonly List<BoxCollider> derailBoxes = new();
        private readonly List<Joint> derailJoints = new();
        private readonly MountedContacts derailContacts = new();
        private PhysicsMaterial derailMaterial;
        private readonly List<(Rigidbody Vehicle, float Mass)> derailMasses = new();
        private bool derailed;

        private sealed class LooseWagon
        {
            public TrackPiece Piece;
            public float Along, Speed;
            public bool Reversed;
            public Vector3 Offset;
            public readonly Dictionary<PlaygroundPlayer, Vector3> Pushes = new();
        }

        private readonly struct CouplerLayout
        {
            public readonly Vector3 Positive, Negative;
            public readonly float FrontSign;
            public CouplerLayout(Vector3 front, Vector3 rear)
            {
                bool frontIsPositive = front.x > rear.x;
                Positive = frontIsPositive ? front : rear;
                Negative = frontIsPositive ? rear : front;
                FrontSign = frontIsPositive ? 1f : -1f;
            }
            public float Center => (Positive.z + Negative.z) * 0.5f;
        }

        public void Configure(TrackPiece first, float start) { firstTrack = first; startDistance = start; }
        public bool HasConfiguredWagon(Rigidbody wagon) => wagon && System.Array.IndexOf(availableWagons, wagon) >= 0;

        public void ConfigureWagons(Rigidbody[] wagons, bool coupledAtStart = false)
        {
            availableWagons = wagons;
            startWithCoupledWagons = coupledAtStart;
        }
        internal bool IsCabControlCollider(Collider candidate) =>
            candidate && (candidate == latchCollider || candidate == micCollider || IsShovelGrip(candidate) || IsLeverHandle(candidate) ||
                IsWagonDoorPanel(candidate) || IsWagonDoorHandle(candidate));

        internal bool IsWagonDoorPanel(Collider candidate)
        {
            if (!candidate) return false;
            foreach (var door in wagonDoors)
                if (door != null && candidate == door.Panel) return true;
            return false;
        }

        internal bool IsWagonDoorHandle(Collider candidate)
        {
            if (!candidate) return false;
            foreach (var door in wagonDoors)
                if (door != null && (candidate == door.OutsideHandle || candidate == door.InsideHandle)) return true;
            return false;
        }

        internal bool CanReachLever(Collider candidate, Vector3 position) => IsLeverHandle(candidate) &&
            (tiltLever ? (candidate.ClosestPoint(position) - position).sqrMagnitude < 1.5f * 1.5f : TryGetCabin(position, .12f, out _));

        internal bool IsLeverHandle(Collider candidate) => leverPivot && candidate && candidate.transform == leverPivot;
        internal bool IsShovelGrip(Collider candidate) => candidate && (candidate == shovelGrip || candidate.transform == shovelLoad);

        internal bool TryClaimCabControl(Collider candidate, Transform hand)
        {
            if (candidate && candidate == micCollider)
            {
                if (micHand && micHand != hand) return false;
                var player = hand ? hand.GetComponentInParent<PlaygroundPlayer>() : null;
                if (!player) return false;
                micHand = hand;
                if (IsServer) micHolder.Value = player.OwnerClientId;
                return true;
            }
            if (!IsShovelGrip(candidate)) return true;
            if (shovelHand && shovelHand != hand) return false;
            shovelHand = hand;
            return true;
        }

        internal void ReleaseCabControl(Collider candidate, Transform hand)
        {
            if (candidate && candidate == micCollider && micHand == hand)
            {
                micHand = null;
                if (IsServer) micHolder.Value = NoMicHolder;
            }
            if (IsShovelGrip(candidate) && shovelHand == hand) shovelHand = null;
        }

        public override void OnNetworkSpawn()
        {
            body = GetComponent<Rigidbody>();
            derailed = false;
            usedShortcut = false;
            body.isKinematic = true;
            body.useGravity = false;
            tiltLever = false;
            lever = startButton = stopButton = speedNeedle = dieselLamp = null;
            Transform hornButton = null;
            ConfigureMotionPresentation(body, IsServer);
            if (IsServer) { micHolder.Value = NoMicHolder; powered.Value = false; throttle.Value = 0f; displayedSpeed.Value = 0f; doorAngle.Value = 0f; wagonDoorOffsets.Value = Vector4.zero; speed = 0f; buttonDown.Value = false; nextButtonPress = 0f; }
            coalBin = coalScoopPoint = coalSource = null;
            coalSourceBody = null;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Regulator" && !tiltLever) { lever = t; leverRest = t.localRotation; }
                if (t.name == "HeatNeedle") heatNeedle = t;
                if (t.name == "CabLamp") cabLamp = t;
                if (t.name == "ThrottleLever") { lever = t; leverRest = t.localRotation; tiltLever = true; }
                if (t.name == "StartButton" || t.name == "Button_Start") startButton = t;
                if (t.name == "Button_Stop") stopButton = t;
                if (t.name == "Button_Alarm") dieselLamp = t;
                if (t.name == "Button_Horn") hornButton = t;
                if (t.name == "SpeedNeedle") speedNeedle = t;
                if (t.name == "FireboxDoor") fireboxDoor = t;
                if (t.name == "FireboxLatch") fireboxLatch = t;
                if (t.name == "CoalShovel") shovel = t;
                if (t.name == "CoalBin" || t.name == "CoalStock") coalBin = t;
                if (t.name == "Cab") cabin = t.GetComponent<MeshFilter>();
                if (t.name == "ChimneySmoke") smokeOrigin = t;
                if (t.name == "Wheels") TrainRunningGear.Attach(t);
                if (t.name == "ShovelLoad") shovelLoad = t;
                if (t.name == "CoalScoopPoint") coalScoopPoint = t;
                if (t.name == "FireboxFeedPoint") fireboxFeedPoint = t;
                if (t.name == "FireboxFlame") fireboxFlame = t;
            }
            if (tiltLever && !startButton) startButton = CreatePowerButton();
            if (startButton) startButtonRest = startButton.localPosition;
            if (dieselLamp && hornButton) CreateMicrophone(hornButton, dieselLamp);
            if (dieselTank)
            {
                CreateDieselFillers();
                if (dieselLamp)
                {
                    var warning = new GameObject("Tanklampje");
                    warning.transform.SetParent(dieselLamp, false);
                    warning.transform.localPosition = Vector3.up * .06f;
                    dieselLampLight = warning.AddComponent<Light>();
                    dieselLampLight.type = LightType.Point;
                    dieselLampLight.color = new Color(1f, .55f, .1f);
                    dieselLampLight.range = .6f;
                    dieselLampLight.intensity = 1.2f;
                    dieselLampLight.shadows = LightShadows.None;
                    dieselLampLight.enabled = false;
                }
            }
            if (speedNeedle) speedNeedleRest = speedNeedle.localRotation;
            CreateCabControls();
            if (cabLamp)
            {
                var glow = new GameObject("Cabinelamp licht");
                glow.transform.SetParent(cabLamp, false);
                glow.transform.localPosition = Vector3.down * 0.11f;
                cabLampLight = glow.AddComponent<Light>();
                cabLampLight.type = LightType.Point;
                cabLampLight.color = new Color(1f, 0.925f, 0.63f);
                cabLampLight.range = 2.4f;
                cabLampLight.intensity = 0.6f;
                cabLampLight.shadows = LightShadows.None;
            }
            if (startButton && startButton.TryGetComponent<Renderer>(out startButtonRenderer))
            {
                buttonOriginalProperties = new MaterialPropertyBlock();
                startButtonRenderer.GetPropertyBlock(buttonOriginalProperties);
                buttonProperties = new MaterialPropertyBlock();
                startButtonRenderer.GetPropertyBlock(buttonProperties);
                var lamp = new GameObject("Startknop licht");
                lamp.transform.SetParent(startButton, false);
                lamp.transform.localPosition = tiltLever ? Vector3.up * .08f : Vector3.left * .08f;
                startButtonLight = lamp.AddComponent<Light>();
                startButtonLight.type = LightType.Point;
                startButtonLight.color = tiltLever ? new Color(.572549f, .737255f, .294118f) : new Color(0.988f, 0.486f, 0.412f);
                startButtonLight.range = 0.55f;
                startButtonLight.intensity = 0.8f;
                buttonLit = null;
            }
            if (fireboxDoor && fireboxLatch)
            {
                doorRest = fireboxDoor.localRotation;
                var latchOffset = fireboxDoor.InverseTransformPoint(fireboxLatch.position);
                doorOpeningSign = Mathf.Sign(latchOffset.x * latchOffset.z);
                doorBody = fireboxDoor.gameObject.AddComponent<Rigidbody>();
                doorBody.isKinematic = true;
                doorBody.useGravity = false;
                latchCollider = fireboxLatch.gameObject.AddComponent<SphereCollider>();
                latchCollider.radius = 0.085f;
            }
            PrepareStoking();
            if (IsServer)
            {
                steamHeat.Value = 0f;
                steamPipeBroken.Value = false;
                steamRepairHits.Value = 0;
                nextSteamHit = 0f;
                coalSurge = 0f;
            }
            if (heatNeedle && lever && canStoke && !tiltLever)
            {
                steamPipe = SteamPipeRepair.Install(heatNeedle, lever);
                steamValve = steamPipe.BoltCollider;
                PresentSteamValve(snap: true);
            }
            if (smokeOrigin && coalBodies.Count > 0)
            {
                var steam = new GameObject("Stoom en motorgeluid");
                steam.transform.SetParent(smokeOrigin, false);
                steamEffects = steam.AddComponent<TrainSteamEffects>();
                var puff = coalBodies[0].GetComponent<MeshFilter>().sharedMesh;
                Material puffMaterial = coalBodies[0].GetComponent<Renderer>().sharedMaterial;
                foreach (var part in GetComponentsInChildren<Renderer>(true))
                    if (part.name == "FireboxCoals") { puffMaterial = part.sharedMaterial; break; }
                Vector3 puffSize = puff ? puff.bounds.size : Vector3.one * 0.137f;
                steamEffects.Configure(puff, puffMaterial, 0.137f / Mathf.Max(0.01f, (puffSize.x + puffSize.y + puffSize.z) / 3f));
            }
            couplers.Clear();
            couplers.Add(body, GetCouplers(transform));
            TrainBodies.Add(body);
            ControlOwners[body] = this;
            foreach (var wagon in availableWagons)
                if (wagon)
                {
                    ConfigureMotionPresentation(wagon, IsServer);
                    TrainBodies.Add(wagon);
                    ControlOwners[wagon] = this;
                }
            railCenterOffset = couplers[body].Center;
            rearwardRailSign = couplers[body].FrontSign;
            foreach (var wagon in availableWagons)
                if (wagon && wagon != body) couplers[wagon] = GetCouplers(wagon.transform);
            PrepareWagonDoors();
            PrepareEndDoors();
            serviceCoach = System.Array.Find(availableWagons, wagon =>
                wagon && RepairPoint.FindDeep(wagon.transform, "DoorLeaf_L"));
            if (IsServer) serviceCoachVisible.Value = true;
            serviceCoachVisible.OnValueChanged += OnServiceCoachChanged;
            PresentServiceCoach(serviceCoachVisible.Value);
            if (!IsServer) return;
            invalidConsist = false;
            awaitingConsist = startWithCoupledWagons && availableWagons.Length > 0;
            if (NetworkManager.TryGetComponent<PlaygroundHost>(out var host) && host.Exploring)
            {
                var run = FindAnyObjectByType<ServiceRun>();
                if (run && run.Train == this)
                {
                    highlands = run.EnsureHighlands(true);
                    Configure(highlands.First, highlands.Orient(rearwardRailSign > 0));
                    var chosen = Depot.DepotCatalog.Train(Depot.DepotLoadout.Active.Train);
                    SetDepotPerformance(Mathf.Max(10f, chosen.MaximumSpeed), Mathf.Max(2.4f, chosen.AccelerationRate));
                }
            }
            BuildRailLinks();
            foreach (var wagon in availableWagons)
                if (wagon && wagon != body) looseWagons.TryAdd(wagon, new LooseWagon());
            track = firstTrack;
            if (track) distance = Mathf.Clamp(startDistance, 0f, track.Length);
            if (!RailUsable(track))
                Debug.LogError("TrainDrive: configure a connected starting track.", this);
            else
            {
                if (TryRailPose(track, distance, railCenterOffset, false, out var position, out var rotation))
                {
                    body.position = position;
                    body.rotation = rotation;
                    if (canStoke)
                    {
                        shovelBody.position = body.position + body.rotation * shovelStartPosition;
                        shovelBody.rotation = body.rotation * shovelStartRotation;
                    }
                }
            }
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (snowPlow.Value && !snowPlowModel) BuildSnowPlow();
            if (!IsServer && leverPivot) PresentLever(throttle.Value);
            if (startButton && tiltLever)
                startButton.localPosition = startButtonRest - startButton.localRotation * Vector3.up * (buttonDown.Value ? 0.02f : 0f);
            else if (startButton) startButton.localScale = new Vector3(buttonDown.Value ? 0.6f : 1f, 1f, 1f);
            // knippert als de tank bijna leeg is, brandt continu als hij leeg is
            if (dieselLampLight) dieselLampLight.enabled = fuel.Value <= 0f || (FuelFraction < .25f && Mathf.Repeat(Time.time, .8f) < .4f);
            if (startButtonRenderer && buttonLit != powered.Value)
            {
                buttonProperties.SetFloat("_Emissive", powered.Value ? 1f : 0f);
                startButtonRenderer.SetPropertyBlock(buttonProperties);
                if (startButtonLight) startButtonLight.enabled = powered.Value;
                buttonLit = powered.Value;
            }
            if (speedNeedle)
            {
                float sweep = (tiltLever ? 258f : 240f) * Mathf.Clamp01(displayedSpeed.Value / Mathf.Max(TopSpeed, 0.01f));
                speedNeedle.localRotation = tiltLever ? speedNeedleRest * Quaternion.AngleAxis(-sweep, Vector3.up)
                    : Quaternion.Euler(sweep - (fireboxLatch ? 0f : 120f), 0f, 0f);
            }
            if (heatNeedle)
            {
                // Hittemeter: de brandstof in de oven (0 = koud links, vol = rode zone rechts), zelfde zwaai als SpeedNeedle.
                float heat = IsSpawned && steamValve ? steamHeat.Value : 0f;
                displayedHeat = Mathf.MoveTowards(displayedHeat, heat, 0.6f * Time.deltaTime);
                heatNeedle.localRotation = Quaternion.Euler(240f * displayedHeat, 0f, 0f);
            }
            if (!IsServer && fireboxDoor && fireboxLatch) ApplyDoorAngle();
            if (IsSpawned && !IsServer) ApplyWagonDoors();
            if (!IsServer) ApplyEndDoors(Time.deltaTime);
            if (IsSpawned && canStoke) PresentStoking();
            if (steamValve) PresentSteamValve();
            if (steamEffects) steamEffects.Present(powered.Value, displayedSpeed.Value / Mathf.Max(TopSpeed, .01f),
                steamPipeBroken.Value ? 1f : Mathf.InverseLerp(.65f, 1f, steamHeat.Value));
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            UpdateCabControls();
            guidedMotion.Clear();
            MoveTrain();
            UpdateEndDoors();
            CarryRidingParts();
            UpdateCoal();
            looseItems.Step(this, canStoke && !shovelHeld ? shovelBody : null, looseCoal);
        }

        private readonly LooseItems looseItems = new();

        /// <summary>Afstand van een punt tot het dichtstbijzijnde voertuig van deze trein (hart van het voertuig).</summary>
        internal float DistanceToTrain(Vector3 point)
        {
            float nearest = (body.position - point).sqrMagnitude;
            foreach (var wagon in coupledWagons)
                if (wagon) nearest = Mathf.Min(nearest, (wagon.position - point).sqrMagnitude);
            return Mathf.Sqrt(nearest);
        }

        // Lever, firebox door and door leaves are kinematic child bodies that the hierarchy only teleports along. Without
        // their own kinematic target PhysX treats them as standing still and shoves away a player touching them in a moving train.
        private void CarryRidingParts()
        {
            foreach (var (vehicle, motion) in guidedMotion)
            {
                Quaternion turn = motion.To.rotation * Quaternion.Inverse(motion.From.rotation);
                CarryPart(leverBody, vehicle, motion, turn);
                CarryPart(doorBody, vehicle, motion, turn);
                foreach (var door in wagonDoors) CarryPart(door?.Body, vehicle, motion, turn);
                foreach (var door in TrainVehicleDoors.Bodies) CarryPart(door, vehicle, motion, turn);
            }
        }

        private static void CarryPart(Rigidbody part, Rigidbody vehicle, (Pose From, Pose To) motion, Quaternion turn)
        {
            if (!part || !part.isKinematic || part == vehicle || !part.transform.IsChildOf(vehicle.transform)) return;
            part.Move(motion.To.position + turn * (part.transform.position - motion.From.position), turn * part.transform.rotation);
        }

        private void PresentSteamValve(bool snap = false)
        {
            bool broken = steamPipeBroken.Value;
            float progress = broken ? steamRepairHits.Value / (float)RequiredSteamHits : 1f;
            steamPipe.Present(broken, progress, snap);
        }

        private float SteamTargetSpeed(float demand, bool enableBoost)
        {
            if (!steamValve || !enableBoost) return demand * maximumSpeed;
            float step = Time.fixedDeltaTime;
            coalSurge = Mathf.MoveTowards(coalSurge, 0f, .028f * step);
            float load = Mathf.Abs(demand);
            float targetHeat = !powered.Value || fuel.Value <= 0f ? 0f :
                (load <= .72f ? Mathf.Lerp(.10f, .48f, load / .72f)
                    : Mathf.Lerp(.48f, 1.55f, Mathf.InverseLerp(.72f, 1f, load))) + coalSurge;
            float warmRate = Mathf.Lerp(.023f, .078f, Mathf.InverseLerp(.50f, 1f, load + coalSurge * .45f));
            float heatRate = steamPipeBroken.Value ? .10f : targetHeat > steamHeat.Value ? warmRate : .048f;
            float heat = Mathf.Clamp01(Mathf.MoveTowards(steamHeat.Value, steamPipeBroken.Value ? 0f : targetHeat, heatRate * step));
            if (heat != steamHeat.Value) steamHeat.Value = heat;
            if (heat >= 1f && !steamPipeBroken.Value)
            {
                steamRepairHits.Value = 0;
                steamPipeBroken.Value = true;
            }
            if (steamPipeBroken.Value) return 0f;
            if (demand <= 0f) return demand * maximumSpeed;
            float speedFactor = demand <= .72f ? demand / .72f : demand < .90f
                ? Mathf.Lerp(1f, 1.25f, Mathf.InverseLerp(.72f, .90f, demand))
                : Mathf.Lerp(1.25f, 1.55f, Mathf.InverseLerp(.90f, 1f, demand));
            return maximumSpeed * speedFactor;
        }

        private void CreateDieselFillers()
        {
            var shell = RepairPoint.FindDeep(transform, "Body");
            if (!shell || !shell.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return;
            Bounds bounds = filter.sharedMesh.bounds;
            Material gold = null, trim = null;
            foreach (var renderer in GetComponentsInChildren<Renderer>())
                foreach (var material in renderer.sharedMaterials)
                {
                    if (!material) continue;
                    if (material.name == "M_Diesel_Interact") gold = material;
                    if (material.name == "M_Diesel_Trim") trim = material;
                }

            foreach (float side in new[] { -1f, 1f })
            {
                var filler = new GameObject(side < 0f ? "Vuldop links" : "Vuldop rechts");
                filler.transform.SetParent(shell, false);
                // On the flat panel between the engine bay and the cab door, clear of the grille and sill.
                filler.transform.localPosition = new Vector3(bounds.center.x + .96f, bounds.min.y + .51f,
                    (side < 0f ? bounds.min.z : bounds.max.z) + side * .041f);
                MakeDieselCap(filler.transform, "Flens", side * -.025f, new Vector3(.36f, .026f, .36f), trim);
                MakeDieselCap(filler.transform, "Dop", side * .005f, new Vector3(.28f, .041f, .28f), gold);
                var label = new GameObject("Diesel").AddComponent<TextMesh>();
                label.transform.SetParent(filler.transform, false);
                label.transform.SetLocalPositionAndRotation(new Vector3(0f, -.24f, side * -.011f),
                    Quaternion.Euler(0f, side > 0f ? 180f : 0f, 0f));
                label.anchor = TextAnchor.MiddleCenter;
                label.alignment = TextAlignment.Center;
                label.fontSize = 42;
                label.fontStyle = FontStyle.Bold;
                label.characterSize = .013f;
                label.color = new Color(.98f, .87f, .55f);
                label.text = "DIESEL";
                filler.AddComponent<DieselFiller>().Train = this;
                dieselFillers.Add(filler);
            }
        }

        private static void MakeDieselCap(Transform mount, string name, float depth, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            part.name = name;
            var collider = part.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            part.transform.SetParent(mount, false);
            part.transform.SetLocalPositionAndRotation(Vector3.forward * depth, Quaternion.Euler(90f, 0f, 0f));
            part.transform.localScale = scale;
            if (material) part.GetComponent<Renderer>().sharedMaterial = material;
        }

        internal bool NearDieselFiller(Vector3 position)
        {
            foreach (var filler in dieselFillers)
                if (filler && (filler.transform.position - position).sqrMagnitude < 2.4f * 2.4f) return true;
            return false;
        }

        /// <summary>Vulopening voor LiquidSource: alleen diesel telt, ander spul loopt over de rand.</summary>
        internal sealed class DieselFiller : MonoBehaviour, ConductorChaos.Yard.ILiquidInlet
        {
            internal TrainDrive Train;
            public bool HatchOpen => Train && Train.dieselTank;
            public Vector3 Inlet => transform.position;
            public float InletRadius => .22f;
            public void Pour(float liters, ConductorChaos.Yard.LiquidKind what)
            {
                if (what == ConductorChaos.Yard.LiquidKind.Diesel && Train) Train.AddDiesel(liters);
            }
            private void OnEnable() => ConductorChaos.Yard.LiquidInlets.All.Add(this);
            private void OnDisable() => ConductorChaos.Yard.LiquidInlets.All.Remove(this);
        }

        /// <summary>De microfoon op het jaren-60-bureau zit vast in het bureaumodel: zet er een greep op. Plaats volgt uit
        /// train_consoles.py: zelfde bureauvlak als de knoppen, u = 0,75 tegen -0,60 (claxon) en -0,36 (alarm).</summary>
        private void CreateMicrophone(Transform horn, Transform alarm)
        {
            var grip = new GameObject("Microfoon greep");
            grip.transform.SetParent(horn.parent, false);
            grip.transform.position = horn.position + (alarm.position - horn.position) * (1.35f / .24f) + transform.up * .2f;
            micCollider = grip.AddComponent<SphereCollider>();
            micCollider.radius = .07f;
            microphones.Add(this);
        }

        internal void TryRepairSteamPipe(Collider bolt, float impactSpeed)
        {
            if (!IsServer || !IsSpawned || !steamValve || bolt != steamValve || !steamPipeBroken.Value ||
                !SteamRepairReady || impactSpeed < 1.4f || Time.time < nextSteamHit) return;
            nextSteamHit = Time.time + .2f;
            ++steamRepairHits.Value;
            if (steamRepairHits.Value < RequiredSteamHits) return;
            steamPipeBroken.Value = false;
        }

        private void MoveTrain()
        {
            if (derailed)
            {
                displayedSpeed.Value = body.linearVelocity.magnitude;
                return;
            }
            var service = ServiceRun.Active;
            if (service && service.Train == this && service.Phase == ServiceRun.RunPhase.Loading && !service.Introduction) return;
            if (invalidConsist || (awaitingConsist && !PlaceStartingConsist())) return;
            TryCoupleWagon();
            foreach (var wagon in coupledWagons)
                if (wagon) couplingGaps[wagon] = Mathf.MoveTowards(couplingGaps[wagon], 0f, 0.4f * Time.fixedDeltaTime);
            MoveLooseWagons();
            if (!RailUsable(track))
            {
                displayedSpeed.Value = 0f;
                return;
            }
            bool training = service && (service.IsTrainingTrain(this) || service.Exploring);
            bool needsFuel = (canStoke || HasDieselTank) && !training;
            bool canDrive = powered.Value && (!needsFuel || fuel.Value > 0f) && (!service || service.AllowsMotion(this));
            float demand = canDrive ? throttle.Value : 0f;
            breakdownFactor = training ? 1f : ScanBreakdowns();
            float requestedSpeed = SteamTargetSpeed(demand, !training) * breakdownFactor;
            if (canDrive && needsFuel && !steamPipeBroken.Value)
                fuel.Value = Mathf.Max(0f, fuel.Value - Mathf.Abs(requestedSpeed / Mathf.Max(maximumSpeed, .01f)) * Time.fixedDeltaTime /
                    (secondsPerFuelUnit * (dieselTank ? DieselBurnFactor : 1f)));
            float railResponse = ConductorChaos.Nature.LevelWeather.RailResponse(speed, requestedSpeed, training);
            speed = Mathf.MoveTowards(speed, requestedSpeed, acceleration * railResponse * Time.fixedDeltaTime);
            var oldTrack = track;
            float oldDistance = distance;
            float remaining = speed * Time.fixedDeltaTime;
            if (tiltLever) remaining *= -rearwardRailSign;
            bool reachedEnd = !AdvanceOnRail(ref track, ref distance, remaining);
            // kapotte wissel (issue #214): wie erop rijdt, ontspoort echt
            if (track != oldTrack && TrackSwitch.For(track) is { IsBroken: true })
            {
                SampleRail(oldTrack, oldDistance, out _, out var brokenDirection);
                Derail(brokenDirection * (remaining / Time.fixedDeltaTime));
                return;
            }
            bool towardTail = remaining * rearwardRailSign > 0f;
            float leadingEnd = Mathf.Sign(remaining) * (towardTail ? ConsistRearExtent() : FrontExtent(body));
            bool wagonsFit = coupledWagons.Count == 0 || CanPlaceWagons(track, distance);
            Rigidbody obstruction = null;
            bool blocked = Mathf.Abs(remaining) > 0.0001f && RailMovementBlocked(body, oldTrack, oldDistance, track, distance, leadingEnd, out obstruction);
            if ((!reachedEnd && !blocked && DangerousSpeed(track, requestedSpeed)) || (blocked && IsLogImpact(obstruction)))
            {
                // Keep the entry tangent for the impact, and the bend for the outward skid.
                SampleRail(oldTrack, oldDistance, out _, out var direction);
                Derail(direction * (remaining / Time.fixedDeltaTime));
                track = oldTrack;
                distance = oldDistance;
                return;
            }
            if (blocked && !towardTail && snowPlow.Value && Mathf.Abs(speed) <= 2.6f &&
                IsTrackDebris(obstruction) && obstruction.mass < 15f)
            {
                SampleRail(oldTrack, oldDistance, out var rail, out var direction);
                Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
                if (Vector3.Dot(obstruction.worldCenterOfMass - rail, side) < 0f) side = -side;
                obstruction.AddForce((side + direction * .2f) * 13f, ForceMode.Acceleration);
            }
            if ((reachedEnd || (towardTail && !wagonsFit)) && !blocked && Mathf.Abs(speed) > 0.01f)
            {
                var endTrack = track;
                float endDistance = distance;
                if (towardTail && !wagonsFit)
                    AdvanceOnRail(ref endTrack, ref endDistance, ConsistRearExtent() * rearwardRailSign);
                if (endTrack && !endTrack.name.Contains("BufferStop") &&
                    !(towardTail && IsEaglecrestDepartureEnd(service, endTrack, endDistance)))
                {
                    SampleRail(oldTrack, oldDistance, out _, out var direction);
                    Derail(direction * (remaining / Time.fixedDeltaTime));
                    return;
                }
            }
            if (reachedEnd) speed = 0f;
            if (!TryRailPose(track, distance, railCenterOffset, false, out var target, out var rotation) ||
                blocked || !wagonsFit)
            {
                track = oldTrack;
                distance = oldDistance;
                speed = 0f;
                displayedSpeed.Value = 0f;
                PlaceWagons();
                return;
            }
            if (campaignShortcut && oldTrack != track && TrackSwitch.For(track) == campaignShortcut.Switch)
                usedShortcut = track == campaignShortcut.FastEntry;
            SampleRail(oldTrack, oldDistance, out var oldRailPosition, out _);
            SampleRail(track, distance, out var railPosition, out _);
            displayedSpeed.Value = Vector3.Distance(oldRailPosition, railPosition) / Time.fixedDeltaTime;
            MoveGuidedBody(body, target, rotation);
            PlaceWagons();
        }

        private bool IsEaglecrestDepartureEnd(ServiceRun service, TrackPiece piece, float along)
        {
            if (!service || service.gameObject.scene.name != ServiceRun.FourthLevelScene ||
                !service.Departure || !service.Departure.TrainStop || along > .01f || previous.ContainsKey(piece))
                return false;
            // The station was authored as a terminus with no connected buffer-stop piece on its western end.
            Vector3 end = piece.StartPosition;
            return (service.Departure.TrainStop.ClosestPoint(end) - end).sqrMagnitude < 35f * 35f;
        }

        private bool DangerousSpeed(TrackPiece piece, float requestedSpeed)
        {
            if (!piece || Mathf.Abs(throttle.Value) * breakdownFactor < .96f || Mathf.Abs(requestedSpeed) < .01f ||
                Mathf.Abs(speed) < Mathf.Abs(requestedSpeed) * .98f) return false;
            return piece.DangerousCurve || ((gameObject.scene.name == ServiceRun.FifthLevelScene || ServiceRun.IsDesertScene(gameObject.scene.name)) &&
                Mathf.Abs(piece.TurnDegrees) >= 25f);
        }

        private float ScanBreakdowns()
        {
            if (Time.time >= breakdownScanAt)
            {
                breakdownScanAt = Time.time + 1f;
                breakdownPoints.Clear();
                if (body) breakdownPoints.AddRange(body.GetComponentsInChildren<RepairPoint>(true));
                foreach (var wagon in coupledWagons)
                    if (wagon) breakdownPoints.AddRange(wagon.GetComponentsInChildren<RepairPoint>(true));
            }
            return TrainBreakdowns.SpeedFactor(breakdownPoints);
        }

        private bool IsLogImpact(Rigidbody obstacle) => gameObject.scene.name == ServiceRun.FifthLevelScene &&
            Mathf.Abs(speed) >= 4.5f && IsTrackDebris(obstacle);

        private static bool IsTrackDebris(Rigidbody obstacle) => obstacle && !obstacle.isKinematic &&
            (obstacle.TryGetComponent<LowTrackObstacle>(out _) ||
                (ServiceIncidents.Active && ServiceIncidents.Active.IsFallenObstacle(obstacle)));

        private void BuildSnowPlow()
        {
            var layout = GetCouplers(transform);
            Vector3 front = layout.FrontSign > 0 ? layout.Positive : layout.Negative;
            var asset = Resources.Load<GameObject>(ServiceGear.PusherResource);
            var blade = asset ? RepairPoint.FindDeep(asset.transform, "Blad") : null;
            var look = blade ? blade.GetComponent<Renderer>() : null;
            snowPlowModel = new GameObject("Sneeuwploeg");
            snowPlowModel.transform.SetParent(transform, false);
            snowPlowModel.transform.localPosition = new Vector3(front.x + layout.FrontSign * .28f, -.31f, layout.Center);
            snowPlowModel.transform.localRotation = Quaternion.LookRotation(Vector3.right * layout.FrontSign, Vector3.up);
            for (int side = -1; side <= 1; side += 2)
            {
                var wing = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wing.transform.SetParent(snowPlowModel.transform, false);
                wing.transform.localPosition = new Vector3(side * .63f, 0f, -.16f);
                wing.transform.localRotation = Quaternion.Euler(-12f, side * 24f, 0f);
                wing.transform.localScale = new Vector3(1.4f, .57f, .10f);
                wing.GetComponent<BoxCollider>().enabled = false;
                if (look) wing.GetComponent<MeshRenderer>().sharedMaterial = look.sharedMaterial;
            }
        }

        private void Derail(Vector3 velocity)
        {
            derailed = true;
            powered.Value = false;
            throttle.Value = 0f;
            leverOffset = 0f;
            speed = 0f;
            derailMaterial = new PhysicsMaterial("Derailment friction") { dynamicFriction = 0.02f, staticFriction = 0.02f, frictionCombine = PhysicsMaterialCombine.Minimum };
            // Redirect the leading end out of the bend once. The rest of the
            // consist follows at a shallower angle, then contacts take over.
            float bend = track ? track.TurnDegrees : 0f;
            float side = 1f;
            if (Mathf.Abs(bend) > 1f)
            {
                bool backwards = Vector3.Dot(velocity, track.StartDirection) < 0f;
                side = backwards ? Mathf.Sign(bend) : -Mathf.Sign(bend);
            }
            bool tailFirst = coupledWagons.Count > 0 && coupledWagons[0] &&
                Vector3.Dot(velocity, coupledWagons[0].position - body.position) > 0f;
            int index = tailFirst ? coupledWagons.Count : 0;
            Rigidbody tail = body;
            MakeDynamic(body, velocity, side, index);
            foreach (var wagon in coupledWagons)
            {
                index += tailFirst ? -1 : 1;
                if (!wagon) continue;
                MakeDynamic(wagon, velocity, side, index);
                var joint = wagon.gameObject.AddComponent<ConfigurableJoint>();
                joint.connectedBody = tail;
                joint.autoConfigureConnectedAnchor = false;
                var layout = couplers[wagon];
                joint.anchor = PositiveTowardHead(wagon) ? layout.Positive : layout.Negative;
                joint.connectedAnchor = tail.transform.InverseTransformPoint(wagon.transform.TransformPoint(joint.anchor));
                joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Free;
                joint.breakForce = body.mass * Physics.gravity.magnitude * 0.75f;
                derailJoints.Add(joint);
                tail = wagon;
            }
            if (canStoke)
                for (int i = 0; i < coalBodies.Count; i++)
                    if (coalBodies[i].gameObject.activeSelf) WakeCoal(i);
        }

        private void MakeDynamic(Rigidbody vehicle, Vector3 velocity, float skidSide, int fromFront)
        {
            var shapes = vehicle.GetComponentsInChildren<MeshCollider>();
            var shell = vehicle == serviceCoach ? System.Array.Find(shapes, shape =>
                shape.name == "Body" && shape.enabled && !shape.convex && !shape.isTrigger &&
                shape.sharedMesh && shape.attachedRigidbody == vehicle) : null;
            foreach (var shape in shapes)
            {
                if (shape.attachedRigidbody != vehicle || shape.convex || !shape.enabled || !shape.sharedMesh) continue;
                Bounds bounds = shape.sharedMesh.bounds;
                if (shape == shell) AddCoachShell(shape, bounds);
                else if (shape.transform == cabin?.transform)
                {
                    float floor = bounds.size.y * 0.2f;
                    float wall = Mathf.Min(bounds.size.z * 0.1f, 0.2f);
                    AddDerailBox(shape, new Vector3(bounds.center.x, bounds.min.y + floor * 0.5f, bounds.center.z),
                        new Vector3(bounds.size.x, floor, bounds.size.z));
                    for (int side = -1; side <= 1; side += 2)
                        AddDerailBox(shape, new Vector3(bounds.center.x, bounds.center.y, bounds.center.z + side * (bounds.extents.z - wall * 0.5f)),
                            new Vector3(bounds.size.x, bounds.size.y, wall));
                }
                // These merged meshes span both sides of the aisle. Their bounding boxes
                // would trap the cart, crew and luggage inside solid blocks at impact.
                else if (!shell || shape.isTrigger || shape.name is not ("Ends" or "Interior" or "Livery" or "Windows"
                    or "DoorFrame" or "GrabRails" or "SideDoorFrame" or "SideDoorSill"))
                    AddDerailBox(shape, bounds.center, bounds.size);
                shape.enabled = false;
                derailColliders.Add(shape);
            }
            // The guided cars have placeholder masses as low as 1, while the
            // trolley alone weighs 25. Cargo must not bounce the car off the track.
            derailMasses.Add((vehicle, vehicle.mass));
            vehicle.mass = Mathf.Max(vehicle.mass, 80f);
            vehicle.isKinematic = false;
            // Doors and cab controls follow this car. Otherwise their kinematic
            // colliders continuously eject the dynamic shell from its own fittings.
            derailContacts.IgnoreChildParts(vehicle);
            vehicle.useGravity = true;
            float impact = Mathf.Clamp01(velocity.magnitude / 5f) * Mathf.Pow(.74f, fromFront);
            float deflection = skidSide * impact;
            Vector3 heading = Vector3.ProjectOnPlane(velocity, Vector3.up).normalized;
            vehicle.linearVelocity = Quaternion.AngleAxis(32f * deflection, Vector3.up) * velocity
                + Vector3.up * (1.55f * impact);
            vehicle.angularVelocity = (Vector3.up * .94f - heading * .68f) * deflection;
        }

        // Both boarding coaches use the same floor, wall and gangway dimensions
        // (train_kit.py and build_regional_wagon.py). Keep the moving door leaves.
        private void AddCoachShell(MeshCollider shape, Bounds bounds)
        {
            const float floor = .12f, wall = .1f, gangway = .9f;
            Vector3 center = bounds.center, size = bounds.size;
            AddDerailBox(shape, new Vector3(center.x, bounds.min.y + floor * .5f, center.z),
                new Vector3(size.x, floor, size.z));
            for (int side = -1; side <= 1; side += 2)
            {
                float halfEnd = (size.z - gangway) * .5f;
                float x = center.x + side * (size.x - wall) * .5f;
                float z = center.z + side * (size.z - wall) * .5f;
                for (int end = -1; end <= 1; end += 2)
                    AddDerailBox(shape, new Vector3(x, center.y, center.z + end * (gangway + halfEnd) * .5f),
                        new Vector3(wall, size.y, halfEnd));

                float left = bounds.max.x, right = bounds.min.x;
                foreach (var door in wagonDoors)
                {
                    if (door == null || !door.Leaf || !door.Panel) continue;
                    var rest = door.Leaf.parent.TransformPoint(door.RestPosition + door.Panel.center);
                    var local = shape.transform.InverseTransformPoint(rest);
                    if ((local.z - center.z) * side <= 0f) continue;
                    left = Mathf.Min(left, local.x - door.Panel.size.x * .5f);
                    right = Mathf.Max(right, local.x + door.Panel.size.x * .5f);
                }
                if (right <= left)
                    AddDerailBox(shape, new Vector3(center.x, center.y, z), new Vector3(size.x, size.y, wall));
                else
                {
                    AddDerailBox(shape, new Vector3((bounds.min.x + left) * .5f, center.y, z),
                        new Vector3(left - bounds.min.x, size.y, wall));
                    AddDerailBox(shape, new Vector3((bounds.max.x + right) * .5f, center.y, z),
                        new Vector3(bounds.max.x - right, size.y, wall));
                }
            }
        }

        private void AddDerailBox(MeshCollider shape, Vector3 center, Vector3 size)
        {
            var box = shape.gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = Vector3.Max(size, Vector3.one * 0.01f);
            box.sharedMaterial = derailMaterial;
            box.isTrigger = shape.isTrigger;
            derailBoxes.Add(box);
        }

        private static bool RailUsable(TrackPiece piece) =>
            RailLinkable(piece) && piece.isActiveAndEnabled && !IsBrokenTrack(piece);

        // Mag in het spoornet (ook als het nu kapot is): een kapot stuk met RepairPoint wordt na reparatie berijdbaar
        // (issue #215). Een kapot stuk zonder RepairPoint blijft zoals vroeger buiten het spoornet.
        private static bool RailLinkable(TrackPiece piece) =>
            piece && piece.HasSockets && piece.Length >= 0.01f &&
            (!piece.name.Contains("Broken") || piece.GetComponent<RepairPoint>());

        private static bool IsBrokenTrack(TrackPiece piece)
        {
            if (!piece.name.Contains("Broken")) return false;
            var repair = piece.GetComponent<RepairPoint>();
            return !repair || repair.IsBroken;
        }

        private void BuildRailLinks()
        {
            railPieces = FindObjectsByType<TrackPiece>();
            foreach (var shortcut in FindObjectsByType<CampaignShortcut>())
                if (shortcut.gameObject.scene == gameObject.scene) { campaignShortcut = shortcut; break; }
            foreach (var piece in railPieces)
            {
                if (!piece.HasSockets || !piece.next) continue;
                following[piece] = piece.next;
                previous.TryAdd(piece.next, piece);
            }
            foreach (var piece in railPieces)
            {
                if (!RailLinkable(piece) || following.ContainsKey(piece) || piece.OpenEnd || piece.name.Contains("BufferStop")) continue;
                TrackPiece nearest = null;
                float best = 0.25f * 0.25f;
                foreach (var candidate in railPieces)
                {
                    if (candidate == piece || previous.ContainsKey(candidate) || !RailLinkable(candidate)) continue;
                    float gap = (piece.EndPosition - candidate.StartPosition).sqrMagnitude;
                    if (gap >= best || Vector3.Dot(piece.EndDirection, candidate.StartDirection) < 0.9f) continue;
                    nearest = candidate;
                    best = gap;
                }
                if (!nearest) continue;
                following.Add(piece, nearest);
                previous.Add(nearest, piece);
            }
            // wissels (issue #214): beide routes hebben hetzelfde stuk ervoor; welke je oprijdt, kiest de wissel
            foreach (var piece in railPieces)
            {
                var junction = TrackSwitch.For(piece);
                if (!junction || piece != junction.Straight || !junction.Diverge) continue;
                TrackPiece entry = null;
                if (!previous.TryGetValue(junction.Straight, out entry)) previous.TryGetValue(junction.Diverge, out entry);
                if (!entry) continue;
                previous[junction.Straight] = entry;
                previous[junction.Diverge] = entry;
                following[entry] = junction.Straight;
            }
        }

        private bool AdvanceOnRail(ref TrackPiece piece, ref float along, float delta)
        {
            for (int i = 0; i < 64 && RailUsable(piece); i++)
            {
                float length = piece.Length;
                float target = along + delta;
                if (target >= 0f && target <= length)
                {
                    along = target;
                    return true;
                }
                bool forward = target > length;
                var links = forward ? following : previous;
                links.TryGetValue(piece, out var next);
                if (highlands != null) next = highlands.Route(piece, forward, next);
                if (!forward && campaignShortcut && piece == campaignShortcut.Merge)
                    next = usedShortcut ? campaignShortcut.Shortcut : campaignShortcut.LastSafe;
                // oprijden vanaf het begin van een wissel (issue #214): de stand van de wissel kiest de route
                var junction = forward ? TrackSwitch.For(next) : null;
                if (junction && previous.TryGetValue(next, out var entry) && entry == piece) next = junction.ActiveRoute;
                if (!next || !RailUsable(next))
                {
                    along = forward ? length : 0f;
                    return false;
                }
                delta = forward ? target - length : target;
                piece = next;
                along = forward ? 0f : next.Length;
            }
            return false;
        }

        private void SampleRail(TrackPiece piece, float along, out Vector3 position, out Vector3 direction)
        {
            float length = piece.Length;
            piece.Evaluate(along / length, out position, out direction);
            const float seam = 0.5f;
            // Meet halfway across a recovered socket gap so slow wagons never jump it in one tick.
            if (along < seam && previous.TryGetValue(piece, out var before) && before && before.next != piece)
            {
                float blend = Mathf.SmoothStep(0.5f, 0f, along / seam);
                position += (before.EndPosition - piece.StartPosition) * blend;
                direction = Vector3.Slerp(direction, before.EndDirection, blend);
            }
            else if (length - along < seam && following.TryGetValue(piece, out var after) && after && piece.next != after)
            {
                float blend = Mathf.SmoothStep(0.5f, 0f, (length - along) / seam);
                position += (after.StartPosition - piece.EndPosition) * blend;
                direction = Vector3.Slerp(direction, after.StartDirection, blend);
            }
        }

        private bool TryRailPose(TrackPiece piece, float along, float center, bool reversed,
            out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;
            if (!RailUsable(piece)) return false;
            SampleRail(piece, along, out var rail, out var direction);
            if (direction.sqrMagnitude < 0.01f) return false;
            rotation = Quaternion.LookRotation(direction, piece.transform.up) *
                       Quaternion.Euler(0f, reversed ? -90f : 90f, 0f);
            position = rail + rotation * new Vector3(0f, TrackPiece.RailToTrainPivot, -center);
            return true;
        }

        private bool RailMovementBlocked(Rigidbody vehicle, TrackPiece from, float before, TrackPiece to, float after, float lead) =>
            RailMovementBlocked(vehicle, from, before, to, after, lead, out _);

        private bool RailMovementBlocked(Rigidbody vehicle, TrackPiece from, float before, TrackPiece to, float after, float lead,
            out Rigidbody obstruction)
        {
            obstruction = null;
            Vector3 start = RailProbePoint(from, before, lead, out var facing);
            Vector3 end = RailProbePoint(to, after, lead, out _);
            Vector3 move = end - start;
            float length = move.magnitude;
            if (length <= 0.0001f) return false;
            Vector3 lowCenter = (start + end) * .5f - facing * Vector3.up * .97f;
            int lowCount = Physics.OverlapBoxNonAlloc(lowCenter, new Vector3(1.05f, .43f, length * .5f + .12f),
                lowRailObstacleHits, facing, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < lowCount; i++)
                if (lowRailObstacleHits[i].attachedRigidbody is { } obstacle &&
                    obstacle.TryGetComponent<LowTrackObstacle>(out _))
                {
                    obstruction = obstacle;
                    return true;
                }
            int count = Physics.BoxCastNonAlloc(start, new Vector3(1.05f, 0.55f, 0.06f), move / length,
                railObstacleHits, facing, length + 0.05f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var obstacle = railObstacleHits[i].collider;
                if (obstacle.transform.IsChildOf(vehicle.transform) || (vehicle == body && IsCoupledWagon(obstacle)) ||
                    obstacle is TerrainCollider || obstacle.GetComponentInParent<TrackPiece>() ||
                    obstacle.GetComponentInParent<PlaygroundPlayer>()) continue;
                obstruction = obstacle.attachedRigidbody;
                return true;
            }
            return false;
        }

        private Vector3 RailProbePoint(TrackPiece piece, float along, float lead, out Quaternion facing)
        {
            var nosePiece = piece;
            float noseDistance = along;
            bool onTrack = AdvanceOnRail(ref nosePiece, ref noseDistance, lead);
            if (onTrack) { piece = nosePiece; along = noseDistance; }
            SampleRail(piece, along, out var rail, out var direction);
            if (direction.sqrMagnitude < 0.01f) direction = piece.StartDirection;
            facing = Quaternion.LookRotation(direction * Mathf.Sign(lead), piece.transform.up);
            return rail + facing * Vector3.up * 1.35f + (onTrack ? Vector3.zero : direction * lead);
        }

        private static Bounds ModelBounds(Transform root)
        {
            var bounds = new Bounds();
            bool found = false;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.sharedMesh) continue;
                var b = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    p = root.InverseTransformPoint(filter.transform.TransformPoint(p));
                    if (!found) { bounds = new Bounds(p, Vector3.zero); found = true; }
                    else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }

        private static CouplerLayout GetCouplers(Transform root)
        {
            Transform front = null, rear = null, chimney = null;
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
            {
                if (node.name == "Coupler_Front") front = node;
                if (node.name == "Coupler_Rear") rear = node;
                if (node.name == "ChimneySmoke") chimney = node;
            }
            if (front && rear)
                return new CouplerLayout(root.InverseTransformPoint(front.position), root.InverseTransformPoint(rear.position));

            // Legacy scene models still use their previous bounds-based spacing.
            Bounds bounds = ModelBounds(root);
            float center = bounds.center.z;
            foreach (var node in root.GetComponentsInChildren<Transform>())
                if (node.name == "Wheels" && node.TryGetComponent<Renderer>(out var wheels))
                {
                    center = root.InverseTransformPoint(wheels.bounds.center).z;
                    break;
                }
            var positive = new Vector3(bounds.max.x, 0.17f, center);
            var negative = new Vector3(bounds.min.x, 0.17f, center);
            return chimney && root.InverseTransformPoint(chimney.position).x < bounds.center.x
                ? new CouplerLayout(negative, positive) : new CouplerLayout(positive, negative);
        }

        internal bool PrepareServiceConsist(bool wantsCoach, bool wantsFreight, out BoxCollider freightBay)
        {
            var plan = new List<Depot.WagonKind>(2);
            if (wantsCoach) plan.Add(Depot.WagonKind.Regional);
            if (wantsFreight) plan.Add(Depot.WagonKind.Flatbed);
            return PrepareServiceConsist(plan, _ => true, out freightBay);
        }

        /// <summary>Zet het treinstel uit het depot (#239) achter de loc op het vertrekspoor. Wagons die niet passen
        /// (optioneel, achteraan eerst) blijven achter; verplichte wagons nooit.</summary>
        internal bool PrepareServiceConsist(IReadOnlyList<Depot.WagonKind> wagons, System.Func<Depot.WagonKind, bool> required,
            out BoxCollider freightBay)
        {
            freightBay = null;
            if (!IsServer || !IsSpawned || !track) return false;
            var plan = new List<Depot.WagonKind>(wagons);
            int coachIndex = Depot.DepotCatalog.PassengerCoachIndex(plan);
            var passengerKind = coachIndex >= 0 ? plan[coachIndex] : Depot.WagonKind.Regional;
            if (!serviceCoach && coachIndex >= 0)
            {
                if (required(passengerKind)) return false;
                plan.RemoveAll(kind => kind == passengerKind);
            }
            var prefab = Resources.Load<GameObject>("ServiceFreightWagon");
            var spawned = new List<ServiceFreightWagon>();
            while (true)
            {
                spawned.Clear();
                coupledWagons.Clear();
                couplingGaps.Clear();
                reversedWagons.Clear();
                awaitingConsist = false;
                bool built = true;
                foreach (var wagon in availableWagons)
                    if (wagon && wagon != body && wagon != serviceCoach) AddServiceWagon(wagon);
                foreach (var kind in plan)
                {
                    if (kind == passengerKind)
                    {
                        AddServiceWagon(serviceCoach);
                        continue;
                    }
                    if (!prefab) { built = false; break; }
                    var freight = Instantiate(prefab, body.position, body.rotation).GetComponent<ServiceFreightWagon>();
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(freight.gameObject, gameObject.scene);
                    freight.ApplyKind(kind);
                    RegisterFreightWagon(freight.Body);
                    AddServiceWagon(freight.Body);
                    spawned.Add(freight);
                }

                var start = track;
                float along = distance;
                // Fit the whole consist before spawning it. Some station tracks stop just behind the platform.
                if (built)
                    for (int step = 0; step < 24 && !FitsAtDeparture(start, along); step++)
                        if (!AdvanceOnRail(ref start, ref along, -.5f * rearwardRailSign)) break;
                if (built && FitsAtDeparture(start, along) &&
                    TryRailPose(start, along, railCenterOffset, false, out var position, out var rotation))
                {
                    bool wantsCoach = plan.Contains(passengerKind);
                    serviceCoachVisible.Value = wantsCoach;
                    if (serviceCoach && !wantsCoach) looseWagons.Remove(serviceCoach);
                    track = start;
                    distance = along;
                    body.position = position;
                    body.rotation = rotation;
                    GetComponent<NetworkTransform>().Teleport(position, rotation, transform.localScale);
                    if (canStoke)
                    {
                        shovelBody.position = position + rotation * shovelStartPosition;
                        shovelBody.rotation = rotation * shovelStartRotation;
                    }
                    float offset = RearExtent(body);
                    foreach (var wagon in coupledWagons)
                    {
                        offset += couplingGaps[wagon] + FrontExtent(wagon);
                        var freight = spawned.Find(candidate => candidate.Body == wagon);
                        if (freight && WagonPose(start, along, offset, wagon, reversedWagons.Contains(wagon),
                                out var wagonPosition, out var wagonRotation))
                        {
                            freight.transform.SetPositionAndRotation(wagonPosition, wagonRotation);
                            freight.Body.position = wagonPosition;
                            freight.Body.rotation = wagonRotation;
                        }
                        offset += RearExtent(wagon);
                    }
                    foreach (var freight in spawned)
                    {
                        NetworkManager.PrefabHandler.SetInstantiationData(freight.NetworkObject,
                            new Depot.DepotWagonData { Kind = (byte)freight.Kind });
                        freight.NetworkObject.Spawn(destroyWithScene: true);
                        if (!freightBay && freight.LoadArea && freight.Kind != Depot.WagonKind.Cattle) freightBay = freight.LoadArea;
                    }
                    PlaceWagons(snap: true);
                    return true;
                }

                foreach (var freight in spawned)
                {
                    UnregisterFreightWagon(freight.Body);
                    Destroy(freight.gameObject);
                }
                int drop = plan.FindLastIndex(kind => !required(kind));
                if (!built || drop < 0)
                {
                    Debug.LogError("De combinatie van dienstwagons past niet op het vertrekspoor.", this);
                    return false;
                }
                Debug.LogWarning($"Depot: {Depot.DepotCatalog.Wagon(plan[drop]).Name} past niet meer op het vertrekspoor en blijft in het depot.", this);
                plan.RemoveAt(drop);
            }
        }

        private bool FitsAtDeparture(TrackPiece piece, float along) => CanPlaceWagons(piece, along) &&
            AdvanceOnRail(ref piece, ref along, ConsistRearExtent() * rearwardRailSign);

        private void AddServiceWagon(Rigidbody wagon)
        {
            coupledWagons.Add(wagon);
            couplingGaps[wagon] = 0f;
            if (couplers[wagon].FrontSign != rearwardRailSign) reversedWagons.Add(wagon);
            looseWagons.Remove(wagon);
        }

        internal void RegisterFreightWagon(Rigidbody wagon)
        {
            ConfigureMotionPresentation(wagon, IsServer);
            TrainBodies.Add(wagon);
            ControlOwners[wagon] = this;
            couplers[wagon] = GetCouplers(wagon.transform);
        }

        internal void UnregisterFreightWagon(Rigidbody wagon)
        {
            coupledWagons.Remove(wagon);
            couplingGaps.Remove(wagon);
            reversedWagons.Remove(wagon);
            couplers.Remove(wagon);
            TrainBodies.Remove(wagon);
            ControlOwners.Remove(wagon);
        }

        private void OnServiceCoachChanged(bool previousValue, bool visible) => PresentServiceCoach(visible);

        private void PresentServiceCoach(bool visible)
        {
            if (!serviceCoach) return;
            if (visible)
            {
                foreach (var renderer in hiddenCoachRenderers) if (renderer) renderer.enabled = true;
                foreach (var collider in hiddenCoachColliders) if (collider) collider.enabled = true;
                hiddenCoachRenderers.Clear();
                hiddenCoachColliders.Clear();
                return;
            }
            foreach (var renderer in serviceCoach.GetComponentsInChildren<Renderer>())
                if (renderer.enabled) { hiddenCoachRenderers.Add(renderer); renderer.enabled = false; }
            foreach (var collider in serviceCoach.GetComponentsInChildren<Collider>())
                if (collider.enabled) { hiddenCoachColliders.Add(collider); collider.enabled = false; }
        }

        private bool PlaceStartingConsist()
        {
            foreach (var wagon in availableWagons)
                if (!wagon || !wagon.TryGetComponent<NetworkObject>(out var networkWagon) || !networkWagon.IsSpawned)
                    return false;

            awaitingConsist = false;
            foreach (var wagon in availableWagons)
            {
                coupledWagons.Add(wagon);
                couplingGaps.Add(wagon, 0f);
                if (couplers[wagon].FrontSign != rearwardRailSign) reversedWagons.Add(wagon);
            }
            if (!CanPlaceWagons(track, distance))
            {
                invalidConsist = true;
                coupledWagons.Clear();
                couplingGaps.Clear();
                reversedWagons.Clear();
                Debug.LogError("TrainDrive: onvoldoende aansluitend spoor achter de locomotief voor deze samenstelling.", this);
                return false;
            }
            foreach (var wagon in coupledWagons) looseWagons.Remove(wagon);
            PlaceWagons(snap: true);
            return true;
        }

        private void TryCoupleWagon()
        {
            if (!RailUsable(track) || Mathf.Abs(speed) > 2.2f) return;
            var tail = coupledWagons.Count == 0 ? body : coupledWagons[coupledWagons.Count - 1];
            if (!tail || !couplers.TryGetValue(tail, out var tailLayout)) return;
            bool tailPositiveTowardHead = PositiveTowardHead(tail);
            Vector3 rear = tail.position + tail.rotation * (tailPositiveTowardHead ? tailLayout.Negative : tailLayout.Positive);
            Vector3 outward = tail.rotation * (tailPositiveTowardHead ? Vector3.left : Vector3.right);
            float tailExtent = ConsistRearExtent();
            Rigidbody nearest = null;
            bool nearestReversed = false;
            float nearestGap = 0f;
            float nearestDistance = CouplingRange * CouplingRange;
            foreach (var wagon in availableWagons)
            {
                if (!wagon || wagon == body || (wagon == serviceCoach && !serviceCoachVisible.Value) ||
                    coupledWagons.Contains(wagon) || !couplers.TryGetValue(wagon, out var layout) ||
                    !wagon.TryGetComponent<NetworkObject>(out var networkWagon) || !networkWagon.IsSpawned) continue;
                float alignment = Vector3.Dot(outward, wagon.rotation * Vector3.right);
                if (Mathf.Abs(alignment) < 0.86f) continue;
                bool positiveTowardHead = alignment < 0f;
                bool reversed = positiveTowardHead != (rearwardRailSign > 0f);
                Vector3 socket = positiveTowardHead ? layout.Positive : layout.Negative;
                Vector3 front = wagon.position + wagon.rotation * socket;
                Vector3 gap = front - rear;
                float forwardGap = Vector3.Dot(gap, outward);
                if (gap.sqrMagnitude >= nearestDistance || forwardGap < -0.09f ||
                    (gap - forwardGap * outward).sqrMagnitude > 0.24f * 0.24f) continue;
                float spacing = Mathf.Max(0f, forwardGap);
                if (!WagonPose(track, distance, tailExtent + spacing + Mathf.Abs(socket.x), wagon, reversed, out var expected, out _) ||
                    (expected - wagon.position).sqrMagnitude > 0.50f * 0.50f) continue;
                nearest = wagon;
                nearestReversed = reversed;
                nearestGap = spacing;
                nearestDistance = gap.sqrMagnitude;
            }
            if (!nearest) return;
            coupledWagons.Add(nearest);
            couplingGaps.Add(nearest, nearestGap);
            if (nearestReversed) reversedWagons.Add(nearest);
            looseWagons.Remove(nearest);
        }

        internal void QueueWagonPush(Rigidbody wagon, PlaygroundPlayer player, Vector3 direction)
        {
            if (IsSpawned && IsServer && looseWagons.TryGetValue(wagon, out var motion))
                motion.Pushes.TryAdd(player, direction);
        }

        private void MoveLooseWagons()
        {
            foreach (var entry in looseWagons)
            {
                var wagon = entry.Key;
                var motion = entry.Value;
                if (!wagon || !wagon.TryGetComponent<NetworkObject>(out var net) || !net.IsSpawned ||
                    (motion.Pushes.Count == 0 && Mathf.Abs(motion.Speed) < 0.001f))
                {
                    motion.Pushes.Clear();
                    motion.Speed = 0f;
                    continue;
                }
                if (!RailUsable(motion.Piece) && !FindWagonRail(wagon, motion))
                {
                    motion.Pushes.Clear();
                    motion.Speed = 0f;
                    continue;
                }

                SampleRail(motion.Piece, motion.Along, out _, out var direction);
                float effort = 0f;
                var tangent = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
                foreach (var push in motion.Pushes)
                    if (push.Key && push.Key.IsSpawned) effort += Vector3.Dot(push.Value, tangent);
                motion.Pushes.Clear();
                float requestedSpeed = Mathf.Clamp(effort * 0.20f, -0.65f, 0.65f);
                float acceleration = Mathf.Abs(requestedSpeed) > 0.001f ? 0.36f : 1.2f;
                motion.Speed = Mathf.MoveTowards(motion.Speed, requestedSpeed, acceleration * Time.fixedDeltaTime);
                float step = motion.Speed * Time.fixedDeltaTime;
                if (Mathf.Abs(step) < 0.0001f) continue;

                var piece = motion.Piece;
                float along = motion.Along;
                var layout = couplers[wagon];
                bool towardRear = (step > 0f) != motion.Reversed;
                float lead = Mathf.Sign(step) * (towardRear ? -layout.Negative.x : layout.Positive.x);
                if (!AdvanceOnRail(ref piece, ref along, step) ||
                    !TryRailPose(piece, along, layout.Center, motion.Reversed, out var position, out var rotation))
                {
                    motion.Speed = 0f;
                    continue;
                }
                var nose = piece;
                float noseDistance = along;
                if (!AdvanceOnRail(ref nose, ref noseDistance, lead) ||
                    RailMovementBlocked(wagon, motion.Piece, motion.Along, piece, along, lead))
                {
                    motion.Speed = 0f;
                    continue;
                }

                motion.Piece = piece;
                motion.Along = along;
                motion.Offset = Vector3.MoveTowards(motion.Offset, Vector3.zero, Mathf.Abs(step) * 0.5f);
                MoveGuidedBody(wagon, position + rotation * motion.Offset,
                    Quaternion.RotateTowards(wagon.rotation, rotation, 60f * Time.fixedDeltaTime));
            }
        }

        private bool FindWagonRail(Rigidbody wagon, LooseWagon motion)
        {
            motion.Piece = null;
            float center = couplers[wagon].Center;
            Vector3 railOrigin = wagon.position + wagon.rotation * new Vector3(0f, -TrackPiece.RailToTrainPivot, center);
            float nearest = 0.65f * 0.65f;
            foreach (var piece in railPieces)
            {
                if (!RailUsable(piece)) continue;
                float length = piece.Length;
                if ((railOrigin - piece.StartPosition).sqrMagnitude > (length + 0.65f) * (length + 0.65f)) continue;
                int segments = Mathf.CeilToInt(length * 2f);
                Vector3 start = piece.StartPosition;
                for (int i = 1; i <= segments; i++)
                {
                    piece.Evaluate(i / (float)segments, out var end, out _);
                    Vector3 chord = end - start;
                    float fraction = Mathf.Clamp01(Vector3.Dot(railOrigin - start, chord) / Mathf.Max(0.0001f, chord.sqrMagnitude));
                    float gap = (railOrigin - Vector3.Lerp(start, end, fraction)).sqrMagnitude;
                    start = end;
                    if (gap >= nearest) continue;
                    float progress = (i - 1 + fraction) / segments;
                    piece.Evaluate(progress, out _, out var direction);
                    float facing = Vector3.Dot(wagon.rotation * Vector3.right, direction);
                    if (Mathf.Abs(facing) < 0.85f) continue;
                    nearest = gap;
                    motion.Piece = piece;
                    motion.Along = progress * length;
                    motion.Reversed = facing > 0f;
                }
            }
            if (!TryRailPose(motion.Piece, motion.Along, center, motion.Reversed, out var position, out var rotation)) return false;
            motion.Offset = Quaternion.Inverse(rotation) * (wagon.position - position);
            return true;
        }

        private bool IsCoupledWagon(Collider collider)
        {
            foreach (var wagon in coupledWagons)
                if (wagon && collider.transform.IsChildOf(wagon.transform)) return true;
            return false;
        }

        private bool WagonPose(TrackPiece piece, float along, float offset, Rigidbody wagon, bool reversed,
            out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;
            return AdvanceOnRail(ref piece, ref along, offset * rearwardRailSign) &&
                   TryRailPose(piece, along, couplers[wagon].Center, reversed, out position, out rotation);
        }

        // The FBX importer can mirror the model's X axis. The named locomotive mounts define which way is forward.
        private bool PositiveTowardHead(Rigidbody wagon) => (rearwardRailSign > 0f) != reversedWagons.Contains(wagon);

        private float FrontExtent(Rigidbody wagon) =>
            PositiveTowardHead(wagon) ? couplers[wagon].Positive.x : -couplers[wagon].Negative.x;

        private float RearExtent(Rigidbody wagon) =>
            PositiveTowardHead(wagon) ? -couplers[wagon].Negative.x : couplers[wagon].Positive.x;

        private float ConsistRearExtent()
        {
            float extent = RearExtent(body);
            foreach (var wagon in coupledWagons)
                if (wagon) extent += couplingGaps[wagon] + FrontExtent(wagon) + RearExtent(wagon);
            return extent;
        }

        private bool CanPlaceWagons(TrackPiece piece, float along)
        {
            float offset = RearExtent(body);
            foreach (var wagon in coupledWagons)
            {
                if (!wagon || !couplers.ContainsKey(wagon)) return false;
                offset += couplingGaps[wagon] + FrontExtent(wagon);
                if (!WagonPose(piece, along, offset, wagon, reversedWagons.Contains(wagon), out _, out _)) return false;
                offset += RearExtent(wagon);
            }
            return true;
        }

        private void PlaceWagons(bool snap = false)
        {
            float offset = RearExtent(body);
            foreach (var wagon in coupledWagons)
            {
                if (!wagon) return;
                offset += couplingGaps[wagon] + FrontExtent(wagon);
                if (WagonPose(track, distance, offset, wagon, reversedWagons.Contains(wagon), out var position, out var rotation))
                {
                    if (snap)
                    {
                        wagon.position = position;
                        wagon.rotation = rotation;
                        wagon.GetComponent<NetworkTransform>().Teleport(position, rotation, wagon.transform.localScale);
                    }
                    else MoveGuidedBody(wagon, position, rotation);
                }
                offset += RearExtent(wagon);
            }
        }

        private void PrepareEndDoors()
        {
            if (IsServer) endDoorsOpen.Clear();
            PrepareVehicleEndDoors(body);
            foreach (var wagon in availableWagons)
                if (wagon && wagon != body) PrepareVehicleEndDoors(wagon);
            if (!IsServer) ApplyEndDoors(1f);
        }

        private void PrepareVehicleEndDoors(Rigidbody vehicle)
        {
            var breakdowns = vehicle.GetComponent<TrainBreakdowns>();
            if (breakdowns && breakdowns.isActiveAndEnabled) return;
            foreach (var door in FindEndDoors(vehicle.gameObject))
            {
                endDoors.Add(door);
                if (IsServer) endDoorsOpen.Add(0);
            }
        }

        internal static IEnumerable<EndDoor> FindEndDoors(GameObject vehicle)
        {
            var leaves = vehicle.GetComponentsInChildren<MeshFilter>(true);
            var body = vehicle.GetComponent<Rigidbody>();
            foreach (string end in new[] { "Front", "Rear" })
            {
                var leftMesh = System.Array.Find(leaves, f => f.name == "EndDoorLeaf_L_" + end);
                var rightMesh = System.Array.Find(leaves, f => f.name == "EndDoorLeaf_R_" + end);
                if (!leftMesh || !rightMesh) continue;
                var left = leftMesh.transform;
                var right = rightMesh.transform;
                if (left.parent != right.parent) continue;
                TrainBreakdowns.EnsureEndDoorCollider(leftMesh);
                TrainBreakdowns.EnsureEndDoorCollider(rightMesh);
                bool automatic = vehicle.name.StartsWith("Modern", System.StringComparison.Ordinal) ||
                    vehicle.name.StartsWith("Futuristic", System.StringComparison.Ordinal);
                if (!automatic && left.TryGetComponent<Renderer>(out var renderer))
                    foreach (var material in renderer.sharedMaterials)
                        if (material && (material.name.StartsWith("M_Modern_", System.StringComparison.Ordinal) ||
                            material.name.StartsWith("M_Future_", System.StringComparison.Ordinal)))
                        {
                            automatic = true;
                            break;
                        }
                yield return new EndDoor
                {
                    Root = vehicle, Vehicle = body, Left = left, Right = right, Automatic = automatic,
                    LeftRest = left.localPosition, RightRest = right.localPosition,
                    Slide = (left.localPosition - right.localPosition).normalized * EndDoorTravel
                };
            }
        }

        private void UpdateEndDoors()
        {
            for (int i = 0; i < endDoors.Count; i++)
            {
                var door = endDoors[i];
                if (!door.Root || !door.Left || !door.Right) continue;
                bool nearby = !derailed && door.Root.activeInHierarchy && door.HasNearbyPlayer();
                if (!door.Automatic)
                {
                    if (nearby && Time.time >= door.NextManualPush) CheckManualEndDoor(i, door);
                    continue;
                }
                byte target = door.ShouldOpen(nearby) ? (byte)1 : (byte)0;
                if (endDoorsOpen[i] != target) endDoorsOpen[i] = target;
            }
            ApplyEndDoors(Time.fixedDeltaTime);
        }

        private void CheckManualEndDoor(int index, EndDoor door)
        {
            bool open = endDoorsOpen[index] != 0;
            Vector3 slideDirection = door.Left.parent.TransformDirection(door.Slide.normalized);
            for (int side = -1; side <= 1; side += 2)
            {
                Transform leaf = side > 0 ? door.Left : door.Right;
                Vector3 handle = leaf.position + leaf.up * 0.74f - slideDirection * (side * 0.15f);
                int count = Physics.OverlapSphereNonAlloc(handle, 0.19f, buttonContacts, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var hand = buttonContacts[i];
                    var player = hand.GetComponentInParent<PlaygroundPlayer>();
                    if (!player || !player.IsSpawned || !player.IsHandCollider(hand) || !hand.attachedRigidbody) continue;
                    Vector3 relative = hand.attachedRigidbody.GetPointVelocity(handle) - GuidedPointVelocity(door.Vehicle, handle);
                    if (Vector3.Dot(relative, slideDirection) * side * (open ? -1f : 1f) < 0.45f) continue;
                    endDoorsOpen[index] = open ? (byte)0 : (byte)1;
                    door.NextManualPush = Time.time + 0.6f;
                    return;
                }
            }
        }

        private void ApplyEndDoors(float deltaTime)
        {
            for (int i = 0; i < endDoors.Count && i < endDoorsOpen.Count; i++)
            {
                var door = endDoors[i];
                if (!door.Left || !door.Right) continue;
                float opening = Mathf.MoveTowards(door.Opening, endDoorsOpen[i], 3f * deltaTime);
                if (opening != door.Opening) door.Apply(opening);
            }
        }

        private void UpdateCabControls()
        {
            if (Time.time >= nextPlayerScan)
            {
                players = FindObjectsByType<PlaygroundPlayer>(FindObjectsSortMode.None);
                nextPlayerScan = Time.time + 0.25f;
            }
            UpdateFireboxDoor();
            UpdateWagonDoors();
            UpdateShovel();
            if (!leverPivot) return;
            PlaygroundPlayer operatorPlayer = null;
            Transform hand = null;
            foreach (var player in players)
                if (player && player.IsSpawned && player.TryGetControlHand(leverBody, out hand, out _, out _))
                { operatorPlayer = player; break; }
            if (hand)
            {
                float pitch = operatorPlayer.CabAimPitch;
                if (leverHand != hand)
                {
                    leverGripPitch = pitch;
                    leverGripOffset = leverOffset;
                }
                float travel = tiltLever ? pitch - leverGripPitch : leverGripPitch - pitch;
                leverOffset = MoveCabLever(leverGripOffset, travel);
            }
            leverHand = hand;
            bool stop = stopButton && IsButtonPushed(stopButton, false);
            if (stop)
            {
                leverOffset = leverGripOffset = 0f;
                if (operatorPlayer) leverGripPitch = operatorPlayer.CabAimPitch;
                if (startButton) powered.Value = false;
            }
            float input = derailed ? 0f : leverOffset / LeverTravel;
            PresentLever(input);
            if (Mathf.Abs(input - throttle.Value) > 0.01f || (input == 0f && throttle.Value != 0f)) throttle.Value = input;

            if (!startButton) return;
            bool pressed = IsButtonPushed(startButton, buttonDown.Value);
            if (!derailed && !stop && pressed && !buttonDown.Value && Time.time >= nextButtonPress)
            {
                powered.Value = stopButton || !powered.Value;
                nextButtonPress = Time.time + 0.35f;
            }
            if (buttonDown.Value != pressed) buttonDown.Value = pressed;
        }

        private void PresentLever(float input)
        {
            if (tiltLever) leverPivot.localRotation = leverRest * Quaternion.AngleAxis(-input * LeverTilt, Vector3.forward);
            else leverPivot.localPosition = leverRestPosition + leverSlideAxis * (input * LeverTravel);
        }

        private bool IsButtonPushed(Transform button, bool held)
        {
            // Klikken op de opgelichte knop telt als indrukken; met de hand ertegenaan duwen blijft ook werken.
            foreach (var player in players)
                if (player && player.IsSpawned && player.IsClickingControl(button)) return true;
            int count = Physics.OverlapSphereNonAlloc(button.position, 0.12f, buttonContacts, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider contact = buttonContacts[i];
                var player = contact.GetComponentInParent<PlaygroundPlayer>();
                if (!player || !player.IsSpawned || !player.IsHandCollider(contact)) continue;
                if (held) return true;
                Vector3 point = contact.bounds.center;
                Vector3 towardButton = button.position - point;
                var handBody = contact.attachedRigidbody;
                if (handBody && towardButton.sqrMagnitude > 0.0001f &&
                    Vector3.Dot(handBody.GetPointVelocity(point) - GuidedPointVelocity(body, point), towardButton.normalized) > 0.2f)
                    return true;
            }
            return false;
        }

        private static float MoveCabLever(float startOffset, float pitchDelta)
        {
            float offset = Mathf.Clamp(startOffset + pitchDelta * (LeverTravel / 22f), -LeverTravel, LeverTravel);
            return Mathf.Abs(offset) <= LeverTravel * .10f ? 0f : offset;
        }

        private void PrepareWagonDoors()
        {
            Debug.Assert(Mathf.Approximately(MoveWagonDoor(-WagonDoorTravel, -1f, true), -WagonDoorTravel));
            Debug.Assert(Mathf.Approximately(MoveWagonDoor(WagonDoorTravel, 1f, false), WagonDoorTravel));
            Debug.Assert(Mathf.Approximately(MoveWagonDoor(0f, -.04f, true, WagonDoorPanelGrip), -.026f));
            Debug.Assert(Mathf.Approximately(WagonDoorDisplacement(WagonDoorLeadIn * 0.5f).x, 0f));
            Debug.Assert(Mathf.Approximately(WagonDoorDisplacement(WagonDoorTravel).z, -WagonDoorInset));
            Debug.Assert(WagonDoorIsClosed(WagonDoorLeadIn) && !WagonDoorIsClosed(WagonDoorTravel));
            foreach (var wagon in availableWagons)
            {
                if (!wagon) continue;
                Transform left = null, right = null, farLeft = null, farRight = null;
                foreach (var part in wagon.GetComponentsInChildren<Transform>(true))
                {
                    if (part.name == "DoorLeaf_L") left = part;
                    else if (part.name == "DoorLeaf_R") right = part;
                    else if (part.name == "DoorLeaf_L_Far") farLeft = part;
                    else if (part.name == "DoorLeaf_R_Far") farRight = part;
                }
                if (!left || !right) continue;
                var leftMesh = left.GetComponent<MeshFilter>();
                var rightMesh = right.GetComponent<MeshFilter>();
                if (!leftMesh || !leftMesh.sharedMesh || !rightMesh || !rightMesh.sharedMesh ||
                    left.GetComponent<Rigidbody>() || right.GetComponent<Rigidbody>())
                {
                    Debug.LogWarning("TrainDrive: wagon door panels are missing meshes or already have rigidbodies.", wagon);
                    return;
                }
                float leftSide = left.localPosition.x - left.parent.InverseTransformPoint(right.position).x;
                float rightSide = right.localPosition.x - right.parent.InverseTransformPoint(left.position).x;
                if (Mathf.Abs(leftSide) < 0.01f || Mathf.Abs(rightSide) < 0.01f || Mathf.Sign(leftSide) == Mathf.Sign(rightSide))
                {
                    Debug.LogWarning("TrainDrive: wagon door panels do not have distinct sides.", wagon);
                    return;
                }
                wagonDoors[0] = CreateWagonDoor(left, leftMesh.sharedMesh.bounds, leftSide < 0f);
                wagonDoors[1] = CreateWagonDoor(right, rightMesh.sharedMesh.bounds, rightSide < 0f);
                // Same door on the far side of the wagon: slides the same way along X, but tucks in toward +Z.
                var farLeftMesh = farLeft ? farLeft.GetComponent<MeshFilter>() : null;
                var farRightMesh = farRight ? farRight.GetComponent<MeshFilter>() : null;
                if (farLeftMesh && farLeftMesh.sharedMesh && farRightMesh && farRightMesh.sharedMesh &&
                    !farLeft.GetComponent<Rigidbody>() && !farRight.GetComponent<Rigidbody>())
                {
                    wagonDoors[2] = CreateWagonDoor(farLeft, farLeftMesh.sharedMesh.bounds, leftSide < 0f, 1f);
                    wagonDoors[3] = CreateWagonDoor(farRight, farRightMesh.sharedMesh.bounds, rightSide < 0f, 1f);
                }
                ApplyWagonDoors();
                return;
            }
        }

        private WagonDoorPanel CreateWagonDoor(Transform leaf, Bounds bounds, bool opensNegative, float inward = -1f)
        {
            var panel = new WagonDoorPanel { Leaf = leaf, RestPosition = leaf.localPosition, OpensNegative = opensNegative, Inward = inward };
            panel.OriginalColliders = leaf.GetComponentsInChildren<Collider>(true);
            panel.OriginalEnabled = new bool[panel.OriginalColliders.Length];
            for (int i = 0; i < panel.OriginalColliders.Length; i++)
            {
                panel.OriginalEnabled[i] = panel.OriginalColliders[i].enabled;
                panel.OriginalColliders[i].enabled = false;
            }
            panel.Body = leaf.gameObject.AddComponent<Rigidbody>();
            panel.Body.isKinematic = true;
            panel.Body.useGravity = false;
            panel.Panel = leaf.gameObject.AddComponent<BoxCollider>();
            panel.Panel.center = bounds.center;
            panel.Panel.size = new Vector3(bounds.size.x, bounds.size.y, Mathf.Max(0.09f, bounds.size.z));
            float handleX = Mathf.Lerp(bounds.min.x, bounds.max.x, opensNegative ? .82f : .18f);
            float handleY = Mathf.Lerp(bounds.min.y, bounds.max.y, .45f);
            float outsideZ = inward < 0f ? bounds.max.z + .03f : bounds.min.z - .03f;
            float insideZ = inward < 0f ? bounds.min.z - .03f : bounds.max.z + .03f;
            panel.OutsideHandle = CreateWagonDoorHandle(leaf, "Outside", new Vector3(handleX, handleY, outsideZ));
            panel.InsideHandle = CreateWagonDoorHandle(leaf, "Inside", new Vector3(handleX, handleY, insideZ));
            ControlOwners[panel.Body] = this;
            return panel;
        }

        private static CapsuleCollider CreateWagonDoorHandle(Transform leaf, string side, Vector3 fallbackCenter)
        {
            var mesh = leaf.Find(leaf.name + "_Handle" + side);
            var handle = leaf.gameObject.AddComponent<CapsuleCollider>();
            handle.center = mesh ? mesh.localPosition : fallbackCenter;
            handle.direction = 1;
            handle.radius = .06f;
            handle.height = .55f;
            return handle;
        }

        private void UpdateWagonDoors()
        {
            if (!serviceCoachVisible.Value) return;
            Vector4 offsets = wagonDoorOffsets.Value;
            for (int i = 0; i < wagonDoors.Length; i++)
            {
                var panel = wagonDoors[i];
                if (panel == null || !panel.Body) continue;
                Transform holdingHand = null;
                foreach (var player in players)
                {
                    if (!player || !player.IsSpawned ||
                        !player.TryGetControlHand(panel.Body, out var hand, out var position, out var surface, useAim: true)) continue;
                    float handX = panel.Leaf.parent.InverseTransformPoint(position).x;
                    if (panel.Hand == hand)
                    {
                        float delta = handX - panel.PreviousHandX;
                        float grip = surface == panel.Panel ? WagonDoorPanelGrip : 1f;
                        offsets[i] = MoveWagonDoor(offsets[i], delta, panel.OpensNegative, grip);
                    }
                    panel.PreviousHandX = handX;
                    holdingHand = hand;
                    break;
                }
                panel.Hand = holdingHand;
                if (!holdingHand && WagonDoorIsClosed(offsets[i])) offsets[i] = 0f;
            }
            if (offsets != wagonDoorOffsets.Value) wagonDoorOffsets.Value = offsets;
            ApplyWagonDoors();
        }

        private static float MoveWagonDoor(float offset, float delta, bool opensNegative, float grip = 1f) =>
            Mathf.Clamp(offset + Mathf.Clamp(delta, -0.06f, 0.06f) * grip, opensNegative ? -WagonDoorTravel : 0f, opensNegative ? 0f : WagonDoorTravel);

        private static bool WagonDoorIsClosed(float offset) => Mathf.Abs(WagonDoorDisplacement(offset).x) <= .02f;

        private static Vector3 WagonDoorDisplacement(float offset)
        {
            float distance = Mathf.Abs(offset);
            float slide = Mathf.Max(0f, distance - WagonDoorLeadIn) * WagonDoorTravel / (WagonDoorTravel - WagonDoorLeadIn);
            return new Vector3(Mathf.Sign(offset) * slide, 0f, -WagonDoorInset * Mathf.Clamp01(distance / WagonDoorLeadIn));
        }

        private void ApplyWagonDoors()
        {
            Vector4 offsets = wagonDoorOffsets.Value;
            for (int i = 0; i < wagonDoors.Length; i++)
            {
                if (wagonDoors[i] == null || !wagonDoors[i].Leaf) continue;
                Vector3 move = WagonDoorDisplacement(offsets[i]);
                move.z *= -wagonDoors[i].Inward;      // platform side tucks in toward -Z, far side toward +Z
                wagonDoors[i].Leaf.localPosition = wagonDoors[i].RestPosition + move;
            }
        }

        private void UpdateFireboxDoor()
        {
            if (!doorBody) return;
            foreach (var player in players)
            {
                if (!player || !player.IsSpawned || !player.TryGetControlHand(doorBody, out var hand, out var position, out _)) continue;
                Vector3 handDirection = fireboxDoor.parent.InverseTransformPoint(position) - fireboxDoor.localPosition;
                handDirection = Vector3.ProjectOnPlane(Quaternion.Inverse(doorRest) * handDirection, Vector3.up);
                if (handDirection.sqrMagnitude < 0.04f) break;
                if (doorHand == hand && player.HasCabControlInput)
                {
                    float delta = Vector3.SignedAngle(previousDoorHand, handDirection, Vector3.up) * doorOpeningSign;
                    doorAngle.Value = Mathf.Clamp(doorAngle.Value + Mathf.Clamp(delta, -6f, 6f), 0f, 100f);
                    ApplyDoorAngle();
                }
                doorHand = hand;
                previousDoorHand = handDirection;
                return;
            }
            doorHand = null;
        }

        private void ApplyDoorAngle() =>
            fireboxDoor.localRotation = doorRest * Quaternion.AngleAxis(doorAngle.Value * doorOpeningSign, Vector3.up);

        private void PrepareStoking()
        {
            canStoke = shovel && shovelLoad && fireboxFeedPoint && fireboxFlame && doorBody;
            if (!canStoke) return;
            if (!coalBin) FindCoalStockOnWagons();
            canStoke = coalBin && coalScoopPoint;
            if (!canStoke)
            {
                Debug.LogWarning("TrainDrive: geen schepkolen gevonden. Koppel de kolenwagen (Tender_Blockout met 'CoalStock') " +
                                 "via Tools > Conductor Chaos > Configure Train On Selected Track; stoken staat uit.", this);
                return;
            }
            coalSource = coalBin.IsChildOf(transform) ? transform : coalSourceBody ? coalSourceBody.transform : coalBin.root;
            if (coalSource == transform) coalSourceBody = body;
            var chunks = System.Array.FindAll(coalBin.GetComponentsInChildren<MeshFilter>(),
                mesh => mesh.name.StartsWith("CoalChunk", System.StringComparison.Ordinal));
            if (chunks.Length == 0) { canStoke = false; return; }
            System.Array.Sort(chunks, (a, b) => string.CompareOrdinal(a.name, b.name));
            if (!coalBin.GetComponent<Collider>() && coalBin.TryGetComponent<MeshFilter>(out var binMesh))
            {
                addedCoalBinCollider = coalBin.gameObject.AddComponent<BoxCollider>();
                addedCoalBinCollider.center = binMesh.sharedMesh.bounds.center;
                addedCoalBinCollider.size = binMesh.sharedMesh.bounds.size;
            }

            if (IsServer) coalPoses.Clear();
            foreach (var chunk in chunks)
            {
                var piece = Instantiate(chunk.gameObject, chunk.transform.position, chunk.transform.rotation);
                piece.name = chunk.name + " (fysiek)";
                chunk.gameObject.SetActive(false);
                foreach (var existing in piece.GetComponents<Collider>()) existing.enabled = false;
                // Botsvorm = de convexe vorm van het brok (zoals bij het vullen van de bak in settle_coal.py), zodat de
                // brokken blijven liggen zoals ze liggen; zonder leesbare mesh een iets kleinere box.
                var mesh = chunk.sharedMesh;
                if (mesh && mesh.isReadable)
                {
                    var hull = piece.AddComponent<MeshCollider>();
                    hull.sharedMesh = mesh;
                    hull.convex = true;
                }
                else
                {
                    var box = piece.AddComponent<BoxCollider>();
                    box.center = mesh ? mesh.bounds.center : Vector3.zero;
                    box.size = mesh ? mesh.bounds.size * 0.85f : Vector3.one * 0.13f;
                }
                var coal = piece.AddComponent<Rigidbody>();
                coal.mass = 0.25f;
                coal.maxDepenetrationVelocity = 0.5f;
                coal.isKinematic = true;
                coal.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                // Clients render in wagon space. The server moves each sleeping collider on the physics tick.
                piece.transform.SetParent(coalSource, true);
                var rest = new Pose(piece.transform.localPosition, piece.transform.localRotation);
                if (IsServer)
                {
                    piece.transform.SetParent(null, true);
                    coal.interpolation = RigidbodyInterpolation.Interpolate;
                }
                int index = coalBodies.Count;
                if (IsServer)
                {
                    GrippableCoal.Add(coal, this);
                    coalPoses.Add(new CoalPose { Position = rest.position, Rotation = rest.rotation, Visible = true });
                }
                coalIndex[coal] = index;
                coalBodies.Add(coal);
                coalAsleep.Add(true);
                coalRestPoses.Add(rest);
                coalCalmTime.Add(0f);
                Vector3 extents = mesh ? Vector3.Scale(mesh.bounds.extents, piece.transform.lossyScale) : Vector3.one * 0.065f;
                coalRadius.Add(Mathf.Max(extents.x, Mathf.Max(extents.y, extents.z)));
                coalHomes.Add(rest.position);
                coalHomeRotations.Add(rest.rotation);
                coalRespawnTimes.Add(0f);
            }
            // gebied waarin kolen mogen slapen en waarin schep/handen/spelers ze wekken: de vulling + marge
            coalBinLocal = new Bounds(coalHomes[0], Vector3.zero);
            foreach (var home in coalHomes) coalBinLocal.Encapsulate(home);
            coalBinLocal.Expand(new Vector3(0.5f, 0.8f, 0.5f));

            shovelRestPosition = shovel.localPosition;
            shovelRestRotation = shovel.localRotation;
            shovelParent = shovel.parent;
            shovelStartPosition = transform.InverseTransformPoint(shovel.position);
            shovelStartRotation = Quaternion.Inverse(transform.rotation) * shovel.rotation;
            shownShovel = new Pose(shovelStartPosition, shovelStartRotation);
            Vector3 bladeDirection = Vector3.ProjectOnPlane(shovelLoad.localPosition, Vector3.up);
            shovelBladeRotation = Quaternion.LookRotation(bladeDirection, Vector3.up);
            originalShovelColliders = shovel.GetComponentsInChildren<Collider>(true);
            originalShovelColliderStates = new bool[originalShovelColliders.Length];
            for (int i = 0; i < originalShovelColliders.Length; i++)
            {
                originalShovelColliderStates[i] = originalShovelColliders[i].enabled;
                originalShovelColliders[i].enabled = false;
            }
            shovel.SetParent(null, true);
            shovelBody = shovel.gameObject.AddComponent<Rigidbody>();
            shovelBody.mass = 0.4f;
            shovelBody.isKinematic = !IsServer;
            shovelBody.useGravity = IsServer;
            // Clients place the shovel through its transform; interpolation would write stale physics poses over it.
            shovelBody.interpolation = IsServer ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            ControlOwners[shovelBody] = this;
            shovelGrip = shovel.gameObject.AddComponent<SphereCollider>();
            shovelGrip.radius = 0.066f;
            shovelBlade = shovelLoad.gameObject.AddComponent<BoxCollider>();
            shovelBlade.center = new Vector3(0f, -0.03f, 0f);
            shovelBlade.size = new Vector3(0.38f, 0.032f, 0.38f);
            for (int i = 0; i < shovelRims.Length; i++)
            {
                var rim = shovelLoad.gameObject.AddComponent<BoxCollider>();
                rim.center = i == 2 ? new Vector3(0f, -0.0055f, 0.179f) : new Vector3(i == 0 ? -0.1775f : 0.1775f, 0.0095f, -0.0075f);
                rim.size = i == 2 ? new Vector3(0.38f, 0.049f, 0.022f) : new Vector3(0.025f, 0.079f, 0.355f);
                shovelRims[i] = rim;
            }
            var firelightObject = new GameObject("Vuurlicht");
            firelightObject.transform.SetParent(fireboxFlame, false);
            firelight = firelightObject.AddComponent<Light>();
            firelight.type = LightType.Point;
            firelight.color = new Color(1f, 0.49f, 0.18f);
            firelight.range = 0.9f;
            if (!IsServer) return;
            fuel.Value = StartingFuel;
            ShareShovel(shovelBody.position, shovelBody.rotation);
        }

        private void ShareShovel(Vector3 position, Quaternion rotation)
        {
            Quaternion toTrain = Quaternion.Inverse(body.rotation);
            position = toTrain * (position - body.position);
            rotation = toTrain * rotation;
            if ((position - shovelPosition.Value).sqrMagnitude < .002f * .002f && Quaternion.Angle(rotation, shovelRotation.Value) < .5f) return;
            shovelPosition.Value = position;
            shovelRotation.Value = rotation;
        }

        private void FindCoalStockOnWagons()
        {
            foreach (var wagon in availableWagons)
            {
                if (!wagon || wagon == body) continue;
                Transform stock = null, scoop = null;
                foreach (var t in wagon.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "CoalStock" || t.name == "CoalBin") stock = t;
                    if (t.name == "CoalScoopPoint") scoop = t;
                }
                if (!stock || !scoop) continue;
                coalBin = stock;
                coalScoopPoint = scoop;
                coalSourceBody = wagon;
                return;
            }
        }

        private void UpdateShovel()
        {
            if (!canStoke) return;
            foreach (var player in players)
            {
                if (!player || !player.IsSpawned || !player.TryGetControlHand(shovelBody, out var hand, out var handPosition, out _) ||
                    hand != shovelHand) continue;
                if (!shovelHeld)
                {
                    shovelHeld = true;
                    shovelBody.isKinematic = true;
                    previousShovelHand = handPosition;
                    shovelReleaseVelocity = Vector3.zero;
                    shovelHolderColliders = player.GetComponentsInChildren<Collider>();
                    SetShovelHolderCollisions(true);
                }
                shovelReleaseVelocity = Vector3.ClampMagnitude((handPosition - previousShovelHand) / Time.fixedDeltaTime, 10f);
                previousShovelHand = handPosition;
                Quaternion rotation = Quaternion.LookRotation(player.CabAimForward, transform.up) * Quaternion.Inverse(shovelBladeRotation);
                shovelBody.MovePosition(handPosition);
                rotation = Quaternion.RotateTowards(shovelBody.rotation, rotation, 360f * Time.fixedDeltaTime);
                shovelBody.MoveRotation(rotation);
                ShareShovel(handPosition, rotation);
                return;
            }
            if (shovelHeld)
            {
                SetShovelHolderCollisions(false);
                shovelHolderColliders = null;
                shovelHeld = false;
                shovelBody.isKinematic = false;
                shovelBody.linearVelocity = shovelReleaseVelocity;
            }
            ShareShovel(shovelBody.position, shovelBody.rotation);
        }

        private void SetShovelHolderCollisions(bool ignore)
        {
            if (shovelHolderColliders == null) return;
            foreach (var part in shovelHolderColliders)
            {
                if (!part || !part.enabled) continue;
                if (shovelGrip) Physics.IgnoreCollision(part, shovelGrip, ignore);
                if (shovelBlade) Physics.IgnoreCollision(part, shovelBlade, ignore);
                foreach (var rim in shovelRims)
                    if (rim) Physics.IgnoreCollision(part, rim, ignore);
            }
        }

        private void UpdateCoal()
        {
            looseCoal.Clear();
            if (!canStoke) return;
            Vector3 mouth = Vector3.Lerp(fireboxFeedPoint.position, fireboxFlame.position, 0.42f);
            Pose source = CoalSourcePose();
            Pose nextSource = coalSourceBody && guidedMotion.TryGetValue(coalSourceBody, out var motion) ? motion.To : source;
            Quaternion worldToSource = Quaternion.Inverse(source.rotation);
            Bounds shovelBounds = shovelBlade.bounds;
            foreach (var rim in shovelRims)
                if (rim && rim.enabled) shovelBounds.Encapsulate(rim.bounds);
            for (int i = 0; i < coalBodies.Count; i++)
            {
                var coal = coalBodies[i];
                if (!coal.gameObject.activeSelf)
                {
                    if (Time.time < coalRespawnTimes[i]) continue;
                    Vector3 home = source.position + source.rotation * coalHomes[i];
                    int overlaps = Physics.OverlapSphereNonAlloc(home, 0.05f, buttonContacts, ~0, QueryTriggerInteraction.Ignore);
                    bool occupied = false;
                    for (int j = 0; j < overlaps && !occupied; j++)
                        occupied = IsCoalBody(buttonContacts[j].attachedRigidbody);
                    if (occupied) continue;
                    coal.isKinematic = true;
                    coalRestPoses[i] = new Pose(coalHomes[i], coalHomeRotations[i]);
                    coal.transform.SetPositionAndRotation(home, source.rotation * coalHomeRotations[i]);
                    coalAsleep[i] = true;
                    coalCalmTime[i] = 0f;
                    coal.gameObject.SetActive(true);
                }
                // A free ride moves the consist to another map after stoking setup.
                // Rebase resting pieces before testing the firebox and loss distances.
                if (coalAsleep[i] && !derailed && (coal.position - source.position).sqrMagnitude > 10000f)
                {
                    Pose rest = coalRestPoses[i];
                    coal.position = source.position + source.rotation * rest.position;
                    coal.rotation = source.rotation * rest.rotation;
                }
                Vector3 position = coal.position;
                float reach = coalRadius[i] + 0.025f;
                bool shovelContact = (shovelBounds.ClosestPoint(position) - position).sqrMagnitude < reach * reach &&
                                     ShovelTouchesCoal(position, reach);
                if (coalAsleep[i])
                {
                    if (shovelContact || derailed) WakeCoal(i);
                }
                else
                {
                    Vector3 local = worldToSource * (coal.position - source.position);
                    Vector3 relative = coal.linearVelocity - SourceVelocity(coal.position);
                    Vector3 spin = coal.angularVelocity - (coalSourceBody ? coalSourceBody.angularVelocity : Vector3.zero);
                    bool calm = !derailed && !shovelContact && !CoalIsHeld(coal) && coalBinLocal.Contains(local) &&
                                relative.sqrMagnitude < 0.12f * 0.12f && spin.sqrMagnitude < 0.8f * 0.8f;
                    coalCalmTime[i] = calm ? coalCalmTime[i] + Time.fixedDeltaTime : 0f;
                    if (coalCalmTime[i] > 0.6f) SleepCoal(i);
                    // Spilled coal rides along on the floor; coal in the bin, in a hand or on the shovel moves freely.
                    else if (!derailed && !coalBinLocal.Contains(local) && !CoalIsHeld(coal) &&
                        (shovelBounds.ClosestPoint(position) - position).sqrMagnitude > .15f * .15f) looseCoal.Add(coal);
                }
                bool inFire = doorAngle.Value >= 50f &&
                              (coal.position - mouth).sqrMagnitude < 0.23f * 0.23f;
                Vector3 stock = source.position;
                if (inFire || coal.position.y < stock.y - 20f || (coal.position - stock).sqrMagnitude > 10000f)
                {
                    if (inFire)
                    {
                        fuel.Value = Mathf.Min(FuelCapacity, fuel.Value + .5f);
                        coalSurge = Mathf.Min(.65f, coalSurge + .16f);
                    }
                    WakeCoal(i);
                    looseCoal.Remove(coal);
                    coal.gameObject.SetActive(false);
                    coalRespawnTimes[i] = Time.time + 2.5f;
                }
                var previousPose = coalPoses[i];
                var pose = new CoalPose { Visible = coal.gameObject.activeSelf };
                if (coalAsleep[i])
                {
                    Pose rest = coalRestPoses[i];
                    pose.Position = rest.position;
                    pose.Rotation = rest.rotation;
                    coal.MovePosition(nextSource.position + nextSource.rotation * rest.position);
                    coal.MoveRotation(nextSource.rotation * rest.rotation);
                }
                else
                {
                    pose.Position = worldToSource * (coal.position - source.position);
                    pose.Rotation = worldToSource * coal.rotation;
                }
                if (pose.Visible != previousPose.Visible || (pose.Position - previousPose.Position).sqrMagnitude > 0.0001f ||
                    Quaternion.Angle(pose.Rotation, previousPose.Rotation) > 2f)
                    coalPoses[i] = pose;
            }
        }

        private Pose CoalSourcePose()
        {
            return coalSourceBody ? new Pose(coalSourceBody.position, coalSourceBody.rotation)
                : new Pose(coalSource.position, coalSource.rotation);
        }
        private Vector3 SourceVelocity(Vector3 point) => coalSourceBody ? GuidedPointVelocity(coalSourceBody, point) : Vector3.zero;

        private bool ShovelTouchesCoal(Vector3 point, float reach)
        {
            if (!shovelBlade || !shovelBlade.enabled || !shovelBlade.gameObject.activeInHierarchy) return false;
            if ((shovelBlade.ClosestPoint(point) - point).sqrMagnitude < reach * reach) return true;
            foreach (var rim in shovelRims)
                if (rim && rim.enabled && (rim.ClosestPoint(point) - point).sqrMagnitude < reach * reach) return true;
            return false;
        }

        private bool CoalIsHeld(Rigidbody coal)
        {
            foreach (var player in players)
                if (player && player.TryGetControlHand(coal, out _, out _, out _)) return true;
            return false;
        }

        private void WakeCoal(int index)
        {
            if (!coalAsleep[index]) return;
            var coal = coalBodies[index];
            coal.isKinematic = false;
            coal.linearVelocity = SourceVelocity(coal.position);
            coal.angularVelocity = coalSourceBody ? coalSourceBody.angularVelocity : Vector3.zero;
            coal.WakeUp();
            coalAsleep[index] = false;
            coalCalmTime[index] = 0f;
        }

        private void SleepCoal(int index)
        {
            var coal = coalBodies[index];
            coal.linearVelocity = Vector3.zero;
            coal.angularVelocity = Vector3.zero;
            Pose source = CoalSourcePose();
            Quaternion toLocal = Quaternion.Inverse(source.rotation);
            coalRestPoses[index] = new Pose(toLocal * (coal.position - source.position), toLocal * coal.rotation);
            coal.isKinematic = true;
            coalAsleep[index] = true;
            coalCalmTime[index] = 0f;
        }

        private void PresentStoking()
        {
            if (!IsServer)
            {
                float follow = 1f - Mathf.Exp(-24f * Time.deltaTime);
                shownShovel = new Pose(Vector3.Lerp(shownShovel.position, shovelPosition.Value, follow),
                    Quaternion.Slerp(shownShovel.rotation, shovelRotation.Value, follow));
                shovel.SetPositionAndRotation(transform.position + transform.rotation * shownShovel.position, transform.rotation * shownShovel.rotation);
                // kolen hangen op clients altijd aan hun wagen; de pose is relatief, dus rijden ze zonder naijlen mee
                for (int i = 0; i < coalBodies.Count && i < coalPoses.Count; i++)
                {
                    var coal = coalBodies[i].transform;
                    var pose = coalPoses[i];
                    if (!coal.gameObject.activeSelf && pose.Visible)
                    {
                        coal.localPosition = pose.Position;
                        coal.localRotation = pose.Rotation;
                    }
                    coal.gameObject.SetActive(pose.Visible);
                    if (!pose.Visible) continue;
                    coal.localPosition = Vector3.Lerp(coal.localPosition, pose.Position, follow);
                    coal.localRotation = Quaternion.Slerp(coal.localRotation, pose.Rotation, follow);
                }
            }
            float targetFlame = fuel.Value > 0f ? Mathf.Lerp(.18f, 1f, Mathf.Sqrt(Mathf.Clamp01(FuelFraction))) : 0f;
            visibleFlame = Mathf.MoveTowards(visibleFlame, targetFlame, 2.5f * Time.deltaTime);
            float flameStrength = visibleFlame;
            fireboxFlame.gameObject.SetActive(flameStrength > .01f);
            float flicker = 1f + 0.12f * Mathf.Sin(Time.time * 9f) + 0.07f * Mathf.Sin(Time.time * 17f);
            fireboxFlame.localScale = new Vector3(1f, flicker, 1f) * flameStrength;
            firelight.intensity = 1.1f * flameStrength * flicker;
        }

        private Transform CreatePowerButton()
        {
            var reference = RepairPoint.FindDeep(transform, "Button_Horn");
            if (!reference) reference = lever;
            var button = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            button.name = "Button_Start";
            generatedStartButton = button.transform;
            button.transform.SetParent(reference.parent, false);
            button.transform.localPosition = reference.localPosition + reference.localRotation * new Vector3(0f, .025f, -.21f);
            button.transform.localRotation = reference.localRotation;
            button.transform.localScale = new Vector3(.13f, .025f, .13f);
            var renderer = button.GetComponent<Renderer>();
            foreach (var source in GetComponentsInChildren<Renderer>(true))
                foreach (var material in source.sharedMaterials)
                    if (material && material.name.EndsWith("_Go", System.StringComparison.Ordinal))
                    {
                        renderer.sharedMaterial = material;
                        return button.transform;
                    }
            renderer.sharedMaterial = reference.GetComponent<Renderer>().sharedMaterial;
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            properties.SetColor("_BaseColor", new Color(.572549f, .737255f, .294118f));
            renderer.SetPropertyBlock(properties);
            return button.transform;
        }

        private void CreateCabControls()
        {
            if (!lever || (!tiltLever && !startButton)) { Debug.LogError("TrainDrive: de cabinehendel of startknop ontbreekt in het locomotiefmodel.", this); return; }
            leverParent = lever.parent;
            leverPosition = lever.localPosition;
            leverScale = lever.localScale;
            Vector3 pivotPosition = lever.position;
            leverColliders = lever.GetComponentsInChildren<Collider>(true);
            leverColliderEnabled = new bool[leverColliders.Length];
            for (int i = 0; i < leverColliders.Length; i++)
            {
                leverColliderEnabled[i] = leverColliders[i].enabled;
                leverColliders[i].enabled = false;
            }

            leverPivot = new GameObject("Cabinehendel fysica").transform;
            leverPivot.SetParent(leverParent, false);
            leverPivot.position = pivotPosition;
            leverPivot.localRotation = leverRest;
            leverRestPosition = leverPivot.localPosition;
            leverSlideAxis = leverParent.InverseTransformDirection(transform.up).normalized;
            leverOffset = leverGripPitch = leverGripOffset = 0f;
            lever.SetParent(leverPivot, false);
            lever.localPosition = Vector3.zero;
            lever.localRotation = Quaternion.identity;
            lever.localScale = leverScale;
            // Greep = de brede gele trekstang (pivot = hart van de greep); de capsule volgt de lengte van de stang.
            var handle = leverPivot.gameObject.AddComponent<CapsuleCollider>();
            handle.direction = 2;
            handle.height = 0.30f;
            if (lever.TryGetComponent<MeshFilter>(out var leverMesh) && leverMesh.sharedMesh)
            {
                Vector3 size = Vector3.Scale(leverMesh.sharedMesh.bounds.size, leverScale);
                handle.direction = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
                handle.height = size[handle.direction] + 0.04f;
                if (tiltLever) handle.center = Vector3.Scale(leverMesh.sharedMesh.bounds.center, leverScale);
            }
            handle.radius = 0.06f;
            leverBody = leverPivot.gameObject.AddComponent<Rigidbody>();
            leverBody.mass = 0.15f;
            leverBody.useGravity = false;
            leverBody.isKinematic = true;
            leverBody.angularDamping = 0.75f;
            leverBody.interpolation = RigidbodyInterpolation.None;

        }

        public override void OnNetworkDespawn()
        {
            serviceCoachVisible.OnValueChanged -= OnServiceCoachChanged;
            PresentServiceCoach(true);
            serviceCoach = null;
            foreach (var door in endDoors)
                if (door.Left && door.Right) door.Apply(0f);
            endDoors.Clear();
            if (body)
            {
                TrainBodies.Remove(body);
                ControlOwners.Remove(body);
            }
            foreach (var wagon in availableWagons)
                if (wagon)
                {
                    TrainBodies.Remove(wagon);
                    ControlOwners.Remove(wagon);
                }
            if (derailed)
            {
                if (body) { body.isKinematic = true; body.useGravity = false; }
                foreach (var wagon in coupledWagons)
                    if (wagon) { wagon.isKinematic = true; wagon.useGravity = false; }
                derailContacts.Restore();
                foreach (var joint in derailJoints)
                    if (joint) Destroy(joint);
                foreach (var box in derailBoxes)
                    if (box) Destroy(box);
                foreach (var shape in derailColliders)
                    if (shape) shape.enabled = true;
                foreach (var (vehicle, mass) in derailMasses)
                    if (vehicle) vehicle.mass = mass;
                derailMasses.Clear();
                if (derailMaterial) Destroy(derailMaterial);
                derailMaterial = null;
                derailJoints.Clear();
                derailBoxes.Clear();
                derailColliders.Clear();
                derailed = false;
            usedShortcut = false;
            }
            if (startButton && tiltLever) startButton.localPosition = startButtonRest;
            else if (startButton) startButton.localScale = Vector3.one;
            if (startButtonRenderer && buttonOriginalProperties != null) startButtonRenderer.SetPropertyBlock(buttonOriginalProperties);
            if (startButtonLight) Destroy(startButtonLight.gameObject);
            if (dieselLampLight) Destroy(dieselLampLight.gameObject);
            dieselLampLight = null;
            foreach (var filler in dieselFillers) if (filler) Destroy(filler);
            dieselFillers.Clear();
            if (micCollider) Destroy(micCollider.gameObject);
            micCollider = null;
            micHand = null;
            microphones.Remove(this);
            if (generatedStartButton) Destroy(generatedStartButton.gameObject);
            generatedStartButton = null;
            startButtonRenderer = null;
            startButtonLight = null;
            if (speedNeedle) speedNeedle.localRotation = speedNeedleRest;
            if (heatNeedle) heatNeedle.localRotation = Quaternion.identity;
            displayedHeat = 0f;
            if (cabLampLight) Destroy(cabLampLight.gameObject);
            cabLampLight = null;
            if (fireboxDoor && fireboxLatch) fireboxDoor.localRotation = doorRest;
            if (latchCollider) Destroy(latchCollider);
            if (doorBody) Destroy(doorBody);
            for (int i = 0; i < wagonDoors.Length; i++)
            {
                var panel = wagonDoors[i];
                if (panel == null) continue;
                if (panel.Leaf) panel.Leaf.localPosition = panel.RestPosition;
                if (panel.Body) { ControlOwners.Remove(panel.Body); Destroy(panel.Body); }
                if (panel.OutsideHandle) Destroy(panel.OutsideHandle);
                if (panel.InsideHandle) Destroy(panel.InsideHandle);
                if (panel.Panel) Destroy(panel.Panel);
                for (int j = 0; j < panel.OriginalColliders.Length; j++)
                    if (panel.OriginalColliders[j]) panel.OriginalColliders[j].enabled = panel.OriginalEnabled[j];
                wagonDoors[i] = null;
            }
            if (canStoke)
            {
                SetShovelHolderCollisions(false);
                shovelHolderColliders = null;
                shovelHeld = false;
                ControlOwners.Remove(shovelBody);
                if (shovelBody) shovelBody.isKinematic = true;
                shovel.SetParent(shovelParent, false);
                shovel.localPosition = shovelRestPosition;
                shovel.localRotation = shovelRestRotation;
                for (int i = 0; i < originalShovelColliders.Length; i++)
                    if (originalShovelColliders[i]) originalShovelColliders[i].enabled = originalShovelColliderStates[i];
                fireboxFlame.gameObject.SetActive(true);
                fireboxFlame.localScale = Vector3.one;
                Destroy(shovelGrip);
                Destroy(shovelBody);
                Destroy(firelight.gameObject);
                Destroy(shovelBlade);
                foreach (var rim in shovelRims)
                    if (rim) Destroy(rim);
                if (addedCoalBinCollider) Destroy(addedCoalBinCollider);
                foreach (var coal in coalBodies)
                {
                    GrippableCoal.Remove(coal);
                    if (coal) Destroy(coal.gameObject);
                }
                coalBodies.Clear();
                coalAsleep.Clear();
                coalRestPoses.Clear();
                coalCalmTime.Clear();
                coalRadius.Clear();
                coalIndex.Clear();
                coalHomes.Clear();
                coalHomeRotations.Clear();
                coalRespawnTimes.Clear();
                foreach (var chunk in coalBin.GetComponentsInChildren<MeshFilter>(true))
                    if (chunk.name.StartsWith("CoalChunk", System.StringComparison.Ordinal)) chunk.gameObject.SetActive(true);
            }
            if (steamEffects) steamEffects.Teardown();
            if (steamPipe) Destroy(steamPipe.gameObject);
            steamPipe = null;
            steamValve = null;
            shovelHand = null;
            canStoke = false;
            coalSource = null;
            coalSourceBody = null;
            doorHand = null;
            if (lever && leverParent)
            {
                lever.SetParent(leverParent, false);
                lever.localPosition = leverPosition;
                lever.localRotation = leverRest;
                lever.localScale = leverScale;
            }
            if (leverColliders != null)
                for (int i = 0; i < leverColliders.Length; i++)
                    if (leverColliders[i]) leverColliders[i].enabled = leverColliderEnabled[i];
            if (leverPivot) Destroy(leverPivot.gameObject);
            players = System.Array.Empty<PlaygroundPlayer>();
            leverHand = null;
            leverOffset = leverGripPitch = leverGripOffset = 0f;
            nextPlayerScan = 0f;
            previous.Clear();
            following.Clear();
            highlands = null;
            railPieces = System.Array.Empty<TrackPiece>();
            looseWagons.Clear();
            coupledWagons.Clear();
            couplingGaps.Clear();
            couplers.Clear();
            reversedWagons.Clear();
        }
    }
}
