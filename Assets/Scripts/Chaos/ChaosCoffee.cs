// Conductor Chaos — koffie rondbrengen (Onboard Chaos OC-10). Eén server-autoritatieve beheerder per scène.
//   * Tijdens de rit bestelt af en toe een zittende reiziger koffie: boven zijn hoofd zweeft een kopje.
//   * Breng een volle kop (ChaosCoffeeCup) tot vlak bij hem: hij pakt hem aan, houdt hem even vast en kijkt blij.
//   * Duurt het te lang, dan geeft hij het op en kijkt hij chagrijnig (telt als gemist).
//   * Eén keer per rit doet een zittende reiziger zijn tas open en springt er een geit uit (ChaosGoat, OC-11).
//   * Restauratiewagon (#276): in een scherpe bocht schiet af en toe een kopje van een tafeltje (dat valt om en morst).
// Clients krijgen alleen de bestellingen en tonen zelf het zwevende kopje, de kop in de hand en het gezicht.
using System;
using System.Collections.Generic;
using ConductorChaos.Characters;
using ConductorChaos.Playground;
using ConductorChaos.Stations;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Chaos
{
    [DisallowMultipleComponent, RequireComponent(typeof(NetworkObject))]
    public sealed class ChaosCoffee : NetworkBehaviour
    {
        public const string Resource = "ChaosCoffee";
        public enum State : byte { Waiting, Served, Missed }

        private const int MaxOpen = 2;
        private const float WaitSeconds = 75f, ShowServed = 25f, ShowMissed = 8f, ServeReach = .75f;

        public struct Order : INetworkSerializable, IEquatable<Order>
        {
            public NetworkObjectReference Passenger;
            public byte State;
            public byte SecondsLeft;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Passenger);
                serializer.SerializeValue(ref State);
                serializer.SerializeValue(ref SecondsLeft);
            }

            public bool Equals(Order other) => State == other.State && SecondsLeft == other.SecondsLeft && Passenger.Equals(other.Passenger);
        }

        private sealed class Shown
        {
            public Transform Bubble, Cup;
            public CharacterFace Face;
            public State State;
        }

        [Tooltip("Model van het kopje (Prop_CoffeeCup): zwevend boven het hoofd en in de hand.")]
        [SerializeField] private GameObject cupModel;
        [Tooltip("Tijd tussen twee bestellingen tijdens de rit (s).")]
        [SerializeField] private Vector2 orderEvery = new(35f, 70f);
        [Tooltip("Na zoveel seconden rijden ontsnapt de geit uit een tas (eenmalig per rit).")]
        [SerializeField] private Vector2 goatAfter = new(60f, 140f);

        private NetworkList<Order> orders;
        private readonly NetworkVariable<int> served = new(), missed = new();
        private readonly Dictionary<ulong, float> until = new();             // server: einde van wachten/tonen per reiziger
        private readonly Dictionary<ulong, Shown> shown = new();
        private float nextOrder, nextTick, goatAt, nextSlide;
        private readonly List<Rigidbody> tableCups = new();
        private Vector3 lastHeading;
        private bool goatDone;
        private TrainDrive train;

        internal static ChaosCoffee Current { get; private set; }
        internal int Served => served.Value;
        internal int Missed => missed.Value;

        public void Configure(GameObject cup) => cupModel = cup;

        private void Awake() => orders = new NetworkList<Order>();

        public override void OnNetworkSpawn()
        {
            Current = this;
            nextOrder = Time.time + UnityEngine.Random.Range(orderEvery.x, orderEvery.y) * .5f;
            goatAt = Time.time + UnityEngine.Random.Range(goatAfter.x, goatAfter.y);
        }

        public override void OnNetworkDespawn()
        {
            if (Current == this) Current = null;
            foreach (var s in shown.Values) Clear(s);
            shown.Clear();
        }

        internal static ChaosCoffee EnsureOnServer()
        {
            if (Current && Current.IsSpawned) return Current;
            var nm = NetworkManager.Singleton;
            if (!nm || !nm.IsServer) return null;
            var asset = Resources.Load<GameObject>(Resource);
            if (!asset || !asset.GetComponent<NetworkObject>())
            {
                Debug.LogWarning($"ChaosCoffee: Resources/{Resource} ontbreekt. Bouw hem met Tools > Conductor Chaos > Service Gear.");
                return null;
            }
            var instance = Instantiate(asset);
            instance.GetComponent<NetworkObject>().Spawn(true);
            return instance.GetComponent<ChaosCoffee>();
        }

        // ------------------------------------------------------------------ server

        /// <summary>Server: dit kopje staat op een tafeltje in de restauratiewagon en kan in een bocht wegschuiven.</summary>
        internal void ServerRegisterTableCup(Rigidbody cup)
        {
            if (IsServer && cup) tableCups.Add(cup);
        }

        /// <summary>Server: zijwaartse versnelling van de trein (m/s²); boven ~1 m/s² glijdt er een kopje van tafel.</summary>
        private void SlideCupsInCurves()
        {
            tableCups.RemoveAll(c => !c);
            if (tableCups.Count == 0 || !TrainMoving()) { lastHeading = Vector3.zero; return; }
            var loco = train.LocomotiveBody;
            Vector3 v = TrainDrive.GuidedBodyVelocity(loco, loco.position);
            v.y = 0f;
            float speed = v.magnitude;
            Vector3 heading = v / Mathf.Max(speed, .01f);
            if (lastHeading != Vector3.zero)
            {
                float turn = Vector3.SignedAngle(lastHeading, heading, Vector3.up) * Mathf.Deg2Rad / Time.fixedDeltaTime;
                float lateral = speed * Mathf.Abs(turn);
                if (lateral > 1f && Time.time >= nextSlide)
                {
                    nextSlide = Time.time + UnityEngine.Random.Range(1.2f, 2.5f);
                    var cup = tableCups[UnityEngine.Random.Range(0, tableCups.Count)];
                    if (ServiceGear.IsStowed(cup))
                    {
                        ServiceGear.Unstow(cup);
                        // Naar de buitenkant van de bocht, harder naarmate de bocht scherper is.
                        Vector3 outward = Vector3.Cross(Vector3.up, heading) * -Mathf.Sign(turn);
                        cup.AddForce(outward * Mathf.Clamp(lateral * .6f, .6f, 2.2f), ForceMode.VelocityChange);
                    }
                }
            }
            lastHeading = heading;
        }

        /// <summary>Server: laat `passenger` koffie bestellen (ook voor tests en latere incidenten).</summary>
        internal bool ServerOrder(PlaygroundPassenger passenger)
        {
            if (!IsServer || !passenger || !passenger.IsSpawned || Has(passenger.NetworkObject)) return false;
            orders.Add(new Order { Passenger = passenger.NetworkObject, State = (byte)State.Waiting, SecondsLeft = (byte)WaitSeconds });
            until[passenger.NetworkObjectId] = Time.time + WaitSeconds;
            return true;
        }

        /// <summary>Server: een volle kop op `cup`. Staat er een wachtende reiziger binnen bereik, dan pakt hij hem aan.</summary>
        internal bool ServerTryServe(Vector3 cup)
        {
            if (!IsServer) return false;
            for (int i = 0; i < orders.Count; i++)
            {
                var order = orders[i];
                if ((State)order.State != State.Waiting || !order.Passenger.TryGet(out var passenger)) continue;
                Vector3 chest = passenger.transform.position + Vector3.up * .55f;
                if ((cup - chest).sqrMagnitude > ServeReach * ServeReach) continue;
                order.State = (byte)State.Served;
                orders[i] = order;
                until[passenger.NetworkObjectId] = Time.time + ShowServed;
                served.Value++;
                return true;
            }
            return false;
        }

        private bool Has(NetworkObject passenger)
        {
            for (int i = 0; i < orders.Count; i++)
                if (orders[i].Passenger.TryGet(out var p) && p == passenger) return true;
            return false;
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            if (Time.time >= nextTick)
            {
                nextTick = Time.time + 1f;
                for (int i = orders.Count - 1; i >= 0; i--)
                {
                    var order = orders[i];
                    if (!order.Passenger.TryGet(out var passenger)) { orders.RemoveAt(i); continue; }
                    float left = until.TryGetValue(passenger.NetworkObjectId, out float end) ? end - Time.time : 0f;
                    if (left <= 0f)
                    {
                        if ((State)order.State == State.Waiting)
                        {
                            order.State = (byte)State.Missed;
                            order.SecondsLeft = 0;
                            orders[i] = order;
                            until[passenger.NetworkObjectId] = Time.time + ShowMissed;
                            missed.Value++;
                        }
                        else
                        {
                            orders.RemoveAt(i);
                            until.Remove(passenger.NetworkObjectId);
                        }
                        continue;
                    }
                    if ((State)order.State == State.Waiting && order.SecondsLeft != (byte)Mathf.CeilToInt(left))
                    {
                        order.SecondsLeft = (byte)Mathf.CeilToInt(left);
                        orders[i] = order;
                    }
                }
            }
            SlideCupsInCurves();
            if (!goatDone && Time.time >= goatAt && ServiceRun.ActiveUnlocks(ServiceRun.ChaosStep.Goat))
            {
                goatAt = Time.time + 20f;                                     // geen geschikte reiziger: zo nog eens
                if (TrainMoving() && TryRandomPassenger(out var owner)) goatDone = ServerReleaseGoat(owner);
            }
            if (Time.time >= nextOrder)
            {
                nextOrder = Time.time + UnityEngine.Random.Range(orderEvery.x, orderEvery.y);
                TryRandomOrder();
            }
        }

        /// <summary>Alleen tijdens de rit, en alleen een reiziger die zit.</summary>
        private void TryRandomOrder()
        {
            int open = 0;
            for (int i = 0; i < orders.Count; i++)
                if ((State)orders[i].State == State.Waiting) open++;
            if (open >= MaxOpen) return;
            if (TrainMoving() && TryRandomPassenger(out var passenger)) ServerOrder(passenger);
        }

        private bool TrainMoving()
        {
            if (!train) train = FindAnyObjectByType<TrainDrive>();
            return train && train.LocomotiveBody &&
                   TrainDrive.GuidedBodyVelocity(train.LocomotiveBody, train.LocomotiveBody.position).magnitude >= 1f;
        }

        private bool TryRandomPassenger(out PlaygroundPassenger passenger)
        {
            var candidates = new List<PlaygroundPassenger>();
            foreach (var p in FindObjectsByType<PlaygroundPassenger>(FindObjectsInactive.Exclude))
                if (p.IsSpawned && p.IsSeated && !Has(p.NetworkObject)) candidates.Add(p);
            passenger = candidates.Count > 0 ? candidates[UnityEngine.Random.Range(0, candidates.Count)] : null;
            return passenger;
        }

        /// <summary>Server: de geit springt uit de tas van `owner` en is meteen los.</summary>
        internal bool ServerReleaseGoat(PlaygroundPassenger owner)
        {
            if (!IsServer || !owner) return false;
            var asset = Resources.Load<GameObject>(ChaosGoat.Resource);
            if (!asset || !asset.GetComponent<NetworkObject>())
            {
                Debug.LogWarning($"ChaosCoffee: Resources/{ChaosGoat.Resource} ontbreekt (Conductor Chaos > Art > Animals).");
                return false;
            }
            Vector3 at = owner.transform.position + owner.transform.right * .7f;
            if (Physics.Raycast(at + Vector3.up * 1f, Vector3.down, out var floor, 2f, ~0, QueryTriggerInteraction.Ignore)) at = floor.point;
            var goat = Instantiate(asset, at + Vector3.up * .05f, owner.transform.rotation);
            goat.GetComponent<NetworkObject>().Spawn(true);
            goat.GetComponent<ChaosGoat>().ServerSetOwner(owner);
            return true;
        }

        // ------------------------------------------------------------------ iedereen: kopje boven het hoofd, kop in de hand

        private void LateUpdate()
        {
            if (!IsSpawned || !cupModel) return;
            var seen = new HashSet<ulong>();
            for (int i = 0; i < orders.Count; i++)
            {
                var order = orders[i];
                if (!order.Passenger.TryGet(out var passenger)) continue;
                seen.Add(passenger.NetworkObjectId);
                if (!shown.TryGetValue(passenger.NetworkObjectId, out var s))
                {
                    shown[passenger.NetworkObjectId] = s = new Shown { Face = passenger.GetComponentInChildren<CharacterFace>(true) };
                    s.State = (State)255;
                }
                var state = (State)order.State;
                if (s.State != state) Switch(s, state, passenger.transform);
                if (state == State.Waiting && s.Bubble)
                {
                    // Zweeft en wiebelt boven het hoofd; in de laatste 20 s wordt het ongeduldig (sneller, groter).
                    bool hurry = order.SecondsLeft < 20;
                    float t = Time.time * (hurry ? 7f : 2.5f) + passenger.NetworkObjectId;
                    s.Bubble.position = passenger.transform.position + Vector3.up * (1.55f + .05f * Mathf.Sin(t));
                    s.Bubble.rotation = Quaternion.Euler(0f, Time.time * 60f, hurry ? 12f * Mathf.Sin(t * 1.3f) : 0f);
                    s.Bubble.localScale = Vector3.one * (hurry ? 1.9f + .15f * Mathf.Sin(t * 2f) : 1.6f);
                }
            }
            var gone = new List<ulong>();
            foreach (var pair in shown)
                if (!seen.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (ulong id in gone)
            {
                Clear(shown[id]);
                shown.Remove(id);
            }
        }

        private void Switch(Shown s, State state, Transform passenger)
        {
            Clear(s);
            s.State = state;
            if (state == State.Waiting)
            {
                s.Bubble = Spawn("Koffiebestelling");
                if (s.Face) s.Face.SetMouth(MouthShape.Hmm);
            }
            else if (state == State.Served)
            {
                var hand = FindDeep(passenger, "Hand_R") ?? FindDeep(passenger, "Hand_L") ?? passenger;
                s.Cup = Spawn("Koffie in de hand");
                s.Cup.SetParent(hand, false);
                s.Cup.localPosition = new Vector3(0f, -.02f, .06f);
                s.Cup.localRotation = Quaternion.identity;
                s.Cup.localScale = Vector3.one;
                if (s.Face) s.Face.SetMouth(MouthShape.Happy);
            }
            else if (s.Face) s.Face.SetMouth(MouthShape.Flat);
        }

        private Transform Spawn(string label)
        {
            var go = Instantiate(cupModel);
            go.name = label;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Col_")) t.gameObject.SetActive(false);
            return go.transform;
        }

        private static void Clear(Shown s)
        {
            if (s.Bubble) Destroy(s.Bubble.gameObject);
            if (s.Cup) Destroy(s.Cup.gameObject);
            s.Bubble = s.Cup = null;
            if (s.Face && s.State != State.Waiting) s.Face.SetMouth(MouthShape.Neutral);
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }
    }
}
