using System.Collections.Generic;
using UnityEngine;

namespace ConductorChaos.Playground
{
    // Cosmetic and local: rolls the wheels by the distance the loco actually moved, and drives the
    // coupling rods, crossheads and main rods from the crank pins. Each client measures its own copy.
    internal sealed class TrainRunningGear : MonoBehaviour
    {
        private readonly List<(Transform node, Quaternion rest)> wheels = new();
        private readonly List<(Transform node, Vector3 rest)> couplingRods = new();
        private readonly List<(Transform crosshead, Transform rod, Vector3 pivot, Vector3 pin, Quaternion rest)> mainRods = new();
        private Vector3 lastPosition;
        private float radius, crank, angle;

        internal static void Attach(Transform wheelsRoot)
        {
            if (wheelsRoot.GetComponent<TrainRunningGear>()) return;
            var gear = wheelsRoot.gameObject.AddComponent<TrainRunningGear>();
            if (!gear.Collect()) Destroy(gear);
        }

        private const string SpinName = "SpinningWheels";
        private static readonly Dictionary<Mesh, BakedSplit> splits = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() => splits.Clear();

        /// <summary>Wagons, tender and depot models bake their wheels into one underframe mesh. Cut each wheel (tyre, hub,
        /// cap) out into its own node under a "SpinningWheels" root, so the same rolling code turns them.</summary>
        internal static void AttachVehicle(Transform vehicle)
        {
            if (!vehicle) return;
            foreach (var filter in vehicle.GetComponentsInChildren<MeshFilter>(true))
            {
                var node = filter.transform;
                if (node.name.StartsWith("Wheel") && node.parent && node.parent.name == "Wheels") continue; // steam loco: already separate
                if (node.Find(SpinName) || !filter.TryGetComponent<MeshRenderer>(out var source) || !source.enabled) continue;
                var split = Split(filter.sharedMesh, source.sharedMaterials);
                if (split == null) continue;
                var holder = new GameObject(SpinName).transform;
                holder.gameObject.layer = filter.gameObject.layer;
                holder.SetParent(node, false);
                var block = new MaterialPropertyBlock();
                source.GetPropertyBlock(block);
                for (int i = 0; i < split.Wheels.Count; i++)
                {
                    var wheel = new GameObject("Wheel" + i, typeof(MeshFilter), typeof(MeshRenderer));
                    wheel.layer = holder.gameObject.layer;
                    wheel.transform.SetParent(holder, false);
                    wheel.transform.localPosition = split.Wheels[i].center;
                    wheel.GetComponent<MeshFilter>().sharedMesh = split.Wheels[i].mesh;
                    var renderer = wheel.GetComponent<MeshRenderer>();
                    renderer.sharedMaterials = source.sharedMaterials;
                    renderer.shadowCastingMode = source.shadowCastingMode;
                    renderer.SetPropertyBlock(block);
                }
                filter.sharedMesh = split.Body; // colliders keep the original mesh
                Attach(holder);
            }
        }

        private sealed class BakedSplit
        {
            public Mesh Body;
            public readonly List<(Mesh mesh, Vector3 center)> Wheels = new();
        }

        private static BakedSplit Split(Mesh mesh, Material[] materials)
        {
            if (!mesh || !mesh.isReadable) return null;
            if (splits.TryGetValue(mesh, out var cached) && (cached == null || cached.Body)) return cached;
            splits[mesh] = null;
            int wheelSub = -1;
            for (int s = 0; s < Mathf.Min(materials.Length, mesh.subMeshCount) && wheelSub < 0; s++)
                if (materials[s] && materials[s].name.IndexOf("Wheel", System.StringComparison.OrdinalIgnoreCase) >= 0) wheelSub = s;
            if (wheelSub < 0) return null;

            // Islands: triangles joined by shared corners (flat shading duplicates vertices, so join by position).
            var vertices = mesh.vertices;
            var parent = new int[vertices.Length];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Root(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
            void Join(int a, int b) { a = Root(a); b = Root(b); if (a != b) parent[a] = b; }
            var byPosition = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vertices.Length; i++)
            {
                var key = Vector3Int.RoundToInt(vertices[i] * 1000f);
                if (byPosition.TryGetValue(key, out int other)) Join(i, other); else byPosition[key] = i;
            }
            var triangles = new int[mesh.subMeshCount][];
            for (int s = 0; s < triangles.Length; s++)
            {
                triangles[s] = mesh.GetTriangles(s);
                for (int k = 0; k < triangles[s].Length; k += 3) { Join(triangles[s][k], triangles[s][k + 1]); Join(triangles[s][k + 1], triangles[s][k + 2]); }
            }
            var islands = new Dictionary<int, (Bounds bounds, bool tyre)>();
            for (int s = 0; s < triangles.Length; s++)
                for (int k = 0; k < triangles[s].Length; k++)
                {
                    int root = Root(triangles[s][k]);
                    var p = vertices[triangles[s][k]];
                    if (islands.TryGetValue(root, out var island)) island.bounds.Encapsulate(p);
                    else island = (new Bounds(p, Vector3.zero), false);
                    islands[root] = (island.bounds, island.tyre || s == wheelSub);
                }

            // A tyre is a disc around the local Z axis (the axle), as in train_kit.py.
            var wheels = new List<Bounds>();
            foreach (var island in islands.Values)
            {
                var e = island.bounds.extents;
                if (island.tyre && e.x > .15f && e.x < .8f && Mathf.Abs(e.x - e.y) < e.x * .12f && e.z < e.x * .8f) wheels.Add(island.bounds);
            }
            if (wheels.Count == 0) return null;
            var owner = new Dictionary<int, int>();
            foreach (var pair in islands)
                for (int w = 0; w < wheels.Count; w++)
                {
                    Bounds b = pair.Value.bounds, t = wheels[w];
                    float r = t.extents.x + .01f, z = t.extents.z + .06f; // hubs and caps stick out past the tyre
                    if (b.min.x >= t.center.x - r && b.max.x <= t.center.x + r && b.min.y >= t.center.y - r && b.max.y <= t.center.y + r &&
                        b.min.z >= t.center.z - z && b.max.z <= t.center.z + z) { owner[pair.Key] = w; break; }
                }

            var parts = new WheelMesh[wheels.Count];
            for (int w = 0; w < parts.Length; w++) parts[w] = new WheelMesh(mesh, vertices, wheels[w].center);
            var split = new BakedSplit { Body = Object.Instantiate(mesh) };
            split.Body.name = mesh.name + " (wheels cut out)";
            for (int s = 0; s < triangles.Length; s++)
            {
                var kept = new List<int>(triangles[s].Length);
                for (int k = 0; k < triangles[s].Length; k += 3)
                {
                    if (owner.TryGetValue(Root(triangles[s][k]), out int w)) parts[w].Add(s, triangles[s], k, s == wheelSub);
                    else { kept.Add(triangles[s][k]); kept.Add(triangles[s][k + 1]); kept.Add(triangles[s][k + 2]); }
                }
                split.Body.SetTriangles(kept, s, false);
            }
            for (int w = 0; w < parts.Length; w++)
                split.Wheels.Add((parts[w].Build(wheelSub, wheels[w].extents.x), wheels[w].center));
            return splits[mesh] = split;
        }

        // One cut-out wheel, re-centred on its axle, plus a few bolt heads so the turning reads on a round hub.
        private sealed class WheelMesh
        {
            private readonly Vector3[] sourceVertices, sourceNormals;
            private readonly Color[] sourceColors;
            private readonly Vector2[] sourceUv;
            private readonly Vector3 center;
            private readonly Dictionary<int, int> remap = new();
            private readonly List<Vector3> vertices = new(), normals = new();
            private readonly List<Color> colors = new();
            private readonly List<Vector2> uv = new();
            private readonly List<int>[] triangles;
            private Color tyreColor = Color.white;
            private float front = float.MinValue, back = float.MaxValue;

            public WheelMesh(Mesh mesh, Vector3[] meshVertices, Vector3 axle)
            {
                sourceVertices = meshVertices;
                sourceNormals = mesh.normals;
                sourceColors = mesh.colors;
                sourceUv = mesh.uv;
                center = axle;
                triangles = new List<int>[mesh.subMeshCount];
                for (int s = 0; s < triangles.Length; s++) triangles[s] = new List<int>();
            }

            public void Add(int sub, int[] source, int start, bool tyre)
            {
                for (int c = 0; c < 3; c++)
                {
                    int old = source[start + c];
                    if (!remap.TryGetValue(old, out int index))
                    {
                        remap[old] = index = vertices.Count;
                        var p = sourceVertices[old] - center;
                        vertices.Add(p);
                        front = Mathf.Max(front, p.z);
                        back = Mathf.Min(back, p.z);
                        normals.Add(sourceNormals.Length > old ? sourceNormals[old] : Vector3.forward);
                        var color = sourceColors.Length > old ? sourceColors[old] : Color.white;
                        if (tyre) tyreColor = color;
                        colors.Add(color);
                        uv.Add(sourceUv.Length > old ? sourceUv[old] : Vector2.zero);
                    }
                    triangles[sub].Add(index);
                }
            }

            public Mesh Build(int boltSub, float radius)
            {
                float size = radius * .07f;
                for (int i = 0; i < 3; i++)
                {
                    var turn = Quaternion.AngleAxis(i * 120f, Vector3.forward);
                    Bolt(boltSub, turn, turn * new Vector3(0f, radius * .2f, front), size, 1f);
                    Bolt(boltSub, turn, turn * new Vector3(0f, radius * .2f, back), size, -1f);
                }
                var result = new Mesh { name = "Wheel" };
                result.SetVertices(vertices);
                result.SetNormals(normals);
                result.SetColors(colors);
                result.SetUVs(0, uv);
                result.subMeshCount = triangles.Length;
                for (int s = 0; s < triangles.Length; s++) result.SetTriangles(triangles[s], s);
                result.RecalculateBounds();
                return result;
            }

            // Square bolt head: sunk a little into the hub face, standing one half-width proud of it (buried end left open).
            private void Bolt(int sub, Quaternion turn, Vector3 at, float half, float outward)
            {
                Vector3 x = turn * Vector3.right, y = turn * Vector3.up, z = Vector3.forward * outward;
                Vector3 middle = at + z * (half * .25f);
                float depth = half * .75f;
                Face(sub, middle, x, y, half, z, depth, half);
                Face(sub, middle, -x, y, half, z, depth, half);
                Face(sub, middle, y, x, half, z, depth, half);
                Face(sub, middle, -y, x, half, z, depth, half);
                Face(sub, middle, z, x, half, y, half, depth);
            }

            private void Face(int sub, Vector3 middle, Vector3 normal, Vector3 a, float halfA, Vector3 b, float halfB, float offset)
            {
                Vector3 c = middle + normal * offset;
                a *= halfA;
                b *= halfB;
                int first = vertices.Count;
                vertices.Add(c - a - b); vertices.Add(c + a - b); vertices.Add(c + a + b); vertices.Add(c - a + b);
                for (int k = 0; k < 4; k++) { normals.Add(normal); colors.Add(tyreColor); uv.Add(Vector2.zero); }
                // Unity treats a triangle as front-facing when Cross(p1 - p0, p2 - p0) points at the viewer.
                if (Vector3.Dot(Vector3.Cross(a, b), normal) > 0f)
                    triangles[sub].AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                else triangles[sub].AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
            }
        }

        private bool Collect()
        {
            var axles = new List<Transform>();
            foreach (Transform child in transform)
            {
                if (child.name.StartsWith("Wheel")) { wheels.Add((child, child.localRotation)); axles.Add(child); }
                else if (child.name.StartsWith("CouplingRod")) couplingRods.Add((child, child.localPosition));
            }
            if (wheels.Count == 0 || !wheels[0].node.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return false;
            radius = filter.sharedMesh.bounds.extents.y * wheels[0].node.localScale.y;
            // The coupling rod pivot sits on the crank pins, straight below the axles at rest.
            crank = couplingRods.Count > 0 ? axles[0].localPosition.y - couplingRods[0].rest.y : 0f;
            foreach (Transform child in transform)
            {
                if (!child.name.StartsWith("MainRod")) continue;
                var crosshead = transform.Find("Crosshead" + child.name.Substring("MainRod".Length));
                // The main rod drives the axle nearest to its cylinder, on its own side.
                Transform axle = null;
                foreach (var a in axles)
                    if (Mathf.Abs(a.localPosition.z - child.localPosition.z) < .5f &&
                        (!axle || Mathf.Abs(a.localPosition.x - child.localPosition.x) < Mathf.Abs(axle.localPosition.x - child.localPosition.x)))
                        axle = a;
                if (!crosshead || !axle) continue;
                mainRods.Add((crosshead, child, child.localPosition,
                    axle.localPosition + Vector3.down * crank, child.localRotation));
            }
            lastPosition = transform.position;
            return radius > .01f;
        }

        private void LateUpdate()
        {
            float travel = transform.InverseTransformVector(transform.position - lastPosition).x;
            lastPosition = transform.position;
            if (Mathf.Abs(travel) > 5f) travel = 0f; // teleport or respawn
            angle = Mathf.Repeat(angle - travel / radius * Mathf.Rad2Deg, 360f);
            var spin = Quaternion.AngleAxis(angle, Vector3.forward);
            foreach (var (node, rest) in wheels) node.localRotation = spin * rest;

            Vector3 throw_ = spin * (Vector3.down * crank) - Vector3.down * crank;
            foreach (var (node, rest) in couplingRods) node.localPosition = rest + throw_;

            foreach (var (crosshead, rod, pivot, pin, rest) in mainRods)
            {
                Vector3 restRod = pivot - pin;
                Vector3 now = pin + throw_;
                float length = new Vector2(restRod.x, restRod.y).magnitude;
                float rise = pivot.y - now.y;
                float reach = Mathf.Sqrt(Mathf.Max(0f, length * length - rise * rise));
                var head = new Vector3(now.x + Mathf.Sign(restRod.x) * reach, pivot.y, pivot.z);
                crosshead.localPosition = rod.localPosition = head;
                Vector3 rodNow = head - now;
                float turn = Mathf.Atan2(rodNow.y, rodNow.x) - Mathf.Atan2(restRod.y, restRod.x);
                rod.localRotation = Quaternion.AngleAxis(turn * Mathf.Rad2Deg, Vector3.forward) * rest;
            }
        }
    }
}
