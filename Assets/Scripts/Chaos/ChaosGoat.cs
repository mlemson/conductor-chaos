// Conductor Chaos — de ontsnapte geit (Onboard Chaos OC-11). Zit op het geitenprefab naast PlaygroundAnimal (Rascal).
//   Los      springt weg voor wie te dichtbij komt, eet het geknipte kaartje van een reiziger op (die moet opnieuw
//            geknipt worden; de geit loopt nog even met het kaartje in de bek), ramt losse bagage en laat keutels vallen.
//   Vangen   met je handen (hij spartelt en trekt de andere kant op) of met het vangnet (hij zit erin en gaat mee met
//            de hoepel tot je het net loslaat).
//   Thuis    breng je hem (vast of in het net) bij zijn eigenaar, dan blijft hij een tijdje rustig naast hem staan...
//            tot hij weer ontsnapt.
// Server-autoritatief: PlaygroundAnimal doet het lijf, dit script de keuzes. Clients zien het kaartje en de schrikstreepjes.
using ConductorChaos.Animals;
using ConductorChaos.Playground;
using ConductorChaos.Stations;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Chaos
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlaygroundAnimal))]
    public sealed class ChaosGoat : NetworkBehaviour
    {
        public const string Resource = "ChaosGoat";
        public enum State : byte { Loose, Netted, Home }

        private const float FleeDistance = 2.2f, EatReach = .75f, HomeReach = 1.4f;

        private readonly NetworkVariable<byte> state = new((byte)State.Loose);
        private readonly NetworkVariable<bool> ticketInMouth = new();
        private readonly NetworkVariable<NetworkObjectReference> owner = new();

        private Rigidbody body;
        private Transform ticket, alert, head;
        private PlaygroundPassenger victim;
        private ServiceGear net;
        private float nextDropping, homeUntil, mouthUntil, netLostAt = -1f;
        private readonly Collider[] nearby = new Collider[32];

        internal State Current => (State)state.Value;
        /// <summary>Server: zo vaak is deze geit bij zijn eigenaar teruggebracht (beloning, #278).</summary>
        internal int Returned { get; private set; }
        internal bool ServerControlled => (State)state.Value == State.Netted;
        internal static readonly System.Collections.Generic.List<ChaosGoat> All = new();

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
                switch (t.name)
                {
                    case "Ticket": ticket = t; break;
                    case "Fx_Alert": alert = t; break;
                    case "Head": head = t; break;
                }
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            state.OnValueChanged += OnGoatState;
            if (IsServer) nextDropping = Time.time + Random.Range(12f, 25f);
        }

        public override void OnNetworkDespawn()
        {
            state.OnValueChanged -= OnGoatState;
            All.Remove(this);
        }

        private void OnGoatState(byte before, byte now)
        {
            if ((State)now == State.Netted) ChaosSounds.Play(CartoonFoley.Cue.Net, .46f, transform.position);
        }

        /// <summary>Server: van wie is deze geit (hij hoort naast die reiziger).</summary>
        internal void ServerSetOwner(PlaygroundPassenger passenger)
        {
            if (IsServer && passenger) owner.Value = passenger.NetworkObject;
        }

        // ------------------------------------------------------------------ server: keuzes (via PlaygroundAnimal.Think)

        /// <summary>Server, door PlaygroundAnimal: kies het volgende doel. true = gekozen.</summary>
        internal bool ServerThink(PlaygroundAnimal animal)
        {
            Vector3 at = transform.position;
            if ((State)state.Value == State.Home)
            {
                if (!owner.Value.TryGet(out var o) || Time.time >= homeUntil)
                {
                    state.Value = (byte)State.Loose;                       // weer ontsnapt
                    animal.ServerRunTo(at + Flat(Random.insideUnitSphere) * 3f, 3f);
                    return true;
                }
                Vector3 spot = o.transform.position + o.transform.right * .7f;
                if (Flat3(spot - at).magnitude > .5f) animal.ServerWalkTo(spot, 3f);
                else return false;                                         // rustig grazen/staan naast de eigenaar
                return true;
            }
            var chaser = NearestPlayer(at, FleeDistance);
            if (chaser)
            {
                Vector3 away = Flat(at - chaser.transform.position);
                Vector3 side = Vector3.Cross(Vector3.up, away) * Random.Range(-.8f, .8f);
                animal.ServerRunTo(FreeSpot(at, (away + side).normalized, 3.2f), 2.5f);
                return true;
            }
            float r = Random.value;
            if (r < .45f && (victim = NearestPunched(at, 7f)))
            {
                animal.ServerRunTo(victim.transform.position, 6f);
                return true;
            }
            if (r < .75f && NearestLoot(at, 6f) is { } loot)
            {
                animal.ServerRunTo(loot.worldCenterOfMass + Flat(loot.worldCenterOfMass - at) * .4f, 3f);
                return true;
            }
            animal.ServerRunTo(FreeSpot(at, Flat(Random.insideUnitSphere), Random.Range(1.5f, 3f)), 3f);
            return true;
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            var s = (State)state.Value;
            if (ticketInMouth.Value && Time.time >= mouthUntil) ticketInMouth.Value = false;
            if (s == State.Loose)
            {
                if (Time.time >= nextDropping)
                {
                    nextDropping = Time.time + Random.Range(18f, 35f);
                    ChaosMess.EnsureOnServer()?.ServerSpill(ChaosMess.Kind.Droppings, transform.position - transform.forward * .4f, .8f);
                }
                if (victim && head && (victim.transform.position + Vector3.up * .6f - head.position).sqrMagnitude < EatReach * EatReach &&
                    victim.TryGetComponent<PassengerTicket>(out var ticketOf) && ticketOf.IsPunched)
                {
                    ticketOf.ServerNewTicket();                            // kaartje op: opnieuw knippen
                    ticketInMouth.Value = true;
                    mouthUntil = Time.time + 6f;
                    victim = null;
                }
            }
            if (s == State.Netted) FollowNet();
            bool carried = s == State.Netted || GetComponent<PlaygroundAnimal>().IsBeingDragged;
            if (carried && s != State.Home && owner.Value.TryGet(out var o) &&
                Flat3(o.transform.position - transform.position).magnitude < HomeReach)
            {
                state.Value = (byte)State.Home;                            // terug bij de baas
                Returned++;
                homeUntil = Time.time + Random.Range(100f, 160f);
                net = null;
            }
        }

        /// <summary>Server, door het vangnet: zit de geit onder de hoepel, dan zit hij erin.</summary>
        internal bool ServerTryNet(ServiceGear catcher, Vector3 hoop)
        {
            if (!IsServer || (State)state.Value != State.Loose) return false;
            Vector3 off = transform.position + Vector3.up * .35f - hoop;
            if (Flat3(off).magnitude > .45f || Mathf.Abs(off.y) > .6f) return false;
            net = catcher;
            netLostAt = -1f;
            state.Value = (byte)State.Netted;
            return true;
        }

        private void FollowNet()
        {
            bool held = net && net.IsSpawned && net.IsHeldByPlayer;
            if (!held)
            {
                if (netLostAt < 0f) netLostAt = Time.time;
                if (Time.time - netLostAt < .3f) return;
                net = null;
                state.Value = (byte)State.Loose;                           // net losgelaten: hij is weer weg
                return;
            }
            netLostAt = -1f;
            // The animal's pivot is at its feet. Keep it on the floor when the hoop
            // rests there, instead of driving it through the platform every step.
            Vector3 goal = net.WorkPosition - Vector3.up * ServiceGear.HoopClearance;
            Vector3 v = Vector3.ClampMagnitude((goal - body.position) * 8f, 5f);
            body.linearVelocity = Vector3.Lerp(body.linearVelocity, v, .5f);
        }

        // ------------------------------------------------------------------ server: hulpjes

        private static PlaygroundPlayer NearestPlayer(Vector3 at, float within)
        {
            PlaygroundPlayer best = null;
            float d = within * within;
            foreach (var p in PlaygroundPlayer.SpawnedPlayers)
            {
                if (!p) continue;
                float q = Flat3(p.transform.position - at).sqrMagnitude;
                if (q < d) { d = q; best = p; }
            }
            return best;
        }

        private static PlaygroundPassenger NearestPunched(Vector3 at, float within)
        {
            PlaygroundPassenger best = null;
            float d = within * within;
            foreach (var p in FindObjectsByType<PlaygroundPassenger>(FindObjectsInactive.Exclude))
            {
                if (!p.IsSpawned || !p.TryGetComponent<PassengerTicket>(out var t) || !t.IsPunched) continue;
                float q = (p.transform.position - at).sqrMagnitude;
                if (q < d && Mathf.Abs(p.transform.position.y - at.y) < .4f) { d = q; best = p; }
            }
            return best;
        }

        /// <summary>Losse bagage om tegenaan te rammen: dynamisch, niet te zwaar, geen mens, dier of gereedschap.</summary>
        private Rigidbody NearestLoot(Vector3 at, float within)
        {
            int n = Physics.OverlapSphereNonAlloc(at, within, nearby, ~0, QueryTriggerInteraction.Ignore);
            Rigidbody best = null;
            float d = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var rb = nearby[i].attachedRigidbody;
                if (!rb || rb == body || rb.isKinematic || rb.mass < .5f || rb.mass > 40f || TrainDrive.IsTrainBody(rb) ||
                    rb.GetComponent<PlaygroundPlayer>() || rb.GetComponent<PlaygroundPassenger>() || rb.GetComponent<PlaygroundAnimal>() ||
                    rb.GetComponent<ServiceGear>()) continue;
                float q = (rb.worldCenterOfMass - at).sqrMagnitude;
                if (q < d && Mathf.Abs(rb.worldCenterOfMass.y - at.y) < 1f) { d = q; best = rb; }
            }
            return best;
        }

        /// <summary>Een vrije plek op dezelfde vloer, zo veel mogelijk in die richting: lukt het recht vooruit niet (muur,
        /// perronrand), dan schuin, dan opzij. Niets gevonden = blijven staan.</summary>
        private Vector3 FreeSpot(Vector3 at, Vector3 direction, float distance)
        {
            foreach (float angle in new[] { 0f, 40f, -40f, 80f, -80f, 130f, -130f })
            {
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * direction;
                float reach = distance;
                if (Physics.SphereCast(at + Vector3.up * .4f, .2f, dir, out var wall, distance, ~0, QueryTriggerInteraction.Ignore) &&
                    wall.rigidbody != body)
                    reach = wall.distance - .3f;
                if (reach < .8f) continue;
                Vector3 p = at + dir * reach;
                if (Physics.Raycast(p + Vector3.up * .8f, Vector3.down, out var floor, 1.6f, ~0, QueryTriggerInteraction.Ignore) &&
                    Mathf.Abs(floor.point.y - at.y) < .3f)
                    return floor.point;
            }
            return at;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        private static Vector3 Flat3(Vector3 v) { v.y = 0f; return v; }

        // ------------------------------------------------------------------ iedereen: kaartje in de bek, schrikstreepjes

        private void Update()
        {
            if (!IsSpawned) return;
            if (ticket)
            {
                bool show = ticketInMouth.Value;
                if (ticket.gameObject.activeSelf != show) ticket.gameObject.SetActive(show);
                if (show && ticket.TryGetComponent<Renderer>(out var r)) r.enabled = true;
            }
            if (alert && (State)state.Value == State.Netted)
            {
                alert.gameObject.SetActive(true);
                if (alert.TryGetComponent<Renderer>(out var r)) r.enabled = true;
            }
        }
    }
}
