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
