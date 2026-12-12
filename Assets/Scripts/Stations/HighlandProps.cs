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
        }
        public GameObject stationSign;
        public Model[] models;
        readonly System.Collections.Generic.Dictionary<string,Model> lookup = new();

        internal bool Place(string key, Transform parent, Vector3 position, float angle, float scale = 1f, bool solid = false)
        {
            if (lookup.Count == 0)
                foreach (var item in models) lookup[item.key] = item;
            if (!lookup.TryGetValue(key,out var model) || model.parts.Length == 0) return false;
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
                renderers[i] = renderer;
                if (solid) child.AddComponent<MeshCollider>().sharedMesh = part.mesh;
            }
            var lod = root.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.012f, renderers) });
            lod.RecalculateBounds();
            return true;
        }
    }
}
