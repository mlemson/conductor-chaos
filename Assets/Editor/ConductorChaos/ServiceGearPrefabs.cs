// Conductor Chaos — bouwt de netwerkprefabs voor de spullen op het vertrekperron (ServiceGear): jerrycan, pompslang met
// spuitmond en sneeuwschuiver. Ze komen in Resources/, zodat de server ze bij elke dienst kan neerzetten en PlaygroundHost
// ze registreert. Ontbreekt er een, dan bouwt de editor ze vanzelf na het compileren; opnieuw bouwen kan via het menu.
// Onboard Chaos: ook brandblusser en lasbrander (uit de modellen in Art/Models/Props/Chaos), de vuurbeheerder ChaosFire
// en de vlam die op een brand komt (Art/Prefabs/Chaos/Fx_FlameVisual).
using ConductorChaos.Chaos;
using ConductorChaos.Stations;
using ConductorChaos.Yard;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace ConductorChaos.EditorTools
{
    internal static class ServiceGearPrefabs
    {
        const string Folder = "Assets/Resources";
        const string MaterialDir = "Assets/Art/Materials/Environment/Station";
        const string NozzleModel = StationKitPrefabs.ModelDir + "/Props/Prop_HoseNozzle.fbx";
        const string PumpModel = StationKitPrefabs.ModelDir + "/Yard/Yard_OilPump.fbx";
        const string ChaosModels = "Assets/Art/Models/Props/Chaos";
        const string FlamePrefab = "Assets/Art/Prefabs/Chaos/Fx_FlameVisual.prefab";

        [InitializeOnLoadMethod]
        static void BuildWhenMissing() => EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (string name in ServiceGear.ResourceNames)
                if (!AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{name}.prefab")) { Build(onlyMissing: true); return; }
            foreach (string name in new[] { ChaosFire.Resource, ChaosMess.Resource, ServiceGear.MopBucketResource, ChaosCoffee.Resource,
                         ChaosCoffeeCup.Resource, ServiceGear.CoffeeCartResource })
                if (!AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{name}.prefab")) { Build(onlyMissing: true); return; }
            foreach (var luggage in ServiceGear.BigLuggage)
                if (!AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{ServiceGear.LuggagePrefix}{luggage.Name}.prefab")) { Build(onlyMissing: true); return; }
        };

        [MenuItem("Tools/Conductor Chaos/Service Gear (jerrycan, pompslang, sneeuwschuiver) bouwen")]
        static void Build() => Build(onlyMissing: false);

        // Alleen ontbrekende prefabs bouwen na het compileren: een bestaande prefab opnieuw opslaan geeft hem een nieuwe
        // GlobalObjectIdHash (netwerk-ID), wat clients met een oudere build breekt.
        static bool onlyMissingPrefabs;

        static void Build(bool onlyMissing)
        {
            onlyMissingPrefabs = onlyMissing;
            Save(Jerrycan(), ServiceGear.JerrycanResource);
            Save(Nozzle(), ServiceGear.NozzleResource);
            Save(Pusher(), ServiceGear.PusherResource);
            var flame = FlameVisual();
            Save(FireTool(ServiceGear.GearKind.Extinguisher, ServiceGear.ExtinguisherResource, "Prop_Extinguisher", "Nozzle", 4.5f, null), ServiceGear.ExtinguisherResource);
            Save(FireTool(ServiceGear.GearKind.Welder, ServiceGear.WelderResource, "Prop_Welder", "Flame", 2.5f, flame), ServiceGear.WelderResource);
            Save(FireTool(ServiceGear.GearKind.Mop, ServiceGear.MopResource, "Prop_Mop", "MopHead", 1.4f, null), ServiceGear.MopResource);
            Save(FireTool(ServiceGear.GearKind.CatchNet, ServiceGear.CatchNetResource, "Prop_CatchNet", "NetHoop", 1.2f, null), ServiceGear.CatchNetResource);
            Save(LooseProp(ServiceGear.MopBucketResource, "Prop_MopBucket", 9f), ServiceGear.MopBucketResource);
            var mess = new GameObject(ChaosMess.Resource);
            mess.AddComponent<NetworkObject>();
            mess.AddComponent<ChaosMess>().Configure(System.Array.ConvertAll(
                new[] { "Mess_CoffeePuddle", "Mess_Mud", "Mess_GoatDroppings", "Mess_Soot", "Mess_Foam", "Mess_FootprintMud", "Mess_FootprintCoffee" },
                n => AssetDatabase.LoadAssetAtPath<GameObject>($"{ChaosModels}/{n}.fbx")));
            Save(mess, ChaosMess.Resource);
            Save(CoffeePot(), ServiceGear.CoffeePotResource);
            var cup = LooseProp(ChaosCoffeeCup.Resource, "Prop_CoffeeCup", .3f);
            cup.AddComponent<ChaosCoffeeCup>();
            Save(cup, ChaosCoffeeCup.Resource);
            var cart = LooseProp(ServiceGear.CoffeeCartResource, "Prop_CoffeeCartService", 25f);
            cart.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            cart.AddComponent<ChaosCoffeeCart>().Configure(Find(cart.transform, "Tap"));
            Save(cart, ServiceGear.CoffeeCartResource);
            foreach (var luggage in ServiceGear.BigLuggage)
            {
                var item = LooseProp(ServiceGear.LuggagePrefix + luggage.Name, "Luggage_" + luggage.Name, luggage.Mass);
                if (luggage.Name == "Piano")                                  // op wieltjes: rolt, met twee man te duwen
                    foreach (var col in item.GetComponentsInChildren<Collider>()) col.sharedMaterial = RollingMaterial();
                Save(item, ServiceGear.LuggagePrefix + luggage.Name);
            }
            var coffee = new GameObject(ChaosCoffee.Resource);
            coffee.AddComponent<NetworkObject>();
            coffee.AddComponent<ChaosCoffee>().Configure(AssetDatabase.LoadAssetAtPath<GameObject>($"{ChaosModels}/Prop_CoffeeCup.fbx"));
            Save(coffee, ChaosCoffee.Resource);
            var manager = new GameObject(ChaosFire.Resource);
            manager.AddComponent<NetworkObject>();
            manager.AddComponent<ChaosFire>().Configure(flame);
            Save(manager, ChaosFire.Resource);
            Debug.Log("[ServiceGear] Prefabs gebouwd: " + string.Join(", ", ServiceGear.ResourceNames) + ", " + ChaosFire.Resource);
        }

        static GameObject Jerrycan()
        {
            var root = Root(ServiceGear.JerrycanResource, 4f);
            Part(root, PrimitiveType.Cube, "Romp", new Vector3(0f, .21f, 0f), Quaternion.identity, new Vector3(.17f, .42f, .34f), "M_Stn_Red", true);
            Part(root, PrimitiveType.Cube, "Handvat", new Vector3(0f, .45f, -.05f), Quaternion.identity, new Vector3(.05f, .05f, .2f), "M_Stn_Dark", true);
            Part(root, PrimitiveType.Cylinder, "Tuit", new Vector3(0f, .46f, .15f), Quaternion.Euler(50f, 0f, 0f), new Vector3(.04f, .06f, .04f), "M_Stn_Dark", false);
            var outlet = Point(root, "Point_WaterOut", new Vector3(0f, .5f, .2f));
            var spout = root.AddComponent<LiquidSource>();
            spout.Setup(LiquidKind.Diesel, outlet, Vector3.forward, null, null, 5f, .9f, .025f);
            root.GetComponent<ServiceGear>().Configure(ServiceGear.GearKind.Jerrycan, spout, null, null, null);
            return root;
        }

        static GameObject Nozzle()
        {
            var root = Root(ServiceGear.NozzleResource, 1.2f);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(NozzleModel);
            Transform outlet, hoseIn;
            if (model)
            {
                var nozzle = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                PrefabUtility.UnpackPrefabInstance(nozzle, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                nozzle.name = "Spuitmond";
                // BoxCollider zonder maat neemt zelf de grenzen van de mesh op hetzelfde object over; anders een kleine doos.
                var mesh = nozzle.GetComponentInChildren<MeshFilter>();
                var box = (mesh ? mesh.gameObject : nozzle).AddComponent<BoxCollider>();
                if (!mesh) box.size = new Vector3(.3f, .08f, .06f);
                outlet = Find(root.transform, "Point_WaterOut");
                hoseIn = Find(root.transform, "Point_HoseIn");
            }
            else
            {
                Debug.LogWarning("[ServiceGear] Prop_HoseNozzle ontbreekt; eenvoudige spuitmond.");
                Part(root, PrimitiveType.Cube, "Spuitmond", Vector3.zero, Quaternion.identity, new Vector3(.3f, .08f, .06f), "M_Stn_Dark", true);
                outlet = hoseIn = null;
            }
            if (!outlet) outlet = Point(root, "Point_WaterOut", new Vector3(.16f, 0f, 0f));
            if (!hoseIn) hoseIn = Point(root, "Point_HoseIn", new Vector3(-.16f, 0f, 0f));
            var spout = root.AddComponent<LiquidSource>();
            spout.Setup(LiquidKind.Diesel, outlet, Vector3.right, null, null, 6f, 1.2f, .03f);
            var pump = AssetDatabase.LoadAssetAtPath<GameObject>(PumpModel);
            if (!pump) Debug.LogWarning("[ServiceGear] Yard_OilPump ontbreekt; de slang hangt dan aan de spuitmond zelf.");
            root.GetComponent<ServiceGear>().Configure(ServiceGear.GearKind.FuelNozzle, spout, hoseIn, pump, Material("M_Stn_Dark"));
            return root;
        }

        static GameObject Pusher()
        {
            var root = Root(ServiceGear.PusherResource, 3f);
            Part(root, PrimitiveType.Cube, "Blad", new Vector3(0f, .16f, .25f), Quaternion.identity, new Vector3(.8f, .32f, .03f), "M_Stn_Metal", true);
            Vector3 from = new(0f, .2f, .23f), to = new(0f, 1f, -.6f);
            Part(root, PrimitiveType.Cylinder, "Steel", (from + to) * .5f, Quaternion.FromToRotation(Vector3.up, to - from),
                new Vector3(.035f, Vector3.Distance(from, to) * .5f, .035f), "M_Stn_WoodLight", true);
            Part(root, PrimitiveType.Cube, "Greep", to, Quaternion.identity, new Vector3(.35f, .04f, .04f), "M_Stn_Dark", true);
            root.GetComponent<ServiceGear>().Configure(ServiceGear.GearKind.SnowPusher, null, null, null, null);
            return root;
        }

        /// <summary>Vlam op een brand: het Fx_Flame-model, flakkerend, met een warm puntlicht (alleen presentatie).</summary>
        static GameObject FlameVisual()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(FlamePrefab);
            if (onlyMissingPrefabs && existing) return existing;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ChaosModels}/Fx_Flame.fbx");
            var root = new GameObject("Fx_FlameVisual");
            if (model)
            {
                var flame = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                PrefabUtility.UnpackPrefabInstance(flame, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                foreach (var r in flame.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            else Debug.LogWarning("[ServiceGear] Fx_Flame ontbreekt; bouw de chaos-props (build_station_kit.py chaos).");
            var light = new GameObject("Gloed").AddComponent<Light>();
            light.transform.SetParent(root.transform, false);
            light.transform.localPosition = new Vector3(0f, .3f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, .62f, .28f);
            light.range = 3.5f;
            light.shadows = LightShadows.None;
            root.AddComponent<ChaosFlameVisual>().Configure(light);
            EnsureFolder("Assets/Art/Prefabs/Chaos");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, FlamePrefab);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Brandblusser of lasbrander uit het model: Col_* worden botsvormen, `work` is de spuitmond/brander.</summary>
        static GameObject FireTool(ServiceGear.GearKind kind, string resource, string modelName, string work, float mass, GameObject flamePrefab)
        {
            var root = Root(resource, mass);
            if (!AddModel(root, modelName)) return root;
            var workPoint = Find(root.transform, work);
            ChaosFlameVisual torch = null;
            if (flamePrefab && workPoint)
            {
                var mount = new GameObject("Branderhouder").transform;
                mount.SetParent(workPoint, false);
                mount.localRotation = Quaternion.Euler(90f, 0f, 0f);       // +Y van de vlam wijst langs de brander (+Z)
                mount.localScale = Vector3.one * .28f;
                var flame = (GameObject)PrefabUtility.InstantiatePrefab(flamePrefab, mount);
                torch = flame.GetComponent<ChaosFlameVisual>();
                var glow = flame.GetComponentInChildren<Light>();
                if (glow) { glow.range = 2f; glow.color = new Color(.65f, .8f, 1f); }
            }
            root.GetComponent<ServiceGear>().ConfigureFireTool(kind, workPoint, torch);
            return root;
        }

        /// <summary>Koffiekan: model, greep aan het hengsel, straal koffie uit de tuit (LiquidSource, gaat open bij een kopje).</summary>
        static GameObject CoffeePot()
        {
            var root = Root(ServiceGear.CoffeePotResource, 1.1f);
            if (!AddModel(root, "Prop_CoffeePot")) return root;
            var tip = Find(root.transform, "Spout");
            var stream = root.AddComponent<LiquidSource>();
            stream.Setup(LiquidKind.Coffee, tip, new Vector3(0f, -.5f, 1f), null, null, .1f, .6f, .012f);
            root.GetComponent<ServiceGear>().ConfigurePot(tip, stream);
            return root;
        }

        /// <summary>Model onder `root`, met de Col_*-knopen als (convexe) botsvormen.</summary>
        static bool AddModel(GameObject root, string modelName)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ChaosModels}/{modelName}.fbx");
            if (!model)
            {
                Debug.LogWarning($"[ServiceGear] {modelName} ontbreekt; bouw de chaos-props (build_station_kit.py chaos).");
                return false;
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (var t in instance.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Col_")) continue;
                if (t.TryGetComponent<MeshRenderer>(out var mr)) Object.DestroyImmediate(mr);
                if (t.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh)
                {
                    var col = t.gameObject.AddComponent<MeshCollider>();
                    col.convex = true;
                    col.sharedMesh = mf.sharedMesh;
                    Object.DestroyImmediate(mf);
                }
            }
            return true;
        }

        /// <summary>Los netwerkvoorwerp zonder gedrag (de dweilemmer): duwen, trekken, omgooien.</summary>
        static GameObject LooseProp(string name, string modelName, float mass)
        {
            var root = new GameObject(name);
            var body = root.AddComponent<Rigidbody>();
            body.mass = mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            root.AddComponent<NetworkObject>();
            root.AddComponent<NetworkTransform>();
            root.AddComponent<NetworkRigidbody>();
            AddModel(root, modelName);
            return root;
        }

        static PhysicsMaterial RollingMaterial()
        {
            const string path = "Assets/Art/Prefabs/Chaos/PM_Rolling.physicMaterial";
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material) return material;
            EnsureFolder("Assets/Art/Prefabs/Chaos");
            material = new PhysicsMaterial("Rollend") { dynamicFriction = .08f, staticFriction = .12f,
                frictionCombine = PhysicsMaterialCombine.Minimum };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        static GameObject Root(string name, float mass)
        {
            var root = new GameObject(name);
            var body = root.AddComponent<Rigidbody>();
            body.mass = mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            root.AddComponent<NetworkObject>();
            root.AddComponent<NetworkTransform>();
            root.AddComponent<NetworkRigidbody>();
            root.AddComponent<ServiceGear>();
            return root;
        }

        static void Part(GameObject root, PrimitiveType shape, string name, Vector3 position, Quaternion rotation, Vector3 scale, string material, bool collide)
        {
            var part = GameObject.CreatePrimitive(shape);
            part.name = name;
            part.transform.SetParent(root.transform, false);
            part.transform.SetLocalPositionAndRotation(position, rotation);
            part.transform.localScale = scale;
            if (!collide) Object.DestroyImmediate(part.GetComponent<Collider>());
            var look = Material(material);
            if (look) part.GetComponent<Renderer>().sharedMaterial = look;
        }

        static Transform Point(GameObject root, string name, Vector3 position)
        {
            var point = new GameObject(name).transform;
            point.SetParent(root.transform, false);
            point.localPosition = position;
            return point;
        }

        static Material Material(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialDir}/{name}.mat");
            if (!material) Debug.LogWarning($"[ServiceGear] Materiaal {name} ontbreekt.");
            return material;
        }

        static void Save(GameObject root, string name)
        {
            if (!(onlyMissingPrefabs && AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{name}.prefab")))
                PrefabUtility.SaveAsPrefabAsset(root, $"{Folder}/{name}.prefab");
            Object.DestroyImmediate(root);
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var hit = Find(child, name);
                if (hit) return hit;
            }
            return null;
        }
    }
}
