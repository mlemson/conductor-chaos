using ConductorChaos.Playground;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ConductorChaos.Stations
{
    public sealed class ServiceStop : MonoBehaviour
    {
        [SerializeField] private BoxCollider platform;
        [SerializeField] private Transform waiting;
        [SerializeField] private GameObject[] freightPrefabs;
        [Tooltip("Yard_Crane: staat klaar op deze halte als de hijskist hier ligt.")]
        [SerializeField] private GameObject cranePrefab;
        [SerializeField] private Transform craneSpot;
        private ServiceCargo post, required, forbidden;
        private NetworkObject crane;
        private bool opened;

        public const int HoistCrate = 2;          // ServiceManifest.FreightNames[2] = Hijskist
        public const float HoistCrateMass = 150f;   // alleen met de kraan op te tillen
        public const float HoistSlot = 2.7f;     // eerste vrachtvak: daar ligt de hijskist, onder de kraanhaak

        /// <summary>Vrachtvak op het perron (ook gebruikt door de bake om de kraan te plaatsen).</summary>
        public static Vector3 FreightSlot(Transform waiting, float offset) =>
            waiting.position + waiting.right * .75f + waiting.forward * offset;

        internal bool DoorAtPlatform(Transform outside) => ServiceStation.Contains(platform, outside.position);

        public void Configure(BoxCollider zone, Transform waitingArea, GameObject[] freight, GameObject hoist = null,
            Transform hoistSpot = null)
        {
            platform = zone;
            waiting = waitingArea;
            freightPrefabs = freight;
            cranePrefab = hoist;
            craneSpot = hoistSpot;
        }

        /// <summary>Server, bij de start van de dienst: op de ophaalhalte ligt altijd de hijskist, dus daar staat de
        /// kraan al klaar aan het spoor (netwerkspawn: iedereen ziet hem op dezelfde plek).</summary>
        internal void PrepareOnServer(bool pickup)
        {
            if (!pickup || crane || !cranePrefab || !craneSpot) return;
            crane = Spawn(cranePrefab.GetComponent<NetworkObject>(), craneSpot.position, craneSpot.rotation);
        }

        internal bool UpdateOnServer(TrainDrive train, ServiceTickets tickets, BoxCollider destination,
            ServiceManifest manifest, bool pickup)
        {
            float distance = (train.ServiceRailPosition - transform.position).sqrMagnitude;
            if (!opened && distance < 65f * 65f)
            {
                opened = true;
                if (train.ServiceCoachVisible && tickets)
                    tickets.SpawnAtStop(this, waiting, manifest);

                if (pickup)
                {
                    int[] kinds = { manifest.RequiredFreight, manifest.ExcludedFreight, manifest.BonusFreight };
                    float[] slots = { HoistSlot, 4.1f, 5.5f };
                    int hoist = System.Array.IndexOf(kinds, HoistCrate);
                    if (hoist > 0) (slots[0], slots[hoist]) = (slots[hoist], slots[0]);
                    required = SpawnFreight(kinds[0], slots[0], destination, train);
                    forbidden = SpawnFreight(kinds[1], slots[1], destination, train);
                    post = SpawnFreight(kinds[2], slots[2], destination, train);
                }
                else post = SpawnFreight(0, 3.5f, destination, train);
            }

            bool travelling = train.ServiceSpeed >= .22f;
            Observe(post, travelling);
            Observe(required, travelling);
            Observe(forbidden, travelling);
            // Shunting alongside the platform gives the crew a chance to correct a loading mistake. Only a crate that rode
            // along counts: a wagon rolling past one that still stands on the platform is not 'aboard' (LevelSmoke, L5).
            var crate = forbidden ? forbidden.FirstPiece : null;
            return crate && forbidden.AboardCount > 0 && travelling && distance > 23f * 23f &&
                (crate.position - transform.position).sqrMagnitude > 23f * 23f;
        }

        private static void Observe(ServiceCargo freight, bool travelling)
        {
            if (!freight) return;
            freight.ObserveLoadingOnServer();
            if (travelling) freight.ObserveTravelOnServer();
        }

        private ServiceCargo SpawnFreight(int type, float offset, BoxCollider destination, TrainDrive train)
        {
            var prefab = freightPrefabs[type].GetComponent<NetworkObject>();
            var item = Spawn(prefab, FreightSlot(waiting, offset), waiting.rotation);
            var body = item.GetComponent<Rigidbody>();
            // Gewone vracht is met de hand te dragen; de hijskist niet (meer dan twee handgrepen van ~550 N houden),
            // die gaat met de kraan die op deze halte klaarstaat.
            body.mass = type == HoistCrate ? HoistCrateMass : Mathf.Min(body.mass, 6f);
            var cargo = gameObject.AddComponent<ServiceCargo>();
            cargo.SetBonusCargo(body, destination, train);
            return cargo;
        }

        internal int DeliveredPost => post ? post.CountBonusDelivery() : 0;
        internal bool DeliveredRequired => required && required.CountBonusDelivery() > 0;

        internal NetworkObject Spawn(NetworkObject prefab, Vector3 position, Quaternion rotation, byte appearance = 0)
        {
            var item = Instantiate(prefab, position, rotation);
            SceneManager.MoveGameObjectToScene(item.gameObject, gameObject.scene);
            if (appearance != 0) item.GetComponent<PlaygroundPassenger>().SelectStopAppearance(appearance);
            item.Spawn(destroyWithScene: true);
            return item;
        }
    }
}
