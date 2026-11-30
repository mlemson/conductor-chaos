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
        private const int AnimalsPerRun = 2;
        private static readonly float[] AlongOffsets = { -3f, -5f, 3f, 5f, -7f, 7f, 0f, -1.5f, 1.5f, -9f, 9f };
        private static readonly float[] AcrossOffsets = { .55f, 0f, 1.1f, -.45f };
        private readonly List<PlaygroundAnimal> animals = new(AnimalsPerRun);
        private readonly HashSet<PlaygroundAnimal> travelled = new();
        private readonly TrainDrive train;

        private ServiceAnimalTransport(TrainDrive train) => this.train = train;
        internal static ServiceAnimalTransport Spawn(ServiceStation departure, TrainDrive train, NetworkManager network)
        {
            var platform = departure.Platform;
            if (!platform) return null;
            var (prefabName, carryMass) = departure.gameObject.scene.name switch
            {
                ServiceRun.FirstLevelScene => ("Cow", 14f),
                ServiceRun.SecondLevelScene or ServiceRun.ThirdLevelScene or ServiceRun.FourthLevelScene or
                    ServiceRun.FifthLevelScene => ("Sheep", 11f),
                ServiceRun.SixthLevelScene or ServiceRun.SeventhLevelScene => ("Bison_Calf", 13f),
                _ => (null, 0f)
            };
            if (prefabName == null) return null;
            var transport = new ServiceAnimalTransport(train);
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
            foreach (float acrossOffset in AcrossOffsets)
                foreach (float alongOffset in AlongOffsets)
                {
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
                    if (transport.animals.Count == AnimalsPerRun) return transport;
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
            wagon && wagon.TryGetComponent<ServiceFreightWagon>(out var freight) && freight.Kind == WagonKind.Flatbed &&
            ServiceStation.Contains(freight.LoadArea, feet + Vector3.up * .18f) ? freight : null;
    }
}
