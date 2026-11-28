// Conductor Chaos — crew-garderobe en briefing (Grand Whistleton).
// * Setup Crew Wardrobe: vult Resources/CrewWardrobe.asset (skins conducteur, monteur, stoker + vijf extraatjes uit
//   CrewAccessories.fbx) en zet CrewOutfit op de spelersprefab (Assets/Playground/RemotePlayer.prefab).
// * DressBriefing (vanuit GrandStationBuilder.BuildStation): maakt de tenues aan het kledingrek grijpbaar
//   (CrewWardrobeRack), legt extraatjes op de tafel en in twee kluisjes (CrewAccessoryPickup) en zet de stationschef
//   met tekstballonnen (BriefingSpeaker) op het podium.
using System.Linq;
using ConductorChaos.Characters;
using ConductorChaos.Playground;
using ConductorChaos.Stations;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ConductorChaos.EditorTools
{
    internal sealed class RegularCoatRackBake : IProcessSceneWithReport
    {
        public int callbackOrder => 10;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (!ServiceRun.IsServiceScene(scene.name)) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var node in root.GetComponentsInChildren<Transform>())
                {
                    if (node.name == "BriefingRoom" && node.parent && node.parent.Find("Spot_Lockers"))
                        AddGrabZone(node, true);
                    else if (node.name.StartsWith("Prop_CoatStand") && node.Find("Mesh"))
                        AddGrabZone(node, false);
                }
        }

        private static void AddGrabZone(Transform parent, bool onWall)
        {
            const string name = "Conducteurstenue · greep";
            if (parent.Find(name)) return;
            var zone = new GameObject(name, typeof(BoxCollider), typeof(CrewUniformPickup));
            zone.transform.SetParent(parent, false);
            // coat_rack_wall is baked into BriefingRoom. Its original x-axis is mirrored on FBX import.
            zone.transform.localPosition = onWall ? new Vector3(-4.54f, 2.12f, -1.85f) : new Vector3(0f, 1.18f, 0f);
            zone.transform.localRotation = onWall ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
            var reach = zone.GetComponent<BoxCollider>();
            reach.isTrigger = true;
            reach.center = onWall ? new Vector3(0f, 0f, .24f) : Vector3.zero;
            reach.size = onWall ? new Vector3(1.10f, .76f, .44f) : new Vector3(.56f, .76f, .56f);
            zone.GetComponent<CrewUniformPickup>().Configure(onWall);
        }
    }

    public static class CrewWardrobeSetup
    {
        const string CatalogPath = "Assets/Resources/CrewWardrobe.asset";
        const string PlayerPrefab = "Assets/Playground/RemotePlayer.prefab";
        const string Characters = "Assets/Art/Models/Characters";

        [MenuItem("Conductor Chaos/Briefing/Setup Crew Wardrobe")]
        public static void Setup()
        {
            EnsureCatalog();
            EnsurePlayerPrefab();
        }

        public static CrewWardrobeCatalog EnsureCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<CrewWardrobeCatalog>(CatalogPath);
            if (!catalog)
            {
                catalog = ScriptableObject.CreateInstance<CrewWardrobeCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            CrewWardrobeCatalog.Skin Skin(string label, string model) => new()
                { label = label, model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Characters}/{model}/{model}.fbx") };
            CrewWardrobeCatalog.Accessory Acc(string label, string node, CrewWardrobeCatalog.Slot slot) => new()
                { label = label, node = node, slot = slot };
            catalog.Configure(
                new[] { Skin("Conducteur", "Conductor"), Skin("Monteur", "RailMechanic"), Skin("Stoker", "Stoker") },
                AssetDatabase.LoadAssetAtPath<GameObject>($"{Characters}/CrewAccessories/CrewAccessories.fbx"),
                new[]
                {
                    Acc("Hoge hoed", "Acc_TopHat", CrewWardrobeCatalog.Slot.Head),
                    Acc("Strohoed", "Acc_StrawHat", CrewWardrobeCatalog.Slot.Head),
                    Acc("Zonnebril", "Acc_Sunglasses", CrewWardrobeCatalog.Slot.Face),
                    Acc("Snor", "Acc_Mustache", CrewWardrobeCatalog.Slot.Face),
                    Acc("Vlinderdas", "Acc_Bowtie", CrewWardrobeCatalog.Slot.Neck),
                    Acc("Conducteurspet", "Cap", CrewWardrobeCatalog.Slot.Head),
                    Acc("Monteurshelm", "Helmet", CrewWardrobeCatalog.Slot.Head),
                    Acc("Stokersmuts", "Beanie", CrewWardrobeCatalog.Slot.Head),
                });
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }

        public static void EnsurePlayerPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                if (!root.GetComponent<CrewOutfit>()) root.AddComponent<CrewOutfit>();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>Kleedt de briefingruimte aan in een (nog niet opgeslagen) stationsopbouw.</summary>
        public static void DressBriefing(Transform station)
        {
            var catalog = EnsureCatalog();
            var props = station.Find("Props");
            var arch = station.Find("Architecture");
            if (!props || !arch) return;

            // kledingrek: tenues worden vaste lijven die je kunt vastpakken; volgorde = skins in de catalogus
            var rack = props.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("Prop_CrewWardrobe"));
            if (rack)
            {
                var hangers = new[] { "Outfit_Conductor", "Outfit_Engineer", "Outfit_Stoker" }
                    .Select(n => rack.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n))
                    .Select(t => t ? Kinematic(t.gameObject) : null).ToArray();
                var component = rack.GetComponent<CrewWardrobeRack>();
                if (!component) component = rack.gameObject.AddComponent<CrewWardrobeRack>();
                component.Configure(hangers);
            }

            // tafel met extraatjes: hoge hoed en zonnebril (de hoeden zijn te breed voor meer op één tafel)
            var table = props.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("Prop_AccessoryTable"));
            if (table)
            {
                string[] onTable = { "Acc_TopHat", "Acc_Sunglasses" };
                for (int k = 0; k < onTable.Length; k++)
                {
                    var spot = table.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == $"Spot_Item_{k + 1}");
                    if (spot) Pickup(catalog, catalog.IndexOf(onTable[k]), props, spot.position, table.rotation);
                }
            }

            // twee kluisjes in de briefing: vlinderdas en snor op de bodem achter deurtje 2
            // briefing ligt in de linkervleugel van de bron = Unity x > 12 (de import spiegelt x)
            var briefingLockers = props.Cast<Transform>()
                .Where(t => t.name.StartsWith("Prop_Lockers") && station.InverseTransformPoint(t.position).x > 12f)
                .OrderBy(t => t.position.x).ToArray();
            if (briefingLockers.Length >= 2)
            {
                // kast: 4 vakken van 0,46 m (bron-x -0,69, -0,23, ...; Unity spiegelt x), bodem 0,13, plank 1,18
                Pickup(catalog, catalog.IndexOf("Acc_Bowtie"), props, briefingLockers[0].TransformPoint(new Vector3(0.23f, 0.15f, -0.02f)),
                    briefingLockers[0].rotation);
                Pickup(catalog, catalog.IndexOf("Acc_Mustache"), props, briefingLockers[1].TransformPoint(new Vector3(0.23f, 0.15f, -0.02f)),
                    briefingLockers[1].rotation);
            }
            // strohoed vergeten op de achterste bank van de briefing (zitting 0,48 m: binnen handbereik; de kaarttafel
            // is met 0,92 m te hoog voor de crew)
            var bench = props.Cast<Transform>()
                .Where(t => t.name.StartsWith("Prop_Bench") && station.InverseTransformPoint(t.position).x > 12f)
                .OrderByDescending(t => station.InverseTransformPoint(t.position).z)
                .ThenBy(t => station.InverseTransformPoint(t.position).x).FirstOrDefault();
            if (bench)
            {
                Pickup(catalog, catalog.IndexOf("Acc_StrawHat"), props, bench.TransformPoint(new Vector3(0.45f, 0.49f, -0.02f)), bench.rotation);
            }

            // stationschef op het podium, kijkt naar de banken
            var podium = arch.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("GS_Podium"));
            var speakerSpot = podium ? podium.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Spot_Speaker") : null;
            var master = AssetDatabase.LoadAssetAtPath<GameObject>($"{Characters}/StationMaster/StationMaster.fbx");
            if (speakerSpot && master)
            {
                var boss = (GameObject)PrefabUtility.InstantiatePrefab(master, props);
                boss.name = "Stationschef (briefing)";
                boss.transform.SetPositionAndRotation(speakerSpot.position, podium.rotation);
                var face = boss.GetComponent<CharacterFace>();
                if (!face) face = boss.AddComponent<CharacterFace>();
                face.CaptureFromModel();
                boss.AddComponent<BriefingSpeaker>();
                var capsule = boss.AddComponent<CapsuleCollider>();
                capsule.center = new Vector3(0f, 0.62f, 0f);
                capsule.height = 1.24f;
                capsule.radius = 0.3f;
            }
        }

        static Rigidbody Kinematic(GameObject go)
        {
            var body = go.GetComponent<Rigidbody>();
            if (!body) body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            // De handen grijpen alleen lijven onder een gespawnd servereigen NetworkObject (TryGripCast); vast object
            // in de scène, dus geen NetworkTransform nodig.
            if (!go.GetComponent<NetworkObject>()) go.AddComponent<NetworkObject>();
            return body;
        }

        static void Pickup(CrewWardrobeCatalog catalog, int index, Transform parent, Vector3 floor, Quaternion rotation)
        {
            var node = index >= 0 ? catalog.AccessoryNode(index) : null;
            if (!node) return;
            var root = new GameObject("Extra_" + catalog.AccessoryAt(index).label);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(floor, rotation);
            var visual = Object.Instantiate(node.gameObject, root.transform, false);
            visual.name = node.name;
            visual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            // zet het ding met zijn onderkant op de plek (de knoop staat in lijfcoördinaten op hoofdhoogte)
            var rs = visual.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            visual.transform.position += floor - new Vector3(b.center.x, b.min.y, b.center.z) + Vector3.up * 0.005f;
            b.center += floor - new Vector3(b.center.x, b.min.y, b.center.z);
            var box = root.AddComponent<BoxCollider>();
            box.center = root.transform.InverseTransformPoint(b.center) + Vector3.up * 0.005f;
            box.size = Quaternion.Inverse(rotation) * b.size;
            // minstens een handvol groot: snor en vlinderdas zijn anders te klein om met de korte grijpcast te raken
            box.size = Vector3.Max(new Vector3(Mathf.Abs(box.size.x), Mathf.Abs(box.size.y), Mathf.Abs(box.size.z)) + Vector3.one * 0.06f,
                Vector3.one * 0.2f);
            Kinematic(root);
            root.AddComponent<CrewAccessoryPickup>().Configure(index);
        }
    }
}
