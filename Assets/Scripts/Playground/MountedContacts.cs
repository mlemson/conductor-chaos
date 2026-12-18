using System.Collections.Generic;
using UnityEngine;

namespace ConductorChaos.Playground
{
    // Only ignore the contact between a support and its mounted parts. They still
    // collide with players, scenery and other vehicles. Preserve prior exclusions.
    internal sealed class MountedContacts
    {
        private readonly List<(Collider Support, Collider Part)> pairs = new();

        internal void IgnoreChildParts(Rigidbody vehicle)
        {
            var shapes = vehicle.GetComponentsInChildren<Collider>();
            foreach (var part in shapes)
            {
                var child = part.attachedRigidbody;
                if (child && child != vehicle && child.isKinematic)
                    Ignore(vehicle, shapes, part);
            }
        }

        internal void IgnoreMountedBody(Rigidbody support, Rigidbody mounted)
        {
            var shapes = support.GetComponentsInChildren<Collider>();
            foreach (var part in mounted.GetComponentsInChildren<Collider>())
                if (part.attachedRigidbody == mounted) Ignore(support, shapes, part);
        }

        private void Ignore(Rigidbody support, Collider[] shapes, Collider part)
        {
            if (!part.enabled || part.isTrigger) return;
            foreach (var shape in shapes)
            {
                if (!shape.enabled || shape.isTrigger || shape.attachedRigidbody != support ||
                    Physics.GetIgnoreCollision(shape, part)) continue;
                Physics.IgnoreCollision(shape, part);
                pairs.Add((shape, part));
            }
        }

        internal void Restore()
        {
            foreach (var (shape, part) in pairs)
                if (shape && part) Physics.IgnoreCollision(shape, part, false);
            pairs.Clear();
        }
    }
}