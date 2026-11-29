using System.Collections.Generic;
using System.Linq;
using ConductorChaos.Stations;
using ConductorChaos.Track;
using ConductorChaos.Yard;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ConductorChaos.EditorTools
{
    // Complete the campaign scene for builds and Play Mode, including when a level has just been rebuilt.
    internal sealed class CampaignLevelBake : IProcessSceneWithReport
    {
        internal const string SideRoutesName = "Spoor · zijroutes";
        public int callbackOrder => 10;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (!ServiceRun.IsServiceScene(scene.name)) return;
            // Terrain LOD can cast a narrow shadow onto itself at a distance. Props still cast onto the terrain.
            foreach (var surface in Components<Terrain>(scene))
                surface.shadowCastingMode = ShadowCastingMode.Off;

            if (ServiceRun.IsDesertScene(scene.name)) SmallSignsBeforeCurves(scene);
            if (scene.name is not (ServiceRun.SecondLevelScene or ServiceRun.ThirdLevelScene or ServiceRun.FourthLevelScene or ServiceRun.FifthLevelScene)) return;
            AddSideRoutes(scene);
            if (scene.name == ServiceRun.ThirdLevelScene) return;
            if (scene.GetRootGameObjects().Any(root => root.name == "Dienstaanvullingen")) return;
            var pieces = Components<TrackPiece>(scene).Where(p => p.HasSockets).ToArray();
            var terrain = Components<Terrain>(scene).FirstOrDefault();
            var root = new GameObject("Dienstaanvullingen");
            SceneManager.MoveGameObjectToScene(root, scene);
            switch (scene.name)
            {
                case ServiceRun.SecondLevelScene:
                    AddIncidentSigns(scene, root.transform, terrain, false);
                    break;
                case ServiceRun.FourthLevelScene:
                    AddIncidentSigns(scene, root.transform, terrain, true);
                    break;
                case ServiceRun.FifthLevelScene:
                    MoveWaterTower(scene, pieces, root.transform, terrain, BypassedTrack(scene));
                    foreach (var piece in pieces.Where(x => Mathf.Abs(x.TurnDegrees) >= 25f &&
                        !pieces.Any(before => before.next == x && Mathf.Abs(before.TurnDegrees) >= 25f)))
                    {
                        // Vóór de bocht het kleine bochtbord (ruit met bochtpijl), halverwege het brede chevronbord; buitenkant.
                        piece.Evaluate(.5f, out var middle, out var middleDirection);
                        CurveSign(root.transform, terrain, piece.StartPosition - piece.StartDirection * 12f, piece.StartDirection, piece.TurnDegrees > 0f, true);
                        CurveSign(root.transform, terrain, middle, middleDirection, piece.TurnDegrees > 0f, false);
                    }
                    break;
            }
        }

        internal static Transform AddSideRoutes(Scene scene)
        {
            if (scene.name is not (ServiceRun.ThirdLevelScene or ServiceRun.FourthLevelScene or ServiceRun.FifthLevelScene)) return null;
            var existing = scene.GetRootGameObjects().FirstOrDefault(root => root.name == SideRoutesName);
            if (existing) return existing.transform;
            var terrain = Components<Terrain>(scene).FirstOrDefault();
            if (!terrain) return null;

            var root = new GameObject(SideRoutesName).transform;
            SceneManager.MoveGameObjectToScene(root.gameObject, scene);
            switch (scene.name)
            {
                case ServiceRun.ThirdLevelScene:
                    AddShortcut(scene, root, terrain, "kamwissel", true);
                    ExtendSiding(scene, root, terrain, "goederenwissel", "Lang goederenspoor", 40f);
                    break;
                case ServiceRun.FourthLevelScene:
                    ExtendSiding(scene, root, terrain, "dalwissel", "Onvoltooid spoor bij het ijsravijn", 42f, true);
                    break;
                case ServiceRun.FifthLevelScene:
                    AddShortcut(scene, root, terrain, "boswissel", false);
                    ExtendSiding(scene, root, terrain, "houtzagerij", "Lang zijspoor bij vertrek", 42f);
                    break;
            }
            return root;
        }

        private static IEnumerable<T> Components<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>());

        private static void SavePrefabOverride(Object target)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }

        private static void AddIncidentSigns(Scene scene, Transform root, Terrain terrain, bool snow)
        {
            var incidents = Components<ServiceIncidents>(scene).FirstOrDefault();
            if (!incidents) return;
            var config = new SerializedObject(incidents);
            var rockfalls = config.FindProperty("rockfalls");
            for (int i = 0; i < rockfalls.arraySize; i++)
            {
                var entry = rockfalls.GetArrayElementAtIndex(i);
                var site = entry.FindPropertyRelative("site").objectReferenceValue as Transform;
                var trigger = entry.FindPropertyRelative("trigger").objectReferenceValue as BoxCollider;
                if (site && trigger) SymbolSign(root, terrain, trigger.bounds.center - site.forward * 8f, site.forward,
                    snow ? "Sign_Snow_01" : "Sign_Rockfall_01", snow ? "Bord · sneeuw" : "Bord · steenslag");
            }
            if (snow) return;
            var damages = config.FindProperty("damages");
            for (int i = 0; i < damages.arraySize; i++)
            {
                var point = damages.GetArrayElementAtIndex(i).FindPropertyRelative("repair").objectReferenceValue as RepairPoint;
                if (point && !point.GetComponent<TrackSwitch>() && point.TryGetComponent<TrackPiece>(out var piece) && piece.HasSockets)
                    SymbolSign(root, terrain, piece.StartPosition - piece.StartDirection * 24f, piece.StartDirection,
                        "Sign_TrackDamage_01", "Bord · spoorschade");
            }
        }

        private static void MoveWaterTower(Scene scene, TrackPiece[] pieces, Transform root, Terrain terrain,
            HashSet<TrackPiece> bypassed)
        {
            var tower = Components<LiquidSource>(scene).FirstOrDefault(source => source.name == "Yard_WaterTower");
            var candidates = pieces.Where(x => x.name.EndsWith(" · beukenlaan") && x.name.Contains("Straight") &&
                x.next && x.next.name.EndsWith(" · beukenlaan") && x.next.name.Contains("Straight"))
                .ToArray();
            var track = candidates.Skip(1).Concat(candidates.Take(1))
                .FirstOrDefault(x => !bypassed.Contains(x) && !bypassed.Contains(x.next));
            if (!tower || !track) return;
            var nodes = tower.GetComponentsInChildren<Transform>(true);
            var pipe = nodes.FirstOrDefault(t => t.name == "Move_Spout");
            var down = nodes.FirstOrDefault(t => t.name == "Pose_Spout_Down");
            var model = new SerializedObject(tower);
            var nozzle = (Transform)model.FindProperty("outlet").objectReferenceValue;
            if (!pipe || !down || !nozzle) return;
            track.Evaluate(.5f, out var rail, out var forward);
            var startRotation = pipe.localRotation;
            pipe.localRotation = down.localRotation;
            Vector3 aim = Vector3.ProjectOnPlane(tower.OutletPosition - tower.transform.position, Vector3.up);
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
            if (aim.sqrMagnitude < 1f) { pipe.localRotation = startRotation; return; }
            float left = Ground(terrain, rail - side * aim.magnitude, rail.y);
            float right = Ground(terrain, rail + side * aim.magnitude, rail.y);
            if (Mathf.Abs(left - rail.y) < Mathf.Abs(right - rail.y)) side = -side;
            tower.transform.rotation = Quaternion.FromToRotation(aim, -side) * tower.transform.rotation;
            Vector3 basePoint = tower.transform.position + Vector3.ProjectOnPlane(rail - tower.OutletPosition, Vector3.up);
            float ground = Ground(terrain, basePoint, rail.y - .5f);
            const float tankInletAboveRail = TrackPiece.RailToTrainPivot + 2.73f;
            float outletAboveBase = tower.OutletPosition.y - tower.transform.position.y;
            basePoint.y = Mathf.Max(ground, rail.y + tankInletAboveRail + .48f - outletAboveBase);
            tower.transform.position = basePoint;
            Vector3 velocity = nozzle.TransformDirection(model.FindProperty("localDirection").vector3Value.normalized) * model.FindProperty("exitSpeed").floatValue;
            float gravity = -Physics.gravity.y;
            float time = (velocity.y + Mathf.Sqrt(velocity.y * velocity.y + 2f * gravity * (nozzle.position.y - rail.y - tankInletAboveRail))) / gravity;
            tower.transform.position += Vector3.ProjectOnPlane(rail - (nozzle.position + velocity * time), Vector3.up);
            float rise = basePoint.y - ground;
            if (rise > .1f)
            {
                var timber = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Environment/Station/M_Stn_WoodLight.mat");
                Box(root, "Bordes watertoren", tower.transform.position - Vector3.up * rise * .5f,
                    tower.transform.rotation, new Vector3(5.3f, rise, 5.3f), timber, true);
                for (int step = 1; step <= 3; step++)
                    Box(root, "Trede watertoren", tower.transform.position + side * (2.5f + step * .28f) - Vector3.up * (rise * step / 4f),
                        Quaternion.LookRotation(side), new Vector3(1.4f, rise * (1f - step / 4f), .56f), timber, true);
            }
            Debug.Log($"[Campaign] Watertoren bij {track.name}, uitloop {tower.OutletPosition.y - rail.y:F1} m boven de rail.", tower);
            pipe.localRotation = startRotation;
            SymbolSign(root, terrain, rail - forward * 14f, forward, "Sign_WaterStop_01", "Bord · waterstop");
        }

        private static TrackSwitch FindSwitch(Scene scene, string tag) =>
            Components<TrackSwitch>(scene).FirstOrDefault(x => x.name.EndsWith(" · " + tag));

        private static TrackPiece MainRoute(TrackSwitch junction) =>
            junction.IsDiverging ? junction.Straight : junction.Diverge;

        internal static HashSet<TrackPiece> BypassedTrack(Scene scene)
        {
            var bypassed = new HashSet<TrackPiece>();
            foreach (var choice in Components<CampaignShortcut>(scene))
                for (var piece = MainRoute(choice.Switch); piece && piece != choice.Merge; piece = piece.next)
                    if (!bypassed.Add(piece)) break;
            return bypassed;
        }

        private static void AddShortcut(Scene scene, Transform root, Terrain terrain, string tag, bool faster)
        {
            var junction = FindSwitch(scene, tag);
            if (!junction || !junction.Straight || !junction.Diverge) return;
            var main = MainRoute(junction);
            var entry = junction.IsDiverging ? junction.Diverge : junction.Straight;
            TrackPiece bestPrevious = null, bestMerge = null;
            List<Vector3> bestPoints = null;
            float bestScore = faster ? -3f : float.PositiveInfinity;
            float mainDistance = main.Length;
            float maxDistance = faster ? 140f : 72f;
            float minRadius = faster ? 10f : 15f;
            for (var previous = main; previous.next && mainDistance < maxDistance; previous = previous.next)
            {
                var merge = previous.next;
                if (merge.name.Contains("Broken") || merge.GetComponent<TrackSwitch>()) break;
                if (mainDistance > 40f && !merge.name.Contains("Bridge") &&
                    TryConnection(entry, merge, terrain, minRadius, out var points, out float length))
                {
                    float difference = entry.Length + length - mainDistance;
                    float score = faster ? difference : Mathf.Abs(difference);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPrevious = previous;
                        bestMerge = merge;
                        bestPoints = points;
                    }
                }
                mainDistance += merge.Length;
            }
            if (!bestMerge)
            {
                Debug.LogWarning($"[Campaign] Geen vrije spooraansluiting gevonden bij {tag} in {scene.name}.");
                return;
            }
            var siding = entry.next;
            while (siding && siding.name.EndsWith(" · zijspoor"))
            {
                siding.gameObject.SetActive(false);
                SavePrefabOverride(siding.gameObject);
                siding = siding.next;
            }
            string name = faster ? "Snelle doorsteek" : "Bosdoorsteek";
            var piece = BuildTrack(root, terrain, name, bestPoints, entry.EndDirection, bestMerge.StartDirection);
            entry.next = piece;
            SavePrefabOverride(entry);
            piece.next = bestMerge;
            junction.gameObject.AddComponent<CampaignShortcut>().Configure(junction, entry, bestPrevious, piece, bestMerge, faster);
            string setting = entry == junction.Diverge ? "AFBUIGEND" : "RECHTDOOR";
            RouteBoard(root, terrain, entry.StartPosition - entry.StartDirection * 12f, entry.StartDirection,
                faster ? $"{setting} GAS TERUG" : $"BOSROUTE {setting}");
            ClearScenery(scene, bestPoints);
            Debug.Log($"[Campaign] {scene.name}: {name} ({entry.Length + piece.Length:F1} m) sluit aan bij {bestMerge.name}.");
        }

        private static bool TryConnection(TrackPiece entry, TrackPiece merge, Terrain terrain, float minRadius,
            out List<Vector3> points, out float length)
        {
            points = new List<Vector3>();
            length = 0f;
            Vector3 a = entry.EndPosition, d = merge.StartPosition;
            float gap = Vector3.Distance(a, d);
            if (gap < 14f) return false;
            foreach (float reach in new[] { .35f, .5f, .65f })
            {
                Vector3 b = a + entry.EndDirection * gap * reach, c = d - merge.StartDirection * gap * reach;
                points.Clear();
                points.Add(a);
                length = 0f;
                bool clear = true;
                for (int i = 1; i <= 36; i++)
                {
                    float t = i / 36f, u = 1f - t;
                    Vector3 p = u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
                    Vector3 step = p - points[points.Count - 1];
                    if (p.y < Ground(terrain, p, p.y - .5f) + .04f || Mathf.Abs(step.y) > step.magnitude * .21f ||
                        Vector3.Dot(step, d - a) <= 0f)
                    { clear = false; break; }
                    if (i > 1)
                    {
                        Vector3 last = points[points.Count - 1] - points[points.Count - 2];
                        float arc = (last.magnitude + step.magnitude) * .5f;
                        if (Vector3.Angle(last, step) * Mathf.Deg2Rad * minRadius > arc)
                        { clear = false; break; }
                    }
                    points.Add(p);
                    length += step.magnitude;
                }
                if (clear) return true;
            }
            return false;
        }

        private static void ExtendSiding(Scene scene, Transform root, Terrain terrain, string tag, string name,
            float length, bool cliff = false)
        {
            var junction = FindSwitch(scene, tag);
            if (!junction || !junction.Straight || !junction.Diverge) return;
            var tip = junction.IsDiverging ? junction.Diverge : junction.Straight;
            while (tip.next && tip.next.name.EndsWith(" · zijspoor") && !tip.next.name.Contains("BufferStop"))
                tip = tip.next;
            var buffer = tip.next;
            if (!buffer || !buffer.name.Contains("BufferStop")) return;

            Vector3 start = tip.EndPosition, forward = tip.EndDirection;
            var points = new List<Vector3> { start };
            float bedEnd = float.PositiveInfinity;
            if (cliff)
            {
                for (float d = .5f; d <= length; d += .5f)
                {
                    Vector3 point = start + forward * d;
                    float drop = point.y - Ground(terrain, point, point.y - .5f);
                    if (drop > 1.5f && float.IsPositiveInfinity(bedEnd)) bedEnd = d - .5f;
                    points.Add(point);
                    if (drop > 5f)
                    {
                        points.Add(point + forward * 1.5f);
                        break;
                    }
                }
                if (points[points.Count - 1].y - Ground(terrain, points[points.Count - 1], start.y) < 5f)
                {
                    Debug.LogWarning($"[Campaign] Geen open kloofrand gevonden bij {tag} in {scene.name}.");
                    return;
                }
            }
            else
            {
                // Climb gradually after the old buffer and level out before the new one.
                for (float rise = 0f; rise <= 3f; rise += .25f)
                {
                    points.Clear();
                    points.Add(start);
                    for (int d = 1; d <= (int)length; d++)
                    {
                        Vector3 point = start + forward * d +
                            Vector3.up * Mathf.SmoothStep(0f, rise, Mathf.Clamp01((d - 2f) / (length * .475f)));
                        if (point.y < Ground(terrain, point, point.y - .5f) + .14f) break;
                        points.Add(point);
                    }
                    if (points.Count == (int)length + 1) break;
                }
                if (points.Count != (int)length + 1)
                {
                    Debug.LogWarning($"[Campaign] Geen vrije verlenging gevonden bij {tag} in {scene.name}.");
                    return;
                }
            }

            var extension = BuildTrack(root, terrain, name, points, forward, forward, bedEnd);
            tip.next = extension;
            SavePrefabOverride(tip);
            if (cliff)
            {
                buffer.gameObject.SetActive(false);
                SavePrefabOverride(buffer.gameObject);
                extension.OpenEnd = true;
                RouteBoard(root, terrain, extension.StartPosition + forward * 7f, forward, "SPOOR ONVOLTOOID");
            }
            else
            {
                Quaternion rotation = Quaternion.FromToRotation(buffer.StartDirection, extension.EndDirection);
                buffer.transform.SetPositionAndRotation(extension.EndPosition + rotation * (buffer.transform.position - buffer.StartPosition),
                    rotation * buffer.transform.rotation);
                SavePrefabOverride(buffer.transform);
                extension.next = buffer;
            }
            ClearScenery(scene, points);
            Debug.Log($"[Campaign] {scene.name}: {name} {extension.Length:F1} m langer.");
        }

        internal static void ClearScenery(Scene scene, List<Vector3> points)
        {
            var props = scene.GetRootGameObjects().FirstOrDefault(x => x.name == "PaintedProps");
            if (!props) return;
            foreach (string category in new[] { "Trees", "Rocks", "Plants" })
            {
                var group = props.transform.Find(category);
                if (!group) continue;
                float width = category == "Trees" ? 4.5f : 2.35f;
                foreach (Transform item in group)
                    if (points.Any(p => Mathf.Abs(p.y - item.position.y) < 3f &&
                        Vector3.ProjectOnPlane(p - item.position, Vector3.up).sqrMagnitude < width * width))
                    {
                        item.gameObject.SetActive(false);
                        SavePrefabOverride(item.gameObject);
                    }
            }
        }

        private static TrackPiece BuildTrack(Transform root, Terrain terrain, string name, List<Vector3> source,
            Vector3 startDirection, Vector3 endDirection, float bedEnd = float.PositiveInfinity)
        {
            var distances = new float[source.Count];
            for (int i = 1; i < source.Count; i++)
                distances[i] = distances[i - 1] + Vector3.Distance(source[i - 1], source[i]);
            float length = distances[distances.Length - 1];
            int segments = Mathf.CeilToInt(length / .75f);
            var points = new Vector3[segments + 1];
            int sourceIndex = 1;
            for (int i = 0; i <= segments; i++)
            {
                float d = length * i / segments;
                while (sourceIndex < source.Count - 1 && distances[sourceIndex] < d) sourceIndex++;
                float t = Mathf.InverseLerp(distances[sourceIndex - 1], distances[sourceIndex], d);
                points[i] = Vector3.Lerp(source[sourceIndex - 1], source[sourceIndex], t);
            }

            var path = new GameObject(name).transform;
            path.SetParent(root, false);
            path.position = points[0];
            Transform Point(string name, Vector3 p)
            {
                var t = new GameObject(name).transform;
                t.SetParent(path);
                t.position = p;
                return t;
            }
            Vector3 first = points[0], last = points[segments];
            var start = Point("Socket_Start", first);
            var startForward = Point("Socket_Start_Fwd", first + startDirection);
            var end = Point("Socket_End", last);
            var endForward = Point("Socket_End_Fwd", last + endDirection);
            var waypoints = points.Select((p, i) => Point("Path_" + i.ToString("00"), p)).ToArray();
            var track = path.gameObject.AddComponent<TrackPiece>();
            track.start = start; track.startForward = startForward; track.end = end; track.endForward = endForward;
            track.pathPoints = waypoints;
            const string materials = "Assets/Art/Materials/Environment/Track/M_Track_";
            var rail = AssetDatabase.LoadAssetAtPath<Material>(materials + "Rail.mat");
            var timber = AssetDatabase.LoadAssetAtPath<Material>(materials + "Sleeper.mat");
            var gravel = AssetDatabase.LoadAssetAtPath<Material>(materials + "Bed.mat");
            var rotations = new Quaternion[points.Length];
            for (int i = 0; i <= segments; i++)
            {
                Vector3 direction = i == 0 ? startDirection : i == segments ? endDirection : points[i + 1] - points[i - 1];
                rotations[i] = Quaternion.LookRotation(direction);
            }
            for (int i = 1; i <= segments; i++)
            {
                var rotation = Quaternion.LookRotation(points[i] - points[i - 1]);
                Vector3 center = (points[i] + points[i - 1]) * .5f - rotation * Vector3.up * .228f;
                Box(path, "Dwarsligger", center, rotation, new Vector3(3.5f, .15f, .45f), timber, true);
            }
            foreach (float gaugeOffset in new[] { -1.29f, 1.29f })
                TrackStrip("Rail", rail, segments, _ => .15f, gaugeOffset, .078f, .06f, 0f);

            // Leave the last sleepers and rails exposed where construction ends over the ravine.
            int bedSegments = Mathf.Min(segments, Mathf.FloorToInt(Mathf.Min(length, bedEnd) / length * segments));
            TrackStrip("Spoorbedding", gravel, bedSegments,
                i => Mathf.Max(.55f, points[i].y - Ground(terrain, points[i], points[i].y - .5f) + .05f),
                0f, 2.3f, 1.65f, -.24f);

            void TrackStrip(string stripName, Material material, int count, System.Func<int, float> depth,
                float offset, float bottomHalf, float topHalf, float top)
            {
                if (count < 1) return;
                var vertices = new List<Vector3>();
                var triangles = new List<int>();
                for (int row = 0; row <= count; row++)
                {
                    float bottom = -depth(row);
                    var profile = new[] { new Vector3(offset - bottomHalf, bottom), new Vector3(offset - topHalf, top),
                        new Vector3(offset + topHalf, top), new Vector3(offset + bottomHalf, bottom) };
                    foreach (var vertex in profile)
                        vertices.Add(points[row] - first + rotations[row] * vertex);
                }
                for (int row = 0; row < count; row++)
                    for (int side = 0; side < 4; side++)
                    {
                        int a = row * 4 + side, b = row * 4 + (side + 1) % 4;
                        triangles.AddRange(new[] { a, a + 4, b, b, a + 4, b + 4 });
                    }
                int tail = count * 4;
                triangles.AddRange(new[] { 0, 1, 2, 0, 2, 3, tail, tail + 2, tail + 1, tail, tail + 3, tail + 2 });
                var mesh = new Mesh { name = stripName };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                var strip = new GameObject(stripName);
                strip.transform.SetParent(path, false);
                strip.AddComponent<MeshFilter>().sharedMesh = mesh;
                strip.AddComponent<MeshRenderer>().sharedMaterial = material;
                strip.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            return track;
        }

        internal static float Ground(Terrain terrain, Vector3 p, float fallback) => terrain
            ? terrain.SampleHeight(p) + terrain.transform.position.y : fallback;

        internal static StationSign RouteBoard(Transform root, Terrain terrain, Vector3 rail, Vector3 forward, string message)
        {
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .5f) return null;
            const string path = "Assets/Art/Prefabs/Station/Props/Prop_StationSign.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab || !prefab.GetComponentInChildren<StationSign>()) return null;

            // eerst een vrije plek zoeken, dan pas het bord maken (anders telt het nieuwe bord als buur)
            if (!ClearSpot(root.gameObject.scene, rail, Vector3.Cross(Vector3.up, forward), 3.75f, true, out var place)) return null;
            var board = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
            board.name = message;
            var sign = board.GetComponentInChildren<StationSign>();
            Vector3 face = board.transform.InverseTransformDirection(sign.transform.forward);
            place.y = Ground(terrain, place, rail.y - .5f);
            board.transform.SetPositionAndRotation(place, Quaternion.LookRotation(-forward) * Quaternion.Inverse(Quaternion.LookRotation(face)));
            foreach (var collider in board.GetComponentsInChildren<Collider>())
            {
                collider.enabled = false;
                SavePrefabOverride(collider);
            }
            sign.ShowIcon = false;
            sign.Text = message;
            SavePrefabOverride(sign);
            return sign;
        }

        /// <summary>Tekstbord (bv. haltenaam) op het stationsbord met bordletters.</summary>
        internal static void Sign(Transform root, Terrain terrain, Vector3 rail, Vector3 forward, string message) =>
            RouteBoard(root, terrain, rail, forward, message.Replace('\n', ' '));

        /// <summary>Symboolbord uit de bordenset (geel met zwart silhouet) rechts naast het spoor, vrij van elk spoor.</summary>
        internal static GameObject SymbolSign(Transform root, Terrain terrain, Vector3 rail, Vector3 forward, string model, string name) =>
            PlaceSign(root, terrain, rail, forward, Vector3.Cross(Vector3.up, forward), 3.75f, true, $"{SignModels}/{model}.fbx", name);

        internal const string SignModels = "Assets/Art/Models/Environment/Desert";

        /// <summary>Zet een bordmodel naast het spoor met de voorkant naar de trein: minstens TrackClearance van elk
        /// spoor en niet binnen 4 m van een ander bord. Geen geschikte plek: geen bord.</summary>
        static GameObject PlaceSign(Transform root, Terrain terrain, Vector3 rail, Vector3 forward, Vector3 side, float offset,
            bool bothSides, string modelPath, string name)
        {
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (!model || forward.sqrMagnitude < .5f) return null;
            if (!ClearSpot(root.gameObject.scene, rail, side, offset, bothSides, out var place)) return null;
            place.y = Ground(terrain, place, rail.y - .5f) - .05f;
            var sign = (GameObject)PrefabUtility.InstantiatePrefab(model, root);
            sign.name = name;
            sign.transform.SetPositionAndRotation(place, Quaternion.LookRotation(-forward));
            return sign;
        }

        /// <summary>Minimale afstand (m) van een bord tot de hartlijn van elk spoor: trein ±1,5 m breed plus marge.</summary>
        internal const float TrackClearance = 3f;

        /// <summary>Zoekt naast het spoor een plek die van elk spoor in de scène (ook zijsporen en doorsteken) vrij is:
        /// eerst op 'offset', dan verder naar buiten, en desgewenst aan de andere kant.</summary>
        internal static bool ClearSpot(Scene scene, Vector3 rail, Vector3 side, float offset, bool bothSides, out Vector3 place)
        {
            side = Vector3.ProjectOnPlane(side, Vector3.up).normalized;
            foreach (float sign in bothSides ? new[] { 1f, -1f } : new[] { 1f })
                foreach (float extra in new[] { 0f, 1.3f, 2.6f })
                {
                    place = rail + side * sign * (offset + extra);
                    if (TrackDistance(scene, place) >= TrackClearance && !NearSign(scene, place)) return true;
                }
            place = rail;
            return false;
        }

        /// <summary>Staat er binnen 4 m al een bord (bochtbord, symboolbord of stationsbord)?</summary>
        internal static bool NearSign(Scene scene, Vector3 point) =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>()).Any(t =>
                (t.name.StartsWith("Bochtbord") || t.name.StartsWith("Bord ·") || t.GetComponent<StationSign>()) &&
                new Vector2(t.position.x - point.x, t.position.z - point.z).sqrMagnitude < 4f * 4f);

        /// <summary>Horizontale afstand (m) van een punt tot de dichtstbijzijnde spoorhartlijn in de scène.</summary>
        internal static float TrackDistance(Scene scene, Vector3 point)
        {
            float best = float.MaxValue;
            foreach (var piece in Components<TrackPiece>(scene))
            {
                if (!piece.HasSockets || ((piece.StartPosition + piece.EndPosition) * .5f - point).sqrMagnitude > 50f * 50f) continue;
                int steps = Mathf.Max(2, Mathf.CeilToInt(piece.Length / .75f));
                for (int i = 0; i <= steps; i++)
                {
                    piece.Evaluate(i / (float)steps, out var on, out _);
                    best = Mathf.Min(best, new Vector2(on.x - point.x, on.z - point.z).magnitude);
                }
            }
            return best;
        }

        internal const string ChevronModel = "Assets/Art/Models/Environment/Desert/Sign_Chevron_01.fbx";

        /// <summary>Woestijnlevels: de chevronborden vóór een bocht (naast recht spoor of een flauwe bocht) worden het kleine
        /// bochtbord op dezelfde plek; de chevrons in de bocht zelf blijven. Zoals level 5.</summary>
        static void SmallSignsBeforeCurves(Scene scene)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{SignModels}/Sign_Curve_01.fbx");
            if (!model) return;
            var pieces = Components<TrackPiece>(scene).Where(p => p.HasSockets).ToArray();
            var chevrons = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>())
                .Where(t => t.name.StartsWith("Bochtbord")).ToList();
            foreach (var chevron in chevrons)
            {
                TrackPiece nearest = null;
                float best = float.MaxValue;
                foreach (var piece in pieces)
                {
                    if (((piece.StartPosition + piece.EndPosition) * .5f - chevron.position).sqrMagnitude > 40f * 40f) continue;
                    for (int i = 0; i <= 8; i++)
                    {
                        piece.Evaluate(i / 8f, out var on, out _);
                        float d = new Vector2(on.x - chevron.position.x, on.z - chevron.position.z).sqrMagnitude;
                        if (d < best) { best = d; nearest = piece; }
                    }
                }
                if (!nearest || Mathf.Abs(nearest.TurnDegrees) >= 25f) continue;   // staat in de bocht: chevron blijft
                bool rightTurn = chevron.name.EndsWith("rechts");
                var sign = (GameObject)PrefabUtility.InstantiatePrefab(model, chevron.parent);
                sign.name = rightTurn ? "Bord · bocht rechts" : "Bord · bocht links";
                sign.transform.SetPositionAndRotation(chevron.position, chevron.rotation);
                // de bochtpijl wijst in het model naar rechts (gezien vanuit de trein): spiegelen voor links
                if (!rightTurn) sign.transform.localScale = new Vector3(-1f, 1f, 1f);
                chevron.gameObject.SetActive(false);
            }
        }

        /// <summary>Bochtbord aan de buitenkant van de bocht: klein (Sign_Curve_01, ruit met bochtpijl) vóór de bocht, of het
        /// brede chevronbord (Sign_Chevron_01) in de bocht.</summary>
        internal static void CurveSign(Transform root, Terrain terrain, Vector3 rail, Vector3 forward, bool rightTurn, bool small)
        {
            Vector3 outside = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(forward, Vector3.up).normalized) * (rightTurn ? -1f : 1f);
            string side = rightTurn ? "rechts" : "links";
            var sign = PlaceSign(root, terrain, rail, forward, outside, 3.9f, false, small ? $"{SignModels}/Sign_Curve_01.fbx" : ChevronModel,
                small ? $"Bord · bocht {side}" : $"Bochtbord · {side}");
            // Gezien vanuit de trein (de FBX spiegelt X) wijzen de chevrons naar links en de bochtpijl naar rechts.
            if (sign && (small ? !rightTurn : rightTurn)) sign.transform.localScale = new Vector3(-1f, 1f, 1f);
        }

        internal static GameObject Box(Transform root, string name, Vector3 position, Quaternion rotation,
            Vector3 size, Material material, bool solid)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(root, false);
            box.transform.SetPositionAndRotation(position, rotation);
            box.transform.localScale = size;
            box.GetComponent<BoxCollider>().enabled = solid;
            if (material) box.GetComponent<Renderer>().sharedMaterial = material;
            return box;
        }
    }
}
