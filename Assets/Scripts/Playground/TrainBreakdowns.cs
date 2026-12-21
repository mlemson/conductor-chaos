// Conductor Chaos — slijtage aan de trein: af en toe gaat er een onderhoudspunt kapot (dakventilator, stroomafnemer,
// luik, aspot, remslang) en moet iemand het met de moersleutel repareren (RepairPoint, issue #215).
// Zet dit op een voertuig van de nieuwe treinsets (Tools > Conductor Chaos > Train Sets doet dat). Alleen de server kiest een
// storing. RepairPoint synchroniseert de staat.
// Een kapot punt remt de trein af (SpeedFactor); zonder stroom of met drie storingen tegelijk staat hij stil.
using System.Collections.Generic;
using ConductorChaos.Stations;
using ConductorChaos.Track;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Playground
{
    [DisallowMultipleComponent, RequireComponent(typeof(NetworkObject))]
    public sealed class TrainBreakdowns : NetworkBehaviour
    {
        [Tooltip("Eerste storing op zijn vroegst na zoveel seconden.")]
        [SerializeField, Min(0f)] float firstAfter = 60f;
        [Tooltip("Tijd tussen twee storingen (s), willekeurig tussen deze twee waarden.")]
        [SerializeField] Vector2 interval = new Vector2(45f, 110f);
        [Tooltip("Zoveel onderhoudspunten mogen er op dit voertuig tegelijk kapot zijn.")]
        [SerializeField, Range(1, 6)] int maxBroken = 1;

        private NetworkList<float> openings;
        private TrainVehicleDoors doors;
        internal bool DoorsClosed
        {
            get
            {
                if (doors == null || openings == null) return true;
                for (int i = 0; i < doors.Count && i < openings.Count; i++)
                    if (Mathf.Abs(openings[i] - doors.Initial(i)) > .08f) return false;
                return true;
            }
        }

        internal bool IsDoorOpen(string name)
        {
            if (!IsSpawned || doors == null) return false;
            for (int i = 0; i < doors.Count && i < openings.Count; i++)
                if (doors.Name(i) == name && openings[i] >= .8f) return true;
            return false;
        }

        private void Awake() => openings = new NetworkList<float>();

        RepairPoint[] points;
        float next;
        bool serviceVehicle;

        void Start()
        {
            EnsureMeshColliders(gameObject);
            points = GetComponentsInChildren<RepairPoint>(true);
            serviceVehicle = ServiceRun.IsServiceScene(gameObject.scene.name);
            next = Time.time + firstAfter + Random.Range(0f, Mathf.Max(0f, interval.x));
        }

        // Topsnelheid die overblijft per kapot onderdeel (naam RepairPoint_<sleutel>); 0 = de trein staat stil.
        private static readonly Dictionary<string, float> Severity = new()
        {
            { "Pantograph", 0f }, { "PowerCell", 0f },              // geen stroom: de trein rolt uit
            { "BrakeHose", .5f },                                     // slepende remmen
            { "EngineHatch", .65f }, { "Converter", .65f },
            { "AxleBox", .75f },
            { "Fan", .9f }, { "Vent", .9f }, { "Aircon", .9f }, { "Cooler", .9f }, { "DoorLatch", .9f }, { "Valve", .9f },
        };
        internal const int StandstillCount = 3;

        internal static string PartKey(string name) =>
            name.StartsWith("RepairPoint_", System.StringComparison.Ordinal) ? name.Substring(12) : name;

        /// <summary>Deel van de topsnelheid dat de kapotte treinonderdelen overlaten: elke storing knijpt af, drie tegelijk
        /// of een stroomstoring zet de trein stil. Onbekende punten tellen niet mee.</summary>
        internal static float SpeedFactor(IReadOnlyList<RepairPoint> points)
        {
            float factor = 1f;
            int broken = 0;
            foreach (var point in points)
            {
                if (!point || !point.IsSpawned || !point.IsBroken || !Severity.TryGetValue(PartKey(point.name), out float left)) continue;
                factor *= left;
                broken++;
            }
            return broken >= StandstillCount ? 0f : factor;
        }

        public static bool HasMovingDoors(GameObject vehicle) =>
            System.Array.Exists(vehicle.GetComponentsInChildren<MeshFilter>(true), filter =>
                filter.name.StartsWith("SideDoorLeaf", System.StringComparison.Ordinal) || IsEndDoorLeaf(filter.name) ||
                filter.name.StartsWith("RoofHatch_", System.StringComparison.Ordinal) ||
                filter.name.StartsWith("SlideDoor_", System.StringComparison.Ordinal));

        internal static void PrepareDoors(GameObject vehicle)
        {
            if (vehicle.GetComponent<NetworkObject>() && !vehicle.GetComponent<TrainBreakdowns>() && HasMovingDoors(vehicle))
                vehicle.AddComponent<TrainBreakdowns>();
        }

        public static bool IsEndDoorLeaf(string name) => name.StartsWith("EndDoorLeaf_", System.StringComparison.Ordinal);

        public static bool NeedsMeshCollider(MeshFilter filter) =>
            filter.sharedMesh && !filter.GetComponent<Collider>() &&
            !filter.name.StartsWith("Repair_Bolt", System.StringComparison.Ordinal) &&
            !filter.name.StartsWith("Broken_Bits", System.StringComparison.Ordinal) &&
            filter.name != "TankLiquid";

        internal static void EnsureMeshColliders(GameObject vehicle)
        {
            foreach (var filter in vehicle.GetComponentsInChildren<MeshFilter>(true))
            {
                if (IsEndDoorLeaf(filter.name))
                {
                    EnsureEndDoorCollider(filter);
                    continue;
                }
                if (!NeedsMeshCollider(filter)) continue;
                var owner = filter.GetComponentInParent<Rigidbody>();
                if (owner && !owner.isKinematic) continue;
                Mesh mesh = filter.sharedMesh;
                // Imported FBX meshes can be non-readable in Windows builds. Unity tries
                // to cook the mesh on AddComponent, so check BEFORE adding a MeshCollider.
                if (!mesh.isReadable)
                {
                    // Keep door and control collisions available without requiring
                    // Read/Write on every visual train mesh.
                    var box = filter.gameObject.AddComponent<BoxCollider>();
                    box.center = mesh.bounds.center;
                    box.size = Vector3.Max(mesh.bounds.size, Vector3.one * 0.02f);
                    continue;
                }

                var collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
            }
        }

        internal static void EnsureEndDoorCollider(MeshFilter filter)
        {
            if (!filter.sharedMesh || TrainVehicleDoors.IsDoor(filter.GetComponent<Rigidbody>())) return;
            // A sliding leaf needs a solid shape even where the visual mesh cannot be cooked.
            foreach (var mesh in filter.GetComponents<MeshCollider>())
                if (!mesh.isTrigger) mesh.enabled = false;
            var box = System.Array.Find(filter.GetComponents<BoxCollider>(), shape => !shape.isTrigger);
            if (!box) box = filter.gameObject.AddComponent<BoxCollider>();
            Bounds bounds = filter.sharedMesh.bounds;
            box.center = bounds.center;
            box.size = Vector3.Max(bounds.size, Vector3.one * .02f);
            box.enabled = true;
        }

        public override void OnNetworkSpawn()
        {
            doors = new TrainVehicleDoors(gameObject);
            if (IsServer)
            {
                openings.Clear();
                for (int i = 0; i < doors.Count; i++) openings.Add(doors.Initial(i));
            }
            PresentDoors();
        }

        public override void OnNetworkDespawn()
        {
            doors?.Dispose();
            doors = null;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || doors == null) return;
            var drive = TrainDrive.FindControlOwner(GetComponent<Rigidbody>());
            bool allowAutomatic = !drive || !drive.ServiceDerailed;
            for (int i = 0; i < doors.Count && i < openings.Count; i++)
            {
                float opening = doors.ReadInput(i, openings[i], allowAutomatic);
                if (Mathf.Abs(openings[i] - opening) > .0001f) openings[i] = opening;
                doors.Present(i, openings[i]);
            }
        }

        private void PresentDoors()
        {
            if (doors == null) return;
            for (int i = 0; i < doors.Count && i < openings.Count; i++) doors.Present(i, openings[i]);
        }

        void Update()
        {
            if (IsSpawned && !IsServer) PresentDoors();
            if (serviceVehicle || !IsSpawned || !IsServer || points == null || points.Length == 0 || Time.time < next) return;
            next = Time.time + Random.Range(Mathf.Min(interval.x, interval.y), Mathf.Max(interval.x, interval.y));
            var candidates = new List<RepairPoint>();
            AddBreakablePoints(candidates);
            if (candidates.Count > 0) candidates[Random.Range(0, candidates.Count)].ServerBreak();
        }

        internal bool HasBrokenPoint => points != null &&
            System.Array.Exists(points, p => p && p.IsSpawned && p.IsBroken);

        internal void AddBreakablePoints(List<RepairPoint> candidates)
        {
            if (!IsSpawned || !IsServer || !isActiveAndEnabled || points == null) return;
            int broken = 0;
            foreach (var point in points)
                if (point && point.IsSpawned && point.IsBroken && ++broken >= maxBroken) return;

            foreach (var point in points)
                if (point && point.IsSpawned && point.isActiveAndEnabled && !point.IsBroken)
                    candidates.Add(point);
        }
    }
}
