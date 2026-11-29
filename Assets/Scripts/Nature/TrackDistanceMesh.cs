using System;
using System.Collections.Generic;
using ConductorChaos.Track;
using UnityEngine;

namespace ConductorChaos.Nature
{
    internal static class TrackDistanceMesh
    {
        private static readonly int RampMid = Shader.PropertyToID("_Ramp2");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        // Only ordinary track and scenery that uses the same cross-section. Switches,
        // damage, viaducts and dead ends carry silhouettes or gameplay cues of their own.
        internal static bool IsSupported(Transform owner) =>
            owner.name.StartsWith("Track_Straight_", StringComparison.Ordinal) ||
            owner.name.StartsWith("Track_Curve_", StringComparison.Ordinal) ||
            owner.name == "Opstelrail";

        internal static bool TryBuild(Transform owner, Renderer[] originals, out Mesh middle, out Mesh far)
        {
            middle = far = null;
            var piece = owner.GetComponent<TrackPiece>();
            if (piece && !piece.HasSockets) return false;
            // Decorative yard rails still have the kit's model sockets, even with TrackPiece removed.
            var start = piece ? piece.start : owner.Find("Socket_Start");
            var end = piece ? piece.end : owner.Find("Socket_End");
            if (!start || !end) return false;
            float length = piece ? piece.Length : Vector3.Distance(start.position, end.position);
            if (length < .1f) return false;

            if (!TryColors(originals, out var bed, out var rail, out var sleeper)) return false;
            Color surface = Color.Lerp(bed, sleeper, .46f);
            Color mutedRail = Color.Lerp(surface, rail, .44f);
            var up = owner.TransformVector(Vector3.up);
            var profile = new[]
            {
                new Vector2(-2.10f, -.43f), new Vector2(-1.51f, -.18f), new Vector2(1.51f, -.18f), new Vector2(2.10f, -.43f),
                new Vector2(-1.38f, -.015f), new Vector2(-1.20f, -.015f),
                new Vector2(1.20f, -.015f), new Vector2(1.38f, -.015f)
            };
            var colors = new[] { bed, surface, surface, bed, mutedRail, mutedRail, mutedRail, mutedRail };
            bool curved = piece && (Mathf.Abs(piece.TurnDegrees) > .1f || piece.pathPoints is { Length: > 1 });
            int segments = curved ? Mathf.CeilToInt(length / 1.5f) : 1;
            middle = Build(8);
            far = Build(4);
            return true;

            Mesh Build(int stride)
            {
                var vertices = new List<Vector3>((segments + 1) * stride);
                var vertexColors = new List<Color>((segments + 1) * stride);
                var triangles = new List<int>(segments * (stride == 8 ? 30 : 18));
                for (int row = 0; row <= segments; row++)
                {
                    float t = (float)row / segments;
                    Vector3 position = Vector3.Lerp(start.position, end.position, t);
                    Vector3 forward = (end.position - start.position).normalized;
                    if (piece) piece.Evaluate(t, out position, out forward);
                    var cross = Vector3.Cross(owner.up, forward).normalized;
                    var right = owner.TransformVector(owner.InverseTransformDirection(cross));
                    for (int column = 0; column < stride; column++)
                    {
                        vertices.Add(owner.InverseTransformPoint(position + right * profile[column].x + up * profile[column].y));
                        vertexColors.Add(colors[column]);
                    }

                    if (row == 0) continue;
                    int offset = (row - 1) * stride;
                    for (int column = 0; column < 3; column++) Quad(offset + column);
                    if (stride == 8) { Quad(offset + 4); Quad(offset + 6); }
                }

                var mesh = new Mesh { name = stride == 8 ? "Continuous track" : "Distant track bed" };
                mesh.SetVertices(vertices);
                mesh.SetColors(vertexColors);
                mesh.SetTriangles(triangles, 0);
                mesh.UploadMeshData(true);
                return mesh;

                void Quad(int left)
                {
                    triangles.Add(left); triangles.Add(left + stride); triangles.Add(left + 1);
                    triangles.Add(left + 1); triangles.Add(left + stride); triangles.Add(left + stride + 1);
                }
            }
        }

        private static bool TryColors(Renderer[] renderers, out Color bed, out Color rail, out Color sleeper)
        {
            bed = rail = sleeper = default;
            foreach (var renderer in renderers)
                foreach (var material in renderer.sharedMaterials)
                {
                    if (!material || !material.HasProperty(RampMid) && !material.HasProperty(BaseColor)) continue;
                    Color color = material.GetColor(material.HasProperty(RampMid) ? RampMid : BaseColor);
                    if (QualitySettings.activeColorSpace == ColorSpace.Linear) color = color.linear;
                    if (material.name.StartsWith("M_Track_Bed", StringComparison.Ordinal)) bed = color;
                    if (material.name.StartsWith("M_Track_Rail", StringComparison.Ordinal)) rail = color;
                    if (material.name.StartsWith("M_Track_Sleeper", StringComparison.Ordinal)) sleeper = color;
                }
            return bed.a > 0f && rail.a > 0f && sleeper.a > 0f;
        }
    }
}
