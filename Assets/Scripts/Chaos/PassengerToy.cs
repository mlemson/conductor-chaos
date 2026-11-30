using ConductorChaos.Playground;
using ConductorChaos.Stations;
using ConductorChaos.Track;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Chaos
{
    [DisallowMultipleComponent]
    internal sealed class PassengerToy : NetworkBehaviour
    {
        internal const string Resource = "PassengerToy";
        internal enum Kind : byte { Plane, Raincoat }
        private static PassengerToy prefab;

        private readonly NetworkVariable<Kind> kind = new();
        private readonly NetworkVariable<NetworkObjectReference> child = new();
        private readonly NetworkVariable<bool> hung = new();

        private Rigidbody body, coach;
        private Collider shape;
        private GameObject look;
        private Transform hook;
        private TextMesh returnLabel;
        private Vector3 flightDirection;
        private float flightUntil, expires;
        private bool handled, wasHeld;
        internal bool Hung => hung.Value;

        private void Awake() => body = GetComponent<Rigidbody>();

        internal static PassengerToy Spawn(Kind type, Rigidbody coach, Vector3 position, Quaternion rotation,
            PlaygroundPassenger passenger = null)
        {
            if (!prefab)
            {
                var asset = Resources.Load<GameObject>(Resource);
                if (asset) prefab = asset.GetComponent<PassengerToy>();
            }
            if (!prefab) return null;
            var toy = Instantiate(prefab, position, rotation);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(toy.gameObject, coach.gameObject.scene);
            toy.kind.Value = type;
            toy.coach = coach;
            if (passenger) toy.child.Value = passenger.NetworkObject;
            toy.NetworkObject.Spawn(destroyWithScene: true);
            return toy;
        }

        public override void OnNetworkSpawn()
        {
            var box = gameObject.AddComponent<BoxCollider>();
            box.size = kind.Value == Kind.Plane ? new Vector3(.22f, .09f, .35f) : new Vector3(.67f, .73f, .32f);
            shape = box;
            body.mass = kind.Value == Kind.Plane ? .045f : .85f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Present();
        }

        internal Vector3 HookPosition
        {
            get
            {
                var frame = coach.transform;
                return frame.TransformPoint(3.33f, 1.44f, -2.08f);
            }
        }

        internal void Launch(Vector3 direction)
        {
            flightDirection = Vector3.ProjectOnPlane(direction, coach.transform.up).normalized;
            body.useGravity = false;
            flightUntil = Time.time + 2.1f;
            expires = Time.time + 38f;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (IsServer && flightUntil > 0f) Land();
        }

        private void Land()
        {
            if (coach)
            {
                Vector3 support = TrainDrive.GuidedBodyVelocity(coach, body.position);
                body.linearVelocity = support + (body.linearVelocity - support) * .35f;
            }
            flightUntil = 0f;
            body.useGravity = true;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            if (!coach)
            {
                Remove();
                return;
            }
            bool held = false;
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                if (player && player.TryGetControlHand(body, out _, out _, out _)) { held = true; break; }
            handled |= held;
            if (kind.Value == Kind.Raincoat)
            {
                TickCoat(held);
                wasHeld = held;
                return;
            }

            var passenger = GetChild();
            if (!passenger || !coach.isKinematic || (!held && Time.time >= expires))
            {
                Remove();
                return;
            }
            if (held && flightUntil > 0f) Land();
            if (handled && passenger.IsSeated &&
                (body.position - (passenger.transform.position + Vector3.up * .48f)).sqrMagnitude < .68f * .68f)
            {
                ServiceRun.Active?.RecordPassengerHelp(triplets: false);
                Remove();
                return;
            }
            if (!held && coach.transform.InverseTransformPoint(body.position).y < -.8f)
            {
                Remove();
                return;
            }
            if (flightUntil <= 0f) return;
            if (Time.time >= flightUntil)
            {
                Land();
                return;
            }
            Vector3 up = coach.transform.up;
            var velocity = flightDirection * 2.65f + up * Mathf.Lerp(-.48f, -.10f, (flightUntil - Time.time) / 2.1f);
            body.linearVelocity = TrainDrive.GuidedBodyVelocity(coach, body.position) + velocity;
            body.MoveRotation(Quaternion.LookRotation(velocity, up));
        }

        private void TickCoat(bool held)
        {
            if (!coach.isKinematic) return;
            if (!hung.Value && handled && wasHeld && !held && (body.position - HookPosition).sqrMagnitude < .52f * .52f)
            {
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
                hung.Value = true;
            }
            if (!hung.Value)
            {
                Vector3 local = coach.transform.InverseTransformPoint(body.position);
                if (!held && (local.y < -.65f || Mathf.Abs(local.x) > 9f || Mathf.Abs(local.z + 1.3f) > 5f))
                {
                    // A coat dropped under the train comes back to the vestibule, still loose.
                    body.position = coach.transform.TransformPoint(2.65f, .64f, -1.30f);
                    body.linearVelocity = TrainDrive.GuidedBodyVelocity(coach, body.position);
                }
                return;
            }
            Vector3 position = HookPosition - coach.transform.up * .30f;
            body.MovePosition(position + TrainDrive.GuidedBodyVelocity(coach, position) * Time.fixedDeltaTime);
            body.MoveRotation(Quaternion.LookRotation(-coach.transform.right, coach.transform.up));
        }

        private PlaygroundPassenger GetChild() =>
            child.Value.TryGet(out var target, NetworkManager) && target.TryGetComponent<PlaygroundPassenger>(out var passenger) ? passenger : null;

        private void Present()
        {
            if (look) return;
            if (kind.Value == Kind.Raincoat)
            {
                look = RaincoatLook.Create(transform, false);
                return;
            }
            var passenger = GetChild();
            if (!passenger || !passenger.PaperPlane || !passenger.PaperPlane.TryGetComponent<MeshFilter>(out var source) ||
                !passenger.PaperPlane.TryGetComponent<MeshRenderer>(out var skin) || !source.sharedMesh) return;
            look = new GameObject("Papieren vliegtuigje");
            look.transform.SetParent(transform, false);
            Bounds bounds = source.sharedMesh.bounds;
            look.transform.localRotation = Quaternion.Euler(0f, Mathf.Abs(bounds.min.x) > Mathf.Abs(bounds.max.x) ? -90f : 90f, 0f);
            look.transform.localPosition = -(look.transform.localRotation * bounds.center);
            look.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            look.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
            returnLabel = RaincoatLook.Label(passenger.transform, "Vliegtuigje terugbrengen", Vector3.up * 1.27f);
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (kind.Value == Kind.Raincoat && shape && shape.enabled == hung.Value) shape.enabled = !hung.Value;
            if (!look) Present();
            if (kind.Value == Kind.Raincoat && !hook)
            {
                if (!coach && ServiceRun.Active && ServiceRun.Active.Train) coach = ServiceRun.Active.Train.ServiceCoachBody;
                if (coach)
                {
                    hook = new GameObject("Kapstok").transform;
                    hook.SetParent(coach.transform, false);
                    hook.position = HookPosition;
                    RaincoatLook.Hook(hook);
                    returnLabel = RaincoatLook.Label(hook, "Hang de regenjas hier", Vector3.up * .29f);
                }
            }
            if (!returnLabel) return;
            returnLabel.gameObject.SetActive(!hung.Value);
            var camera = Camera.main;
            if (camera) returnLabel.transform.rotation = Quaternion.LookRotation(camera.transform.forward);
        }

        private void Remove()
        {
            var passenger = kind.Value == Kind.Plane ? GetChild() : null;
            if (passenger) passenger.SetPaperPlaneAway(false);
            if (IsSpawned) NetworkObject.Despawn(true);
        }

        public override void OnNetworkDespawn()
        {
            if (returnLabel) Destroy(returnLabel.gameObject);
            if (hook) Destroy(hook.gameObject);
        }
    }

    internal static class RaincoatLook
    {
        private static readonly Color Cloth = new(.9647f, .7373f, .2f);
        private static readonly Color Fold = new(.48f, .294f, .164f);
        private static readonly Color Boot = new(.204f, .2f, .357f);
        private static GameObject model;

        internal static GameObject Create(Transform parent, bool worn, int traveller = 0)
        {
            if (!model) model = Resources.Load<GameObject>("RaincoatDisguise");
            var mesh = model ? RepairPoint.FindDeep(model.transform, worn ? "WornRaincoat" : "LooseRaincoat") : null;
            if (!mesh)
            {
                Debug.LogError("Het regenjasmodel of een van zijn onderdelen ontbreekt.");
                return null;
            }
            var instance = Object.Instantiate(mesh.gameObject, parent, false);
            instance.name = "Gele regenjas";
            instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (worn)
            {
                var briefcase = RepairPoint.FindDeep(instance.transform, "Briefcase");
                var camera = RepairPoint.FindDeep(instance.transform, "Camera");
                if (briefcase) briefcase.gameObject.SetActive(traveller == 0);
                if (camera) camera.gameObject.SetActive(traveller == 1);
            }
            return instance;
        }

        internal static void Hook(Transform parent)
        {
            Part(parent, PrimitiveType.Cube, new Vector3(.05f, 0f, 0f), new Vector3(.08f, .24f, .34f), Fold);
            Part(parent, PrimitiveType.Cube, new Vector3(-.035f, 0f, 0f), new Vector3(.16f, .048f, .05f), Boot);
            Part(parent, PrimitiveType.Sphere, new Vector3(-.115f, .042f, 0f), Vector3.one * .085f, Cloth);
        }

        internal static TextMesh Label(Transform parent, string caption, Vector3 position)
        {
            var label = new GameObject(caption).AddComponent<TextMesh>();
            label.transform.SetParent(parent, false);
            label.transform.localPosition = position;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 46;
            label.fontStyle = FontStyle.Bold;
            label.characterSize = .017f;
            label.color = new Color(.996f, .925f, .631f);
            label.text = GameLanguage.Text(caption);
            return label;
        }

        private static Transform Part(Transform root, PrimitiveType type, Vector3 position, Vector3 scale, Color color, float lean = 0f)
        {
            var item = GameObject.CreatePrimitive(type);
            var collider = item.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            item.transform.SetParent(root, false);
            item.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, 0f, lean));
            item.transform.localScale = scale;
            SetColor(item.GetComponent<Renderer>(), color);
            return item.transform;
        }

        private static void SetColor(Renderer renderer, Color color)
        {
            renderer.sharedMaterial = Yard.LiquidLook.Material;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetFloat("_Flow", 0f);
            block.SetFloat("_Spec", .18f);
            block.SetColor("_Ramp0", Color.Lerp(color, Boot, .42f));
            block.SetColor("_Ramp1", Color.Lerp(color, Boot, .20f));
            block.SetColor("_Ramp2", color);
            block.SetColor("_Ramp3", Color.Lerp(color, Color.white, .18f));
            block.SetColor("_Ramp4", Color.Lerp(color, Color.white, .36f));
            renderer.SetPropertyBlock(block);
        }
    }
}
