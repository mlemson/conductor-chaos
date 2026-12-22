// Conductor Chaos — losse spullen in en om de trein (server).
// Een rijdende wagon is een kinematisch lichaam en geeft uit zichzelf te weinig wrijving. LooseItems laat alles wat op een
// treinvloer ligt met die vloer meebewegen, met een begrensde kracht: een harde duw of worp glijdt nog gewoon door.
// Gereedschap (en oma/opa) dat meereed en langs het spoor achterblijft, komt terug in de trein, zodat een rit niet vastloopt.
using System.Collections.Generic;
using ConductorChaos.Animals;
using ConductorChaos.Stations;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace ConductorChaos.Playground
{
    internal sealed class LooseItems
    {
        // Een knik in het spoor geeft losse spullen een tik van zo'n 2,5 m/s; daarboven moet de vloer ze dus nog vasthouden.
        private const float FloorGrip = 14f, SpinGrip = 60f, MaxSlip = 6f, LostDistance = 30f;
        private readonly List<Rigidbody> items = new();
        private readonly Dictionary<Rigidbody, Collider[]> shapes = new();
        private readonly Dictionary<Rigidbody, Rigidbody> floors = new();
        private readonly HashSet<Rigidbody> rode = new();
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private float nextScan;

        /// <summary>Een los voorwerp dat in één hand past: kool, gereedschap, kopje, jerrycan. Geen mens, dier of deur.</summary>
        internal static bool IsHandheld(Rigidbody item) => item && !item.isKinematic && item.mass <= 5f && IsLoose(item);

        private static bool IsLoose(Rigidbody item) => !TrainDrive.IsTrainBody(item) && !TrainVehicleDoors.IsDoor(item) &&
            !item.GetComponentInParent<PlaygroundPlayer>() && !item.GetComponentInParent<PlaygroundPassenger>() &&
            !item.GetComponentInParent<PlaygroundAnimal>();

        internal void Step(TrainDrive train, Rigidbody shovel, List<Rigidbody> coal)
        {
            if (Time.time >= nextScan)
            {
                nextScan = Time.time + .5f;
                Scan(train, shovel);
            }
            foreach (var item in items)
                if (item && !item.isKinematic) Carry(train, item);
            foreach (var piece in coal) Carry(train, piece);
        }

        private void Scan(TrainDrive train, Rigidbody shovel)
        {
            items.Clear();
            if (shovel) items.Add(shovel);
            foreach (var net in train.NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (!net || !net.TryGetComponent<Rigidbody>(out var item)) continue;
                if (IsLoose(item))
                {
                    items.Add(item);
                    // Net als de wagon: een verloren pakket mag nieuwere posities niet tegenhouden, anders verspringt het voorwerp in de trein.
                    if (net.TryGetComponent<NetworkTransform>(out var sync) && !sync.SwitchTransformSpaceWhenParented) sync.UseUnreliableDeltas = true;
                }
                if (!ReturnsToTrain(item)) continue;
                float distance = train.DistanceToTrain(item.position);
                if (distance < 5f && train.ServiceSpeed > 1f) rode.Add(item);
                else if (distance > LostDistance && rode.Contains(item) && !item.isKinematic) Return(train, item);
            }
        }

        private static bool ReturnsToTrain(Rigidbody item) =>
            item.TryGetComponent<RepairWrench>(out _) || item.TryGetComponent<TicketPunch>(out _) ||
            (item.TryGetComponent<ServiceGear>(out var gear) && gear.Kind != ServiceGear.GearKind.FuelNozzle) ||
            (item.TryGetComponent<PlaygroundPassenger>(out var passenger) && passenger.IsEscort);

        private void Carry(TrainDrive train, Rigidbody item)
        {
            var floor = FloorUnder(train, item);
            floors[item] = floor;
            if (!floor || ServiceCargo.Held(item) || item.TryGetComponent<ThrownItem>(out _)) return;
            Vector3 slip = train.GuidedPointVelocity(floor, item.worldCenterOfMass) - item.linearVelocity;
            Vector3 up = floor.rotation * Vector3.up;
            Vector3 sideways = Vector3.ProjectOnPlane(slip, up);
            if (sideways.sqrMagnitude > MaxSlip * MaxSlip) return;
            // Springt het op door een hobbel, dan houdt de vloer het nog even vast. Vallen remmen we niet af.
            Vector3 hold = sideways + up * Mathf.Min(0f, Vector3.Dot(slip, up));
            item.AddForce(Vector3.ClampMagnitude(hold, FloorGrip * Time.fixedDeltaTime), ForceMode.VelocityChange);
            // Ronde kool rolt anders bij elke hobbel een stukje verder, tot het uit de open deur valt.
            item.AddTorque(-Vector3.ClampMagnitude(item.angularVelocity, SpinGrip * Time.fixedDeltaTime), ForceMode.VelocityChange);
        }

        // De treinvloer (of het dak) waar het voorwerp op rust, ook als het op een ander voorwerp ligt dat zelf op de vloer staat.
        private Rigidbody FloorUnder(TrainDrive train, Rigidbody item)
        {
            if (!shapes.TryGetValue(item, out var colliders)) shapes[item] = colliders = item.GetComponentsInChildren<Collider>();
            Vector3 center = item.worldCenterOfMass;
            float bottom = center.y;
            foreach (var shape in colliders)
                if (shape && shape.enabled && !shape.isTrigger) bottom = Mathf.Min(bottom, shape.bounds.min.y);
            int count = Physics.SphereCastNonAlloc(center + Vector3.up * .1f, .09f, Vector3.down, hits, center.y - bottom + .35f,
                ~0, QueryTriggerInteraction.Ignore);
            Rigidbody stacked = null;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (!hit.rigidbody || hit.rigidbody == item || hit.normal.y < .65f) continue;
                var floor = train.GuidedSupport(hit.rigidbody);
                if (floor) return floor;
                if (floors.TryGetValue(hit.rigidbody, out var below) && below) stacked = below;
            }
            return stacked;
        }

        private void Return(TrainDrive train, Rigidbody item)
        {
            if (!item.TryGetComponent<NetworkTransform>(out var sync) || !sync.CanCommitToTransform || ServiceCargo.Held(item) ||
                (item.TryGetComponent<PlaygroundPassenger>(out var passenger) && passenger.IsHeld())) return;
            // Iemand die ernaartoe gelopen is, mag het zelf oprapen.
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                if (player && (player.transform.position - item.position).sqrMagnitude < 12f * 12f) return;
            float height = passenger ? 1.25f : .6f, radius = passenger ? .28f : .2f;
            if (!train.TryFindRecoveryPoint(floor => !Physics.CheckCapsule(floor + Vector3.up * (radius + .06f),
                    floor + Vector3.up * (height - radius), radius, ~0, QueryTriggerInteraction.Ignore), out var point, out var velocity)) return;
            var rotation = passenger ? Quaternion.Euler(0f, train.transform.eulerAngles.y, 0f) : item.rotation;
            var target = point + Vector3.up * (passenger ? .05f : .4f);
            // Armen en benen van een reiziger zijn losse lichamen: verplaats het hele poppetje als één geheel.
            var parts = item.GetComponentsInChildren<Rigidbody>();
            var poses = new Pose[parts.Length];
            Quaternion turn = rotation * Quaternion.Inverse(item.rotation);
            for (int i = 0; i < parts.Length; i++)
                poses[i] = new Pose(target + turn * (parts[i].position - item.position), turn * parts[i].rotation);
            sync.Teleport(target, rotation, item.transform.localScale);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].position = poses[i].position;
                parts[i].rotation = poses[i].rotation;
                if (parts[i].isKinematic) continue;
                parts[i].linearVelocity = velocity;
                parts[i].angularVelocity = Vector3.zero;
            }
            Debug.Log($"{item.name} bleef achter langs het spoor en ligt weer in de trein.", item);
        }
    }

    /// <summary>Server, kort op een gegooid voorwerp: raakt de werper niet en gooit de eerste persoon die het hard raakt om.</summary>
    internal sealed class ThrownItem : MonoBehaviour
    {
        internal const float KnockSpeed = 5f;
        private const float ChestHeight = .8f;
        private readonly MountedContacts contacts = new();
        private Vector3 direction;
        private float clearAt, endAt;

        /// <summary>De eerste persoon recht voor de werper (tot 10 m): richt op de borst en houd rekening met de val onderweg.</summary>
        internal static bool TryAimAtPerson(PlaygroundPlayer thrower, Vector3 from, Vector3 look, float speed, RaycastHit[] buffer, out Vector3 aim)
        {
            aim = default;
            Vector3 flat = Vector3.ProjectOnPlane(look, Vector3.up).normalized;
            int count = Physics.SphereCastNonAlloc(thrower.transform.position + Vector3.up * ChestHeight, .3f, flat, buffer, 10f,
                ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            Transform person = null;
            for (int i = 0; i < count; i++)
            {
                var hit = buffer[i].collider.transform;
                if (buffer[i].distance >= nearest || hit.IsChildOf(thrower.transform)) continue;
                nearest = buffer[i].distance;
                var player = hit.GetComponentInParent<PlaygroundPlayer>();
                var passenger = player ? null : hit.GetComponentInParent<PlaygroundPassenger>();
                person = player ? player.transform : passenger ? passenger.transform : null;
            }
            if (!person) return false;
            Vector3 path = person.position + Vector3.up * ChestHeight - from;
            float time = path.magnitude / speed;
            aim = (path - .5f * time * time * Physics.gravity).normalized;
            return true;
        }

        internal static void Launch(Rigidbody item, Rigidbody thrower, Vector3 velocity, Vector3 aim)
        {
            if (!item.TryGetComponent<ThrownItem>(out var flight)) flight = item.gameObject.AddComponent<ThrownItem>();
            flight.contacts.Restore();
            foreach (var part in thrower.GetComponentsInChildren<Rigidbody>()) flight.contacts.IgnoreMountedBody(part, item);
            flight.direction = aim;
            flight.clearAt = Time.time + .35f;
            flight.endAt = Time.time + 2.5f;
            item.WakeUp();
            item.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            item.linearVelocity = velocity;
            item.angularVelocity = Vector3.Cross(Vector3.up, aim) * 7f;
        }

        private void FixedUpdate()
        {
            if (Time.time >= clearAt) contacts.Restore();
            if (Time.time >= endAt) Destroy(this);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (Time.time >= endAt || collision.relativeVelocity.sqrMagnitude < KnockSpeed * KnockSpeed) return;
            var player = collision.collider.GetComponentInParent<PlaygroundPlayer>();
            var passenger = player ? null : collision.collider.GetComponentInParent<PlaygroundPassenger>();
            if (player) player.ServerKnockOver(direction);
            else if (passenger) passenger.ServerKnockOver(direction);
            else return;
            endAt = 0f;
        }

        private void OnDestroy() => contacts.Restore();
    }
}
