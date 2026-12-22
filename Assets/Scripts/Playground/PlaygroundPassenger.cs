using ConductorChaos.Chaos;
using ConductorChaos.Characters;
using ConductorChaos.Nature;
using ConductorChaos.Track;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Playground
{
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(CapsuleCollider))]
    public sealed class PlaygroundPassenger : NetworkBehaviour
    {
        private readonly NetworkVariable<Quaternion> leftArmPose = new(Quaternion.identity);
        private readonly NetworkVariable<Quaternion> rightArmPose = new(Quaternion.identity);
        private readonly NetworkVariable<Quaternion> leftLegPose = new(Quaternion.identity);
        private readonly NetworkVariable<Quaternion> rightLegPose = new(Quaternion.identity);
        private readonly RaycastHit[] groundHits = new RaycastHit[24];
        // Winter (#243): hoe koud (0..100) en of de reiziger bevroren is. De server rekent, iedereen toont het ijs.
        private readonly NetworkVariable<byte> coldPercent = new();
        [SerializeField] private GameObject[] stopModels;
        private readonly NetworkVariable<byte> stopAppearance = new();
        private readonly NetworkVariable<byte> look = new();
        private readonly NetworkVariable<byte> raincoatType = new();
        private readonly NetworkVariable<bool> planeAway = new();
        private readonly NetworkVariable<byte> markedSeat = new();
        private TextMesh seatLabel;
        private float planeThrownAt = -10f;
        private Quaternion shownLeftArm, shownRightArm;
        private float lastStrideTime;
        private readonly NetworkVariable<bool> guidedPose = new();
        private Transform shoulders;
        private Pose shouldersRest;
        private byte initialDisguise;
        private int costumeLook = -1;
        private GameObject raincoat;
        private Transform raincoatFootLeft, raincoatFootRight;
        private Vector3 raincoatFootLeftRest, raincoatFootRightRest;
        private CapsuleCollider torso;
        private Vector3 normalCapsuleCenter;
        private float normalCapsuleHeight;
        private readonly System.Collections.Generic.List<Renderer> hiddenInCoat = new();
        internal Transform PaperPlane { get; private set; }
        internal bool Disguised => raincoatType.Value != 0;
        internal Transform RaincoatGrip => raincoat ? RepairPoint.FindDeep(raincoat.transform, "TicketGrip") : null;
        internal bool ReadyToThrowPlane => PaperPlane && !planeAway.Value && !Disguised && seated && !IsFrozen;
        internal void SelectDisguise(byte travellerType)
        {
            initialDisguise = (byte)(travellerType + 1);
            costumeLook = 0;
        }

        internal void SelectTripletLook(int index) => costumeLook = index;
        private byte initialStopAppearance;
        internal int StopAppearanceCount => (stopModels?.Length ?? 0) + 1;
        internal int TravellerType { get; private set; } = -1;
        internal void SelectStopAppearance(byte variant) => initialStopAppearance = variant;
        private readonly NetworkVariable<bool> frozen = new();
        private float cold;
        private GameObject iceShell;
        private Rigidbody body, leftArm, rightArm;
        private Transform leftArmVisual, rightArmVisual;
        private Pose leftArmRest, rightArmRest;
        private bool boarding, seated;
        private Rigidbody assignedCoach;
        private bool escortSupport;
        private Rigidbody ridingFloor;
        private Vector3 ridingVelocity;
        private Vector3 ridingAnchor;
        private float boardingStride;
        private ConfigurableJoint leftShoulder, rightShoulder;
        private CapsuleCollider leftCollider, rightCollider;
        private PlaygroundLegRig legs;
        private CharacterFace face;
        private Vector3 waitingForward;
        private float nextPose;
        private float fallenSince = -1f;
        private const float GetUpDelay = 1.2f;
        private const float HandWarmthPerSecond = 1f / 6f;

        /// <summary>Bevroren: staat stijf als een blok ijs en stapt pas in nadat de reiziger is opgewarmd.</summary>
        internal bool IsFrozen => IsSpawned && frozen.Value;
        /// <summary>Hoe koud (0..1), zoals de server het doorgeeft.</summary>
        internal float Cold => coldPercent.Value / 100f;

        /// <summary>Oma of opa van de begeleidopdracht: vaste kleding die geen andere reiziger in dit level draagt.</summary>
        internal void MakeEscort() => escortSupport = true;
        internal bool IsEscort => escortSupport;
        private const int ElderlyKind = 2, GrandpaLook = 1;
        private int EscortLook => gameObject.scene.name == Stations.ServiceRun.FourthLevelScene ? GrandpaLook : 0;

        /// <summary>Server: hard geraakt door een gegooid voorwerp. Staande reizigers vallen om en krabbelen zelf overeind.</summary>
        internal void ServerKnockOver(Vector3 direction)
        {
            if (!IsServer || !body || body.isKinematic) return;
            direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            toppledUntil = Time.time + .7f;
            body.AddForce(direction * 1.2f + Vector3.up * 1.4f, ForceMode.VelocityChange);
            body.AddTorque(Vector3.Cross(Vector3.up, direction) * 8f, ForceMode.VelocityChange);
        }
        private float toppledUntil;
        /// <summary>Zit op zijn plek in de wagon (Onboard Chaos: alleen zittende reizigers bestellen koffie).</summary>
        internal bool IsSeated => seated;
        internal bool CanGripFromSeat => assignedCoach && (seated || boarding) && !IsFrozen;
        internal bool IsWalkingInCoach => assignedCoach && boarding;

        private void Awake()
        {
            if (name != "RailMechanic" || transform.childCount == 0 || !GetComponent<PassengerTicket>()) return;
            // Older service scenes have a mechanic authored in this passenger slot.
            var model = Resources.Load<GameObject>("ServiceBusinessTraveler");
            if (!model) { Debug.LogError("Vervangend reizigersmodel ontbreekt.", this); return; }
            Transform previous = transform.GetChild(0);
            var replacement = Instantiate(model, transform, false).transform;
            replacement.SetLocalPositionAndRotation(previous.localPosition, previous.localRotation);
            replacement.localScale = previous.localScale;
            replacement.SetSiblingIndex(0);
            previous.gameObject.SetActive(false);
            Destroy(previous.gameObject);
            name = "BusinessTraveler";
        }

        public override void OnNetworkSpawn()
        {
            // A delayed retransmission must not hold back the rider while the carriage advances.
            if (TryGetComponent<Unity.Netcode.Components.NetworkTransform>(out var sync))
            {
                if (IsServer && !sync.SwitchTransformSpaceWhenParented) sync.UseUnreliableDeltas = true;
                if (!IsServer) TrainDrive.AlignInterpolation(sync);
            }
            if (IsServer)
            {
                stopAppearance.Value = initialStopAppearance;
                raincoatType.Value = initialDisguise;
            }
            int appearance = stopAppearance.Value;
            if (appearance > 0 && appearance < StopAppearanceCount && stopModels[appearance - 1] && transform.childCount > 0)
            {
                var original = transform.GetChild(0);
                var replacement = Instantiate(stopModels[appearance - 1], transform, false).transform;
                replacement.SetLocalPositionAndRotation(original.localPosition, original.localRotation);
                replacement.localScale = original.localScale;
                replacement.SetSiblingIndex(0);
                original.gameObject.SetActive(false);
                Destroy(original.gameObject);
            }
            body = GetComponent<Rigidbody>();
            Transform model = transform.childCount > 0 ? transform.GetChild(0) : null;
            // Look (kleding/haar/hoed): de server kiest, iedereen kleedt het model hetzelfde aan.
            var wardrobe = PassengerWardrobe.Load();
            int kind = wardrobe && model ? wardrobe.KindOf(model) : -1;
            TravellerType = stopModels is { Length: > 0 } ? appearance : kind switch
            {
                0 => 0, // business traveller
                1 => 3, // child
                2 => 2, // older traveller
                3 => 1, // tourist
                _ => name switch
                {
                    "BusinessTraveler" => 0,
                    "Tourist" => 1,
                    "Grandma" or "Grandpa" or "ElderlyPassenger" => 2,
                    "ChildPassenger" => 3,
                    "Musician" => 4,
                    _ => -1
                }
            };
            if (IsServer)
            {
                int availableLooks = wardrobe ? wardrobe.LookCount(kind) : 0;
                int chosen = costumeLook;
                if (escortSupport) chosen = EscortLook;
                else if (chosen < 0)
                {
                    chosen = Random.Range(0, availableLooks + 1);
                    if (kind == ElderlyKind && chosen == EscortLook) chosen = availableLooks;
                }
                look.Value = (byte)Mathf.Min(chosen, availableLooks);
            }
            if (wardrobe && model) wardrobe.Dress(model, kind, look.Value);
            Transform left = null, right = null;
            if (model)
                foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
                {
                    if (part.name == "Arm_L") left = part;
                    if (part.name == "Arm_R") right = part;
                }
            if (!model || !left || !right) { Debug.LogError("Passenger model or arm anchors missing.", this); return; }
            face = CharacterFace.OnModel(model);
            PaperPlane = RepairPoint.FindDeep(model, "Prop_Plane");
            torso = GetComponent<CapsuleCollider>();
            normalCapsuleCenter = torso.center;
            normalCapsuleHeight = torso.height;
            waitingForward = transform.forward;
            leftArmVisual = left;
            rightArmVisual = right;
            leftArmRest = new Pose(left.localPosition, left.localRotation);
            rightArmRest = new Pose(right.localPosition, right.localRotation);
            boarding = false;
            seated = false;
            assignedCoach = null;
            boardingStride = 0f;
            lastStrideTime = float.NegativeInfinity;
            if (IsServer) guidedPose.Value = false;
            shoulders = left.parent && left.parent.name == "Body" ? left.parent : null;
            if (shoulders) shouldersRest = new Pose(shoulders.localPosition, shoulders.localRotation);
            shownLeftArm = left.localRotation;
            shownRightArm = right.localRotation;
            leftArm = MakeArm(left, out leftShoulder, out leftCollider);
            rightArm = MakeArm(right, out rightShoulder, out rightCollider);
            if (leftCollider && rightCollider) Physics.IgnoreCollision(leftCollider, rightCollider);
            legs = PlaygroundLegRig.Create(model, body, IsServer, skinDetails: true);
            raincoatType.OnValueChanged += PresentDisguise;
            planeAway.OnValueChanged += PresentPaperPlane;
            PresentDisguise(0, raincoatType.Value);
            PresentPaperPlane(false, planeAway.Value);
            frozen.OnValueChanged += OnFrozenChanged;
            if (frozen.Value) ShowFrozen(true);
            if (IsServer)
            {
                // Passengers stand on their own balance: they can be dragged, pushed over and get back up.
                body.constraints = RigidbodyConstraints.None;
                body.centerOfMass = new Vector3(0f, 0.35f, 0f);
                leftArmPose.Value = left.localRotation;
                rightArmPose.Value = right.localRotation;
                if (legs != null) { leftLegPose.Value = legs.LeftRotation; rightLegPose.Value = legs.RightRotation; }
            }
        }

        private Rigidbody MakeArm(Transform arm, out ConfigurableJoint shoulder, out CapsuleCollider capsule)
        {
            shoulder = null;
            capsule = null;
            if (!IsServer) return null;
            var rigid = arm.gameObject.AddComponent<Rigidbody>();
            rigid.mass = 0.35f;
            rigid.interpolation = RigidbodyInterpolation.Interpolate;
            capsule = arm.gameObject.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, -0.18f, 0f);
            capsule.height = 0.27f;
            capsule.radius = 0.07f;
            Physics.IgnoreCollision(capsule, GetComponent<CapsuleCollider>());
            shoulder = arm.gameObject.AddComponent<ConfigurableJoint>();
            shoulder.connectedBody = body;
            shoulder.autoConfigureConnectedAnchor = false;
            shoulder.connectedAnchor = body.transform.InverseTransformPoint(arm.position);
            shoulder.xMotion = shoulder.yMotion = shoulder.zMotion = ConfigurableJointMotion.Locked;
            shoulder.angularXMotion = shoulder.angularYMotion = shoulder.angularZMotion = ConfigurableJointMotion.Limited;
            shoulder.lowAngularXLimit = new SoftJointLimit { limit = -80f };
            shoulder.highAngularXLimit = new SoftJointLimit { limit = 80f };
            shoulder.angularYLimit = new SoftJointLimit { limit = 45f };
            shoulder.angularZLimit = new SoftJointLimit { limit = 65f };
            return rigid;
        }

        internal void BeginBoarding()
        {
            boarding = true;
            body.isKinematic = true;
            guidedPose.Value = true;
            shownLeftArm = leftArmVisual.localRotation;
            shownRightArm = rightArmVisual.localRotation;
            ReleaseArm(leftArm, leftShoulder, leftCollider, leftArmRest);
            ReleaseArm(rightArm, rightShoulder, rightCollider, rightArmRest);
            leftArmPose.Value = leftArmRest.rotation;
            rightArmPose.Value = rightArmRest.rotation;
            legs?.EndPassengerPhysics();
            PoseLegs(0f, 0f);
        }

        private static void ReleaseArm(Rigidbody arm, ConfigurableJoint shoulder, CapsuleCollider collider, Pose rest)
        {
            if (!arm) return;
            if (collider) { collider.enabled = false; Destroy(collider); }
            if (shoulder) Destroy(shoulder);
            arm.interpolation = RigidbodyInterpolation.None;
            arm.isKinematic = true;
            arm.transform.SetLocalPositionAndRotation(rest.position, rest.rotation);
            Destroy(arm);
        }

        internal void PoseSeated(Rigidbody coach)
        {
            assignedCoach = coach;
            body.isKinematic = true;
            boarding = true;
            seated = true;
            PoseLegs(-72f, -72f);
        }

        internal void StandInCoach()
        {
            seated = false;
            boarding = true;
            body.isKinematic = true;
            PoseLegs(0f, 0f);
        }

        internal void ReleaseFromSeat()
        {
            if (!IsServer || !CanGripFromSeat) return;
            seated = false;
            boarding = false;
            body.isKinematic = false;
            body.linearVelocity = TrainDrive.GuidedBodyVelocity(assignedCoach, body.position);
            PoseLegs(0f, 0f);
        }

        internal bool WalkInCoach(Transform coach, Vector3 target, float speed)
        {
            Vector3 from = coach.InverseTransformPoint(body.position);
            Vector3 delta = target - from;
            Vector3 forward = coach.TransformDirection(new Vector3(delta.x, 0f, delta.z));
            if (forward.sqrMagnitude > .008f)
                body.MoveRotation(Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(forward, coach.up), 540f * Time.fixedDeltaTime));

            Vector3 next = Vector3.MoveTowards(from, target, speed * Time.fixedDeltaTime);
            Vector3 floorMotion = TrainDrive.GuidedBodyVelocity(assignedCoach, body.position) * Time.fixedDeltaTime;
            body.MovePosition(coach.TransformPoint(next) + floorMotion);
            WalkPose((next - from).magnitude);
            return delta.sqrMagnitude < .035f * .035f;
        }

        private void WalkPose(float distance)
        {
            // Coach-local travel excludes the motion of the train. Lengthen the step when running.
            float speed = distance / Time.fixedDeltaTime;
            float run = Mathf.InverseLerp(.9f, 2.7f, speed);
            float stepLength = Mathf.Lerp(.265f, .47f, run);
            boardingStride = Mathf.Repeat(boardingStride + distance * Mathf.PI / stepLength, 2f * Mathf.PI);
            float swing = Mathf.Sin(boardingStride) * Mathf.Lerp(31f, 46f, run) * Mathf.Clamp01(speed / .8f);
            PoseLegs(swing, -swing);
            lastStrideTime = Time.fixedTime;
        }

        private void PoseLegs(float left, float right)
        {
            lastStrideTime = float.NegativeInfinity;
            if (legs == null) return;
            var target = legs.PassengerTargets(left, right);
            leftLegPose.Value = target.left;
            rightLegPose.Value = target.right;
        }

        internal bool WalkToward(Vector3 destination)
        {
            if (IsFrozen) return false;
            if (!body.isKinematic) body.isKinematic = true;
            Vector3 from = body.position;
            Vector3 delta = destination - from;
            Vector3 flat = Vector3.ProjectOnPlane(delta, Vector3.up);
            if (flat.sqrMagnitude > .008f)
                body.MoveRotation(Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(flat), 360f * Time.fixedDeltaTime));
            Vector3 next = Vector3.MoveTowards(from, destination, .9f * Time.fixedDeltaTime);
            body.MovePosition(next);
            WalkPose((next - from).magnitude);
            return delta.sqrMagnitude < .018f * .018f;
        }

        internal void RevealRaincoat()
        {
            if (IsServer) raincoatType.Value = 0;
        }

        internal void SetPaperPlaneAway(bool away)
        {
            if (IsServer) planeAway.Value = away;
        }

        internal void MarkSeat(int index)
        {
            if (IsServer) markedSeat.Value = (byte)(index + 1);
        }

        private void PresentMarkedSeat()
        {
            if (markedSeat.Value == 0)
            {
                if (seatLabel) Destroy(seatLabel.gameObject);
                seatLabel = null;
                return;
            }
            var run = Stations.ServiceRun.Active;
            var coach = run && run.Train ? run.Train.ServiceCoachBody : null;
            if (!coach) return;
            if (!seatLabel) seatLabel = RaincoatLook.Label(coach.transform, "Vrije stoel", Vector3.zero);
            var point = Stations.ServiceTickets.BonusSeatPoint(markedSeat.Value - 1);
            seatLabel.transform.localPosition = new Vector3(point.x, .86f, point.y);
            var camera = Camera.main;
            if (camera) seatLabel.transform.rotation = Quaternion.LookRotation(camera.transform.forward);
        }

        private void PresentPaperPlane(bool before, bool away)
        {
            if (PaperPlane)
            {
                PaperPlane.gameObject.SetActive(!away);
                if (away) planeThrownAt = Time.time;
            }
        }

        private void PresentDisguise(byte before, byte adult)
        {
            if (adult == 0)
            {
                if (raincoat)
                {
                    Destroy(raincoat);
                    raincoatFootLeft = raincoatFootRight = null;
                    foreach (var renderer in hiddenInCoat)
                        if (renderer) renderer.enabled = true;
                    hiddenInCoat.Clear();
                    torso.center = normalCapsuleCenter;
                    torso.height = normalCapsuleHeight;
                    TravellerType = 3;
                }
            }
            else
            {
                TravellerType = adult - 1;
                raincoat = RaincoatLook.Create(transform, true, TravellerType);
                if (!raincoat) return;
                raincoatFootLeft = raincoat.transform.Find("Foot_L");
                raincoatFootRight = raincoat.transform.Find("Foot_R");
                if (raincoatFootLeft) raincoatFootLeftRest = raincoatFootLeft.localPosition;
                if (raincoatFootRight) raincoatFootRightRest = raincoatFootRight.localPosition;
                foreach (var renderer in transform.GetChild(0).GetComponentsInChildren<Renderer>(true))
                    if (renderer.enabled)
                    {
                        renderer.enabled = false;
                        hiddenInCoat.Add(renderer);
                    }
                torso.center = new Vector3(0f, .72f, 0f);
                torso.height = 1.47f;
            }
            if (TryGetComponent<PassengerTicket>(out var ticket)) ticket.PresentDisguise(adult != 0);
        }

        // The hidden legs keep walking under the coat; the coat's feet follow them on an arc around the hip.
        private static void StepCoatFoot(Transform foot, Vector3 rest, float swing)
        {
            const float Hip = .26f;
            var pivot = Quaternion.Euler(Mathf.Clamp(swing, -40f, 40f), 0f, 0f);
            foot.SetLocalPositionAndRotation(rest + pivot * Vector3.down * Hip - Vector3.down * Hip,
                Quaternion.Slerp(Quaternion.identity, pivot, .45f));
        }

        private void OnFrozenChanged(bool before, bool now) => ShowFrozen(now);

        private void ShowFrozen(bool on)
        {
            if (!iceShell && on) iceShell = IceShell.For(transform);
            if (iceShell) iceShell.SetActive(on);
        }

        // Server: buiten in de kou loopt de kou op, in de warmte (WarmZone, of een wagon met dichte deuren) zakt hij.
        private void UpdateCold()
        {
            var winter = WinterLevel.Active;
            if (!winter || !body) return;
            float rate;
            if (frozen.Value && IsHeld()) rate = -HandWarmthPerSecond;
            else if (WarmZone.Contains(body.position)) rate = -1f / winter.ThawSeconds;
            else
            {
                var floor = ShelteredVehicle();
                var train = TrainDrive.FindControlOwner(floor);
                rate = !floor ? 1f / winter.FreezeSeconds
                    : train && train.DoorsClosedOn(floor) ? -1f / winter.ThawSeconds : winter.OpenDoorFactor / winter.FreezeSeconds;
            }
            cold = Mathf.Clamp01(cold + rate * Time.fixedDeltaTime);
            if (!frozen.Value && cold >= 1f)
            {
                frozen.Value = true;
                if (boarding && !seated) body.isKinematic = false;
            }
            else if (frozen.Value && cold <= .55f) frozen.Value = false;
            byte percent = (byte)Mathf.RoundToInt(cold * 100f);
            if (Mathf.Abs(percent - coldPercent.Value) >= 2 || (percent == 0) != (coldPercent.Value == 0)) coldPercent.Value = percent;
        }

        private Rigidbody ShelteredVehicle()
        {
            int count = Physics.RaycastNonAlloc(body.position + Vector3.up * .4f, Vector3.down, groundHits, 1.3f, ~0, QueryTriggerInteraction.Ignore);
            Rigidbody floor = null;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.distance >= nearest || hit.normal.y < .45f || !TrainDrive.IsTrainBody(hit.rigidbody)) continue;
                floor = hit.rigidbody;
                nearest = hit.distance;
            }
            if (!floor) return null;
            count = Physics.RaycastNonAlloc(body.position + Vector3.up * .45f, Vector3.up, groundHits, 3.5f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (groundHits[i].rigidbody == floor) return floor;
            return null;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            UpdateCold();
            // The door can close mid-step. Return to rest unless a seated pose replaced the walk.
            if (!IsFrozen && lastStrideTime >= 0f && Time.fixedTime - lastStrideTime > 1.5f * Time.fixedDeltaTime)
                PoseLegs(0f, 0f);
            if (boarding || !body) return;
            RaycastHit floor = default;
            int count = Physics.SphereCastNonAlloc(body.position + Vector3.up * 0.3f, 0.16f, Vector3.down,
                groundHits, 0.34f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.normal.y > .55f && !hit.collider.transform.IsChildOf(transform) &&
                    (!floor.collider || hit.distance < floor.distance)) floor = hit;
            }
            bool grounded = floor.collider;
            if (escortSupport || assignedCoach) FollowWagonFloor(floor.rigidbody);
            bool upright = Vector3.Dot(body.rotation * Vector3.up, Vector3.up) > 0.55f;
            bool standing = grounded && upright && !frozen.Value && Time.time >= toppledUntil;          // bevroren: stijf, geen evenwicht meer
            if (!body.isKinematic)
            {
                float turn = standing && (body.linearVelocity - ridingVelocity).sqrMagnitude < .09f ? GazeTurn() : 0f;
                body.AddTorque(Vector3.up * (turn - body.angularVelocity.y * 4f), ForceMode.Acceleration);
            }
            if (standing && !body.isKinematic)
            {
                Vector3 tilt = Vector3.Cross(body.rotation * Vector3.up, Vector3.up);
                body.AddTorque(tilt * 28f - new Vector3(body.angularVelocity.x, 0f, body.angularVelocity.z) * 7f, ForceMode.Acceleration);
                legs?.Step(body.linearVelocity - ridingVelocity, Vector2.zero, true, 0f, false, out _);
            }
            else legs?.ReleaseSupport();
            // Knocked over and left alone: after a moment the passenger rolls back onto their feet.
            if (upright || body.isKinematic || frozen.Value) fallenSince = -1f;
            else if (fallenSince < 0f)
            {
                if (body.linearVelocity.sqrMagnitude < 0.6f * 0.6f) fallenSince = Time.time;   // wait until they lie still
            }
            else if (Time.time - fallenSince >= GetUpDelay)
            {
                Vector3 tilt = Vector3.Cross(body.rotation * Vector3.up, Vector3.up);
                if (tilt.sqrMagnitude < 0.0004f) tilt = body.rotation * Vector3.right * 0.2f;   // flat on the head: pick a side
                body.AddTorque(tilt * 55f - new Vector3(body.angularVelocity.x, 0f, body.angularVelocity.z) * 5f, ForceMode.Acceleration);
            }
            if (Time.time < nextPose) return;
            nextPose = Time.time + 0.05f;
            if (leftArm) PlaygroundControls.SharePose(leftArmPose, leftArm.transform.localRotation);
            if (rightArm) PlaygroundControls.SharePose(rightArmPose, rightArm.transform.localRotation);
            if (legs != null)
            {
                PlaygroundControls.SharePose(leftLegPose, legs.LeftRotation);
                PlaygroundControls.SharePose(rightLegPose, legs.RightRotation);
            }
        }

        private void FollowWagonFloor(Rigidbody floor)
        {
            Rigidbody wagon = TrainDrive.FindGuidedSupport(floor);
            if (!wagon || body.isKinematic || frozen.Value || IsHeld())
            {
                ridingFloor = null;
                ridingVelocity = Vector3.zero;
                return;
            }

            // Kinematic rail motion supplies little reliable friction on its own. Carry the change in
            // deck velocity and damp sliding while there is floor contact, keeping external pushes physical.
            bool sameFloor = ridingFloor == wagon;
            if (!sameFloor) ridingAnchor = wagon.transform.InverseTransformPoint(body.position);
            Vector3 velocity = Vector3.ProjectOnPlane(TrainDrive.GuidedBodyVelocity(wagon, body.position), Vector3.up);
            Vector3 carry = sameFloor ? Vector3.ClampMagnitude(velocity - ridingVelocity, 12f * Time.fixedDeltaTime) : Vector3.zero;
            Vector3 slip = velocity - Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up) - carry;
            Vector3 drift = Vector3.ProjectOnPlane(wagon.transform.TransformPoint(ridingAnchor) - body.position, Vector3.up);
            body.AddForce(carry + Vector3.ClampMagnitude(slip * 8f + drift * 16f, 8f) * Time.fixedDeltaTime, ForceMode.VelocityChange);
            ridingFloor = wagon;
            ridingVelocity = velocity;
        }

        internal bool IsHeld()
        {
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                if (player && (player.TryGetControlHand(body, out _, out _, out _) ||
                    player.TryGetControlHand(leftArm, out _, out _, out _) ||
                    player.TryGetControlHand(rightArm, out _, out _, out _))) return true;
            return false;
        }

        private float GazeTurn()
        {
            if (!face || !face.TryGetGazeOffset(out var offset) || offset.sqrMagnitude > 9f || IsHeld()) return 0f;
            float bearing = Vector3.SignedAngle(waitingForward, Vector3.ProjectOnPlane(offset, Vector3.up), Vector3.up);
            if (Mathf.Abs(bearing) > 110f) return 0f;
            Vector3 wanted = Quaternion.AngleAxis(Mathf.Clamp(bearing, -24f, 24f), Vector3.up) * waitingForward;
            float error = Vector3.SignedAngle(Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up), wanted, Vector3.up);
            return Mathf.Clamp(error * Mathf.Deg2Rad * 8f, -3f, 3f);
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (markedSeat.Value != 0 || seatLabel) PresentMarkedSeat();
            if (!leftArmVisual || !rightArmVisual) return;
            // Once the server releases the joints, render poses between physics ticks on both peers.
            if (!leftArm)
            {
                float blend = PlaygroundLegRig.PoseBlend;
                shownLeftArm = Quaternion.Slerp(shownLeftArm, leftArmPose.Value, blend);
                shownRightArm = Quaternion.Slerp(shownRightArm, rightArmPose.Value, blend);
                legs?.ShowRemote(leftLegPose.Value, rightLegPose.Value);
                float swing = guidedPose.Value && legs != null ? (legs.LeftSwing - legs.RightSwing) * .5f : 0f;
                leftArmVisual.localRotation = Quaternion.AngleAxis(-.76f * swing, Vector3.right) * shownLeftArm;
                rightArmVisual.localRotation = Quaternion.AngleAxis(.76f * swing, Vector3.right) * shownRightArm;
                // The visual torso follows the displayed feet. No extra per-frame network poses or collider motion.
                if (guidedPose.Value && shoulders)
                {
                    float step = Mathf.Clamp(swing / 32f, -1f, 1f);
                    shoulders.SetLocalPositionAndRotation(
                        shouldersRest.position - Vector3.up * (.013f * step * step),
                        Quaternion.Euler(0f, 3f * step, -1.7f * step) * shouldersRest.rotation);
                }
            }
            if (raincoatFootLeft && raincoatFootRight && legs != null)
            {
                StepCoatFoot(raincoatFootLeft, raincoatFootLeftRest, legs.LeftSwing);
                StepCoatFoot(raincoatFootRight, raincoatFootRightRest, legs.RightSwing);
            }
            float elapsed = Time.time - planeThrownAt;
            if (elapsed < .48f && !leftArm)
            {
                float swing = Mathf.Sin(Mathf.PI * elapsed / .48f);
                leftArmVisual.localRotation *= Quaternion.Euler(-68f * swing, 0f, 13f * swing);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (shoulders) shoulders.SetLocalPositionAndRotation(shouldersRest.position, shouldersRest.rotation);
            if (seatLabel) Destroy(seatLabel.gameObject);
            seatLabel = null;
            raincoatType.OnValueChanged -= PresentDisguise;
            planeAway.OnValueChanged -= PresentPaperPlane;
            if (raincoat) PresentDisguise(raincoatType.Value, 0);
            frozen.OnValueChanged -= OnFrozenChanged;
            legs?.Dispose();
            legs = null;
            if (leftShoulder) Destroy(leftShoulder);
            if (rightShoulder) Destroy(rightShoulder);
            if (leftCollider) Destroy(leftCollider);
            if (rightCollider) Destroy(rightCollider);
            if (leftArm) Destroy(leftArm);
            if (rightArm) Destroy(rightArm);
        }
    }
}
