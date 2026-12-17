using System;
using UnityEngine;

namespace ConductorChaos.Stations
{
    // References to existing artwork. Meshes and materials remain shared with the kit.
    public sealed class HighlandProps : ScriptableObject
    {
        [Serializable] public sealed class Part
        {
            public Mesh mesh;
            public Material[] materials;
            public Vector3 position, scale;
            public Quaternion rotation;
        }
        [Serializable] public sealed class Model
        {
            public string key;
            public Part[] parts;
            public Bounds bounds;
            public Vector3[] vertices;
            public int[] triangles;
            [NonSerialized] public Mesh shape;
        }
        public GameObject stationSign;
        public Material terrainStyle;
        public Material waterSurface;
        public Material sky;
        public TerrainLayer grass, rock, drySand, dryRock, snow;
        public Model[] models;
        readonly System.Collections.Generic.Dictionary<string,Model> lookup = new();

        internal void Prepare(System.Collections.Generic.List<Mesh> owned)
        {
            lookup.Clear();
            foreach (var model in models)
            {
                lookup[model.key] = model;
                if (model.triangles == null || model.triangles.Length == 0) continue;
                model.shape = new Mesh { name = model.key, vertices = model.vertices, triangles = model.triangles };
                owned.Add(model.shape);
            }
        }

        internal bool Place(string key, Transform parent, Vector3 position, float angle, float scale = 1f)
            => lookup.TryGetValue(key, out var model) && PlaceModel(model, parent, position, angle, scale);

        public static bool PlaceModel(Model model, Transform parent, Vector3 position, float angle, float scale)
        {
            if (model.parts.Length == 0) return false;
            string key = model.key;
            var root = new GameObject(key).transform;
            root.SetParent(parent, false);
            root.localPosition = position;
            root.localRotation = Quaternion.Euler(0, angle, 0);
            root.localScale = Vector3.one * scale;
            var renderers = new Renderer[model.parts.Length];
            for (int i = 0; i < model.parts.Length; i++)
            {
                var part = model.parts[i];
                var child = new GameObject(part.mesh.name);
                child.transform.SetParent(root, false);
                child.transform.localPosition = part.position;
                child.transform.localRotation = part.rotation;
                child.transform.localScale = part.scale;
                child.AddComponent<MeshFilter>().sharedMesh = part.mesh;
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = part.materials;
                if (key is "cloud" or "wisps")
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[i] = renderer;
            }
            if (model.shape)
                root.gameObject.AddComponent<MeshCollider>().sharedMesh = model.shape;
            else if (key is "oak" or "birch" or "willow" or "beech" or "maple" or "chestnut" or
                "pine" or "snowPine" or "fir" or "frostFir" or "farPine" or "cactus" or "lamp")
            {
                var trunk = root.gameObject.AddComponent<CapsuleCollider>();
                trunk.radius = key == "lamp" ? .105f : .22f;
                trunk.height = key == "lamp" ? 3f : 2.8f;
                trunk.center = Vector3.up * (trunk.height * .5f);
            }
            else if (key is not ("cloud" or "wisps" or "grassTuft" or "flowers" or "reeds" or
                     "scrub" or "balloon" or "balloonBlue" or "peak" or "ridgePair" or "mesa"))
            {
                var local = model.bounds;
                if (key is "rock" or "granite" or "snowRock" or "boulder" or "crags" or "bush" or "blossom")
                    local.size = Vector3.Scale(local.size, new Vector3(.76f, .9f, .76f));
                Box(root.gameObject, local);
            }
            var lod = root.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.012f, renderers) });
            lod.RecalculateBounds();
            return true;
        }

        static void Box(GameObject target, Bounds bounds)
        {
            var box = target.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = Vector3.Max(bounds.size, Vector3.one * .025f);
        }
    }
}
