using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;
using ConductorChaos.Stations;
using ConductorChaos.Track;

namespace ConductorChaos.Playground
{
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody))]
    public sealed class PlaygroundPlayer : NetworkBehaviour
    {
        private static readonly List<PlaygroundPlayer> spawnedPlayers = new();
        internal static IReadOnlyList<PlaygroundPlayer> SpawnedPlayers => spawnedPlayers;

        [SerializeField] private Transform visual;
        [SerializeField] private Transform leftArm;
        [SerializeField] private Transform rightArm;
        [SerializeField] private float speed = 3.5f;
        [SerializeField] private float sprintSpeed = 4.7f;
        [SerializeField] private float acceleration = 18f;
        [SerializeField] private float reach = 1.8f;
        [SerializeField] private float jumpSpeed = 5f;
        [SerializeField] private float balanceLean = 7f;
        [Tooltip("Upward speed per running step. Higher makes the whole character bounce.")]
        [SerializeField, Min(0f)] private float sprintHop = .6f;
        [Header("Climb Assist")]
        [SerializeField, Min(0f)] private float climbAcceleration = 28f;
        [SerializeField, Min(0f)] private float climbUpSpeed = 2f;
        [SerializeField, Range(1, 2)] private int climbHandsRequired = 1;

        private readonly NetworkVariable<Quaternion> leftPose = new(Quaternion.identity);
        private readonly NetworkVariable<Quaternion> rightPose = new(Quaternion.identity);
        // Replicate only changes to the owning player's grip. The host still owns all joints and contacts.
        private enum GripKind : byte { Free, Pinned, Carry }
        private struct GripMotion : INetworkSerializable, System.IEquatable<GripMotion>
        {
            public GripKind Kind;
            public ulong ObjectId;
            public int TrainPart;
            public bool RightHand;
            public Vector3 Anchor;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Kind);
                serializer.SerializeValue(ref ObjectId);
                serializer.SerializeValue(ref TrainPart);
                serializer.SerializeValue(ref RightHand);
                serializer.SerializeValue(ref Anchor);
            }

            public bool Equals(GripMotion other) => Kind == other.Kind && ObjectId == other.ObjectId &&
                TrainPart == other.TrainPart && RightHand == other.RightHand && Anchor.Equals(other.Anchor);
        }
        private readonly NetworkVariable<GripMotion> gripMotion = new(default, NetworkVariableReadPermission.Owner);
        private readonly NetworkVariable<byte> throwCharge = new(default, NetworkVariableReadPermission.Owner);
        /// <summary>Hoe ver de worp van de eigen speler is opgeladen (0..1).</summary>
        internal float ThrowCharge => throwCharge.Value / 20f;
        private readonly CarryView carryView = new();
        private readonly NetworkVariable<Vector2> armStretch = new(Vector2.one);
        private readonly NetworkVariable<Quaternion> leftLegPose = new(Quaternion.identity);
        private readonly NetworkVariable<Quaternion> rightLegPose = new(Quaternion.identity);
        private Rigidbody body;
        private PlaygroundHost sessionHost;
        private RigidbodyConstraints originalConstraints;
        private Vector3 originalCenterOfMass;
        private CapsuleCollider bodyCapsule;
        private float originalBodyRadius;
        private ArmPhysics left;
        private ArmPhysics right;
        internal bool IsHandCollider(Collider candidate) =>
            (left != null && left.Collider == candidate) || (right != null && right.Collider == candidate);
        internal bool TryGetPunchGrip(TicketPunch punch, out Vector3 palm, out bool pressing)
        {
            bool inLeft = leftHeld && left?.HeldPunch == punch;
            bool inRight = rightHeld && right?.HeldPunch == punch;
            palm = inLeft ? left.HandPosition : inRight ? right.HandPosition : Vector3.zero;
            pressing = inLeft ? rightHeld && right is { HasGrip: false } : inRight && leftHeld && left is { HasGrip: false };
            return inLeft || inRight;
        }
        /// <summary>Server: houdt de speler `tool` in één hand, en knijpt hij met de andere (lege) hand? Zelfde trigger als de
        /// kaartjestang: blusser spuiten, lasbrander aan (Onboard Chaos).</summary>
        internal bool TryGetToolTrigger(Rigidbody tool, out bool pressing)
        {
            bool inLeft = leftHeld && left != null && left.IsHoldingBody(tool);
            bool inRight = rightHeld && right != null && right.IsHoldingBody(tool);
            pressing = inLeft ? rightHeld && right is { HasGrip: false } : inRight && leftHeld && left is { HasGrip: false };
            return inLeft || inRight;
        }

        /// <summary>Server: brandende speler raakt `seconds` lang de controle kwijt en rent in paniek alle kanten op.</summary>
        internal void ServerPanic(float seconds)
        {
            if (!IsServer) return;
            if (Time.time >= panicUntil) panicYaw = requestedYaw + Random.Range(-60f, 60f);
            panicUntil = Mathf.Max(panicUntil, Time.time + seconds);
        }
        internal bool IsPanicking => Time.time < panicUntil;
        private float panicUntil, panicYaw;

        /// <summary>Server, elke physics-stap dat je in een natte vlek staat (ChaosMess): minder grip, je glijdt door.</summary>
        internal void ServerSlippery(float grip)
        {
            slipperyUntil = Time.time + .15f;
            slipperyGrip = Mathf.Clamp01(grip);
        }

        /// <summary>Server: met vaart door de troep = onderuit. Voeten schieten naar voren, je valt achterover en krabbelt
        /// na een seconde weer overeind (de balansmotor staat zolang uit).</summary>
        internal void ServerSlip(Vector3 direction)
        {
            Topple(direction, 1f);
        }

        /// <summary>Server: hard geraakt door een gegooid voorwerp. Je klapt met de worp mee om en krabbelt zelf overeind.</summary>
        internal void ServerKnockOver(Vector3 direction) => Topple(direction, -1f);

        private void Topple(Vector3 direction, float feetFirst)
        {
            if (!IsServer || Time.time < slipUntil || !body) return;
            slipUntil = Time.time + 1.1f;
            direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            body.AddForce(direction * 1.2f + Vector3.up * 1.6f, ForceMode.VelocityChange);
            body.AddTorque(Vector3.Cross(direction, Vector3.up) * (9f * feetFirst), ForceMode.VelocityChange);
            legs?.ReleaseSupport();
        }
        /// <summary>Server: snelheid van de speler, inclusief die van de trein. Wat je loslaat, beweegt eerst zo door.</summary>
        internal Vector3 CarryVelocity => body ? body.linearVelocity : Vector3.zero;
        internal bool IsSlipping => Time.time < slipUntil;
        private float slipperyUntil, slipperyGrip = 1f, slipUntil;

        internal bool TryGetControlHand(Rigidbody candidate, out Transform hand, out Vector3 position, out Collider surface, bool useAim = false)
        {
            var holding = leftHeld && left != null && left.IsHoldingBody(candidate) ? left
                : rightHeld && right != null && right.IsHoldingBody(candidate) ? right : null;
            hand = holding != null ? holding.Transform : null;
            position = holding != null ? (useAim ? holding.AimedHandPosition : holding.HandPosition) : Vector3.zero;
            surface = holding?.GripSurface;
            return holding != null;
        }
        /// <summary>Server: houdt de speler een grijpknop in met die hand binnen `radius` van `target`? Voor kleine vaste
        /// dingen (extraatjes in een smal kluisvak, de vertrekbel), waar de grijpcast eerst iets ernaast raakt.
        /// `minHandY`: de hand moet minstens zo hoog zijn (wereld), bv. opgeheven naar een hoge knop.</summary>
        internal bool IsReachingFor(Collider target, float radius, float minHandY = float.NegativeInfinity)
        {
            bool Near(ArmPhysics arm, bool held) => held && arm != null && arm.HandPosition.y >= minHandY &&
                (target.ClosestPoint(arm.HandPosition) - arm.HandPosition).sqrMagnitude <= radius * radius;
            return target && (Near(left, leftHeld) || Near(right, rightHeld));
        }
        internal bool HasCabControlInput => Time.unscaledTime <= lastLeverInputAt;
        /// <summary>Server: klikt deze speler (grijpknop ingedrukt) op deze knop of hendel terwijl die oplicht?</summary>
        internal bool IsClickingControl(Transform control) => control && aimedControl == control && (leftHeld || rightHeld);
        private Transform aimedControl;
        internal float CabAimPitch => requestedPitch;
        internal Vector3 CabAimForward => Quaternion.Euler(requestedPitch, requestedYaw, 0f) * Vector3.forward;
        private PlaygroundLegRig legs;
        private Vector2 requestedMove;
        private float requestedYaw;
        private float requestedPitch;
        private float requestedHandFocus;
        private bool leftHeld, rightHeld, jumpQueued, sprinting, crouching;
        private bool lastLeft, lastRight;
        private byte leftClicks, rightClicks;
        private ClickGrip leftClickGrip, rightClickGrip;

        // Repeat the click id with every input sample. Even if the press packet is lost,
        // the next sample carries the edge. Zero cancels the latch (menu, focus loss).
        private struct ClickGrip
        {
            private byte seen;
            private bool winding, dropping;
            private float reachUntil, windingSince;

            // Second click on a carried item: a tap drops it, holding the button winds up and releasing throws.
            public float WindUp => winding ? Mathf.InverseLerp(.18f, 1.1f, Time.unscaledTime - windingSince) : 0f;

            public bool Resolve(byte click, bool down, bool carrying, bool otherGrip, out float throwPower)
            {
                throwPower = 0f;
                if (click == 0) { this = default; return down; }
                if (click != seen)
                {
                    seen = click;
                    winding = carrying;
                    dropping = false;
                    windingSince = Time.unscaledTime;
                    reachUntil = Time.unscaledTime + .22f;
                }
                if (winding)
                {
                    if (down && carrying) return true;
                    if (carrying) throwPower = WindUp;
                    winding = false;
                    dropping = true;
                }
                if (dropping) return false;
                if (otherGrip || carrying) reachUntil = 0f;
                return down || carrying || Time.unscaledTime < reachUntil;
            }
        }

        private static byte NextClick(byte value) => (byte)(value % 255 + 1);
        private float nextInput, nextPose, lastJump;
        private float nextSprintHop;
        private float lastServerInput;
        private float lastLeverInputAt;
        private uint inputSequence, lastInputSequence;
        private Quaternion visualRest;
        private Vector3 visualRestPosition, walkLead, walkVelocity, previousPosition, localMove;
        private Transform previousSupport;
        private float lastMoveSample, lastWalking;
        private bool localSprint;
        private Vector2 lastMoveSent;
        private float predictedYawOffset;
        private Vector3 smoothedLean;
        private float yaw, pitch = 18f;
        private Camera playerCamera;
        private float originalCameraFieldOfView;
        private float originalCameraNearClip;
        private Renderer[] cameraBodyRenderers;
        private bool[] cameraBodyRenderingOff;
        private bool cameraHidesBody;
        private float cameraDistance = 4f;
        private float cameraZoomVelocity;
        private float cameraObstructedUntil;
        private float cameraBodyHiddenUntil;
        private float cameraHandFocus;
        private bool padSprint;
        private float desiredCameraDistance = PlaygroundControls.DefaultCameraDistance;
        private float smoothFocusY, smoothFocusVelocity;
        private bool hasSmoothFocus;
        private TrainDrive trainDrive;
        private bool usingCabinCamera;
        private bool usingLookDownCamera;
        private Vector3 wagonPushDirection;
        private Vector3 airborneSupportVelocity;
        private Rigidbody airborneTrainSupport;
        private Vector3 cameraEyeOffset;
        private readonly RaycastHit[] hits = new RaycastHit[32];
        private readonly Collider[] ledgeObstacles = new Collider[64];
        private readonly Collider[] cameraFocusObstacles = new Collider[16];
        private Vector3 ledgeLip, ledgeInward;
        private Vector3 ledgeLocalLip, ledgeLocalInward;
        private Rigidbody ledgeSupport;
        private float nextLedgeProbe;
        private bool hasLedge, mantling;
        private bool clearingLimbs;
        private float stalledTime, nextRecoveryProbe, nextTrackStep, restoreLimbsAt;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static bool showNetStats;
        private float inputGapMax;
        private bool automatedInput;
#endif

        public void Configure(Transform model, Transform armL, Transform armR)
        {
            visual = model;
            leftArm = armL;
            rightArm = armR;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            originalConstraints = body.constraints;
            originalCenterOfMass = body.centerOfMass;
            bodyCapsule = GetComponent<CapsuleCollider>();
            if (bodyCapsule) originalBodyRadius = bodyCapsule.radius;
        }

        public override void OnNetworkSpawn()
        {
            spawnedPlayers.Add(this);
            cameraHandFocus = requestedHandFocus = 0f;
            sessionHost = NetworkManager.GetComponent<PlaygroundHost>();
            cameraDistance = desiredCameraDistance = PlaygroundControls.DefaultCameraDistance;
            cameraZoomVelocity = 0f;
            cameraObstructedUntil = cameraBodyHiddenUntil = 0f;
            cameraEyeOffset = Vector3.zero;
            usingCabinCamera = false;
            usingLookDownCamera = false;
            wagonPushDirection = Vector3.zero;
            airborneSupportVelocity = Vector3.zero;
            airborneTrainSupport = null;
            ledgeSupport = null;
            hasLedge = mantling = false;
            clearingLimbs = false;
            stalledTime = nextRecoveryProbe = nextTrackStep = 0f;
            body.isKinematic = !IsServer;
            TrainDrive.ConfigureMotionPresentation(body, IsServer);
            // Leave clearance for the short arms at the shoulders while keeping
            // a solid torso core for collisions and hand interaction.
            if (bodyCapsule) bodyCapsule.radius = Mathf.Min(originalBodyRadius, 0.20f);
            if (IsServer)
            {
                body.constraints = RigidbodyConstraints.None;
                body.centerOfMass = new Vector3(0, 0.35f, 0);
                body.maxAngularVelocity = 12f;
            }
            left = new ArmPhysics(leftArm, body, IsServer);
            right = new ArmPhysics(rightArm, body, IsServer);
            legs = PlaygroundLegRig.Create(visual, body, IsServer);
            lastServerInput = Time.unscaledTime;
            lastLeverInputAt = -1f;
            inputSequence = lastInputSequence = 0;
            leftClicks = rightClicks = 0;
            leftClickGrip = rightClickGrip = default;
            predictedYawOffset = 0f;
            previousPosition = transform.position;
            previousSupport = null;
            walkLead = walkVelocity = localMove = Vector3.zero;
            lastMoveSent = Vector2.zero;
            if (visual)
            {
                visualRest = visual.localRotation;
                visualRestPosition = visual.localPosition;
            }
            if (left.Collider && right.Collider) Physics.IgnoreCollision(left.Collider, right.Collider);
            if (IsServer)
            {
                leftPose.Value = left.LocalRotation;
                rightPose.Value = right.LocalRotation;
                armStretch.Value = Vector2.one;
                gripMotion.Value = default;
                throwCharge.Value = 0;
            }
            if (IsOwner)
            {
                if (!Application.isBatchMode && !GetComponent<UI.ThrowMeter>()) gameObject.AddComponent<UI.ThrowMeter>();
                playerCamera = Camera.main;
                if (playerCamera)
                {
                    originalCameraNearClip = playerCamera.nearClipPlane;
                    originalCameraFieldOfView = playerCamera.fieldOfView;
                    playerCamera.nearClipPlane = Mathf.Min(originalCameraNearClip, 0.08f);
                    cameraBodyRenderers = visual ? visual.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
                    cameraBodyRenderingOff = new bool[cameraBodyRenderers.Length];
                }
                yaw = transform.eulerAngles.y;
                if (!PlaygroundMenu.BlocksInput)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (!IsServer && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-playground-autotest") >= 0)
                {
                    automatedInput = true;
                    StartCoroutine(RemoteSmokeTest());
                }
#endif
            }
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (automatedInput) return;
#endif
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (keyboard != null && keyboard.f3Key.wasPressedThisFrame) showNetStats = !showNetStats;
#endif
            if (PlaygroundMenu.BlocksInput)
            {
                leftClicks = rightClicks = 0;
                if (lastLeft || lastRight || lastMoveSent != Vector2.zero || Time.unscaledTime >= nextInput)
                {
                    SendInput(Vector2.zero, yaw, pitch, false, false, false, false);
                    nextInput = Time.unscaledTime + InputInterval;
                    lastLeft = lastRight = false;
                }
                return;
            }
            Gamepad pad = Gamepad.current;
            bool hasKeys = keyboard != null && mouse != null;
            if (!hasKeys && pad == null)
            {
                leftClicks = rightClicks = 0;
                SendInput(Vector2.zero, yaw, pitch, false, false, false, false);
                lastLeft = lastRight = false;
                return;
            }
            if (hasKeys && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                leftClicks = rightClicks = 0;
                SendInput(Vector2.zero, yaw, pitch, false, false, false, false);
                lastLeft = lastRight = false;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                return;
            }
            // Keyboard/mouse and controller add up, so either works at any moment (PlaygroundMenu shows the layout).
            bool active = hasKeys && Cursor.lockState == CursorLockMode.Locked && Application.isFocused;
            bool padActive = pad != null && Application.isFocused;
            Vector2 move = Vector2.zero;
            bool l = false, r = false, jump = false, sprint = false, crouch = false;
            if (active)
            {
                Vector2 delta = mouse.delta.ReadValue();
                yaw += delta.x * 0.12f;
                pitch = Mathf.Clamp(pitch - delta.y * 0.12f, -80f, 65f);
                desiredCameraDistance = PlaygroundControls.ZoomDistance(desiredCameraDistance, mouse.scroll.ReadValue().y);
                move = new Vector2((keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                    (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
                if (mouse.leftButton.wasPressedThisFrame) leftClicks = NextClick(leftClicks);
                if (mouse.rightButton.wasPressedThisFrame) rightClicks = NextClick(rightClicks);
                l = mouse.leftButton.isPressed;
                r = mouse.rightButton.isPressed;
                jump = keyboard.spaceKey.wasPressedThisFrame;
                sprint = keyboard.leftShiftKey.isPressed;
                crouch = keyboard.leftCtrlKey.isPressed || keyboard.cKey.isPressed;
            }
            else if (!padActive) leftClicks = rightClicks = 0;
            if (padActive)
            {
                // Squared stick response: small deflections aim finely at levers and buttons, full tilt turns quickly.
                Vector2 look = pad.rightStick.ReadValue();
                look *= look.magnitude * Time.unscaledDeltaTime;
                yaw += look.x * 170f;
                pitch = Mathf.Clamp(pitch - look.y * 110f, -80f, 65f);
                desiredCameraDistance = Mathf.Clamp(desiredCameraDistance - pad.dpad.ReadValue().y * 4f * Time.unscaledDeltaTime, 0f, 6f);
                Vector2 stick = pad.leftStick.ReadValue();
                move += stick;
                // L3 latches sprint until the stick is released, as holding a stick click while steering is awkward.
                if (pad.leftStickButton.wasPressedThisFrame) padSprint = true;
                else if (stick.sqrMagnitude < 0.04f) padSprint = false;
                if (pad.leftTrigger.wasPressedThisFrame) leftClicks = NextClick(leftClicks);
                if (pad.rightTrigger.wasPressedThisFrame) rightClicks = NextClick(rightClicks);
                l |= pad.leftTrigger.isPressed;
                r |= pad.rightTrigger.isPressed;
                jump |= pad.buttonSouth.wasPressedThisFrame;
                sprint |= padSprint;
                crouch |= pad.buttonEast.isPressed;
            }
            if (jump) JumpServerRpc();
            move = Vector2.ClampMagnitude(move, 1f);
            bool movementEdge = (move == Vector2.zero) != (lastMoveSent == Vector2.zero) || Vector2.Dot(move, lastMoveSent) < 0f;
            if (Time.unscaledTime >= nextInput || movementEdge || l != lastLeft || r != lastRight)
            {
                SendInput(move, yaw, pitch, l, r, sprint, crouch, cameraHandFocus);
                nextInput = Time.unscaledTime + InputInterval;
                lastLeft = l;
                lastRight = r;
            }
        }

        // Input is a full state sent every network tick, so a lost packet is replaced by the next one; reliable
        // delivery would hold newer input back behind a resent packet.
        private float InputInterval => NetworkManager ? 1f / Mathf.Max(1u, NetworkManager.NetworkConfig.TickRate) : 0.02f;

        private void SendInput(Vector2 move, float direction, float lookPitch, bool l, bool r, bool sprint, bool crouch, float handFocus = 0f)
        {
            lastMoveSent = move;
            if (!IsServer && IsOwner)
            {
                localMove = Quaternion.Euler(0f, direction, 0f) * new Vector3(move.x, 0f, move.y);
                localSprint = sprint && !crouch;
                lastMoveSample = Time.unscaledTime;
            }
            SendInputRpc(++inputSequence, move, direction, lookPitch, l, r, sprint, crouch, handFocus, leftClicks, rightClicks);
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
        private void SendInputRpc(uint sequence, Vector2 move, float direction, float lookPitch, bool l, bool r, bool sprint, bool crouch, float handFocus, byte leftId, byte rightId)
        {
            if ((int)(sequence - lastInputSequence) <= 0) return; // unreliable packets may arrive out of order
            lastInputSequence = sequence;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            inputGapMax = Mathf.Max(inputGapMax * 0.999f, Time.unscaledTime - lastServerInput);
#endif
            if (sessionHost && sessionHost.Phase != PlaygroundHost.SessionPhase.Playing)
            {
                leftId = rightId = 0;
                l = r = false;
            }
            l = leftClickGrip.Resolve(leftId, l, left?.ClickCarry == true, left?.HasGrip == true, out float leftThrow);
            r = rightClickGrip.Resolve(rightId, r, right?.ClickCarry == true, right?.HasGrip == true, out float rightThrow);
            if (!l) { leftHeld = false; LetGo(left, right, leftThrow); }
            if (!r) { rightHeld = false; LetGo(right, left, rightThrow); }
            if (sessionHost && sessionHost.Phase != PlaygroundHost.SessionPhase.Playing) return;
            if (!float.IsFinite(move.x) || !float.IsFinite(move.y) || !float.IsFinite(direction) || !float.IsFinite(lookPitch) ||
                !float.IsFinite(handFocus)) return;
            if ((l || r) && (move.sqrMagnitude > 0.01f || Mathf.Abs(Mathf.DeltaAngle(requestedYaw, direction)) > 0.02f || Mathf.Abs(requestedPitch - lookPitch) > 0.02f))
                lastLeverInputAt = Time.unscaledTime + 0.25f; // covers one late 20 Hz input packet from a remote client
            requestedMove = Vector2.ClampMagnitude(move, 1f);
            requestedYaw = Mathf.Repeat(direction, 360f);
            requestedPitch = Mathf.Clamp(lookPitch, -80f, 65f);
            requestedHandFocus = Mathf.Clamp01(handFocus);
            lastServerInput = Time.unscaledTime;
            leftHeld = l;
            rightHeld = r;
            crouching = crouch;
            sprinting = sprint && !crouch;
        }

        // Server: drop the item, or throw it along the view when the click was held.
        private void LetGo(ArmPhysics arm, ArmPhysics other, float power)
        {
            if (arm == null) return;
            var item = power > 0f && arm.CanThrow ? arm.CarriedBody : null;
            arm.Release();
            if (!item) return;
            if (other.CarriedBody == item) other.Release();
            float speed = Mathf.Lerp(3.5f, Mathf.Clamp(13f / Mathf.Sqrt(Mathf.Max(.1f, item.mass)), 5f, 16f), power);
            // The third-person camera looks down on the crew; lift the throw so it does not end at your own feet.
            Vector3 aim = (CabAimForward + Vector3.up * Mathf.Lerp(.38f, .08f, requestedHandFocus)).normalized;
            if (Mathf.Abs(requestedPitch) < 35f && ThrownItem.TryAimAtPerson(this, item.position, CabAimForward, speed, hits, out var direct)) aim = direct;
            ThrownItem.Launch(item, body, CarryVelocity + aim * speed, aim);
            ContactSoundRpc(false);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused || !IsSpawned || !IsOwner) return;
            leftClicks = rightClicks = 0;
            lastLeft = lastRight = false;
            SendInput(Vector2.zero, yaw, pitch, false, false, false, false);
        }

        [ServerRpc]
        private void JumpServerRpc()
        {
            if (!sessionHost || sessionHost.Phase == PlaygroundHost.SessionPhase.Playing) jumpQueued = true;
        }

        internal void RequestUnstuck()
        {
            if (IsSpawned && IsOwner) UnstuckServerRpc();
        }

        [ServerRpc]
        private void UnstuckServerRpc()
        {
            if (sessionHost && sessionHost.Phase != PlaygroundHost.SessionPhase.Playing) return;
            if (!trainDrive) trainDrive = FindAnyObjectByType<TrainDrive>();
            if (!trainDrive || !bodyCapsule || !trainDrive.TryFindRecoveryPoint(CanRecoverAt, out Vector3 floor, out Vector3 velocity)) return;
            float radius = bodyCapsule.radius;
            Vector3 lower = floor + Vector3.up * (radius + 0.08f);
            left.Release(); right.Release(); legs?.ReleaseSupport();
            Quaternion rotation = Quaternion.Euler(0f, requestedYaw, 0f);
            Vector3 destination = lower - rotation * (bodyCapsule.center - Vector3.up * (bodyCapsule.height * 0.5f - radius));
            Quaternion turn = rotation * Quaternion.Inverse(body.rotation);
            Rigidbody[] parts = GetComponentsInChildren<Rigidbody>();
            Vector3[] positions = new Vector3[parts.Length];
            Quaternion[] rotations = new Quaternion[parts.Length];
            for (int i = 0; i < parts.Length; i++) { positions[i] = destination + turn * (parts[i].position - body.position); rotations[i] = turn * parts[i].rotation; }
            GetComponent<NetworkTransform>().Teleport(destination, rotation, transform.localScale);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].position = positions[i];
                parts[i].rotation = rotations[i];
                if (!parts[i].isKinematic) { parts[i].linearVelocity = velocity; parts[i].angularVelocity = Vector3.zero; }
            }
        }

        private bool CanRecoverAt(Vector3 floor)
        {
            float radius = bodyCapsule.radius;
            Vector3 lower = floor + Vector3.up * (radius + .08f);
            Vector3 upper = lower + Vector3.up * Mathf.Max(0f, bodyCapsule.height - 2f * radius);
            int count = Physics.OverlapCapsuleNonAlloc(lower, upper, radius, ledgeObstacles, ~0, QueryTriggerInteraction.Ignore);
            if (count == ledgeObstacles.Length) return false;
            for (int i = 0; i < count; i++)
                if (!ledgeObstacles[i].transform.IsChildOf(transform)) return false;
            return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private System.Collections.IEnumerator RemoteSmokeTest()
        {
            yield return new WaitForSeconds(1.5f);
            Vector3 start = transform.position;
            Transform testLeg = null;
            foreach (Transform candidate in visual.GetComponentsInChildren<Transform>())
                if (candidate.name == "Leg_L") { testLeg = candidate; break; }
            Quaternion initialLeg = testLeg ? testLeg.localRotation : Quaternion.identity;
            float legAngle = 0f;
            for (int i = 0; i < 25; i++)
            {
                SendInput(Vector2.up, 0f, 0f, false, false, false, false);
                yield return new WaitForSeconds(0.05f);
                if (testLeg) legAngle = Mathf.Max(legAngle, Quaternion.Angle(initialLeg, testLeg.localRotation));
            }
            SendInput(Vector2.zero, 0f, 0f, false, false, false, false);
            yield return new WaitForSeconds(0.3f);
            float moved = Vector3.Distance(start, transform.position);
            float baseY = transform.position.y;
            float peakY = baseY;
            JumpServerRpc();
            for (int i = 0; i < 30; i++)
            {
                yield return new WaitForSeconds(0.03f);
                peakY = Mathf.Max(peakY, transform.position.y);
            }
            Debug.Log($"PLAYGROUND_REMOTE_SMOKE moved={moved:F2} jump={peakY - baseY:F2} legAngle={legAngle:F1}");
        }
#endif

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            // Remote input arrives with network jitter (a resent packet holds later ones back); a short gap must not
            // stop a remote player or open their hands. Focus loss and menus already send an explicit stop.
            if (Time.unscaledTime - lastServerInput > 1f)
            {
                requestedMove = Vector2.zero;
                requestedHandFocus = 0f;
                leftHeld = rightHeld = false;
                sprinting = crouching = false;
                left.Release();
                right.Release();
            }
            if (Time.time < panicUntil)
            {
                // Brand (Onboard Chaos): rennen en zigzaggen, eigen input telt even niet; de volgende input herstelt alles.
                panicYaw += Mathf.Sin(Time.time * 2.7f) * 220f * Time.fixedDeltaTime;
                requestedYaw = panicYaw;
                requestedMove = Vector2.up;
                sprinting = true;
            }
            Quaternion facing = Quaternion.Euler(0f, requestedYaw, 0f);
            float uprightControl = Mathf.InverseLerp(0.15f, 0.75f, Vector3.Dot(body.rotation * Vector3.up, Vector3.up));
            Vector3 current = body.linearVelocity;
            RaycastHit groundHit = default;
            bool leavingFloor = Time.time - lastJump < 0.18f && current.y > airborneSupportVelocity.y + 0.5f;
            bool grounded = !leavingFloor && IsGrounded(out groundHit);
            Quaternion aim = Quaternion.Euler(requestedPitch, requestedYaw, 0f);
            bool pulling = requestedMove.y > 0.1f;
            bool firmLedgeGrip = hasLedge && pulling;
            Vector3 moveDirection = facing * new Vector3(requestedMove.x, 0f, requestedMove.y);
            bool stretchArms = (leftHeld || rightHeld) && !left.HoldingAimedTool && !right.HoldingAimedTool;
            if (!trainDrive) trainDrive = FindAnyObjectByType<TrainDrive>();
            Rigidbody trainSupport = grounded ? TrainDrive.FindGuidedSupport(groundHit.rigidbody) :
                legs != null ? TrainDrive.FindGuidedSupport(legs.SupportBody) : null;
            Vector3 trainVelocity = trainSupport ? TrainDrive.GuidedBodyVelocity(trainSupport, body.position) : Vector3.zero;
            bool cabinView = trainDrive && trainDrive.TryGetCabin(transform.position, -0.06f, out _);
            // The gait only biases relaxed hands. Reaching and tool aim still use the camera.
            float swing = grounded && !cabinView && !left.HasGrip && !right.HasGrip && !leftHeld && !rightHeld && legs != null
                ? legs.WalkSwing * uprightControl * 32f : 0f;
            left.WalkSwing = -swing;
            right.WalkSwing = swing;
            left.WindUp = left.CanThrow ? leftClickGrip.WindUp : 0f;
            right.WindUp = right.CanThrow ? rightClickGrip.WindUp : 0f;
            byte charge = (byte)Mathf.RoundToInt(Mathf.Max(left.WindUp, right.WindUp) * 20f);
            if (throwCharge.Value != charge) throwCharge.Value = charge;
            bool hadLeft = left.HasGrip, hadRight = right.HasGrip;
            // Een klik pakt of drukt de bediening die bij deze speler oplicht (ControlHighlight).
            aimedControl = (leftHeld && !left.ClickCarry) || (rightHeld && !right.ClickCarry) ? ControlHighlight.Aimed(this, hits) : null;
            left.Step(leftHeld, stretchArms, aim, hits, transform, reach, pulling, firmLedgeGrip, moveDirection, cabinView, requestedHandFocus, right, aimedControl);
            right.Step(rightHeld, stretchArms, aim, hits, transform, reach, pulling, firmLedgeGrip, moveDirection, cabinView, requestedHandFocus, left, aimedControl);
            if (!IsOwner) gripMotion.Value = GetGripMotion();
            if ((!hadLeft && left.HasGrip) || (!hadRight && right.HasGrip)) PlayContact(false);
            bool climbing = ApplyClimbAssist(pulling && !jumpQueued && (leftHeld || rightHeld));
            float handPush = 0f;
            if (!climbing && !jumpQueued && Time.time - lastJump > 0.18f)
            {
                float press = Mathf.InverseLerp(28f, 60f, requestedPitch);
                handPush = Mathf.Max(left.PushUp(press, current.y), right.PushUp(press, current.y));
            }
            bool bracing = handPush > 0f;
            if (!grounded && !climbing && !bracing && !pulling && !jumpQueued && left.HasGrip != right.HasGrip)
                (left.HasGrip ? left : right).SlideDown();
            int hangingHands = GripCenter(out Vector3 gripCenter, out Rigidbody gripSupport);
            bool hanging = !climbing && hangingHands > 0;
            wagonPushDirection = grounded && !hanging && !climbing && !jumpQueued ? moveDirection * uprightControl : Vector3.zero;
            Vector3 recoveryGroundVelocity = trainSupport ? trainVelocity : grounded && groundHit.rigidbody && groundHit.rigidbody.isKinematic
                ? groundHit.rigidbody.GetPointVelocity(groundHit.point) : Vector3.zero;
            RecoverFromPinch(moveDirection, recoveryGroundVelocity);
            if ((grounded || stalledTime >= 0.25f) && !jumpQueued && !left.HasGrip && !right.HasGrip)
                StepOverTrack(moveDirection);
            float walkSpeed = MoveSpeed(sprinting);
            bool stepped = false;
            if (climbing) legs?.BraceForClimb(mantling);
            if (bracing) legs?.ReleaseSupport();
            bool footOnGround = !leavingFloor && legs != null && (grounded || legs.HasFootContact());
            bool supported = !climbing && !bracing && legs != null && legs.Step(current - trainVelocity, requestedMove,
                footOnGround && current.y - legs.SupportVelocity.y < 0.5f, walkSpeed, sprinting && !hanging, out stepped);
            // The torso may be between floor contacts while either foot is still
            // planted. Kinematic wagons report zero GetPointVelocity, so use
            // TrainDrive's guided motion for that foot as well.
            if (!trainSupport && supported) trainSupport = TrainDrive.FindGuidedSupport(legs.SupportBody);
            if (trainSupport) trainVelocity = TrainDrive.GuidedBodyVelocity(trainSupport, body.position);
            Vector3 groundVelocity = trainSupport ? trainVelocity : supported ? legs.SupportVelocity : recoveryGroundVelocity;
            Vector3 appliedCarry = Vector3.zero;
            if (grounded || supported)
            {
                if (trainSupport && airborneTrainSupport == trainSupport)
                {
                    appliedCarry = TrainVelocityChange(groundVelocity);
                    body.AddForce(appliedCarry, ForceMode.VelocityChange);
                    current += appliedCarry;
                }
                airborneSupportVelocity = groundVelocity;
                airborneTrainSupport = trainSupport;
            }
            else
            {
                Vector3 correction = FollowTrainInAir();
                if (correction.sqrMagnitude > 0f)
                {
                    body.AddForce(correction, ForceMode.VelocityChange);
                    current += correction;
                }
                groundVelocity = airborneSupportVelocity;
            }
            Vector3 target = groundVelocity + moveDirection * walkSpeed * uprightControl;
            bool jumping = jumpQueued && Time.time - lastJump > 0.25f &&
                (grounded || supported || ((left.HasGrip || right.HasGrip) && legs != null && legs.HasFootContact()));
            // Keep some steering when the torso touches uneven ground but neither foot probe finds support.
            float movementAcceleration = grounded || supported ? acceleration * (supported ? (sprinting ? 1.35f : 1f) : 0.45f)
                : acceleration * (sprinting ? 0.45f : 0.2f);
            // Winter (#243): op ijs (IceSurface) minder grip, dus trager remmen en draaien; in de trein nooit.
            if (grounded && !trainSupport) movementAcceleration *= ConductorChaos.Nature.IceSurface.GripOn(groundHit.collider);
            if (Time.time < slipperyUntil) movementAcceleration *= slipperyGrip;      // natte vlek (ChaosMess)
            Vector3 change = Vector3.ClampMagnitude(new Vector3(target.x - current.x, 0f, target.z - current.z), movementAcceleration * Time.fixedDeltaTime);
            if (climbing || hanging || Time.time < slipUntil) change = Vector3.zero;
            else if (!jumping || !trainSupport) body.AddForce(change, ForceMode.VelocityChange);
            if (hanging) MoveWhileGripping(gripCenter, moveDirection, hangingHands, pulling && !jumpQueued && !bracing, gripSupport);
            if (bracing) body.AddForce(Vector3.up * handPush, ForceMode.Acceleration);

            // A small push on alternating planted steps makes running a hop, not a repeated full jump.
            Vector3 relativeVelocity = current - groundVelocity;
            if (sprinting && supported && grounded && !jumpQueued && !climbing && !hanging && uprightControl > 0.8f &&
                requestedMove.sqrMagnitude > 0.01f && new Vector2(relativeVelocity.x, relativeVelocity.z).sqrMagnitude > 0.0225f &&
                (stepped || Time.time >= nextSprintHop + 0.12f) &&
                Time.time >= nextSprintHop && Time.time - lastJump > 0.3f)
            {
                legs.BeginSprintHop();
                body.AddForce(Vector3.up * Mathf.Clamp(sprintHop - relativeVelocity.y, 0f, sprintHop + .4f), ForceMode.VelocityChange);
                nextSprintHop = Time.time + 0.32f;
            }

            // A damped upright motor yields to impacts instead of freezing body rotation.
            Vector3 localChange = Quaternion.Inverse(facing) * (change / Mathf.Max(Time.fixedDeltaTime, 0.001f));
            Vector3 desiredLean = new Vector3(-localChange.z, 0f, localChange.x);
            desiredLean = Vector3.ClampMagnitude(desiredLean, acceleration) / acceleration * balanceLean;
            smoothedLean = Vector3.Lerp(smoothedLean, desiredLean, 5f * Time.fixedDeltaTime);
            Quaternion targetBalance = climbing
                ? Quaternion.LookRotation(ledgeInward) * Quaternion.Euler(mantling ? 78f : 12f, 0f, 0f)
                : facing * Quaternion.Euler(smoothedLean.x + (crouching ? 50f : 0f), 0f, smoothedLean.z);
            if (hanging)
            {
                float lean = hangingHands == 1 ? 30f : 16f;
                targetBalance = facing * Quaternion.Euler(requestedMove.y * lean, 0f, -requestedMove.x * lean * 0.6f);
            }
            Quaternion error = targetBalance * Quaternion.Inverse(body.rotation);
            error.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            if (float.IsFinite(axis.x) && axis.sqrMagnitude > 0.01f && Time.time >= slipUntil)
                body.AddTorque(Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad * (hanging ? 38f : 100f))
                    - body.angularVelocity * (hanging ? 7f : 18f), hanging ? 65f : 140f), ForceMode.Acceleration);

            if (jumpQueued)
            {
                jumpQueued = false;
                if (jumping)
                {
                    legs?.ReleaseSupport();
                    // Preserve velocity relative to the wagon, including a running jump.
                    Vector3 velocity = trainSupport ? current - appliedCarry : body.linearVelocity;
                    airborneTrainSupport = trainSupport;
                    airborneSupportVelocity = groundVelocity;
                    velocity.y = (trainSupport ? trainVelocity.y - appliedCarry.y : 0f) + jumpSpeed * Mathf.Sqrt(1.15f) * (hanging ? 0.8f : 1f);
                    body.linearVelocity = velocity;
                    lastJump = Time.time;
                }
            }
            if (Time.time >= nextPose)
            {
                PlaygroundControls.SharePose(leftPose, left.LocalRotation);
                PlaygroundControls.SharePose(rightPose, right.LocalRotation);
                armStretch.Value = new Vector2(left.Stretch, right.Stretch);
                if (legs != null)
                {
                    PlaygroundControls.SharePose(leftLegPose, legs.LeftRotation);
                    PlaygroundControls.SharePose(rightLegPose, legs.RightRotation);
                }
                nextPose = Time.time + 0.05f;
            }
        }

        private int GripCenter(out Vector3 center, out Rigidbody support)
        {
            bool leftGrip = left.TryClimbAnchor(out Vector3 leftAnchor, out Rigidbody leftBody);
            bool rightGrip = right.TryClimbAnchor(out Vector3 rightAnchor, out Rigidbody rightBody);
            // Never average anchors attached to independent moving frames.
            if (leftGrip && rightGrip && leftBody != rightBody) rightGrip = false;
            support = leftGrip ? leftBody : rightGrip ? rightBody : null;
            center = leftGrip && rightGrip ? (leftAnchor + rightAnchor) * 0.5f
                : leftGrip ? leftAnchor : rightAnchor;
            return (leftGrip ? 1 : 0) + (rightGrip ? 1 : 0);
        }

        private void MoveWhileGripping(Vector3 anchor, Vector3 move, int hands, bool pulling, Rigidbody support)
        {
            if (move.sqrMagnitude < 0.01f) return;
            Vector3 toGrip = anchor - body.worldCenterOfMass;
            Vector3 tether = toGrip.normalized;
            Vector3 velocity = body.linearVelocity - (support
                ? TrainDrive.GuidedBodyVelocity(support, body.worldCenterOfMass) : Vector3.zero);
            // Steer along the swing, leaving a little give for leaning away from the wall.
            Vector3 tangent = Vector3.ProjectOnPlane(move, tether);
            Vector3 push = tangent * (hands == 1 ? 8f : 5f) + move * 2f;
            if (tangent.sqrMagnitude > 0.01f)
                push -= Vector3.Project(velocity, tangent) * 3f;

            // A plain grip can pull the torso to hand height; crossing a lip still needs a validated ledge.
            float rise = toGrip.y + 0.10f;
            if (pulling && rise > 0.02f && velocity.y < climbUpSpeed && Time.time - lastJump > 0.18f)
            {
                float targetUp = Mathf.Min(rise * 5f, climbUpSpeed * 0.75f);
                float lift = Mathf.Max(0f, (targetUp - velocity.y) * 9f - Physics.gravity.y * 0.8f);
                push.y = Mathf.Max(0f, push.y) + Mathf.Min(lift, climbAcceleration * (hands == 1 ? 0.64f : 0.82f));
            }

            body.AddForce(Vector3.ClampMagnitude(push, climbAcceleration), ForceMode.Acceleration);
        }

        private void RecoverFromPinch(Vector3 move, Vector3 groundVelocity)
        {
            if (clearingLimbs && Time.time >= restoreLimbsAt) SetLimbClearance(false);
            Vector3 velocity = body.linearVelocity - groundVelocity;
            if (!bodyCapsule || left.HasGrip || right.HasGrip || move.sqrMagnitude < 0.04f ||
                jumpQueued || Mathf.Abs(velocity.y) > 1f || Vector3.Dot(velocity, move.normalized) >= 0.18f)
            {
                stalledTime = 0f;
                if (left.HasGrip || right.HasGrip) SetLimbClearance(false);
                return;
            }

            stalledTime += Time.fixedDeltaTime;
            if (stalledTime < 0.25f || Time.time < nextRecoveryProbe || clearingLimbs) return;
            nextRecoveryProbe = Time.time + 0.12f;

            Vector3 direction = move.normalized;
            int count = Physics.OverlapSphereNonAlloc(body.position, bodyCapsule.radius + 0.30f,
                ledgeObstacles, ~0, QueryTriggerInteraction.Ignore);
            bool nearTrack = false;
            for (int i = 0; i < count && !nearTrack; i++)
                nearTrack = ledgeObstacles[i].GetComponentInParent<TrackPiece>();

            // Limb contact can yield when backing away from a wall or straddling the track.
            bool backingAway = LedgeRay(body.worldCenterOfMass, -direction, bodyCapsule.radius + 0.18f, out var wall) &&
                Mathf.Abs(wall.normal.y) < 0.60f && Vector3.Dot(direction, wall.normal) > 0.3f;
            if (!nearTrack && !backingAway) return;
            SetLimbClearance(true);
            restoreLimbsAt = Time.time + 0.22f;
            nextRecoveryProbe = Time.time + 0.42f;
        }

        private void StepOverTrack(Vector3 move)
        {
            if (!bodyCapsule || move.sqrMagnitude < 0.04f || Mathf.Abs(body.linearVelocity.y) > 0.35f || Time.time < nextTrackStep) return;
            Vector3 forward = move.normalized;
            Vector3 foot = body.position;
            float reach = bodyCapsule.radius + 0.22f;
            Vector3 stepProbe = foot;
            if (LedgeRay(foot + Vector3.up * 0.08f, forward, reach, out var edge) &&
                edge.collider.GetComponentInParent<TrackPiece>() && edge.normal.y <= 0.55f)
                stepProbe = new Vector3(edge.point.x, foot.y, edge.point.z) + forward * 0.055f;
            else if (stalledTime < 0.25f) return;

            Vector3 aboveEdge = stepProbe + Vector3.up * 0.27f;
            if (!LedgeRay(aboveEdge, Vector3.down, 0.30f, out var top) ||
                !top.collider.GetComponentInParent<TrackPiece>() || top.normal.y < 0.65f) return;
            float rise = top.point.y - foot.y;
            if (rise < 0.045f || rise > 0.24f) return;

            float radius = bodyCapsule.radius - 0.015f;
            Vector3 axis = Vector3.up * Mathf.Max(0f, bodyCapsule.height * 0.5f - bodyCapsule.radius);
            Vector3 center = foot + body.rotation * bodyCapsule.center;
            float lift = rise + 0.045f;
            int count = Physics.CapsuleCastNonAlloc(center - axis, center + axis, radius,
                Vector3.up, hits, lift, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return;
            for (int i = 0; i < count; i++)
                if (!hits[i].collider.transform.IsChildOf(transform)) return;

            center += Vector3.up * lift + forward * 0.14f;
            count = Physics.OverlapCapsuleNonAlloc(center - axis, center + axis, radius,
                ledgeObstacles, ~0, QueryTriggerInteraction.Ignore);
            if (count == ledgeObstacles.Length) return;
            for (int i = 0; i < count; i++)
                if (!ledgeObstacles[i].transform.IsChildOf(transform)) return;

            SetLimbClearance(true);
            restoreLimbsAt = Time.time + 0.20f;
            nextTrackStep = Time.time + 0.24f;
            float liftSpeed = Mathf.Sqrt(2f * Mathf.Abs(Physics.gravity.y) * (lift + 0.025f));
            body.AddForce(Vector3.up * Mathf.Max(0f, liftSpeed - body.linearVelocity.y), ForceMode.VelocityChange);
        }

        private void SetLimbClearance(bool clearing)
        {
            if (clearing == clearingLimbs) return;
            clearingLimbs = clearing;
            if (left.Collider) left.Collider.enabled = !clearing;
            if (right.Collider) right.Collider.enabled = !clearing;
            legs?.SetContactEnabled(!clearing);
            if (clearing) legs?.ReleaseSupport();
        }

        private bool ApplyClimbAssist(bool pulling)
        {
            RefreshLedgeFrame();
            bool leftGrip = left.TryClimbAnchor(out Vector3 leftAnchor, out Rigidbody leftBody);
            bool rightGrip = right.TryClimbAnchor(out Vector3 rightAnchor, out Rigidbody rightBody);
            if (!pulling || !bodyCapsule || (!leftGrip && !rightGrip))
            {
                hasLedge = mantling = false;
                ledgeSupport = null;
                nextLedgeProbe = 0f;
                return false;
            }

            bool leftOnLedge = hasLedge && leftGrip && leftBody == ledgeSupport && NearLedge(leftAnchor);
            bool rightOnLedge = hasLedge && rightGrip && rightBody == ledgeSupport && NearLedge(rightAnchor);
            if (!leftOnLedge && !rightOnLedge) mantling = false;
            if (Time.time >= nextLedgeProbe)
            {
                nextLedgeProbe = Time.time + 0.10f;
                // All three probes (wall, lip and landing) must agree on one
                // support body. A grab on a passing wagon must never mantle
                // onto a different wagon or a nearby stationary cliff.
                hasLedge = (leftGrip && TryFindLedge(leftAnchor, leftBody)) ||
                           (rightGrip && TryFindLedge(rightAnchor, rightBody));
                leftOnLedge = hasLedge && leftGrip && leftBody == ledgeSupport && NearLedge(leftAnchor);
                rightOnLedge = hasLedge && rightGrip && rightBody == ledgeSupport && NearLedge(rightAnchor);
            }

            int hands = (leftOnLedge ? 1 : 0) + (rightOnLedge ? 1 : 0);
            if (hands < climbHandsRequired)
            {
                mantling = false;
                return false;
            }

            Bounds torso = bodyCapsule.bounds;
            float inwardDistance = Vector3.Dot(body.worldCenterOfMass - ledgeLip, ledgeInward);
            mantling |= torso.center.y >= ledgeLip.y - 0.14f;
            float clearance = ledgeLip.y + 0.04f - torso.min.y;
            if (mantling && inwardDistance >= 0.12f && clearance <= 0.10f)
            {
                if (leftOnLedge) left.FinishClimb();
                if (rightOnLedge) right.FinishClimb();
                hasLedge = mantling = false;
                ledgeSupport = null;
                return false;
            }

            float gripStrength = hands == 2 ? 1f : 0.72f;
            float upSpeed = mantling ? Mathf.Clamp(clearance * 7f, 0f, climbUpSpeed) : climbUpSpeed;
            float inwardSpeed = mantling ? Mathf.Lerp(0.20f, 1.05f, Mathf.InverseLerp(0.22f, 0.04f, clearance)) : 0.12f;
            Vector3 supportVelocity = ledgeSupport ? TrainDrive.GuidedBodyVelocity(ledgeSupport, body.worldCenterOfMass) : Vector3.zero;
            Vector3 velocity = body.linearVelocity - supportVelocity;
            float lift = velocity.y < climbUpSpeed ? Mathf.Max(0f, (upSpeed * gripStrength - velocity.y) * 9f - Physics.gravity.y) : 0f;
            Vector3 assist = Vector3.up * lift
                + ledgeInward * ((inwardSpeed - Vector3.Dot(velocity, ledgeInward)) * 9f);
            body.AddForce(Vector3.ClampMagnitude(assist, climbAcceleration * gripStrength), ForceMode.Acceleration);
            return true;
        }

        private void RefreshLedgeFrame()
        {
            if (!ledgeSupport) return;
            if (TrainDrive.FindGuidedSupport(ledgeSupport) != ledgeSupport)
            {
                hasLedge = mantling = false;
                ledgeSupport = null;
                return;
            }
            ledgeLip = ledgeSupport.transform.TransformPoint(ledgeLocalLip);
            ledgeInward = ledgeSupport.transform.TransformDirection(ledgeLocalInward);
        }

        private bool NearLedge(Vector3 anchor) => (anchor - ledgeLip).sqrMagnitude <= 0.48f * 0.48f
            && Mathf.Abs(Vector3.Dot(anchor - ledgeLip, ledgeInward)) <= 0.26f;

        private bool TryFindLedge(Vector3 anchor, Rigidbody support)
        {
            if (support && TrainDrive.FindGuidedSupport(support) != support) return false;
            Vector3 approach = hasLedge && support == ledgeSupport && NearLedge(anchor) ? ledgeInward
                : Vector3.ProjectOnPlane(anchor - body.worldCenterOfMass, Vector3.up).normalized;
            if (approach == Vector3.zero ||
                !LedgeRay(anchor - approach * 0.24f - Vector3.up * 0.10f, approach, 0.45f, out RaycastHit wall) ||
                Mathf.Abs(wall.normal.y) > 0.55f || wall.rigidbody != support)
                return false;

            Vector3 inward = Vector3.ProjectOnPlane(-wall.normal, Vector3.up).normalized;
            float radius = bodyCapsule.radius;
            Vector3 lip = new Vector3(wall.point.x, anchor.y, wall.point.z);
            Vector3 aboveLip = lip + Vector3.up * 0.30f;
            if (!LedgeRay(aboveLip + inward * 0.08f, Vector3.down, 0.48f, out RaycastHit top) ||
                top.normal.y < 0.70f || top.rigidbody != support ||
                !LedgeRay(aboveLip + inward * (radius * 0.85f + 0.03f), Vector3.down, 0.48f, out RaycastHit landing) ||
                landing.normal.y < 0.70f || landing.rigidbody != support ||
                Mathf.Abs(landing.point.y - top.point.y) > 0.12f)
                return false;

            Vector3 lower = landing.point + Vector3.up * (radius / landing.normal.y + 0.04f);
            Vector3 upper = lower + Vector3.up * Mathf.Max(0f, bodyCapsule.height - 2f * radius);
            int count = Physics.OverlapCapsuleNonAlloc(lower, upper, radius, ledgeObstacles, ~0, QueryTriggerInteraction.Ignore);
            if (count == ledgeObstacles.Length) return false;
            for (int i = 0; i < count; i++)
                if (!ledgeObstacles[i].transform.IsChildOf(transform)) return false;

            ledgeLip = new Vector3(lip.x, Mathf.Max(top.point.y, landing.point.y), lip.z);
            ledgeInward = inward;
            ledgeSupport = support;
            if (support)
            {
                ledgeLocalLip = support.transform.InverseTransformPoint(ledgeLip);
                ledgeLocalInward = support.transform.InverseTransformDirection(ledgeInward);
            }
            return true;
        }

        private bool LedgeRay(Vector3 origin, Vector3 direction, float distance, out RaycastHit nearest)
        {
            nearest = default;
            float closest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(origin, direction, hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance >= closest || hit.collider.transform.IsChildOf(transform)) continue;
                closest = hit.distance;
                nearest = hit;
            }
            return nearest.collider != null;
        }

        private Vector3 FollowTrainInAir()
        {
            if (!airborneTrainSupport) return Vector3.zero;
            if (TrainDrive.FindGuidedSupport(airborneTrainSupport) != airborneTrainSupport ||
                !IsGrounded(out _, 2.4f, airborneTrainSupport))
            {
                airborneTrainSupport = null;
                return Vector3.zero;
            }
            // Apply only the change in wagon velocity so the initial carry is counted once.
            Vector3 velocity = TrainDrive.GuidedBodyVelocity(airborneTrainSupport, body.position);
            Vector3 correction = TrainVelocityChange(velocity);
            airborneSupportVelocity += correction;
            return correction;
        }

        private Vector3 TrainVelocityChange(Vector3 velocity) =>
            Vector3.ClampMagnitude(velocity - airborneSupportVelocity, 20f * Time.fixedDeltaTime);

        private bool IsGrounded(out RaycastHit groundHit, float distance = 0.22f, Rigidbody requiredSupport = null)
        {
            groundHit = default;
            Vector3 origin = body.position + body.rotation * Vector3.up * 0.28f;
            int count = Physics.SphereCastNonAlloc(origin, 0.22f, Vector3.down, hits, distance, ~0, QueryTriggerInteraction.Ignore);
            bool bestIsLooseCoal = false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider.transform.IsChildOf(transform) || hit.normal.y <= 0.55f) continue;
                if (requiredSupport && TrainDrive.FindGuidedSupport(hit.rigidbody) != requiredSupport) continue;
                bool looseCoal = TrainDrive.IsCoalBody(hit.rigidbody) && !hit.rigidbody.isKinematic;
                if (groundHit.collider && (looseCoal == bestIsLooseCoal ? hit.distance >= groundHit.distance : looseCoal)) continue;
                groundHit = hit;
                bestIsLooseCoal = looseCoal;
            }
            return groundHit.collider;
        }

        private float nextGrabSound, nextImpactSound;

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsSpawned || !IsServer || collision.contactCount == 0) return;
            // Relative normal speed ignores sliding along a wall or standing on a moving train.
            if (Mathf.Abs(Vector3.Dot(collision.relativeVelocity, collision.GetContact(0).normal)) > 5.2f)
                PlayContact(true);
        }

        private void PlayContact(bool impact)
        {
            if (impact)
            {
                if (Time.time < nextImpactSound) return;
                nextImpactSound = Time.time + .68f;
            }
            else
            {
                if (Time.time < nextGrabSound) return;
                nextGrabSound = Time.time + .16f;
            }
            ContactSoundRpc(impact);
        }

        [Rpc(SendTo.ClientsAndHost, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        private void ContactSoundRpc(bool impact)
        {
            ChaosSounds.Play(impact ? CartoonFoley.Cue.Bump : CartoonFoley.Cue.Pop, impact ? .32f : .22f, transform.position);
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!IsSpawned || !IsServer || wagonPushDirection.sqrMagnitude < 0.01f ||
                !collision.rigidbody || !collision.rigidbody.isKinematic) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                if (Vector3.Dot(wagonPushDirection, -collision.GetContact(i).normal) < 0.2f) continue;
                if (!trainDrive) trainDrive = FindAnyObjectByType<TrainDrive>();
                if (trainDrive) trainDrive.QueueWagonPush(collision.rigidbody, this, wagonPushDirection);
                break;
            }
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (!IsServer)
            {
                legs?.ShowRemote(leftLegPose.Value, rightLegPose.Value);
                Vector3? anchor = null;
                bool rightHand = false;
                if (IsOwner && visual)
                {
                    PredictFacing();
                    PredictWalking();
                    var motion = gripMotion.Value;
                    if (motion.Kind == GripKind.Carry && carryView.Item)
                    {
                        anchor = carryView.Item.transform.TransformPoint(motion.Anchor) + walkLead;
                        rightHand = motion.RightHand;
                    }
                }
                left.ShowRemote(leftPose.Value, armStretch.Value.x, rightHand ? null : anchor);
                right.ShowRemote(rightPose.Value, armStretch.Value.y, rightHand ? anchor : null);
            }
            if (!IsOwner || !playerCamera) return;
            Vector3 focus = transform.position + walkLead + Vector3.up * 0.9f;
            if (PlayerPrefs.GetInt("ChaosUI.CameraBob", 0) == 0)
            {
                if (!hasSmoothFocus || Mathf.Abs(focus.y - smoothFocusY) > 2f) { smoothFocusY = focus.y; smoothFocusVelocity = 0f; }
                smoothFocusY = Mathf.SmoothDamp(smoothFocusY, focus.y, ref smoothFocusVelocity, 0.2f, Mathf.Infinity, Time.unscaledDeltaTime);
                focus.y = smoothFocusY;
                hasSmoothFocus = true;
            }
            else hasSmoothFocus = false;
            Quaternion look = Quaternion.Euler(pitch, yaw, 0f);
            usingLookDownCamera = pitch >= (usingLookDownCamera ? 50f : 58f);
            if (!trainDrive) trainDrive = FindAnyObjectByType<TrainDrive>();
            Transform cabinFrame = null;
            usingCabinCamera = trainDrive && trainDrive.TryGetCabin(transform.position, usingCabinCamera ? 0.04f : -0.06f, out cabinFrame);
            float zoomTarget = usingCabinCamera ? 0f : Mathf.SmoothStep(desiredCameraDistance, 0f, Mathf.InverseLerp(44f, 58f, pitch));
            float eyeBlend = PlaygroundControls.FirstPersonBlend(cameraDistance);
            Vector3 eyeOffset = PlaygroundControls.FirstPersonEyeOffset(yaw) * eyeBlend;
            if (usingCabinCamera)
            {
                Vector3 eye = trainDrive.ClampCabinEye(cabinFrame.InverseTransformPoint(focus + eyeOffset));
                eyeOffset = cabinFrame.TransformPoint(eye) - focus;
            }
            cameraEyeOffset = Vector3.Lerp(cameraEyeOffset, eyeOffset, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            focus += cameraEyeOffset;
            float nearHeight = Mathf.Tan(playerCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * playerCamera.nearClipPlane;
            float radius = Mathf.Max(0.16f, new Vector3(nearHeight * playerCamera.aspect, nearHeight, playerCamera.nearClipPlane).magnitude);
            Bounds modelBounds = new(focus, Vector3.one * 0.45f);
            foreach (Renderer renderer in cameraBodyRenderers)
                if (renderer && renderer.enabled && renderer.gameObject.activeInHierarchy) modelBounds.Encapsulate(renderer.bounds);

            Vector3 direction = -(look * Vector3.forward);
            float available = Mathf.Max(zoomTarget, cameraDistance);
            int focusCount = Physics.OverlapSphereNonAlloc(focus, radius, cameraFocusObstacles, ~0, QueryTriggerInteraction.Ignore);
            int count = Physics.SphereCastNonAlloc(focus, radius, direction, hits, available, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var obstacle = hits[i].collider;
                if (obstacle.transform.IsChildOf(transform)) continue;
                bool containsFocus = false;
                if (obstacle is BoxCollider or SphereCollider or CapsuleCollider or MeshCollider { convex: true })
                    for (int j = 0; j < focusCount; j++)
                        if (cameraFocusObstacles[j] == obstacle && (obstacle.ClosestPoint(focus) - focus).sqrMagnitude < 0.000001f)
                        { containsFocus = true; break; }
                if (!containsFocus) available = Mathf.Min(available, Mathf.Max(0f, hits[i].distance - 0.025f));
            }
            // A sphere cast catches narrow posts and railings too. Retract only when the
            // intended view hides the entire character, or the camera itself would clip.
            if (available < zoomTarget)
            {
                Vector3 desired = focus + direction * zoomTarget;
                if (CameraPositionClear(desired, radius) && CharacterVisibleFrom(desired, look))
                    available = zoomTarget;
            }
            bool recoveringCamera = Time.unscaledTime < cameraObstructedUntil;
            if (available < cameraDistance || (recoveringCamera && available < zoomTarget && available < cameraDistance + 0.05f))
                cameraObstructedUntil = Time.unscaledTime + 0.35f;
            float targetDistance = Mathf.Min(zoomTarget, available);
            if (Time.unscaledTime < cameraObstructedUntil)
                targetDistance = Mathf.Min(targetDistance, cameraDistance);
            cameraDistance = PlaygroundControls.EaseCameraDistance(cameraDistance, targetDistance, ref cameraZoomVelocity);
            if (available < cameraDistance)
            {
                cameraDistance = available;
                cameraZoomVelocity = 0f;
            }
            Vector3 cameraPosition = focus + direction * cameraDistance;
            // Keep the camera on the aim axis while retracting around an obstruction.
            if (!CameraPositionClear(cameraPosition, radius))
            {
                cameraObstructedUntil = Time.unscaledTime + 0.35f;
                cameraZoomVelocity = 0f;
                do
                {
                    cameraDistance = Mathf.Max(0f, cameraDistance - 0.1f);
                    cameraPosition = focus + direction * cameraDistance;
                } while (cameraDistance > 0f && !CameraPositionClear(cameraPosition, radius));
            }
            Vector3 offset = cameraPosition - focus;
            Vector3 viewDirection = offset.sqrMagnitude > 0.0001f ? offset.normalized : direction;
            Vector3 axis = new(Mathf.Abs(viewDirection.x), Mathf.Abs(viewDirection.y), Mathf.Abs(viewDirection.z));
            float modelEdge = Vector3.Dot(modelBounds.center - focus, viewDirection) + Vector3.Dot(modelBounds.extents, axis);
            cameraHandFocus = Mathf.MoveTowards(cameraHandFocus,
                PlaygroundControls.FirstPersonBlend(offset.magnitude), 6f * Time.unscaledDeltaTime);
            if (offset.magnitude < Mathf.Max(PlaygroundControls.FirstPersonDistance,
                modelEdge + radius + (cameraHidesBody ? 0.15f : 0.03f)))
                cameraBodyHiddenUntil = Time.unscaledTime + 0.25f;
            SetCameraBodyHidden(Time.unscaledTime < cameraBodyHiddenUntil);
            UpdateCameraFieldOfView(usingCabinCamera || usingLookDownCamera ||
                (desiredCameraDistance >= 1.5f && offset.sqrMagnitude < 1.5f * 1.5f));
            playerCamera.transform.SetPositionAndRotation(cameraPosition, look);
        }

        private GripMotion GetGripMotion()
        {
            GripMotion pinned = new() { Kind = GripKind.Pinned };
            if (IsPanicking || Time.time < slipUntil) return pinned;
            if (!left.HasGrip && !right.HasGrip) return default;
            var item = left.HasGrip ? left.CarriedBody : right.CarriedBody;
            if (!item || (right.HasGrip && right.CarriedBody != item)) return pinned;
            foreach (var other in spawnedPlayers)
                if (other != this && other && (other.left?.CarriedBody == item || other.right?.CarriedBody == item))
                    return pinned;

            var motion = new GripMotion { Kind = GripKind.Carry, RightHand = !left.HasGrip,
                Anchor = (left.HasGrip ? left : right).CarryAnchor };
            if (trainDrive && trainDrive.TryGetCarryPart(item, out motion.TrainPart))
            {
                motion.ObjectId = trainDrive.NetworkObjectId;
                return motion;
            }

            // A joint can also be attached to a door, a person, a wall or a large shared load.
            if (!item.TryGetComponent<NetworkObject>(out var net) || !net.IsSpawned ||
                (!left.ClickCarry && !right.ClickCarry)) return pinned;
            motion.ObjectId = net.NetworkObjectId;
            return motion;
        }

        private Rigidbody ResolveCarry(GripMotion state)
        {
            if (state.Kind != GripKind.Carry ||
                !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(state.ObjectId, out var net)) return null;
            if (state.TrainPart == 0) return net.GetComponent<Rigidbody>();
            return net.TryGetComponent<TrainDrive>(out var train) ? train.CarryPart(state.TrainPart) : null;
        }

        // Only offset the rendered meshes. Never move a replicated transform, Rigidbody, hitbox or joint.
        // Some props (including coal) have their mesh on the physics root itself.
        private sealed class CarryView
        {
            private readonly List<(MeshRenderer source, MeshRenderer view)> meshes = new();
            private readonly List<Collider> shapes = new();
            public Rigidbody Item { get; private set; }
            private Vector3 displayedOffset;
            public bool Ready => meshes.Count > 0;

            public void Bind(Rigidbody item)
            {
                if (ReferenceEquals(Item, item)) return;
                // When a moving player lets go, return the prop smoothly to its replicated pose.
                if (!item && Item && displayedOffset != Vector3.zero) return;
                Clear();
                if (!item) return;
                Item = item;
                item.GetComponentsInChildren(false, shapes);
                foreach (var source in item.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!source.enabled || source.forceRenderingOff || !source.TryGetComponent<MeshFilter>(out var filter) ||
                        !filter.sharedMesh || source.GetComponentInParent<Rigidbody>() != item) continue;
                    var child = new GameObject("Held mesh") { layer = source.gameObject.layer };
                    child.transform.SetParent(source.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    var view = child.AddComponent<MeshRenderer>();
                    view.sharedMaterials = source.sharedMaterials;
                    view.shadowCastingMode = source.shadowCastingMode;
                    view.receiveShadows = source.receiveShadows;
                    view.renderingLayerMask = source.renderingLayerMask;
                    source.forceRenderingOff = true;
                    meshes.Add((source, view));
                }
            }

            public void Present(Vector3 offset, bool carrying, float dt)
            {
                if (!Item) return;
                if (!carrying)
                {
                    offset = Vector3.MoveTowards(displayedOffset, Vector3.zero, 2f * dt);
                    if (offset == Vector3.zero) { Clear(); return; }
                }
                displayedOffset = offset;
                foreach (var (source, view) in meshes)
                    if (source && view)
                    {
                        view.enabled = source.enabled;
                        view.transform.position = source.transform.position + offset;
                    }
            }

            public void Clear()
            {
                foreach (var (source, view) in meshes)
                {
                    if (source) source.forceRenderingOff = false;
                    if (view) { view.enabled = false; Object.Destroy(view.gameObject); }
                }
                displayedOffset = Vector3.zero;
                meshes.Clear();
                shapes.Clear();
                Item = null;
            }

            public Vector3 Limit(Vector3 offset, Transform player, RaycastHit[] hits)
            {
                foreach (var shape in shapes)
                {
                    if (!shape || !shape.enabled || shape.isTrigger || shape.attachedRigidbody != Item) continue;
                    float distance = offset.magnitude;
                    if (distance < 0.001f) break;
                    Bounds bounds = shape.bounds;
                    int count = Physics.BoxCastNonAlloc(bounds.center, bounds.extents, offset / distance,
                        hits, Quaternion.identity, distance + 0.06f, ~0, QueryTriggerInteraction.Ignore);
                    offset = SlideAlongSurface(offset, hits, count, player, Item, bounds.center);
                }
                return offset;
            }
        }

        // Ease the last few centimetres into a wall without cancelling the step parallel to it.
        private static Vector3 SlideAlongSurface(Vector3 offset, RaycastHit[] hits, int count, Transform player, Rigidbody item, Vector3 center)
        {
            Vector3 direction = offset.normalized;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.transform.IsChildOf(player) || (item && hit.rigidbody == item)) continue;
                // A cast starting in contact reports the opposite of the cast direction, even on retreat.
                // Don't let a teammate's swinging hand pin the carrier. Their torso still blocks the step.
                if (hit.rigidbody && hit.rigidbody.GetComponentInParent<PlaygroundPlayer>() is { } other &&
                    hit.rigidbody != other.body) continue;
                if (hit.distance == 0f && hit.collider is BoxCollider or SphereCollider or CapsuleCollider or MeshCollider { convex: true })
                {
                    Vector3 outward = center - hit.collider.ClosestPoint(center);
                    if (outward.sqrMagnitude > 0.000001f) hit.normal = outward.normalized;
                }
                if (hit.normal.y >= 0.55f) continue;
                float inward = -Vector3.Dot(offset, hit.normal);
                if (inward <= 0f) continue;
                float room = Mathf.Max(0f, hit.distance - 0.02f) * Mathf.Max(0f, -Vector3.Dot(direction, hit.normal));
                const float cushion = 0.05f;
                float blend = Mathf.Max(0f, cushion - Mathf.Abs(inward - room));
                float allowed = Mathf.Max(0f, Mathf.Min(inward, room) - blend * blend / (4f * cushion));
                offset += hit.normal * (inward - allowed);
            }
            offset.y = 0f;
            return offset;
        }

        private float MoveSpeed(bool sprint) => Mathf.Min(sprint ? sprintSpeed : speed, sprint ? 3.8f : 1.5f);

        // Only the owning client's model and camera lead the replicated body. Measure progress
        // in floor space so that the motion of a train never counts as a step by the player.
        private void PredictWalking()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector3 position = transform.position;
            bool grounded = IsGrounded(out var floor);
            Transform support = grounded && floor.rigidbody ? floor.rigidbody.transform : null;
            Vector3 step = support == previousSupport
                ? position - (support ? support.TransformPoint(previousPosition) : previousPosition) : Vector3.zero;
            previousPosition = support ? support.InverseTransformPoint(position) : position;
            previousSupport = support;
            step.y = 0f;
            bool moving = localMove.sqrMagnitude > 0.0001f && Time.unscaledTime - lastMoveSample <= 0.15f;
            GripMotion grip = gripMotion.Value;
            bool carrying = grip.Kind == GripKind.Carry;
            carryView.Bind(ResolveCarry(grip));
            bool blocked = grip.Kind == GripKind.Pinned || (carrying && !carryView.Ready) || (usingCabinCamera && !carrying) ||
                PlaygroundMenu.BlocksInput || (sessionHost && sessionHost.Phase != PlaygroundHost.SessionPhase.Playing) ||
                transform.up.y < 0.75f || !grounded;
            if (step.sqrMagnitude > 0.75f * 0.75f)
            {
                walkLead = walkVelocity = Vector3.zero;
            }
            else if (!blocked && !moving && Time.unscaledTime - lastWalking > 0.55f && TrainDrive.IsTrainBody(floor.rigidbody))
            {
                // Idle train and player snapshots can arrive a frame apart. Filter only their relative
                // jitter, with a small bound so a shove or a change of floor is still visible.
                walkVelocity = Vector3.zero;
                walkLead = Vector3.ClampMagnitude((walkLead - step) * Mathf.Exp(-dt * 14f), 0.08f);
            }
            else if (!blocked && moving)
            {
                // Approximate planted footsteps. The host still resolves acceleration, falls and contact.
                Vector3 target = localMove * (MoveSpeed(localSprint) * (localSprint ? 0.6f : 0.75f));
                // Short taps rarely complete a full stride. Ease in from rest to avoid sliding back on release.
                float rate = localSprint || Vector3.Dot(walkVelocity, target) < 0f ? acceleration : acceleration * 0.45f;
                walkVelocity = Vector3.MoveTowards(walkVelocity, target, rate * dt);
                Vector3 change = walkVelocity * dt - step;
                float limit = carrying ? (usingCabinCamera ? 0.10f : 0.22f) :
                    (lastLeft || lastRight) ? 0.10f : localSprint ? 0.45f : 0.32f;
                if (Vector3.Dot(change, walkLead) > 0f)
                    change *= 1f - Mathf.InverseLerp(limit * 0.65f, limit, walkLead.magnitude);
                walkLead = Vector3.ClampMagnitude(walkLead + change, Mathf.Max(limit, walkLead.magnitude - dt));
                lastWalking = Time.unscaledTime;
            }
            else
            {
                // Let incoming motion catch up before easing away any residual prediction error.
                walkVelocity = Vector3.zero;
                float caughtUp = Mathf.Max(0f, Vector3.Dot(step, walkLead.normalized));
                walkLead = Vector3.MoveTowards(walkLead, Vector3.zero, caughtUp);
                if (blocked || Time.unscaledTime - lastWalking > 0.25f)
                    walkLead *= Mathf.Exp(-dt * (blocked ? 16f : 9f));
            }

            if (walkLead.sqrMagnitude < 0.000001f) walkLead = Vector3.zero;
            else if (bodyCapsule)
            {
                // Sweep the torso from the real position to prevent looking through a thin wall.
                float radius = bodyCapsule.radius;
                Vector3 center = transform.TransformPoint(bodyCapsule.center);
                Vector3 axis = Vector3.up * Mathf.Max(0f, bodyCapsule.height * 0.5f - radius - 0.06f);
                float distance = walkLead.magnitude;
                Vector3 direction = walkLead / distance;
                int count = Physics.CapsuleCastNonAlloc(center - axis, center + axis, radius - 0.01f,
                    direction, hits, distance + 0.06f, ~0, QueryTriggerInteraction.Ignore);
                walkLead = SlideAlongSurface(walkLead, hits, count, transform, carrying ? carryView.Item : null, center);
                if (carrying) walkLead = carryView.Limit(walkLead, transform, hits);
            }
            visual.localPosition = visualRestPosition + transform.InverseTransformVector(walkLead);
            carryView.Present(walkLead, carrying, dt);
        }

        // A remote owner sees its own turn at once: the server body turns to the same yaw a round trip later, so the
        // visual leads by the difference. Not while gripping (hands are pinned server-side) or when knocked over.
        private void PredictFacing()
        {
            float upright = Mathf.InverseLerp(0.6f, 0.9f, Vector3.Dot(transform.up, Vector3.up));
            Vector3 flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            float target = gripMotion.Value.Kind == GripKind.Free && !lastLeft && !lastRight && flat.sqrMagnitude > 0.01f
                ? Mathf.DeltaAngle(Quaternion.LookRotation(flat).eulerAngles.y, yaw) * upright : 0f;
            predictedYawOffset = Mathf.Lerp(predictedYawOffset, target, 1f - Mathf.Exp(-25f * Time.deltaTime));
            visual.localRotation = Quaternion.Inverse(transform.rotation) * Quaternion.AngleAxis(predictedYawOffset, Vector3.up)
                * transform.rotation * visualRest;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void OnGUI()
        {
            if (!showNetStats || !IsSpawned || !IsOwner) return;
            var net = NetworkManager;
            int buffer = 1 + NetworkTransform.InterpolationBufferTickOffset;
            string text = $"Netwerk (F3)  tick {net.NetworkConfig.TickRate} Hz  buffer {buffer} ticks (NGO {net.NetworkTimeSystem.TickLatency})";
            if (!IsServer)
                text += $"\nRTT {net.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId)} ms  draai vooruit {predictedYawOffset:F0}°";
            foreach (var player in spawnedPlayers)
                if (IsServer && player != this) text += $"\nSpeler {player.OwnerClientId}: grootste inputgat {player.inputGapMax * 1000f:F0} ms";
            float height = 22 + 20 * text.Split('\n').Length;
            GUI.Box(new Rect(10, Screen.height - height - 10, 470, height), text); // bottom-left, clear of the level HUD
        }
#endif

        private void UpdateCameraFieldOfView(bool fixedPosition)
        {
            float target = fixedPosition
                ? PlaygroundControls.ZoomFieldOfView(originalCameraFieldOfView, desiredCameraDistance)
                : originalCameraFieldOfView;
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, target, 1f - Mathf.Exp(-7f * Time.unscaledDeltaTime));
        }

        private bool CharacterVisibleFrom(Vector3 cameraPoint, Quaternion look)
        {
            Vector3 center = bodyCapsule ? bodyCapsule.bounds.center : transform.position + Vector3.up * .62f;
            center += walkLead;
            float halfHeight = bodyCapsule ? bodyCapsule.bounds.extents.y : .62f;
            Vector3 side = look * Vector3.right * .24f;
            return Visible(center) || Visible(center + Vector3.up * (.85f * halfHeight)) ||
                Visible(center - Vector3.up * (.8f * halfHeight)) ||
                Visible(center + side) || Visible(center - side);

            bool Visible(Vector3 point)
            {
                Vector3 delta = point - cameraPoint;
                int count = Physics.RaycastNonAlloc(cameraPoint, delta.normalized, hits, delta.magnitude,
                    ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (!hits[i].collider.transform.IsChildOf(transform)) return false;
                return count < hits.Length;
            }
        }

        private bool CameraPositionClear(Vector3 position, float radius)
        {
            int count = Physics.OverlapSphereNonAlloc(position, radius, ledgeObstacles, ~0, QueryTriggerInteraction.Ignore);
            if (count == ledgeObstacles.Length) return false;
            for (int i = 0; i < count; i++)
                if (!ledgeObstacles[i].transform.IsChildOf(transform)) return false;
            return true;
        }

        internal Transform Visual => visual;
        internal Transform LeftArm => leftArm;
        internal Transform RightArm => rightArm;
        internal bool VisualReady => IsSpawned && (legs != null || !visual);

        /// <summary>Called by CrewOutfit after it swapped body, arm or clothing meshes.</summary>
        internal void RefreshOutfitVisual()
        {
            legs?.RefreshBody();
            if (cameraBodyRenderers == null) return;
            bool hidden = cameraHidesBody;
            SetCameraBodyHidden(false);
            cameraBodyRenderers = visual ? visual.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            cameraBodyRenderingOff = new bool[cameraBodyRenderers.Length];
            SetCameraBodyHidden(hidden);
        }

        private void SetCameraBodyHidden(bool hidden)
        {
            if (cameraBodyRenderers == null || cameraHidesBody == hidden) return;
            cameraHidesBody = hidden;
            for (int i = 0; i < cameraBodyRenderers.Length; i++)
            {
                Renderer renderer = cameraBodyRenderers[i];
                if (!renderer) continue;
                if (hidden) cameraBodyRenderingOff[i] = renderer.forceRenderingOff;
                bool isArm = (leftArm && renderer.transform.IsChildOf(leftArm)) || (rightArm && renderer.transform.IsChildOf(rightArm));
                renderer.forceRenderingOff = (hidden && !isArm) || cameraBodyRenderingOff[i];
            }
        }

        public override void OnNetworkDespawn()
        {
            carryView.Clear();
            spawnedPlayers.Remove(this);
            if (visual && IsOwner && !IsServer)
            {
                visual.localRotation = visualRest;
                visual.localPosition = visualRestPosition;
            }
            SetCameraBodyHidden(false);
            if (playerCamera)
            {
                playerCamera.nearClipPlane = originalCameraNearClip;
                playerCamera.fieldOfView = originalCameraFieldOfView;
            }
            left?.Dispose();
            right?.Dispose();
            legs?.Dispose();
            if (body && IsServer)
            {
                body.constraints = originalConstraints;
                body.centerOfMass = originalCenterOfMass;
            }
            if (bodyCapsule) bodyCapsule.radius = originalBodyRadius;
            if (IsOwner) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }

// Arm physics exists only on the server; observers receive the shoulder pose.
        private sealed class ArmPhysics
        {
            private static readonly Vector3 HandOffset = new(0f, -0.205f, 0f);
            private const float GripStretch = 1.55f;
            private const float StretchSpeed = 3f;
            private const float GripAssistRadius = 0.28f;
            private const float SecondHandPlantMargin = 0.04f;
            private static readonly Vector3[] GripAssistRays =
            {
                Vector3.forward, new(-0.62f, 0f, 1f), new(0.62f, 0f, 1f), new(0f, -0.62f, 1f), new(0f, 0.62f, 1f)
            };
            private readonly Transform arm;
            private readonly Rigidbody parent;
            private readonly Rigidbody rigid;
            private readonly Quaternion rest;
            private readonly Vector3 restScale;
            private readonly CapsuleCollider collider;
            private readonly ConfigurableJoint shoulder;
            private Joint grip;
            private Collider gripSurface;
            private Vector3 gripNormal;
            private TrainDrive cabGripTrain;
            private TicketPunch heldPunch;
            private RepairWrench heldWrench;
            private ServiceGear heldServiceGear;
            private readonly Collider[] leverOverlaps = new Collider[32];
            private float nextAttempt;
            private float poseHandFocus;
            public float WalkSwing { private get; set; }
            private float handYield;
            private Collider pinchingSurface;
            private float pinchedFor, retractUntil;
            private bool releasedAtCrest;

            public Quaternion LocalRotation => arm ? arm.localRotation : Quaternion.identity;
            public Collider Collider => collider;
            public Collider GripSurface => gripSurface;
            public Transform Transform => arm;
            public Vector3 HandPosition => arm ? arm.TransformPoint(HandOffset) : Vector3.zero;
            public Vector3 AimedHandPosition { get; private set; }
            public float Stretch { get; private set; } = 1f;
            public bool IsHoldingBody(Rigidbody candidate) => (grip && grip.connectedBody == candidate) ||
                (heldWrench && heldWrench.IsSpawned && heldWrench.Body == candidate) ||
                (heldServiceGear && heldServiceGear.IsSpawned && heldServiceGear.Body == candidate);
            public bool HoldingAimedTool => (cabGripTrain && cabGripTrain.IsShovelGrip(gripSurface)) ||
                (heldWrench && heldWrench.IsSpawned) || (heldServiceGear && heldServiceGear.IsSpawned);
            public TicketPunch HeldPunch => heldPunch && heldPunch.IsSpawned ? heldPunch : null;
            public bool ClickCarry => HeldPunch || HoldingAimedTool || (grip && grip.connectedBody && !cabGripTrain &&
                (LooseItems.IsHandheld(grip.connectedBody) ||
                 ServiceRun.Active && ServiceRun.Active.IsHandLuggage(grip.connectedBody)));
            // The shovel belongs to the cab and the fuel nozzle hangs on its hose.
            public bool CanThrow => ClickCarry && !cabGripTrain && !(heldServiceGear && heldServiceGear.Kind == ServiceGear.GearKind.FuelNozzle);
            public float WindUp { get; set; }
            public Vector3 CarryAnchor => HeldPunch ? HeldPunch.GripAnchor : heldWrench ? heldWrench.GripAnchor :
                heldServiceGear ? heldServiceGear.GripAnchor : grip ? grip.connectedAnchor : Vector3.zero;
            public Rigidbody CarriedBody => HeldPunch ? HeldPunch.GetComponent<Rigidbody>() :
                heldWrench ? heldWrench.Body : heldServiceGear ? heldServiceGear.Body : grip ? grip.connectedBody : null;
            public bool HasGrip => grip || HeldPunch || (heldWrench && heldWrench.IsSpawned) || (heldServiceGear && heldServiceGear.IsSpawned);
            public float PushUp(float press, float upSpeed) => cabGripTrain ? 0f
                : PlaygroundControls.HandPushAcceleration(grip, gripSurface, press, upSpeed);
            public void SlideDown() => PlaygroundControls.SlideWallGrip(grip, gripSurface, ref gripNormal);

            public bool TryClimbAnchor(out Vector3 anchor, out Rigidbody support)
            {
                anchor = default;
                support = null;
                if (!grip || !gripSurface || !gripSurface.enabled || !gripSurface.gameObject.activeInHierarchy ||
                    cabGripTrain || heldPunch) return false;
                support = grip.connectedBody;
                // Only static geometry and rail-guided kinematic wagon bodies can
                // support a mantle. Loose dynamic props must not lift the player.
                if (support && TrainDrive.FindGuidedSupport(support) != support) return false;
                anchor = support ? support.transform.TransformPoint(grip.connectedAnchor) : grip.connectedAnchor;
                if ((anchor - HandPosition).sqrMagnitude > 0.30f * 0.30f) return false;
                if (grip is ConfigurableJoint)
                    anchor -= gripSurface.transform.TransformDirection(gripNormal) * PlaygroundControls.GripPalmOffset;
                return true;
            }

            public ArmPhysics(Transform transform, Rigidbody body, bool server)
            {
                arm = transform;
                parent = body;
                if (!arm) { Debug.LogError("Playground: missing conductor arm."); return; }
                rest = arm.localRotation;
                restScale = arm.localScale;
                rigid = arm.gameObject.AddComponent<Rigidbody>();
                rigid.mass = 0.35f;
                rigid.isKinematic = !server;
                // Clients move the arm with its NetworkTransform-driven parent; interpolating a kinematic child
                // writes stale physics poses back and leaves the hand metres behind the body.
                rigid.interpolation = server ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
                collider = arm.gameObject.AddComponent<CapsuleCollider>();
                collider.direction = 1;
                // Keep the shoulder clear of the torso; the forearm/hand remains
                // solid so it cannot sweep through the body during a collision.
                collider.center = HandOffset;
                collider.height = 0.12f;
                collider.radius = 0.045f;
                rigid.centerOfMass = Vector3.zero;
                rigid.inertiaTensor = Vector3.one * 0.01f;
                rigid.inertiaTensorRotation = Quaternion.identity;
                if (!server) return;
                shoulder = arm.gameObject.AddComponent<ConfigurableJoint>();
                shoulder.connectedBody = body;
                shoulder.autoConfigureConnectedAnchor = false;
                shoulder.anchor = Vector3.zero;
                shoulder.connectedAnchor = body.transform.InverseTransformPoint(arm.position);
                shoulder.xMotion = shoulder.yMotion = shoulder.zMotion = ConfigurableJointMotion.Locked;
                shoulder.angularXMotion = shoulder.angularYMotion = shoulder.angularZMotion = ConfigurableJointMotion.Limited;
                shoulder.lowAngularXLimit = new SoftJointLimit { limit = -170f };
                shoulder.highAngularXLimit = new SoftJointLimit { limit = 170f };
                shoulder.angularYLimit = new SoftJointLimit { limit = 85f };
                shoulder.angularZLimit = new SoftJointLimit { limit = 85f };
                shoulder.enableCollision = true;
            }

            public void Step(bool held, bool stretch, Quaternion aim, RaycastHit[] buffer, Transform player, float reach, bool pulling, bool firmLedgeGrip, Vector3 move, bool cabinView, float handFocus, ArmPhysics otherHand, Transform aimedControl)
            {
                if (!rigid) return;
                if (!held) releasedAtCrest = false;
                if (!held || (heldPunch && !heldPunch.IsSpawned) ||
                    (heldWrench && !heldWrench.IsSpawned) ||
                    (heldServiceGear && !heldServiceGear.IsSpawned) ||
                    (grip && (!gripSurface || !gripSurface.enabled || !gripSurface.gameObject.activeInHierarchy)) ||
                    (!grip && gripSurface)) Release();
                bool hasGrip = HasGrip;
                bool retracting = RetractIfPinched(held || hasGrip, player);
                bool followsCamera = otherHand.HasGrip && !hasGrip;
                var otherHandPunch = otherHand.HeldPunch;
                bool activelyAiming = held || followsCamera;
                if (!grip) poseHandFocus = handFocus;
                bool holdingAimedTool = HoldingAimedTool;
                bool holdingExtinguisher = heldServiceGear && heldServiceGear.IsExtinguisher;
                bool holdingPunch = HeldPunch;
                Vector3 lookDirection = aim * Vector3.forward;
                float upwardReach = Mathf.InverseLerp(cabinView ? -0.18f : 0.25f, cabinView ? 0.65f : 0.9f, lookDirection.y);
                float cabinReach = cabinView ? Mathf.Sqrt(upwardReach) : upwardReach;
                float wrenchDownReach = heldWrench ? Mathf.InverseLerp(.45f, .88f, -lookDirection.y) : 0f;
                float wrenchStretch = Mathf.Lerp(Mathf.Lerp(1.15f, 1.65f, cabinReach), 2.6f, wrenchDownReach);
                float targetStretch = heldWrench ? wrenchStretch : holdingExtinguisher ? 1f : holdingAimedTool ? 0.75f : holdingPunch ? 1.45f : stretch ? GripStretch : 1f;
                if (!hasGrip) targetStretch = Mathf.Max(targetStretch, Mathf.Lerp(1f, cabinView ? 2.6f : 1.9f, cabinReach));
                if (holdingPunch && float.IsFinite(heldPunch.ReachLimit))
                {
                    float armLength = arm.parent.TransformVector(rest * Vector3.Scale(restScale, HandOffset)).magnitude;
                    targetStretch = Mathf.Min(targetStretch, Mathf.Max(.45f, heldPunch.ReachLimit / Mathf.Max(.001f, armLength)));
                }
                if (retracting) targetStretch = .75f;
                bool pressingPunch = false;
                Vector3 pressDirection = Vector3.zero;
                if (held && !hasGrip && otherHandPunch && otherHandPunch.PressHandle)
                {
                    Vector3 towardHandle = otherHandPunch.PressHandle.position - arm.position;
                    float armLength = arm.parent.TransformVector(rest * Vector3.Scale(restScale, HandOffset)).magnitude;
                    float distance = towardHandle.magnitude;
                    pressDirection = towardHandle.normalized;
                    pressingPunch = armLength > .001f && distance > .001f;
                    if (pressingPunch) targetStretch = Mathf.Clamp(distance / armLength, .75f, 2.4f);
                }
                if (!(grip is ConfigurableJoint)) StretchToward(targetStretch, Time.fixedDeltaTime);
                // The model's arms are angled outward at rest. Rotate the actual
                // shoulder-to-hand direction toward the camera aim, rather than
                // rotating around the arm's already-tilted local X axis.
                float upwardAim = Mathf.Clamp01(lookDirection.y);
                Vector3 raisedAim = Vector3.Slerp(lookDirection, Vector3.up, 0.35f * upwardAim);
                // Lift the grip above the floor while the nozzle keeps the actual camera aim.
                if (holdingExtinguisher) raisedAim = (raisedAim + Vector3.up * .46f).normalized;
                if (holdingPunch) raisedAim = (raisedAim + Vector3.up * 0.28f).normalized;
                if (!held) raisedAim = (raisedAim + Vector3.up * 0.20f).normalized;
                // Pull the hand up and back while a throw charges, so everybody sees it coming.
                if (WindUp > 0f) raisedAim = Vector3.Slerp(raisedAim, (Vector3.up * 1.4f - Vector3.ProjectOnPlane(lookDirection, Vector3.up)).normalized, .65f * WindUp);
                Vector3 restDirection = rest * Vector3.down;
                float outwardAim = Mathf.Lerp(0.55f, cabinView ? -0.25f : 0.30f, cabinView ? cabinReach : upwardAim);
                outwardAim = Mathf.Lerp(outwardAim, .15f, wrenchDownReach);
                float handSide = Mathf.Sign(restDirection.x);
                outwardAim = holdingPunch ? -0.55f : Mathf.Lerp(outwardAim, -0.35f, poseHandFocus);
                Quaternion gripAim = PlaygroundControls.HandGripAim(aim, handSide, handFocus);
                Vector3 aimInParent = arm.parent.InverseTransformDirection(followsCamera ? gripAim * Vector3.forward : raisedAim);
                if (!followsCamera)
                    aimInParent = (aimInParent + Vector3.right * handSide * outwardAim).normalized;
                if (pressingPunch)
                    aimInParent = arm.parent.InverseTransformDirection(pressDirection);
                if (grip && gripSurface && grip is ConfigurableJoint)
                {
                    var support = grip.connectedBody;
                    Vector3 anchor = support ? support.transform.TransformPoint(grip.connectedAnchor) : grip.connectedAnchor;
                    Vector3 towardAnchor = arm.parent.InverseTransformDirection(anchor - rigid.position);
                    if (towardAnchor.sqrMagnitude > 0.001f) aimInParent = towardAnchor.normalized;
                }
                Quaternion aiming = Quaternion.FromToRotation(restDirection, aimInParent) * rest;
                AimedHandPosition = arm.position + arm.parent.TransformVector(aiming * Vector3.Scale(arm.localScale, HandOffset));
                // Keep both arms aimed even when their grip buttons are released.
                Quaternion localTarget = holdingAimedTool && !heldWrench && !holdingExtinguisher ? Quaternion.FromToRotation(restDirection, Vector3.Slerp(Vector3.down, aimInParent, 0.35f)) * rest
                    : Quaternion.Slerp(rest, aiming, activelyAiming ? 1f : Mathf.Lerp(0.75f, 0.95f, upwardAim));
                if (WalkSwing != 0f && !holdingAimedTool)
                    localTarget = Quaternion.AngleAxis(WalkSwing, Vector3.right) * localTarget;
                bool blocked = false;
                if (!activelyAiming && collider && collider.enabled && move.sqrMagnitude > 0.01f)
                {
                    Vector3 handPoint = arm.TransformPoint(HandOffset);
                    int count = Physics.OverlapSphereNonAlloc(handPoint + move.normalized * 0.04f, 0.075f,
                        leverOverlaps, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < count; i++)
                    {
                        Collider obstacle = leverOverlaps[i];
                        if (obstacle.transform.IsChildOf(player)) continue;
                        Vector3 nearest = obstacle is MeshCollider mesh && !mesh.convex
                            ? obstacle.bounds.ClosestPoint(handPoint) : obstacle.ClosestPoint(handPoint);
                        if (Mathf.Abs(nearest.y - handPoint.y) > 0.075f) continue;
                        blocked = true;
                        break;
                    }
                }
                handYield = Mathf.MoveTowards(handYield, blocked ? 1f : 0f, Time.fixedDeltaTime * (blocked ? 9f : 4f));
                if (!activelyAiming) localTarget = Quaternion.Slerp(localTarget, rest, handYield);
                if (retracting) localTarget = rest;
                Quaternion desired = arm.parent.rotation * localTarget;
                Quaternion error = desired * Quaternion.Inverse(rigid.rotation);
                error.ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f) angle -= 360f;
                bool looseGrip = grip && !grip.connectedBody && !firmLedgeGrip;
                if (float.IsFinite(axis.x) && axis.sqrMagnitude > 0.01f)
                    rigid.AddTorque(Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad * (looseGrip ? 85f : activelyAiming ? 180f : Mathf.Lerp(32f, 8f, handYield)))
                        - rigid.angularVelocity * (looseGrip ? 7f : activelyAiming ? 14f : 5f), looseGrip ? 150f : activelyAiming ? 420f : Mathf.Lerp(55f, 20f, handYield)), ForceMode.Acceleration);

                if (!held || hasGrip || otherHandPunch || releasedAtCrest || Time.time < nextAttempt) return;
                nextAttempt = Time.time + 0.04f;
                Vector3 hand = arm.TransformPoint(HandOffset);
                if (TryGripAimedCabLever(hand, aimedControl) || TryGripNearbyCabControl(hand, aim * Vector3.forward, buffer, player, reach)) return;
                Vector3 direction = gripAim * Vector3.forward;
                Collider pairedSurface = followsCamera ? otherHand.GripSurface : null;
                if (!TryGripCast(hand, direction, followsCamera ? 0.17f : 0.15f, 0.38f, buffer, player, reach, false, out RaycastHit chosen) &&
                    !TryGripAssist(hand, gripAim, buffer, player, reach, pairedSurface, out chosen) &&
                    (followsCamera || !pulling || !TryGripCast(hand, Vector3.ProjectOnPlane(direction, Vector3.up).normalized,
                        0.09f, 0.18f, buffer, player, reach, true, out chosen))) return;

                var train = TrainDrive.FindControlOwner(chosen.rigidbody);
                bool cabGrip = train && train.IsSpawned && train.IsOwnedByServer && train.IsCabControlCollider(chosen.collider);
                float plantMargin = MatchesGripSurface(chosen.collider, pairedSurface) ? SecondHandPlantMargin : 0f;
                AttachGrip(chosen.collider, chosen.rigidbody, chosen.point, IsClimbSurface(chosen), cabGrip, chosen.normal, plantMargin);
            }

            private bool RetractIfPinched(bool usingHand, Transform player)
            {
                if (pinchingSurface)
                {
                    if (!usingHand && Time.time < retractUntil) return true;
                    Physics.IgnoreCollision(collider, pinchingSurface, false);
                    pinchingSurface = null;
                }
                if (usingHand) { pinchedFor = 0f; return false; }

                Vector3 palm = HandPosition;
                int count = Physics.OverlapSphereNonAlloc(palm, .09f, leverOverlaps, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var obstacle = leverOverlaps[i];
                    if (obstacle.transform.IsChildOf(player) || Physics.GetIgnoreCollision(collider, obstacle) ||
                        !Physics.ComputePenetration(collider, arm.position, arm.rotation, obstacle, obstacle.transform.position,
                            obstacle.transform.rotation, out _, out float depth) || depth < .012f) continue;
                    pinchedFor += Time.fixedDeltaTime;
                    if (pinchedFor < .16f) return false;
                    pinchedFor = 0f;
                    pinchingSurface = obstacle;
                    retractUntil = Time.time + .24f;
                    Physics.IgnoreCollision(collider, obstacle, true);
                    return true;
                }
                pinchedFor = 0f;
                return false;
            }

            private bool AttachGrip(Collider surface, Rigidbody target, Vector3 point, bool climbingGrip, bool cabGrip,
                Vector3 normal = default, float plantMargin = 0f)
            {
                if (target && target.TryGetComponent<PlaygroundPassenger>(out var passenger))
                    passenger.ReleaseFromSeat();
                if (target) ServiceGear.Unstow(target);
                if (!cabGrip && (!target || target.isKinematic && !TrainDrive.IsCoalBody(target) && !TrainVehicleDoors.IsDoor(target)) && normal.sqrMagnitude > 0.5f)
                {
                    if (!PlaygroundControls.CanPlantHand(HandPosition, point, normal, plantMargin)) return false;
                    gripSurface = surface;
                    gripNormal = surface.transform.InverseTransformDirection(normal);
                    grip = PlaygroundControls.PlantHand(arm.gameObject, target, HandOffset, point, normal, 1100f);
                    return true;
                }

                if (cabGrip)
                {
                    var train = TrainDrive.FindControlOwner(target);
                    if (!train.TryClaimCabControl(surface, arm)) return false;
                    cabGripTrain = train;
                    if (train.IsShovelGrip(surface)) point = target.position;
                    else if (surface is SphereCollider handle) point = handle.transform.TransformPoint(handle.center);
                    if (collider) Physics.IgnoreCollision(collider, surface, true);
                }
                else if (target && target.TryGetComponent<TicketPunch>(out var punch))
                {
                    if (!punch.TryHold(parent.GetComponent<PlaygroundPlayer>(), arm)) return false;
                    heldPunch = punch;
                    return true;
                }
                else if (target && target.TryGetComponent<RepairWrench>(out var wrench))
                {
                    if (!wrench.TryHold(parent.GetComponent<PlaygroundPlayer>(), arm)) return false;
                    heldWrench = wrench;
                    return true;
                }
                else if (target && target.TryGetComponent<ServiceGear>(out var gear) && gear.AimsInHand)
                {
                    if (!gear.TryHold(parent.GetComponent<PlaygroundPlayer>(), arm)) return false;
                    heldServiceGear = gear;
                    return true;
                }
                TrainDrive.WakeGrippedCoal(target);
                gripSurface = surface;
                gripNormal = cabGrip ? Vector3.zero : surface.transform.InverseTransformDirection(normal);
                var spring = arm.gameObject.AddComponent<SpringJoint>();
                spring.autoConfigureConnectedAnchor = false;
                spring.connectedBody = target;
                spring.connectedAnchor = target ? target.transform.InverseTransformPoint(point) : point;
                spring.anchor = HandOffset;
                spring.spring = cabGrip ? 450f : climbingGrip ? 380f : 320f;
                spring.damper = cabGrip ? 40f : climbingGrip ? 36f : 32f;
                spring.minDistance = 0f;
                spring.maxDistance = 0.03f;
                spring.breakForce = cabGrip ? 1000f : climbingGrip ? 725f : 550f;
                grip = spring;
                return true;
            }

            // De opgelichte cabinehendel pakken, ook als de hand er nog niet vlak bij is: de greepveer trekt de hand erheen.
            private bool TryGripAimedCabLever(Vector3 hand, Transform aimedControl)
            {
                if (!aimedControl || !aimedControl.TryGetComponent<Collider>(out var lever)) return false;
                var train = TrainDrive.FindControlOwner(lever.attachedRigidbody);
                return train && train.IsSpawned && train.IsOwnedByServer && train.IsLeverHandle(lever) &&
                    AttachGrip(lever, lever.attachedRigidbody, lever.ClosestPoint(hand), false, true);
            }

            private bool TryGripNearbyCabControl(Vector3 hand, Vector3 aim, RaycastHit[] buffer, Transform player, float reach)
            {
                int count = Physics.OverlapSphereNonAlloc(hand, 0.40f, leverOverlaps, ~0, QueryTriggerInteraction.Ignore);
                Collider closest = null;
                Vector3 closestPoint = default;
                float closestDistance = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    Collider surface = leverOverlaps[i];
                    Rigidbody target = surface.attachedRigidbody;
                    var train = TrainDrive.FindControlOwner(target);
                    bool cabControl = train && train.IsSpawned && train.IsOwnedByServer && train.IsCabControlCollider(surface);
                    if (!cabControl && !TrainDrive.IsCoalBody(target)) continue;
                    if (cabControl && train.IsWagonDoorPanel(surface)) continue;
                    Vector3 point = surface is SphereCollider handle ? handle.transform.TransformPoint(handle.center) : surface.ClosestPoint(hand);
                    bool wagonHandle = cabControl && train.IsWagonDoorHandle(surface);
                    if (wagonHandle && surface is CapsuleCollider bar)
                    {
                        Vector3 localHand = bar.transform.InverseTransformPoint(hand);
                        if (localHand.z * bar.center.z < 0f) continue;
                        Vector3 anchor = bar.center;
                        float halfBar = bar.height * .5f - bar.radius;
                        anchor.y = Mathf.Clamp(localHand.y, anchor.y - halfBar, anchor.y + halfBar);
                        point = bar.transform.TransformPoint(anchor);
                    }
                    if ((point - parent.position).sqrMagnitude > reach * reach) continue;
                    Vector3 offset = point - hand;
                    bool cabLever = train && train.CanReachLever(surface, player.position);
                    float maxOffset = cabLever ? .36f : wagonHandle ? .25f : .20f;
                    if ((!train || !train.IsShovelGrip(surface)) && offset.sqrMagnitude > maxOffset * maxOffset) continue;
                    if (Vector3.Dot(offset, aim) < -0.08f || offset.sqrMagnitude >= closestDistance) continue;
                    bool blocked = false;
                    int obstacles = Physics.RaycastNonAlloc(hand, offset.normalized, buffer, Mathf.Max(0f, offset.magnitude - 0.025f),
                        ~0, QueryTriggerInteraction.Ignore);
                    for (int j = 0; j < obstacles && !blocked; j++)
                        blocked = buffer[j].collider != surface && (buffer[j].rigidbody != target || wagonHandle) &&
                            !buffer[j].collider.transform.IsChildOf(player) &&
                            !(cabLever && buffer[j].collider.transform.IsChildOf(train.transform));
                    if (blocked) continue;
                    closest = surface;
                    closestPoint = point;
                    closestDistance = offset.sqrMagnitude;
                }
                return closest && AttachGrip(closest, closest.attachedRigidbody, closestPoint, false,
                    !TrainDrive.IsCoalBody(closest.attachedRigidbody));
            }

            private bool TryGripCast(Vector3 hand, Vector3 direction, float radius, float distance,
                RaycastHit[] buffer, Transform player, float reach, bool wallOnly, out RaycastHit chosen)
            {
                int count = Physics.SphereCastNonAlloc(hand, radius, direction, buffer, distance, ~0, QueryTriggerInteraction.Ignore);
                float closest = float.PositiveInfinity;
                chosen = default;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = buffer[i];
                    if (hit.collider.transform.IsChildOf(player) || hit.distance <= 0f || hit.distance >= closest ||
                        (wallOnly && (hit.rigidbody || Mathf.Abs(hit.normal.y) > 0.55f)) ||
                        Vector3.Distance(parent.position, hit.point) > reach) continue;
                    if (hit.rigidbody)
                    {
                        NetworkObject target = hit.rigidbody.GetComponentInParent<NetworkObject>();
                        // Players are server-simulated whoever owns them, so every crew member can be grabbed alike.
                        bool networkOwned = target && target.IsSpawned && (target.IsOwnedByServer || target.TryGetComponent<PlaygroundPlayer>(out _));
                        bool guidedWagon = TrainDrive.FindGuidedSupport(hit.rigidbody) == hit.rigidbody;
                        if (!networkOwned && !guidedWagon && !TrainDrive.IsCoalBody(hit.rigidbody)) continue;
                    }
                    if (!hit.rigidbody || hit.rigidbody.isKinematic && !TrainDrive.IsCoalBody(hit.rigidbody))
                    {
                        var train = TrainDrive.FindControlOwner(hit.rigidbody);
                        bool control = TrainVehicleDoors.IsDoor(hit.rigidbody) || CanGripPassenger(hit.rigidbody) || ServiceGear.IsStowed(hit.rigidbody) ||
                            train && train.IsCabControlCollider(hit.collider) && !train.IsWagonDoorPanel(hit.collider);
                        if (!control && !PlaygroundControls.CanPlantHand(hand, hit.point, hit.normal)) continue;
                    }
                    closest = hit.distance;
                    chosen = hit;
                }
                return chosen.collider != null;
            }

            private bool TryGripAssist(Vector3 hand, Quaternion aim, RaycastHit[] buffer, Transform player, float reach,
                Collider pairedSurface, out RaycastHit chosen)
            {
                chosen = default;
                float closest = GripAssistRadius * GripAssistRadius;
                Vector3 forward = aim * Vector3.forward;
                foreach (Vector3 ray in GripAssistRays)
                {
                    Vector3 direction = aim * ray.normalized;
                    // Start just behind the hand so a palm already touching a mesh can still find its surface.
                    const float backtrack = 0.12f;
                    int count = Physics.RaycastNonAlloc(hand - direction * backtrack, direction, buffer,
                        backtrack + GripAssistRadius, ~0, QueryTriggerInteraction.Ignore);
                    if (count == buffer.Length) continue;
                    RaycastHit surface = default;
                    float firstDistance = float.PositiveInfinity;
                    for (int i = 0; i < count; i++)
                    {
                        RaycastHit hit = buffer[i];
                        if (hit.collider.transform.IsChildOf(player) || hit.distance >= firstDistance) continue;
                        firstDistance = hit.distance;
                        surface = hit;
                    }

                    if (!surface.collider) continue;
                    var train = TrainDrive.FindControlOwner(surface.rigidbody);
                    bool cabControl = train && train.IsSpawned && train.IsOwnedByServer && train.IsCabControlCollider(surface.collider);
                    bool doorControl = TrainVehicleDoors.IsDoor(surface.rigidbody);
                    bool paired = MatchesGripSurface(surface.collider, pairedSurface);
                    bool pairedProp = paired && surface.rigidbody && !surface.rigidbody.isKinematic;
                    bool canRelease = CanGripPassenger(surface.rigidbody) || ServiceGear.IsStowed(surface.rigidbody);
                    if (!IsClimbSurface(surface) && !cabControl && !doorControl && !paired && !canRelease) continue;
                    if (!pairedProp && !doorControl && !canRelease && (!cabControl || train.IsWagonDoorPanel(surface.collider)) &&
                        !PlaygroundControls.CanPlantHand(hand, surface.point, surface.normal, paired ? SecondHandPlantMargin : 0f)) continue;
                    Vector3 offset = surface.point - hand;
                    float distance = offset.sqrMagnitude;
                    if (pairedProp && distance > .22f * .22f) continue;
                    if (distance >= closest || Vector3.Dot(offset, forward) < -0.06f ||
                        (surface.point - parent.position).sqrMagnitude > reach * reach) continue;
                    closest = distance;
                    chosen = surface;
                }
                return chosen.collider != null;
            }

            private static bool CanGripPassenger(Rigidbody body) =>
                body && body.TryGetComponent<PlaygroundPassenger>(out var passenger) && passenger.CanGripFromSeat;

            private static bool MatchesGripSurface(Collider surface, Collider other) =>
                other && (surface == other || (other.attachedRigidbody && surface.attachedRigidbody == other.attachedRigidbody));

            private bool IsClimbSurface(RaycastHit hit) =>
                (!hit.rigidbody || TrainDrive.FindGuidedSupport(hit.rigidbody) == hit.rigidbody) &&
                (hit.normal.y <= 0.65f || hit.point.y >= parent.worldCenterOfMass.y + 0.06f);

            public void FinishClimb()
            {
                Release();
                releasedAtCrest = true;
            }

            public void ShowRemote(Quaternion rotation, float stretch, Vector3? anchor)
            {
                if (!arm) return;
                // A tool can stop against a wall before the hand does. Bend the displayed arm
                // towards the actual grip without affecting hits, and ignore stale pickup poses.
                if (anchor.HasValue)
                {
                    Vector3 grip = arm.parent.InverseTransformPoint(anchor.Value) - arm.localPosition;
                    float length = Mathf.Abs(HandOffset.y * restScale.y);
                    if (length > .001f && grip.sqrMagnitude > .001f && grip.magnitude < length * (stretch + .8f))
                    {
                        Quaternion reach = Quaternion.FromToRotation(rotation * Vector3.down, grip) * rotation;
                        rotation = Quaternion.RotateTowards(rotation, reach, 80f);
                        stretch = Mathf.Clamp(grip.magnitude / length, .4f, stretch + .5f);
                    }
                }
                arm.localRotation = Quaternion.Slerp(arm.localRotation, rotation, PlaygroundLegRig.PoseBlend);
                StretchToward(stretch, Time.deltaTime);
            }

            private void StretchToward(float target, float deltaTime)
            {
                if (Stretch == target) return;
                Stretch = Mathf.MoveTowards(Stretch, target, StretchSpeed * deltaTime);
                arm.localScale = new Vector3(restScale.x, restScale.y * Stretch, restScale.z);
            }

            public void Release()
            {
                if (heldServiceGear)
                {
                    heldServiceGear.Release(arm);
                    heldServiceGear = null;
                }
                if (heldWrench)
                {
                    heldWrench.Release(arm);
                    heldWrench = null;
                }
                if (heldPunch)
                {
                    heldPunch.Release(arm);
                    heldPunch = null;
                }
                if (cabGripTrain)
                {
                    cabGripTrain.ReleaseCabControl(gripSurface, arm);
                    if (collider && gripSurface) Physics.IgnoreCollision(collider, gripSurface, false);
                    cabGripTrain = null;
                }
                PlaygroundControls.ReleaseGrip(grip);
                grip = null;
                gripSurface = null;
                nextAttempt = 0f;
            }

            public void Dispose()
            {
                Release();
                if (collider && pinchingSurface) Physics.IgnoreCollision(collider, pinchingSurface, false);
                if (shoulder) Object.Destroy(shoulder);
                if (collider) Object.Destroy(collider);
                if (rigid) Object.Destroy(rigid);
                if (arm)
                {
                    arm.localRotation = rest;
                    arm.localScale = restScale;
                }
            }
        }
    }
}
