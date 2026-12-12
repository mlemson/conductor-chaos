// Conductor Chaos — achtergrondkit in een level: een dorpje met kerk, een gehucht met losse kerktoren, een ruïne op de hoogste
// plek in de buurt, een kasteelheuvel verderop, glooiende heuvels en extra bergen en wolken tussen de bestaande. Alles komt
// onder één root ('Achtergrond · Dorp en ruïne'); opnieuw draaien vervangt die root. Plaatsing is vast per scène (seed uit
// de naam): op het terrein, ver genoeg van spoor en stations, niet in het water en niet op een steile helling.
// Achtergrond: geen botsvormen, spelers komen er niet.
// Tweede menu: landmerken (kasteel, abdij of steencirkel, aquaduct, watermolen met hooimijten, luchtballonnen) onder een eigen
// root ('Achtergrond · Landmerken'), zodat het dorp en handmatige aanpassingen daarin blijven staan.
using System.Collections.Generic;
using System.Linq;
using ConductorChaos.Nature;
using ConductorChaos.Stations;
using ConductorChaos.Track;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = System.Random;

namespace ConductorChaos.EditorTools
{
    public static class BackdropDresser
    {
        public const string RootName = "Achtergrond · Dorp en ruïne";
        public const string LandmarkRoot = "Achtergrond · Landmerken";
        const string EnvDir = "Assets/Art/Models/Environment";
        static readonly string[] Levels = { "ServiceLevel01", "ServiceLevel02", "ServiceLevel05" };

        [MenuItem("Tools/Conductor Chaos/Achtergrond: dorp, ruïne, bergen en wolken (open scène)")]
        public static void DressOpenScene()
        {
            var scene = SceneManager.GetActiveScene();
            Debug.Log(Dress(scene));
            EditorSceneManager.MarkSceneDirty(scene);
        }

        [MenuItem("Tools/Conductor Chaos/Achtergrond: dorp, ruïne, bergen en wolken (level 1, 2 en 5, opslaan)")]
        public static void DressLevels() => DressAll(false);

        [MenuItem("Tools/Conductor Chaos/Achtergrond: landmerken (open scène)")]
        public static void DressLandmarksOpenScene()
        {
            var scene = SceneManager.GetActiveScene();
            Debug.Log(Dress(scene, true));
            EditorSceneManager.MarkSceneDirty(scene);
        }

        [MenuItem("Tools/Conductor Chaos/Achtergrond: landmerken (level 1, 2 en 5, opslaan)")]
        public static void DressLandmarkLevels() => DressAll(true);

        static void DressAll(bool landmarks)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            foreach (var name in Levels)
            {
                var scene = EditorSceneManager.OpenScene($"Assets/Scenes/{name}.unity", OpenSceneMode.Single);
                Debug.Log(Dress(scene, landmarks));
                EditorSceneManager.SaveScene(scene);
            }
        }

        static GameObject Model(string rel) => AssetDatabase.LoadAssetAtPath<GameObject>($"{EnvDir}/{rel}.fbx");

        public static string Dress(Scene scene, bool landmarks = false)
        {
            string rootName = landmarks ? LandmarkRoot : RootName;
            foreach (var old in scene.GetRootGameObjects().Where(r => r.name == rootName).ToArray()) Object.DestroyImmediate(old);
            Physics.SyncTransforms();
            var c = new Context(scene, rootName, landmarks ? 0x1a4d3e : 0x5ac4d0);
            c.Run(landmarks);
            return $"{scene.name}: {c.Summary}";
        }

        sealed class Context
        {
            readonly Scene scene;
            readonly Random rng;
            readonly Transform root;
            readonly List<Vector3> track = new();
            readonly List<Vector3> stations = new();
            readonly List<(Vector3 p, float r)> taken = new();
            readonly Dictionary<string, Transform> groups = new();
            readonly List<string> log = new();
            readonly List<Bounds> obstacles = new();
            Bounds area;

            public Context(Scene scene, string rootName, int salt)
            {
                this.scene = scene;
                rng = new Random(scene.name.GetHashCode() ^ salt);
                var go = new GameObject(rootName);
                SceneManager.MoveGameObjectToScene(go, scene);
                root = go.transform;
            }

            public string Summary => string.Join(", ", log);

            T[] InScene<T>() where T : Component =>
                scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

            public void Run(bool landmarks)
            {
                foreach (var piece in InScene<TrackPiece>())
                {
                    if (piece.HasSockets) { track.Add(piece.StartPosition); track.Add(piece.end.position); }
                    if (piece.pathPoints != null) track.AddRange(piece.pathPoints.Where(p => p).Select(p => p.position));
                    track.Add(piece.transform.position);
                }
                stations.AddRange(InScene<ServiceStation>().Select(s => s.transform.position));
                var terrains = InScene<Terrain>();
                if (terrains.Length == 0 || track.Count == 0)
                {
                    log.Add("geen terrein of spoor: niets gezet");
                    return;
                }
                area = new Bounds(terrains[0].transform.position + terrains[0].terrainData.size * .5f, terrains[0].terrainData.size);
                foreach (var t in terrains.Skip(1)) area.Encapsulate(new Bounds(t.transform.position + t.terrainData.size * .5f, t.terrainData.size));
                // Bestaand decor (bomen, rotsen, boerderijen): daar zetten we niets doorheen. Bergen, wolken en vlakken niet.
                foreach (var r in InScene<Renderer>())
                {
                    string n = r.gameObject.name;
                    if (r is not MeshRenderer || n.StartsWith("Cloud_")) continue;
                    var b = r.bounds;
                    if (n.StartsWith("Mountain_") || n.StartsWith("Mesa_")) b.Expand(16f);   // bergen staan soms op het terrein
                    else if (b.size.x > 150f || b.size.z > 150f) continue;
                    obstacles.Add(b);
                }

                if (landmarks)
                {
                    Castle();
                    OldStones();
                    Aqueduct();
                    Mill();
                    Balloons();
                    return;
                }
                Village();
                Hamlet();
                Ruin();
                CastleHill();
                Hills();
                Mountains();
                Clouds();
            }

            // ---------------------------------------------------------------- hulpjes
            Transform Group(string name)
            {
                if (groups.TryGetValue(name, out var t)) return t;
                t = new GameObject(name).transform;
                t.SetParent(root, false);
                groups[name] = t;
                return t;
            }

            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            float TrackDistance(Vector3 p, out Vector3 nearest)
            {
                float best = float.PositiveInfinity;
                nearest = p;
                foreach (var t in track)
                {
                    float d = (t.x - p.x) * (t.x - p.x) + (t.z - p.z) * (t.z - p.z);
                    if (d < best) { best = d; nearest = t; }
                }
                return Mathf.Sqrt(best);
            }

            bool NearStation(Vector3 p, float r) => stations.Any(s => new Vector2(s.x - p.x, s.z - p.z).sqrMagnitude < r * r);

            bool Free(Vector3 p, float r)
            {
                if (!taken.All(t => new Vector2(t.p.x - p.x, t.p.z - p.z).magnitude > r + t.r)) return false;
                var box = new Bounds(new Vector3(p.x, 0f, p.z), new Vector3(2f * r, 1e5f, 2f * r));
                return !obstacles.Any(b => b.Intersects(box));
            }

            Vector3 RandomPoint() => new(R(area.min.x + 25f, area.max.x - 25f), 0f, R(area.min.z + 25f, area.max.z - 25f));

            /// <summary>Terreinhoogte onder p (alleen terrein, geen water, spoor of gebouw).</summary>
            bool Ground(ref Vector3 p, out float slope)
            {
                slope = 90f;
                var hits = Physics.RaycastAll(new Vector3(p.x, area.max.y + 300f, p.z), Vector3.down, area.size.y + 900f, ~0,
                    QueryTriggerInteraction.Collide);
                if (hits.Length == 0) return false;
                var hit = hits.OrderBy(h => h.distance).First();
                if (hit.collider is not TerrainCollider) return false;                 // water, rots, gebouw of spoor bovenop
                p.y = hit.point.y;
                slope = Vector3.Angle(hit.normal, Vector3.up);
                return true;
            }

            /// <summary>Vlak genoeg voor een voetafdruk met straal r: laagste punt (om in te zakken) of false.</summary>
            bool Footprint(ref Vector3 p, float r, float maxRise)
            {
                if (!Ground(ref p, out float slope) || slope > 14f) return false;
                float lo = p.y, hi = p.y;
                for (int k = 0; k < 8; k++)
                {
                    var q = p + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * r;
                    if (!Ground(ref q, out _)) return false;
                    lo = Mathf.Min(lo, q.y);
                    hi = Mathf.Max(hi, q.y);
                }
                if (hi - lo > maxRise) return false;
                p.y = lo;
                return true;
            }

            /// <summary>Zichtbaar vanuit de trein: vanaf genoeg spoorpunten in de buurt een vrije lijn naar p + h.</summary>
            bool Visible(Vector3 p, float h)
            {
                int seen = 0, total = 0, stride = Mathf.Max(1, track.Count / 240);
                for (int i = 0; i < track.Count; i += stride)
                {
                    var t = track[i];
                    if ((new Vector2(t.x - p.x, t.z - p.z)).sqrMagnitude > 340f * 340f) continue;
                    total++;
                    if (!Physics.Linecast(t + Vector3.up * 4.5f, p + Vector3.up * h, ~0, QueryTriggerInteraction.Ignore)) seen++;
                }
                return total > 0 && seen >= Mathf.Max(3, total * .25f);
            }

            bool Candidate(out Vector3 p, float minTrack, float maxTrack, float radius, float maxRise, float seenAt, int tries = 600)
            {
                for (int i = 0; i < tries; i++)
                {
                    p = RandomPoint();
                    float d = TrackDistance(p, out _);
                    if (d < minTrack || d > maxTrack || NearStation(p, minTrack + 25f) || !Free(p, radius)) continue;
                    if (Footprint(ref p, radius, maxRise) && Visible(p, seenAt)) return true;
                }
                p = default;
                return false;
            }

            float FacingTrack(Vector3 p)
            {
                TrackDistance(p, out var t);
                var d = t - p;
                return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            }

            GameObject Place(string rel, string group, Vector3 position, float yaw, float scale = 1f, float sink = .3f, float radius = 6f)
            {
                var model = Model(rel);
                if (!model) { log.Add($"ontbreekt: {rel}"); return null; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                go.transform.SetParent(Group(group), true);
                go.transform.SetPositionAndRotation(position + Vector3.down * sink, Quaternion.Euler(0f, yaw, 0f));
                go.transform.localScale = Vector3.one * scale;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                                                           StaticEditorFlags.OccludeeStatic);
                taken.Add((position, radius));
                return go;
            }

            /// <summary>Gebouw rond een middelpunt, gedraaid naar het spoor (met een beetje speling).</summary>
            bool Around(string rel, string group, Vector3 centre, float ring, float radius, float sink)
            {
                for (int i = 0; i < 40; i++)
                {
                    float a = R(0f, 360f);
                    var p = centre + Quaternion.Euler(0f, a, 0f) * Vector3.forward * (ring + R(-2f, 3f));
                    if (!Free(p, radius) || TrackDistance(p, out _) < 35f || !Footprint(ref p, radius * .8f, 2.2f)) continue;
                    Place(rel, group, p, FacingTrack(p) + R(-25f, 25f), 1f, sink, radius);
                    return true;
                }
                return false;
            }

            // ---------------------------------------------------------------- onderdelen
            void Village()
            {
                if (!Candidate(out var c, 60f, 120f, 12f, 2.5f, 7f) && !Candidate(out c, 60f, 200f, 11f, 3f, 7f))
                { log.Add("geen plek voor een dorp"); return; }
                // De lange kant van de kerk (+Z) naar het spoor.
                Place("Village/Church_01", "Dorp", c, FacingTrack(c) + R(-15f, 15f), 1f, .4f, 10f);
                string[] houses = { "Village/House_Cottage_01", "Village/House_Cottage_02", "Village/House_Town_01",
                                    "Village/House_Cottage_01", "Village/House_Cottage_02" };
                int n = 0;
                foreach (var h in houses) if (Around(h, "Dorp", c, 16f, 5f, .3f)) n++;
                log.Add($"dorp: kerk en {n} huizen op {TrackDistanceText(c)}");
            }

            void Hamlet()
            {
                if (!Candidate(out var c, 90f, 180f, 8f, 2.2f, 9f)) { log.Add("geen plek voor een gehucht"); return; }
                Place("Village/Church_Tower_01", "Gehucht", c, FacingTrack(c) + R(-20f, 20f), 1f, .35f, 5f);
                int n = 0;
                foreach (var h in new[] { "Village/House_Town_01", "Village/House_Cottage_01" })
                    if (Around(h, "Gehucht", c, 10f, 5f, .3f)) n++;
                log.Add($"gehucht: toren en {n} huizen op {TrackDistanceText(c)}");
            }

            void Ruin()
            {
                // Hoogste vrije plek in de band: een ruïne hoort op een heuvel.
                Vector3 best = default;
                bool found = false;
                for (int i = 0; i < 25; i++)
                {
                    if (!Candidate(out var p, 80f, 220f, 9f, 3.5f, 5f, 80)) continue;
                    if (!found || p.y > best.y) { best = p; found = true; }
                }
                if (!found) { log.Add("geen plek voor een ruïne"); return; }
                float yaw = FacingTrack(best);
                const float S = 1.3f;                                                    // ver weg: iets groter, dan blijft hij leesbaar
                Place("Ruins/Ruin_Tower_01", "Ruïne", best, yaw + R(0f, 360f), S, .4f, 5f);
                var side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                foreach (var (rel, off) in new[] { ("Ruins/Ruin_Wall_01", 8.5f), ("Ruins/Ruin_Gate_01", -10f) })
                {
                    var p = best + side * off * S + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * R(-1.5f, 1.5f);
                    if (Footprint(ref p, 5f, 3.5f)) Place(rel, "Ruïne", p, yaw + R(-12f, 12f), S, .45f, 6f);
                }
                log.Add($"ruïne op {TrackDistanceText(best)}, {best.y:F0} m hoog");
            }

            void CastleHill()
            {
                if (!Candidate(out var c, 170f, 340f, 16f, 5f, 9f) && !Candidate(out c, 150f, 450f, 15f, 6f, 9f))
                { log.Add("geen plek voor de kasteelheuvel"); return; }
                Place("Ruins/Ruin_Castle_Hill_01", "Ruïne", c, FacingTrack(c) + 180f + R(-30f, 30f), R(1.0f, 1.25f), 1.2f, 20f);
                log.Add($"kasteelheuvel op {TrackDistanceText(c)}");
            }

            void Hills()
            {
                int n = 0;
                for (int k = 0; k < 4; k++)
                {
                    if (!Candidate(out var c, 140f, 320f, 14f, 6f, 4f, 300)) continue;
                    string rel = k % 2 == 0 ? "Mountains/Hill_Rolling_01" : "Mountains/Hill_Rolling_02";
                    Place(rel, "Heuvels", c, FacingTrack(c) + 90f + R(-25f, 25f), R(.9f, 1.3f), 1.2f, 20f);
                    n++;
                }
                log.Add($"{n} heuvels");
            }

            // Extra bergen tussen de bestaande (zelfde ring rond het level, iets verder naar buiten).
            void Mountains()
            {
                var existing = InScene<MeshFilter>().Where(m => m.transform.root != root &&
                                                                (m.name.StartsWith("Mountain_Back") || m.name.StartsWith("Mountain_")))
                                                    .Select(m => m.transform).Distinct().ToList();
                if (existing.Count < 2) { log.Add("geen bergring"); return; }
                var centre = area.center;
                var ring = existing.OrderBy(t => Mathf.Atan2(t.position.z - centre.z, t.position.x - centre.x)).ToList();
                string[] types = { "Mountains/Mountain_Peak_01", "Mountains/Mountain_Range_Far_01", "Mountains/Mountain_Green_01",
                                   "Mountains/Mountain_Ridge_Rock_01", "Mountains/Mountain_Range_Far_02" };
                int added = 0, step = Mathf.Max(1, ring.Count / 6);
                for (int i = 0; i < ring.Count && added < 6; i += step)
                {
                    Transform a = ring[i], b = ring[(i + 1) % ring.Count];
                    var mid = (a.position + b.position) * .5f;
                    if ((a.position - b.position).magnitude > 260f) continue;                 // niet over de ring heen
                    string rel = types[added % types.Length];
                    var outward = new Vector3(mid.x - centre.x, 0f, mid.z - centre.z).normalized;
                    float push = rel.Contains("Far") ? 70f : rel.Contains("Peak") ? 35f : 10f;
                    var p = mid + outward * push;
                    p.y = Mathf.Min(a.position.y, b.position.y);
                    float yaw = Mathf.Atan2(-outward.x, -outward.z) * Mathf.Rad2Deg;       // silhouet naar het level
                    float scale = (a.lossyScale.x + b.lossyScale.x) * .5f * (rel.Contains("Far") ? 1.4f : 1f);
                    Place(rel, "Bergen", p, yaw + R(-10f, 10f), scale, 0f, 0f);
                    added++;
                }
                log.Add($"{added} bergen");
            }

            void Clouds()
            {
                var existing = InScene<MeshFilter>().Where(m => m.transform.root != root && m.name.StartsWith("Cloud_0"))
                                                    .Select(m => m.transform).Distinct().ToList();
                string[] types = { "Sky/Cloud_Cumulus_01", "Sky/Cloud_Wisp_01", "Sky/Cloud_Cumulus_02", "Sky/Cloud_Bank_01" };
                int added = 0;
                for (int i = 0; i < existing.Count && added < 10; i += 3)
                {
                    var t = existing[i];
                    string rel = types[added % types.Length];
                    var p = t.position + Quaternion.Euler(0f, R(0f, 360f), 0f) * Vector3.forward * R(30f, 55f);
                    p.y = t.position.y + R(-4f, 8f) + (rel.Contains("Bank") ? -6f : 0f);
                    Place(rel, "Wolken", p, R(0f, 360f), t.lossyScale.x * R(.8f, 1.2f), 0f, 0f);
                    added++;
                }
                log.Add($"{added} wolken");
            }

            // ---------------------------------------------------------------- landmerken
            void Castle()
            {
                // Hoogste zichtbare plek in de verre band: een kasteel hoort boven het land uit te steken.
                Vector3 best = default;
                bool found = false;
                for (int i = 0; i < 20; i++)
                {
                    if (!Candidate(out var p, 150f, 330f, 12f, 4f, 12f, 80) && !Candidate(out p, 150f, 480f, 10f, 6f, 14f, 80)) continue;
                    if (!found || p.y > best.y) { best = p; found = true; }
                }
                if (!found) { log.Add("geen plek voor een kasteel"); return; }
                Place("Landmarks/Castle_01", "Kasteel", best, FacingTrack(best) + R(-20f, 20f), 1.15f, .5f, 24f);   // ruim: niets tegenaan
                log.Add($"kasteel op {TrackDistanceText(best)}, {best.y:F0} m hoog");
            }

            void OldStones()
            {
                bool abbey = rng.NextDouble() < .5;
                bool AbbeySpot(out Vector3 q) => Candidate(out q, 90f, 220f, 10f, 3f, 6f) || Candidate(out q, 80f, 320f, 8f, 4f, 7f);
                bool CircleSpot(out Vector3 q) => Candidate(out q, 70f, 190f, 9f, 1.6f, 2.5f) || Candidate(out q, 60f, 300f, 8f, 2.2f, 3f);
                Vector3 p;
                if (!(abbey ? AbbeySpot(out p) : CircleSpot(out p)))
                {
                    abbey = !abbey;                                                  // de ander past misschien wel
                    if (!(abbey ? AbbeySpot(out p) : CircleSpot(out p))) { log.Add("geen plek voor abdij of steencirkel"); return; }
                }
                if (abbey) Place("Landmarks/Abbey_Ruin_01", "Abdij", p, FacingTrack(p) + R(-30f, 30f), 1.2f, .4f, 10f);
                else Place("Landmarks/Stone_Circle_01", "Steencirkel", p, R(0f, 360f), 1f, .25f, 9f);
                log.Add($"{(abbey ? "abdij" : "steencirkel")} op {TrackDistanceText(p)}");
            }

            void Aqueduct()
            {
                if (!Candidate(out var p, 110f, 260f, 18f, 5f, 8f) && !Candidate(out p, 100f, 350f, 16f, 6f, 8f))
                { log.Add("geen plek voor het aquaduct"); return; }
                // Lange kant (+Z) naar het spoor, zodat de bogen te lezen zijn.
                Place("Landmarks/Aqueduct_01", "Aquaduct", p, FacingTrack(p) + R(-15f, 15f), 1f, .6f, 22f);
                log.Add($"aquaduct op {TrackDistanceText(p)}");
            }

            void Mill()
            {
                if (!Candidate(out var c, 55f, 140f, 9f, 2f, 5f) && !Candidate(out c, 55f, 220f, 9f, 2.5f, 5f))
                { log.Add("geen plek voor de watermolen"); return; }
                Place("Farm/Watermill_01", "Molen", c, FacingTrack(c) + R(-25f, 25f), 1f, .3f, 8f);
                bool hay = Around("Farm/Haystacks_01", "Molen", c, 13f, 5f, .25f);
                log.Add($"watermolen{(hay ? " met hooimijten" : "")} op {TrackDistanceText(c)}");
            }

            void Balloons()
            {
                int n = 0;
                for (int i = 0; i < 300 && n < 2; i++)
                {
                    var p = RandomPoint();
                    float d = TrackDistance(p, out _);
                    if (d < 80f || d > 260f || !Free(p, 8f) || !Ground(ref p, out _)) continue;
                    // Boven het hoogste dat eronder staat (kliffen en rotsmassa's zijn geen terrein).
                    var hits = Physics.RaycastAll(new Vector3(p.x, area.max.y + 600f, p.z), Vector3.down, area.size.y + 1200f, ~0,
                        QueryTriggerInteraction.Ignore);
                    p.y = Mathf.Max(p.y, hits.Length > 0 ? hits.Max(h => h.point.y) : p.y) + R(30f, 55f);
                    Place(n == 0 ? "Sky/Balloon_01" : "Sky/Balloon_02", "Ballonnen", p, R(0f, 360f), R(1.4f, 1.8f), 0f, 30f);
                    n++;
                }
                log.Add($"{n} ballonnen");
            }

            string TrackDistanceText(Vector3 p) => $"{TrackDistance(p, out _):F0} m van het spoor";
        }
    }
}
