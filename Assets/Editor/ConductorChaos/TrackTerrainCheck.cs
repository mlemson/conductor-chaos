using System;
using ConductorChaos.Track;
using UnityEditor;
using UnityEngine;

namespace ConductorChaos.EditorTools
{
    public static class TrackTerrainCheck
    {
        [MenuItem("Conductor Chaos/Art/Track/Check Terrain Fitting")]
        public static void Run()
        {
            var data = new TerrainData { heightmapResolution = 33, size = new Vector3(20, 10, 20) };
            var heights = new float[33, 33];
            for (int z = 0; z < 33; z++)
                for (int x = 0; x < 33; x++) heights[z, x] = x / 160f;
            data.SetHeights(0, 0, heights);
            var terrain = Terrain.CreateTerrainGameObject(data);
            var root = new GameObject("Track fitting test");
            try
            {
                var piece = root.AddComponent<TrackPiece>();
                piece.start = Socket(root, "start", new Vector3(2, 1.43f, 5));
                piece.startForward = Socket(root, "startForward", new Vector3(3, 1.43f, 5));
                piece.end = Socket(root, "end", new Vector3(8, 1.43f, 5));
                piece.endForward = Socket(root, "endForward", new Vector3(9, 1.43f, 5));
                var anchor = piece.StartPosition;
                TrackBuilderWindow.FitToTerrain(piece, false);
                float expected = data.GetInterpolatedHeight(piece.EndPosition.x / 20f, piece.EndPosition.z / 20f) + 0.43f;
                if (Vector3.Distance(anchor, piece.StartPosition) > 0.001f || Mathf.Abs(piece.EndPosition.y - expected) > 0.02f)
                    throw new Exception("Track terrain fitting failed to preserve the connection or match the slope.");

                anchor = piece.EndPosition;
                TrackBuilderWindow.FitToTerrain(piece, true);
                expected = data.GetInterpolatedHeight(piece.StartPosition.x / 20f, piece.StartPosition.z / 20f) + 0.43f;
                if (Vector3.Distance(anchor, piece.EndPosition) > 0.001f || Mathf.Abs(piece.StartPosition.y - expected) > 0.02f)
                    throw new Exception("Reverse track fitting failed to preserve the connection or match the slope.");

                root.name = "Track_Ramp_Up_12m";
                var rotation = root.transform.rotation;
                TrackBuilderWindow.FitToTerrain(piece, false);
                if (Quaternion.Angle(rotation, root.transform.rotation) > 0.001f)
                    throw new Exception("An elevated ramp must not be fitted to the terrain.");

                root.name = "Track fitting test";
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                for (int z = 0; z < 33; z++)
                    for (int x = 0; x < 33; x++)
                        heights[z, x] = x >= 7 && x <= 9 ? .16f : .1f;
                data.SetHeights(0, 0, heights);
                var start = piece.StartPosition;
                var end = piece.EndPosition;
                var center = (start + end) * .5f;
                float uncoveredHeight = terrain.GetComponent<Terrain>().SampleHeight(new Vector3(center.x, 0f, 12f));
                int repairUndoGroup = Undo.GetCurrentGroup() + 1;
                try
                {
                    if (ExistingTrackTerrain.Repair(root.scene, new[] { root }) != 1 ||
                        ExistingTrackTerrain.Repair(root.scene, new[] { root }) != 0 ||
                        piece.StartPosition != start || piece.EndPosition != end ||
                        Mathf.Abs(terrain.GetComponent<Terrain>().SampleHeight(new Vector3(center.x, 0f, 12f)) - uncoveredHeight) > .001f)
                        throw new Exception("Repair must expose the buried middle of an existing track without moving either connection or distant ground.");
                    Undo.RevertAllDownToGroup(repairUndoGroup);
                    if (Mathf.Abs(terrain.GetComponent<Terrain>().SampleHeight(center) - 1.6f) > .002f)
                        throw new Exception("Undo did not restore the ground under the track.");
                }
                finally
                {
                    if (Undo.GetCurrentGroup() >= repairUndoGroup) Undo.RevertAllDownToGroup(repairUndoGroup);
                }
                Debug.Log("Track terrain fitting, existing-track repair and Undo checks passed.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(terrain);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        static Transform Socket(GameObject root, string name, Vector3 position)
        {
            var socket = new GameObject(name).transform;
            socket.SetParent(root.transform, false);
            socket.position = position;
            return socket;
        }
    }
}

