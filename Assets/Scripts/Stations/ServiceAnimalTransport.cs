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
        private const int SheepPerRun = 2;
        private static readonly float[] PlatformOffsets = { -3f, -5f, 3f, 5f, -7f, 7f, 0f };
        private readonly List<PlaygroundAnimal> sheep = new(SheepPerRun);
        private readonly HashSet<PlaygroundAnimal> travelled = new();
        private readonly TrainDrive train;

        private ServiceAnimalTransport(TrainDrive train) => this.train = train;
        internal int Target => sheep.Count;

        internal static ServiceAnimalTransport Spawn(ServiceStation departure, TrainDrive train, NetworkManager network)
        {
            var platform = departure.Platform;
            if (!platform) return null;
            var transport = new ServiceAnimalTransport(train);
            GameObject prefab = null;
            foreach (var entry in network.NetworkConfig.Prefabs.Prefabs)
                if (entry.Prefab && entry.Prefab.name == "Sheep" && entry.Prefab.GetComponent<PlaygroundAnimal>())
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
            Physics.SyncTransforms();
            foreach (float offset in PlatformOffsets)
            {
                Vector3 point = center + along * offset + across * .55f;
                if (!Physics.Raycast(point + Vector3.up * 1.4f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore) ||
                    hit.rigidbody || hit.normal.y < .8f || !ServiceStation.Contains(platform, hit.point + Vector3.up * .4f))
                    continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * .36f, hit.point + Vector3.up * .76f, .32f, ~0, QueryTriggerInteraction.Ignore))
                    continue;
                var instance = Object.Instantiate(prefab, hit.point + Vector3.up * .04f, Quaternion.LookRotation(-across, Vector3.up));
                var animal = instance.GetComponent<PlaygroundAnimal>();
                animal.PrepareForTransport();
                instance.GetComponent<NetworkObject>().Spawn(true);
                transport.sheep.Add(animal);
                if (transport.Target == SheepPerRun) break;
                Physics.SyncTransforms();
            }
            return transport.Target > 0 ? transport : null;
        }

        internal int Count(bool requireTravel)
        {
            int count = 0;
            foreach (var animal in sheep)
            {
                if (!animal || !animal.IsSpawned) continue;
                foreach (var wagon in train.CoupledWagons)
                {
                    if (!OnDeck(wagon, animal.transform.position)) continue;
                    if (train.ServiceSpeed >= .22f) travelled.Add(animal);
                    if (!requireTravel || travelled.Contains(animal)) count++;
                    break;
                }
            }
            return count;
        }

        internal static ServiceFreightWagon OnDeck(Rigidbody wagon, Vector3 feet) =>
            wagon && wagon.TryGetComponent<ServiceFreightWagon>(out var freight) && freight.Kind == WagonKind.Flatbed &&
            ServiceStation.Contains(freight.LoadArea, feet + Vector3.up * .18f) ? freight : null;
    }
}
