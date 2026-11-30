using System.Collections.Generic;
using ConductorChaos.Playground;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ConductorChaos.Stations
{
    public sealed class ServiceTickets : ServiceObjective
    {
        private enum Boarding { Waiting, ToDoor, ThroughDoor, ToAisle, ToRow, Riding, Returning }
        private sealed class Boarder
        {
            internal readonly PassengerTicket Ticket;
            internal readonly ServiceStop Stop;
            internal readonly Vector3 Home;
            internal Boarding Stage;
            internal int Seat = -1;
            internal bool Started;

            internal Boarder(PassengerTicket ticket, ServiceStop stop = null)
            {
                Ticket = ticket;
                Stop = stop;
                Home = ticket ? ticket.transform.position : default;
            }
        }

        internal const string BonusPassengerResource = "ServiceBonusPassenger";
        private const int TravellerTypes = 5;
        private static readonly Vector2[] BonusSeats =
        {
            new(-2.8f, -2.04f), new(2.75f, -2.04f), new(-1.70f, -.56f), new(1.45f, -.56f),
            new(-2.8f, -.56f), new(2.75f, -.56f), new(-.45f, -2.04f), new(-.45f, -.56f)
        };

        [SerializeField] private PassengerTicket[] passengers;
        [SerializeField] private PassengerTicket[] boardingPassengers;
        [SerializeField] private Transform outside, doorway, seat;
        private Transform otherOutside, otherDoorway;
        private readonly List<Boarder> roster = new();
        private bool rosterInitialized;
        private int RequiredBoarders => boardingPassengers?.Length ?? 0;
        public Transform BoardingApproach => outside;

        private void Start() => InitializeRoster();

        private void InitializeRoster()
        {
            if (rosterInitialized) return;
            rosterInitialized = true;
            if (boardingPassengers != null)
                foreach (var ticket in boardingPassengers)
                    roster.Add(new Boarder(ticket));
            if (passengers != null)
                foreach (var ticket in passengers)
                    if (ticket && !roster.Exists(entry => entry.Ticket == ticket))
                        roster.Add(new Boarder(ticket));
        }

        private static NetworkObject BonusPrefab()
        {
            var asset = Resources.Load<GameObject>(BonusPassengerResource);
            return asset ? asset.GetComponent<NetworkObject>() : null;
        }

        internal void SpawnAtDeparture(BoxCollider platform, int maximum, ServiceManifest manifest)
        {
            var prefab = BonusPrefab();
            if (!prefab || !platform || !seat || !outside || !doorway || RequiredBoarders == 0) return;
            InitializeRoster();
            Transform reference = passengers[0].transform;
            Vector3 along = seat.parent.right;
            Physics.SyncTransforms();
            int count = 0;
            int limit = Mathf.Clamp(maximum, 3, 5);
            Vector3 across = Vector3.Cross(along, Vector3.up);
            float direction = Random.value < .5f ? 1f : -1f;
            for (int i = 0; i < 48 && count < limit; i++)
            {
                int slot = i % 16;
                float distance = (slot / 2 + 1) * 1.25f * (slot % 2 == 0 ? direction : -direction);
                float row = i < 16 ? 0f : i < 32 ? .95f : -.95f;
                Vector3 probe = reference.position + along * distance + across * row + Vector3.up * .8f;
                if (!Physics.Raycast(probe, Vector3.down, out var hit, 1.6f, ~0, QueryTriggerInteraction.Ignore) ||
                    hit.rigidbody || hit.normal.y < .85f || !ServiceStation.Contains(platform, hit.point + Vector3.up * .3f) ||
                    Physics.CheckCapsule(hit.point + Vector3.up * .34f, hit.point + Vector3.up * 1.02f, .25f, ~0,
                        QueryTriggerInteraction.Ignore)) continue;

                var passenger = Instantiate(prefab, hit.point + Vector3.up * .04f, reference.rotation);
                SceneManager.MoveGameObjectToScene(passenger.gameObject, gameObject.scene);
                int excluded = manifest.IsReady ? manifest.ExcludedTraveller : -1;
                int appearance = count == 2 && excluded >= 0 ? excluded : PickAllowedType(excluded);
                passenger.GetComponent<PlaygroundPassenger>().SelectStopAppearance((byte)appearance);
                passenger.Spawn(destroyWithScene: true);
                var extra = passenger.GetComponent<PassengerTicket>();
                if (manifest.IsReady) extra.ServerSetFare(manifest, manifest.PickFare(count != 3));
                else if (count == 2) extra.ServerSetWrong();
                roster.Add(new Boarder(extra));
                count++;
                Physics.SyncTransforms();
            }
        }

        internal void SpawnAtStop(ServiceStop stop, Transform waiting, ServiceManifest manifest)
        {
            var prefab = BonusPrefab();
            if (!prefab || !seat || !outside || !doorway) return;
            InitializeRoster();
            var rotation = Quaternion.LookRotation(-waiting.right);
            int count = Random.Range(4, 6);
            int excludedPlace = Random.Range(0, count);
            int badFarePlace = (excludedPlace + Random.Range(1, count)) % count;
            for (int i = 0; i < count; i++)
            {
                int appearance = i == excludedPlace ? manifest.ExcludedTraveller : PickAllowedType(manifest.ExcludedTraveller);
                var item = stop.Spawn(prefab, waiting.position + waiting.forward * ((i - (count - 1) * .5f) * 1.12f),
                    rotation, (byte)appearance);
                var ticket = item.GetComponent<PassengerTicket>();
                ticket.ServerSetFare(manifest, manifest.PickFare(i != badFarePlace));
                roster.Add(new Boarder(ticket, stop));
            }
        }

        private static int PickAllowedType(int excluded)
        {
            if (excluded < 0) return Random.Range(0, TravellerTypes);
            int appearance = Random.Range(0, TravellerTypes - 1);
            return appearance >= excluded ? appearance + 1 : appearance;
        }

        private int FreeSeat()
        {
            int taken = 0;
            for (int i = RequiredBoarders; i < roster.Count; i++)
                if (roster[i].Seat >= 0)
                    taken |= 1 << roster[i].Seat;
            for (int i = 0; i < BonusSeats.Length; i++)
                if ((taken & (1 << i)) == 0)
                    return i;
            return -1;
        }

        private Transform MirrorBoardingPoint(Transform point)
        {
            var marker = new GameObject(point.name + " · overzijde").transform;
            marker.SetParent(point.parent, false);
            var local = point.localPosition;
            local.z = (-1.30f * 2f) - local.z;
            marker.localPosition = local;
            return marker;
        }

        internal bool TryStopDoor(ServiceStop stop, out Transform approach, out Transform entrance)
        {
            approach = outside;
            entrance = doorway;
            if (stop.DoorAtPlatform(approach)) return true;
            if (!otherOutside) otherOutside = MirrorBoardingPoint(outside);
            if (!otherDoorway) otherDoorway = MirrorBoardingPoint(doorway);
            approach = otherOutside;
            entrance = otherDoorway;
            return stop.DoorAtPlatform(approach);
        }

        private void FixedUpdate()
        {
            if (!outside || !doorway || !seat || !NetworkManager.Singleton || !NetworkManager.Singleton.IsServer) return;
            var run = ServiceRun.Active;
            if (!run || run.gameObject.scene != gameObject.scene || run.Phase is ServiceRun.RunPhase.Won or ServiceRun.RunPhase.Failed) return;
            Transform wagon = seat.parent;
            bool busy = roster.Exists(entry => entry.Stage is Boarding.ToDoor or Boarding.ThroughDoor or Boarding.ToAisle or Boarding.ToRow);
            for (int i = 0; i < roster.Count; i++)
            {
                var entry = roster[i];
                var ticket = entry.Ticket;
                if (!ticket || !ticket.IsSpawned || !ticket.IsPunched) continue;
                bool required = i < RequiredBoarders;
                var approach = outside;
                var entrance = doorway;
                bool atPlatform = entry.Stop
                    ? run.Phase == ServiceRun.RunPhase.Travelling && TryStopDoor(entry.Stop, out approach, out entrance)
                    : run.Phase == ServiceRun.RunPhase.Departure;
                bool canBoard = atPlatform && run.CanBoardAt(entrance);
                var passenger = ticket.GetComponent<PlaygroundPassenger>();
                Vector2 sitting = entry.Seat < 0 ? new Vector2(i == 0 ? -1.70f : 1.45f, -2.04f) : BonusSeats[entry.Seat];
                switch (entry.Stage)
                {
                    case Boarding.Waiting when !busy && canBoard && !passenger.IsFrozen:
                        if (!required)
                        {
                            entry.Seat = FreeSeat();
                            if (entry.Seat < 0) break;
                        }
                        if (!entry.Started) passenger.BeginBoarding();
                        entry.Started = true;
                        entry.Stage = Boarding.ToDoor;
                        busy = true;
                        break;
                    case Boarding.ToDoor or Boarding.ThroughDoor when !required && !atPlatform:
                        entry.Seat = -1;
                        entry.Stage = Boarding.Returning;
                        break;
                    case Boarding.ToDoor when canBoard && passenger.WalkToward(approach.position):
                        entry.Stage = Boarding.ThroughDoor;
                        break;
                    case Boarding.ThroughDoor when canBoard && passenger.WalkToward(entrance.position):
                        entry.Stage = Boarding.ToAisle;
                        break;
                    case Boarding.ToAisle when passenger.WalkToward(wagon.TransformPoint(doorway.localPosition.x, .13f, -1.30f)):
                        entry.Stage = Boarding.ToRow;
                        break;
                    case Boarding.ToRow when passenger.WalkToward(wagon.TransformPoint(sitting.x, .13f, -1.30f)):
                        passenger.PoseSeated();
                        entry.Stage = Boarding.Riding;
                        goto case Boarding.Riding;
                    case Boarding.Riding:
                        var body = ticket.GetComponent<Rigidbody>();
                        body.MovePosition(wagon.TransformPoint(sitting.x, .26f, sitting.y));
                        body.MoveRotation(Quaternion.LookRotation(wagon.right * (sitting.x < 0f ? -1f : 1f), wagon.up));
                        break;
                    case Boarding.Returning when passenger.WalkToward(entry.Home):
                        entry.Stage = Boarding.Waiting;
                        break;
                }
            }
        }

        internal void AssignWrongTicket(ServiceManifest manifest)
        {
            if (!IsConfigured) return;
            if (!manifest.IsReady)
            {
                if (passengers.Length > 1) passengers[Random.Range(0, passengers.Length)].ServerSetWrong();
                return;
            }

            // Preserve the departure target when the board already rules out an authored passenger.
            int allowed = 0;
            int wrong = -1;
            for (int i = 0; i < passengers.Length; i++)
                if (manifest.IsTravellerAllowed(passengers[i].TravellerType) && Random.Range(0, ++allowed) == 0)
                    wrong = i;
            if (allowed <= Target) wrong = -1;
            for (int i = 0; i < passengers.Length; i++)
                passengers[i].ServerSetFare(manifest, manifest.PickFare(i != wrong));
        }

        internal int BoardingTarget => Target;
        internal int BoardedCount => Mathf.Min(Target, CountBoarded(atStop: false));
        internal int BonusBoardedCount => Mathf.Max(0, CountBoarded(atStop: false) - Target) + CountBoarded(atStop: true);

        private int CountBoarded(bool atStop)
        {
            int count = 0;
            foreach (var entry in roster)
                if ((entry.Stop != null) == atStop && entry.Stage == Boarding.Riding) count++;
            return count;
        }

        public override int Target => Mathf.Max(1, (passengers?.Length ?? 0) - 1);
        public override bool IsConfigured => passengers is { Length: > 0 } && System.Array.TrueForAll(passengers, ticket => ticket);

        public override int ReadProgress(bool trainStoppedAtDestination)
        {
            InitializeRoster();
            int count = 0;
            foreach (var entry in roster)
                if (!entry.Stop && entry.Ticket && entry.Ticket.IsPunched) count++;
            return Mathf.Min(Target, count);
        }
    }
}
