using System.Collections.Generic;
using ConductorChaos.Animals;
using ConductorChaos.Depot;
using ConductorChaos.Playground;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Stations
{
    internal sealed class ServiceAnimalTransport
    {
        private const int MaxAnimals = 3;
        internal enum Species { Cow, Sheep, BisonCalf }
        private static readonly float[] AlongOffsets = { -3f, -5f, 3f, 5f, -7f, 7f, 0f, -1.5f, 1.5f, -9f, 9f };
        private static readonly float[] AcrossOffsets = { .55f, 0f, 1.1f, -.45f };
        private readonly List<PlaygroundAnimal> animals = new(MaxAnimals);
        private readonly HashSet<PlaygroundAnimal> travelled = new();
        private readonly TrainDrive train;

        internal int Count => animals.Count;
        internal Species AnimalSpecies { get; }

        private ServiceAnimalTransport(TrainDrive train, Species species)
        {
            this.train = train;
            AnimalSpecies = species;
        }

        internal static int TicketsPerAnimal(int count) => count switch { 1 => 150, 2 => 80, 3 => 55, _ => 0 };
        internal static bool CanCarry(WagonKind kind) => kind is WagonKind.Cattle or WagonKind.Flatbed;
        internal static ServiceAnimalTransport Spawn(ServiceStation departure, TrainDrive train, NetworkManager network)
        {
            var platform = departure.Platform;
            if (!platform) return null;
            var scene = departure.gameObject.scene.name;
            if (!ServiceRun.IsServiceScene(scene)) return null;
            var species = scene switch
            {
                ServiceRun.SixthLevelScene or ServiceRun.SeventhLevelScene => Species.BisonCalf,
                ServiceRun.ThirdLevelScene or ServiceRun.FourthLevelScene => Species.Sheep,
                _ => Random.value < .5f ? Species.Cow : Species.Sheep
            };
            var (prefabName, carryMass) = species switch
            {
                Species.Cow => ("Cow", 14f),
                Species.Sheep => ("Sheep", 11f),
                _ => ("Bison_Calf", 13f)
            };
            int requested = Random.Range(1, MaxAnimals + 1);
            // More trips for a larger group, with lighter animals on each trip.
            carryMass *= requested switch { 1 => 1.15f, 3 => .8f, _ => 1f };
            var transport = new ServiceAnimalTransport(train, species);
            GameObject prefab = null;
            foreach (var entry in network.NetworkConfig.Prefabs.Prefabs)
                if (entry.Prefab && entry.Prefab.name == prefabName && entry.Prefab.GetComponent<PlaygroundAnimal>())
                {
                    prefab = entry.Prefab;
                    break;
                }
            if (!prefab) return null;

            Transform frame = platform.transform;
            bool longX = platform.size.x >= platform.size.z;
            Vector3 along = longX ? frame.right : frame.forward;
            Vector3 across = longX ? frame.forward : frame.right;
            Vector3 center = frame.TransformPoint(platform.center);
            if (Vector3.Dot(train.ServiceRailPosition - center, across) > 0f) across = -across;
            var facing = Quaternion.LookRotation(-across, Vector3.up);
            var clearance = new Vector3(.4f, .49f, .73f);
            Physics.SyncTransforms();
            int start = Random.Range(0, AlongOffsets.Length);
            foreach (float acrossOffset in AcrossOffsets)
                for (int i = 0; i < AlongOffsets.Length; i++)
                {
                    float alongOffset = AlongOffsets[(start + i) % AlongOffsets.Length];
                    Vector3 point = center + along * alongOffset + across * acrossOffset;
                    if (!Physics.Raycast(point + Vector3.up * 1.4f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore) ||
                        hit.rigidbody || hit.normal.y < .8f || !ServiceStation.Contains(platform, hit.point + Vector3.up * .4f) ||
                        Physics.CheckBox(hit.point + Vector3.up * .54f, clearance, facing, ~0, QueryTriggerInteraction.Ignore))
                        continue;
                    var instance = Object.Instantiate(prefab, hit.point + Vector3.up * .04f, facing);
                    var animal = instance.GetComponent<PlaygroundAnimal>();
                    animal.PrepareForTransport(platform, carryMass);
                    instance.GetComponent<NetworkObject>().Spawn(true);
                    transport.animals.Add(animal);
                    if (transport.animals.Count == requested) return transport;
                    Physics.SyncTransforms();
                }
            return transport.animals.Count > 0 ? transport : null;
        }

        internal void ObserveTravel()
        {
            foreach (var animal in animals)
                if (IsAboard(animal)) travelled.Add(animal);
        }

        internal int CountDelivered()
        {
            int count = 0;
            foreach (var animal in travelled)
                if (IsAboard(animal)) count++;
            return count;
        }

        private bool IsAboard(PlaygroundAnimal animal)
        {
            if (!animal || !animal.IsSpawned) return false;
            foreach (var wagon in train.CoupledWagons)
                if (OnDeck(wagon, animal.transform.position)) return true;
            return false;
        }

        internal static ServiceFreightWagon OnDeck(Rigidbody wagon, Vector3 feet) =>
            wagon && wagon.TryGetComponent<ServiceFreightWagon>(out var freight) && CanCarry(freight.Kind) &&
            ServiceStation.Contains(freight.LoadArea, feet + Vector3.up * .18f) ? freight : null;
    }
}
