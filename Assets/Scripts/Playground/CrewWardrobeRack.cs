// Conductor Chaos — kledingrek in de briefingruimte: pak een tenue (Outfit_Conductor/Engineer/Stoker) vast en je
// draagt die skin, in elk level (CrewOutfit onthoudt het). De volgorde van `outfits` = de skins in de garderobe.
// Server ziet de greep en zet de skin; de hangers zijn vaste (kinematische) lijven zonder eigen netwerkstate.
using ConductorChaos.Characters;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Playground
{
    public sealed class CrewWardrobeRack : MonoBehaviour
    {
        [SerializeField] private Rigidbody[] outfits = System.Array.Empty<Rigidbody>();
        private static readonly string[] ShelfHeadwear = { "Cap", "Helmet", "Beanie" };
        private readonly (BoxCollider target, int accessory)[] headwear = new (BoxCollider, int)[ShelfHeadwear.Length];

        public void Configure(Rigidbody[] hangers) => outfits = hangers;

        private void Awake()
        {
            var catalog = CrewWardrobeCatalog.Load();
            if (!catalog) return;
            for (int i = 0; i < headwear.Length && i < outfits.Length; i++)
            {
                int accessory = catalog.IndexOf(ShelfHeadwear[i]);
                if (!outfits[i] || accessory < 0) continue;
                var spot = new GameObject(ShelfHeadwear[i] + " · greep").transform;
                spot.SetParent(transform, false);
                // The hats sit above arm height, directly over their matching hangers.
                spot.localPosition = transform.InverseTransformPoint(outfits[i].position) + Vector3.down * .32f;
                var zone = spot.gameObject.AddComponent<BoxCollider>();
                zone.isTrigger = true;
                zone.size = new Vector3(.50f, .44f, .90f);
                headwear[i] = (zone, accessory);
            }
        }

        private void FixedUpdate()
        {
            var network = NetworkManager.Singleton;
            if (!network || !network.IsServer) return;
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
            {
                if (!player || !player.IsSpawned || !player.TryGetComponent<CrewOutfit>(out var outfit)) continue;
                if (TryWearHeadwear(player, outfit)) continue;
                for (int skin = 0; skin < outfits.Length; skin++)
                    if (outfits[skin] && player.TryGetControlHand(outfits[skin], out _, out _, out _))
                    {
                        outfit.ServerWearSkin(skin);
                        break;
                    }
            }
        }

        private bool TryWearHeadwear(PlaygroundPlayer player, CrewOutfit outfit)
        {
            // Looking up separates reaching for a hat from grabbing an outfit below it.
            if (player.CabAimForward.y < .38f) return false;
            foreach (var (target, accessory) in headwear)
            {
                if (!player.IsReachingFor(target, .20f)) continue;
                outfit.ServerWearAccessory(accessory);
                return true;
            }
            return false;
        }
    }
}
