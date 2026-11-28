using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Playground
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class CrewUniformPickup : MonoBehaviour
    {
        [SerializeField] private bool wallMounted;
        private BoxCollider grabZone;

        public void Configure(bool onWall) => wallMounted = onWall;

        private void Awake() => grabZone = GetComponent<BoxCollider>();

        private void FixedUpdate()
        {
            var network = NetworkManager.Singleton;
            if (!network || !network.IsServer) return;
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
            {
                if (!player || !player.IsSpawned ||
                    (wallMounted && transform.InverseTransformPoint(player.transform.position).z <= 0f) ||
                    !player.IsReachingFor(grabZone, .23f) || !player.TryGetComponent<CrewOutfit>(out var outfit)) continue;
                outfit.ServerWearSkin(0, useUniformHat: true);
            }
        }
    }
}
