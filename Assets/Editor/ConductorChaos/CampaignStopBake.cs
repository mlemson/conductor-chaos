using System.Collections.Generic;
using System.Linq;
using ConductorChaos.Nature;
using ConductorChaos.Stations;
using ConductorChaos.Track;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using static ConductorChaos.EditorTools.CampaignLevelBake;

namespace ConductorChaos.EditorTools
{
    internal sealed class CampaignStopBake : IProcessSceneWithReport
    {
        private const string StationAssets = "Assets/Art/Prefabs/Station/";
        private const string Materials = "Assets/Art/Materials/Environment/Station/";
        private const string ContainerName = "Tussenhaltes";

        private HighlandProps kit;
        public int callbackOrder => 20;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            string[] names = scene.name switch
            {
                ServiceRun.SecondLevelScene => new[] { "Kloofzicht" },
                ServiceRun.ThirdLevelScene => new[] { "Bergweide", "Windkam" },
                ServiceRun.FourthLevelScene => new[] { "Sneeuwzicht", "IJsdal" },
                ServiceRun.FifthLevelScene => new[] { "Beukenwacht" },
                ServiceRun.SixthLevelScene => new[] { "Bizonvlakte" },
                ServiceRun.SeventhLevelScene => new[] { "Windmolenput", "Mijnkamp" },
                _ => null
            };
            if (names == null && scene.name != ServiceRun.FirstLevelScene) return;
            var roots = scene.GetRootGameObjects();
            if (roots.Any(root => root.name == ContainerName)) return;
            var routeRoot = roots.FirstOrDefault(root => root.name == "Spoor · route");
            var run = roots.SelectMany(root => root.GetComponentsInChildren<ServiceRun>()).FirstOrDefault();
            var terrain = roots.SelectMany(root => root.GetComponentsInChildren<Terrain>()).FirstOrDefault();
            if (run) Arrival(scene, run.Arrival, terrain);
            if (names == null) return;
            var ticketing = roots.SelectMany(root => root.GetComponentsInChildren<ServiceTickets>()).FirstOrDefault();
            if (!routeRoot || !run || !ticketing || !ticketing.BoardingApproach) return;

            var route = new List<TrackPiece>();
            foreach (Transform child in routeRoot.transform)
            {
                if (child.name.EndsWith(" · zijspoor") || !child.TryGetComponent<TrackPiece>(out var piece) || !piece.HasSockets) continue;
                if (child.TryGetComponent<TrackSwitch>(out var junction))
                    piece = junction.IsDiverging ? junction.Straight : junction.Diverge;
                if (piece) route.Add(piece);
            }
            if (route.Count < 3) return;
            float length = route.Sum(piece => piece.Length);
            var container = new GameObject(ContainerName);
            SceneManager.MoveGameObjectToScene(container, scene);
            var boardingApproach = ticketing.BoardingApproach;
            var boardingAxis = boardingApproach.localPosition;
            boardingAxis.z = -1.30f;
            var departureRail = boardingApproach.parent.TransformPoint(boardingAxis);
            var departureForward = route[0].StartDirection;
            float doorSide = Mathf.Sign(Vector3.Dot(ticketing.BoardingApproach.position - departureRail,
                Vector3.Cross(Vector3.up, departureForward)));
            var exclusions = roots.SelectMany(root => root.GetComponentsInChildren<CampaignShortcut>()).Select(x => x.Switch.transform.position)
                .Concat(roots.SelectMany(root => root.GetComponentsInChildren<Yard.LiquidSource>())
                    .Where(x => x.name == "Yard_WaterTower").Select(x => x.transform.position)).ToArray();
            var bypassed = BypassedTrack(scene);

            float last = 0f;
            for (int i = 0; i < names.Length; i++)
            {
                float target = length * (i + 1) / (names.Length + 1);
                float limit = i == names.Length - 1 ? length - 95f : target + length / (2 * (names.Length + 1));
                if (!FindLocation(route, terrain, doorSide, Mathf.Max(95f, last + 120f), limit, target, exclusions, bypassed,
                        out var rail, out var forward, out float distance))
                {
                    Debug.LogError($"[Tussenhaltes] Geen geschikte perronlocatie voor {names[i]} in {scene.name}.");
                    continue;
                }

                last = distance;
                BuildStop(container.transform, names[i], rail, forward, doorSide, terrain, scene.name == ServiceRun.FourthLevelScene);
                Sample(route, distance - 38f, out var approach, out var direction);
                Sign(container.transform, terrain, approach, direction, $"HALTE {names[i].ToUpperInvariant()}");
                Debug.Log($"[Tussenhaltes] {scene.name}: {names[i]} op {distance:F0}/{length:F0} m.");
            }
        }

        // Use the stop frame so the same layout follows the curves at all seven terminals.
        // +X points back along the train, +Z faces the rails from the platform.
        private void Arrival(Scene scene, ServiceStation station, Terrain terrain)
        {
            if (!station || !station.TrainStop) return;
            var stop = station.TrainStop;
            var deck = new GameObject("Aankomstperron").transform;
            deck.SetParent(station.transform, false);
            deck.SetPositionAndRotation(stop.transform.TransformPoint(stop.center), stop.transform.rotation);

            // Seven flat six-metre kit sections. Exclude both staircases, the track and the ground below.
            if (!station.Platform)
            {
                var zone = deck.gameObject.AddComponent<BoxCollider>();
                zone.isTrigger = true;
                zone.center = new Vector3(10f, .8f, -3.4f);
                zone.size = new Vector3(42f, 1.7f, 3.5f);
                var serialized = new SerializedObject(station);
                serialized.FindProperty("platform").objectReferenceValue = zone;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            // Keep the entire work area by the doors, luggage marks and crane clear (X = 4..21).
            NameBoard(deck, station.StationName, deck.TransformPoint(-7.3f, 0, -4.65f), -deck.forward);
            NameBoard(deck, station.StationName, deck.TransformPoint(28.3f, 0, -4.65f), -deck.forward);
            foreach (float x in new[] { -9.9f, 2.5f, 21.7f, 30.5f })
                Fixture(deck, "lamp", new Vector3(x, 0, -4.76f));
            Fixture(deck, "bench", new Vector3(-3.7f, 0, -4.46f));
            Fixture(deck, "bench", new Vector3(24.6f, 0, -4.46f));

            bool snow = scene.name is ServiceRun.ThirdLevelScene or ServiceRun.FourthLevelScene;
            bool desert = scene.name is ServiceRun.SixthLevelScene or ServiceRun.SeventhLevelScene;
            if (!snow && !desert)
            {
                Fixture(deck, "planter", new Vector3(-1.6f, 0, -4.54f));
                Fixture(deck, "planter", new Vector3(26.4f, 0, -4.54f));
            }
            if (!terrain) return;
            void Yard(string key, float x, float z, float yaw, float size)
            {
                Vector3 p = deck.TransformPoint(x, 0f, z);
                p.y = Ground(terrain, p, p.y - 1f) - .06f;
                Fixture(deck, key, deck.InverseTransformPoint(p), yaw, size);
            }

            // Break the silhouette beyond the two stair landings without masking the building.
            string tree = scene.name switch
            {
                ServiceRun.FirstLevelScene => "willow",
                ServiceRun.SecondLevelScene => "pine",
                ServiceRun.FifthLevelScene => "beech",
                _ => snow ? "snowPine" : "cactus"
            };
            string low = snow ? "snowRock" : desert ? "agave" : "blossom";
            Yard(tree, -9, -10, 25, 1.3f);
            Yard(tree, -5, -12, 144, .88f);
            Yard(low, -7, -7.3f, 30, 1.13f);
            Yard(low, -5.3f, -7.7f, 125, .82f);
            Yard(tree, 26, -10.5f, 90, 1.1f);
            Yard(low, 27.7f, -7.7f, 15, 1f);
            Yard(low, 23.8f, -8, 67, 1.25f);
            // The roadside landmark identifies the destination before the name comes into view.
            switch (scene.name)
            {
                case ServiceRun.FirstLevelScene:
                    Yard("cottage", 19, -13, -12, .8f);
                    break;
                case ServiceRun.SecondLevelScene:
                    Yard("crags", -1, -14, 37, .88f);
                    Yard("fir", 22, -13, 30, 1.32f);
                    break;
                case ServiceRun.ThirdLevelScene:
                    Yard("frostFir", 21, -11, 80, 1.4f);
                    Yard("frostFir", 23, -14, 90, 1.7f);
                    break;
                case ServiceRun.FourthLevelScene:
                    Yard("cabin", -1.5f, -12, 14, 1.15f);
                    break;
                case ServiceRun.FifthLevelScene:
                    Yard("log", -2, -8, 18, 1.1f);
                    Yard("birch", -1, -11, 25, 1.32f);
                    break;
                case ServiceRun.SixthLevelScene:
                    Yard("mill", -2.6f, -11, 22, 1.04f);
                    Yard("boulder", -3, -8, 32, .9f);
                    break;
                case ServiceRun.SeventhLevelScene:
                    Yard("hoist", -1.3f, -11, -16, 1.27f);
                    Yard("ore", -3, -8, 32, 1.15f);
                    break;
            }
            if (snow) Yard("drift", -2f, -6.9f, 14, 1.1f);
        }

        // Reuse the kit's static meshes and hitboxes, without spawning loose networked furniture.
        private void Fixture(Transform parent, string key, Vector3 position, float angle = 0f, float size = 1f)
        {
            if (!kit) kit = AssetDatabase.LoadAssetAtPath<HighlandProps>("Assets/Resources/HighlandProps.asset");
            var model = kit ? System.Array.Find(kit.models, item => item.key == key) : null;
            if (model == null || !HighlandProps.PlaceModel(model, parent, position, angle, size))
                throw new BuildFailedException($"Stationsmodel {key} ontbreekt in {parent.gameObject.scene.name}.");
        }

        private static bool FindLocation(List<TrackPiece> route, Terrain terrain, float side, float earliest, float latest, float target,
            Vector3[] exclusions, HashSet<TrackPiece> bypassed, out Vector3 rail, out Vector3 forward, out float bestDistance)
        {
            rail = forward = default;
            bestDistance = 0f;
            float traveled = 0f, best = float.PositiveInfinity;
            foreach (var piece in route)
            {
                float half = piece.Length * .5f;
                float distance = traveled + half;
                traveled += piece.Length;
                if (distance < earliest || distance > latest || !piece.name.Contains("Straight") || bypassed.Contains(piece) ||
                    piece.name.Contains("tunnel") || piece.name.Contains("voorportaal")) continue;

                piece.Evaluate(.5f, out var center, out var direction);
                if (Mathf.Abs(direction.y) > .12f || Mathf.Abs(piece.TurnDegrees) > 5f ||
                    exclusions.Any(p => (p - center).sqrMagnitude < 46f * 46f)) continue;
                var along = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
                var across = Vector3.Cross(Vector3.up, along) * side;
                float unevenness = 0f;
                bool fits = true;
                for (int end = -1; end <= 1; end++)
                {
                    float y = Ground(terrain, center + along * (end * 6f) + across * 3.8f, center.y - .5f);
                    if (y > center.y + .42f || y < center.y - 3.5f) { fits = false; break; }
                    unevenness += Mathf.Abs(y - center.y);
                }
                if (!fits || Obstructed(center, along, across)) continue;
                float score = Mathf.Abs(distance - target) + unevenness * 24f + Mathf.Abs(direction.y) * 450f;
                if (score >= best) continue;
                best = score;
                rail = center;
                forward = along;
                bestDistance = distance;
            }
            return bestDistance > 0f;
        }

        /// <summary>Staat er een vaste collider (rotswand, gebouw, hek) in de ruimte van perron en abri: 1,7..6,5 m opzij,
        /// ±10,5 m langs het spoor, van vloer tot 4 m erboven? Terrein, spoor, losse objecten en opruimbare
        /// natuur (bomen, stenen, planten) tellen niet.</summary>
        private static bool Obstructed(Vector3 rail, Vector3 along, Vector3 across)
        {
            Physics.SyncTransforms();
            Vector3 middle = rail + across * 4.1f + Vector3.up * 2.6f;
            foreach (var hit in Physics.OverlapBox(middle, new Vector3(2.4f, 2f, 10.5f), Quaternion.LookRotation(along), ~0,
                         QueryTriggerInteraction.Ignore))
            {
                if (hit is TerrainCollider || hit.attachedRigidbody || hit.GetComponentInParent<TrackPiece>() ||
                    hit.transform.root.name == "Spoor · route" || Clearable(hit.transform)) continue;
                return true;
            }
            return false;
        }

        // Bomen, stenen en planten onder PaintedProps ruimt ClearScenery op; rotswanden daar (CliffSpec) blijven staan.
        private static bool Clearable(Transform item)
        {
            for (var t = item; t && t.parent; t = t.parent)
                if (t.parent.parent == null && t.parent.name == "PaintedProps") return t.name is "Trees" or "Rocks" or "Plants";
            return false;
        }

        private static void Sample(List<TrackPiece> route, float distance, out Vector3 position, out Vector3 direction)
        {
            foreach (var piece in route)
            {
                float length = piece.Length;
                if (length > 0f && distance <= length)
                {
                    piece.Evaluate(Mathf.Clamp01(distance / length), out position, out direction);
                    return;
                }
                distance -= length;
            }
            position = route[0].StartPosition;
            direction = route[0].StartDirection;
        }

        private const float KitDeckHeight = 1.05f, PlatformEnd = 9.845f;

        /// <summary>Stationsbord met de haltenaam en het treinpictogram achter op het perron, evenwijdig aan het spoor en
        /// met de voorkant naar de trein (zoals de grote stations), niet dwars over het perron.</summary>
        private static void NameBoard(Transform station, string name, Vector3 place, Vector3 towardPlatform)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StationAssets + "Props/Prop_StationSign.prefab");
            if (!prefab || !prefab.GetComponentInChildren<StationSign>()) return;
            var board = (GameObject)PrefabUtility.InstantiatePrefab(prefab, station);
            board.name = "Haltebord " + name;
            var sign = board.GetComponentInChildren<StationSign>();
            Vector3 face = board.transform.InverseTransformDirection(sign.transform.forward);
            board.transform.SetPositionAndRotation(place, Quaternion.LookRotation(-towardPlatform) * Quaternion.Inverse(Quaternion.LookRotation(face)));
            sign.ShowIcon = true;
            sign.Text = name.ToUpperInvariant();
        }

        /// <summary>Bomen, stenen, planten en borden die in het perron (of de trap en eindkap) zouden staan, gaan uit.</summary>
        private static void ClearFootprint(Transform station, Vector3 rail, Vector3 along, Vector3 right)
        {
            var footprint = new List<Vector3>();
            for (float a = -9.6f; a <= PlatformEnd + .01f; a += 1.5f)
                for (float l = 1.9f; l <= 5.2f; l += 1.1f)
                    footprint.Add(rail + along * a + right * l);
            var scene = station.gameObject.scene;
            ClearScenery(scene, footprint);
            foreach (var sign in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>())
                         .Where(t => t.name.StartsWith("Bochtbord") || t.name.StartsWith("Bord ·")).ToList())
                if (footprint.Any(p => new Vector2(p.x - sign.position.x, p.z - sign.position.z).sqrMagnitude < 2.5f * 2.5f))
                    sign.gameObject.SetActive(false);
        }

        /// <summary>Winter: kleine sneeuwhoopjes in de achterhoeken van het perron (buiten looproute, wachtplek en vrachtvak)
        /// en lage sneeuwduinen langs de achterkant. Alleen decor: geen collider.</summary>
        private static void SnowPiles(Transform station, Vector3 rail, Vector3 along, Vector3 right, float deckY, Terrain terrain)
        {
            const string winter = "Assets/Art/Models/Environment/Winter/";
            var small = AssetDatabase.LoadAssetAtPath<GameObject>(winter + "Snow_Drift_01.fbx");
            var large = AssetDatabase.LoadAssetAtPath<GameObject>(winter + "Snow_Drift_02.fbx");
            if (!small || !large) return;
            void Pile(GameObject model, float lateral, float at, float scale, float turn, bool onDeck)
            {
                Vector3 place = rail + right * lateral + along * at;
                place.y = onDeck ? rail.y + deckY - .03f : Ground(terrain, place, rail.y - .5f) - .05f;
                var pile = (GameObject)PrefabUtility.InstantiatePrefab(model, station);
                pile.name = "Sneeuwhoop";
                pile.transform.SetPositionAndRotation(place, Quaternion.LookRotation(along) * Quaternion.Euler(0f, turn, 0f));
                pile.transform.localScale = Vector3.one * scale;
                foreach (var collider in pile.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(collider);
            }
            Pile(small, 4.75f, -6.7f, .42f, 92f, true);    // achterhoek bij de trap
            Pile(small, 4.85f, -0.1f, .32f, 85f, true);    // tegen de achterrand, achter de wachtplek
            Pile(large, 6.4f, -3.5f, .7f, 90f, false);     // langs de achterkant van het perron
            Pile(small, 6.3f, 4.6f, .65f, 94f, false);
        }

        /// <summary>Stenen voet onder een deel van het perron (lateraal l0..l1, langs a0..a1, in m t.o.v. de spoorhartlijn),
        /// van net in het perron tot 30 cm onder het laagste grondpunt. Niets als de grond overal tot het perron komt.</summary>
        private static void Foundation(Transform station, string name, Vector3 rail, Vector3 along, Vector3 right, Terrain terrain,
            float baseY, float l0, float l1, float a0, float a1, Material stone)
        {
            float low = float.PositiveInfinity;
            for (float a = a0; a <= a1 + .01f; a += 1f)
                for (float l = l0; l <= l1 + .01f; l += .55f)
                    low = Mathf.Min(low, Ground(terrain, rail + along * a + right * l, baseY));
            if (low > baseY - .03f) return;
            float bottom = low - .3f, top = baseY + .02f;
            Vector3 middle = rail + right * ((l0 + l1) * .5f) + along * ((a0 + a1) * .5f);
            middle.y = (bottom + top) * .5f;
            StoneBlock(station, name, middle, Quaternion.LookRotation(along), new Vector3(l1 - l0, top - bottom, a1 - a0), stone);
        }

        /// <summary>Blok met de mesh in echte meters (schaal 1): het celpatroon van StylizedRamp ligt in objectruimte en zou
        /// op een opgeschaalde kubus uitrekken tot een egaal vlak.</summary>
        private static GameObject StoneBlock(Transform parent, string name, Vector3 center, Quaternion rotation, Vector3 size, Material material)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.SetParent(parent, false);
            block.transform.SetPositionAndRotation(center, rotation);
            var filter = block.GetComponent<MeshFilter>();
            var mesh = Object.Instantiate(filter.sharedMesh);
            mesh.name = name;
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = Vector3.Scale(vertices[i], size);
            mesh.vertices = vertices;
            var uv = mesh.uv;
            for (int i = 0; i < uv.Length; i++) uv[i] = Vector2.Scale(uv[i], new Vector2(Mathf.Max(size.x, size.z), size.y));
            mesh.uv = uv;
            mesh.RecalculateBounds();
            filter.sharedMesh = mesh;
            block.GetComponent<BoxCollider>().size = size;
            block.GetComponent<Renderer>().sharedMaterial = material;
            return block;
        }

        private void BuildStop(Transform container, string name, Vector3 rail, Vector3 forward, float side, Terrain terrain, bool winter)
        {
            var station = new GameObject(name).transform;
            station.SetParent(container, false);
            station.SetPositionAndRotation(rail, Quaternion.LookRotation(forward * side));
            Vector3 right = station.right, along = station.forward;
            const float deckY = .59f;
            // Perron uit de stationskit (zelfde stukken als de grote stations): vloer 1,05 m boven de voet, rand op 1,65 m
            // van de spoorhartlijn. Kit-Z wijst naar de perronkant; elk stuk wordt op zijn echte
            // maten langs het spoor gelegd (de FBX spiegelt X, dus geen aangenomen oorsprong).
            var kitRotation = Quaternion.LookRotation(right, Vector3.up);
            Vector3 foot = rail + Vector3.up * (deckY - KitDeckHeight);
            void Kit(string piece, float start)
            {
                // tussenhaltes zonder gele veiligheidslijn: de _NoStripe-variant van elk kitstuk
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StationAssets + $"Platform/{piece}_NoStripe.prefab");
                if (!prefab) throw new BuildFailedException($"Perronstuk {piece} ontbreekt voor {station.name}.");
                var part = (GameObject)PrefabUtility.InstantiatePrefab(prefab, station);
                part.transform.SetPositionAndRotation(foot, kitRotation);
                float min = float.PositiveInfinity;
                foreach (var filter in part.GetComponentsInChildren<MeshFilter>())
                {
                    if (!filter.sharedMesh) continue;
                    Bounds b = filter.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++)
                    {
                        var corner = new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z);
                        min = Mathf.Min(min, Vector3.Dot(filter.transform.TransformPoint(corner) - foot, along));
                    }
                }
                part.transform.position = foot + along * (start - min);
            }
            Kit("Platform_Stairs_Start", -9.6f);      // trap omlaag: along -9,6 .. -7,5
            Kit("Platform_Straight_3m", -7.5f);       // along -7,5 .. -4,5
            Kit("Platform_Straight_6m", -4.5f);       // along -4,5 .. 1,5
            Kit("Platform_Straight_6m", 1.5f);        // along 1,5 .. 7,5
            Kit("Platform_EndCap_End", 7.5f);         // eindkap: along 7,5 .. 9,85 (kraankant)
            // Fundering: het kitperron is 1,05 m hoog; ligt de grond lager, dan loopt de stenen voet door tot onder het
            // maaiveld (geen zwevend perron). 4 cm ingesprongen t.o.v. de kitzijkant: geen dubbele vlakken.
            var stone = AssetDatabase.LoadAssetAtPath<Material>(Materials + "M_Stn_Stone.mat");
            float baseY = foot.y;
            Foundation(station, "Perronfundering", rail, along, right, terrain, baseY, 1.69f, 5.11f, -9.55f, 7.5f, stone);
            Foundation(station, "Perronfundering · eindkap", rail, along, right, terrain, baseY, 2.2f, 4.6f, 7.5f, 9.2f, stone);

            // winter: abri met sneeuwdak (WinterStationRoofs), zoals de stationsgebouwen in de sneeuw
            var shelter = AssetDatabase.LoadAssetAtPath<GameObject>(StationAssets + (winter ? "Props/Prop_Shelter_Snow.prefab" : "Props/Prop_Shelter.prefab"));
            if (shelter)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(shelter, station);
                // Keep the front posts out of the boarding lane, even on the narrow kit platform.
                instance.transform.localScale = new Vector3(1f, 1f, .62f);
                instance.transform.SetLocalPositionAndRotation(new Vector3(4.1f, deckY, -2.7f), Quaternion.Euler(0f, -90f, 0f));
                Fixture(station, "bench", new Vector3(4.45f, deckY, -2.9f), -90f, .88f);
            }
            Fixture(station, "lamp", new Vector3(4.72f, deckY, -6.5f));
            NameBoard(station, name, rail + right * 4.8f + along * 6f + Vector3.up * deckY, right);
            if (winter) SnowPiles(station, rail, along, right, deckY, terrain);
            var waiting = new GameObject("Instap · post").transform;
            waiting.SetParent(station, false);
            waiting.localPosition = new Vector3(3.42f, deckY + .04f, 1f);

            var zone = new GameObject("Instapzone");
            zone.transform.SetParent(station, false);
            var platform = zone.AddComponent<BoxCollider>();
            platform.isTrigger = true;
            platform.center = new Vector3(3.65f, 1.22f, 0f);
            platform.size = new Vector3(4.36f, 2.62f, 14.7f);
            if (winter) zone.AddComponent<WarmZone>();
            var freight = new[] { "Prop_Crate", "Prop_Barrel", "Prop_CargoCrate" }
                .Select(name => AssetDatabase.LoadAssetAtPath<GameObject>(StationAssets + $"Props/{name}.prefab")).ToArray();
            if (freight.Any(prefab => !prefab || !prefab.GetComponent<Unity.Netcode.NetworkObject>() ||
                !prefab.GetComponent<Rigidbody>()))
                throw new BuildFailedException($"Vrachtprefabs ontbreken voor {station.name}.");
            ClearFootprint(station, rail, along, right);
            var crane = AssetDatabase.LoadAssetAtPath<GameObject>(StationAssets + "Yard/Yard_Crane.prefab");
            station.gameObject.AddComponent<ServiceStop>().Configure(platform, waiting, freight, crane,
                CraneSpot(station, waiting, rail, deckY, terrain, crane,
                    AssetDatabase.LoadAssetAtPath<Material>(Materials + "M_Stn_Stone.mat")));
        }

        // Kraan bij de hijskist: de haak hangt op een vaste straal van de draaias, dus de kraan staat zo dat die cirkel
        // door het hijskistvak op het perron gaat en daarna over het spoor (wagon onder de haak). Het contragewicht
        // blijft met 5 m uit het hart van het spoor vrij van de trein; de giek wijst bij de start naar de kist.
        // De voet staat minstens op perronhoogte (anders komt de haak niet hoog genoeg boven een wagon); ligt de grond
        // lager, dan verlengt een houten bordes het perron tot onder de kraan.
        private static Transform CraneSpot(Transform station, Transform waiting, Vector3 rail, float deckY, Terrain terrain,
            GameObject crane, Material stone)
        {
            var tip = crane ? crane.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Point_HookTip") : null;
            if (!tip) return null;
            Vector3 hook = Vector3.ProjectOnPlane(tip.position - crane.transform.position, Vector3.up);
            const float lateral = 5f;
            Vector3 crate = ServiceStop.FreightSlot(waiting, ServiceStop.HoistSlot);
            float across = lateral - Vector3.Dot(crate - rail, station.right);
            float run = Mathf.Sqrt(Mathf.Max(0f, hook.sqrMagnitude - across * across));
            Vector3 center = crate + station.right * across + station.forward * run;
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            for (int k = 0; k <= 4; k++)
            {
                Vector3 p = center + (k == 0 ? Vector3.zero : Quaternion.Euler(0f, k * 90f, 0f) * station.forward * 1.25f);
                float y = Ground(terrain, p, rail.y - .3f);
                low = Mathf.Min(low, y);
                high = Mathf.Max(high, y);
            }
            center.y = Mathf.Max(low, rail.y + deckY);           // voet in de helling liever dan zwevend
            if (high - center.y > .8f)
                Debug.LogWarning($"[Tussenhaltes] Kraan bij {station.name} staat in een helling ({high - center.y:F1} m).");
            if (center.y - low > .05f)
            {
                const float platformEnd = PlatformEnd - .05f, half = 2f;
                float far = Vector3.Dot(center - rail, station.forward) + half;
                Vector3 middle = rail + station.right * lateral + station.forward * ((platformEnd + far) * .5f);
                middle.y = (low - .2f + center.y) * .5f;
                StoneBlock(station, "Kraanbordes", middle, station.rotation, new Vector3(2f * half, center.y - low + .2f, far - platformEnd),
                    stone);             // zelfde steen als de zijkant van het kitperron
            }
            var spot = new GameObject("Kraan · plek").transform;
            spot.SetParent(station, false);
            spot.SetPositionAndRotation(center, Quaternion.FromToRotation(hook, Vector3.ProjectOnPlane(crate - center, Vector3.up)));
            return spot;
        }
    }
}
