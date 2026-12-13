using System.Collections.Generic;
using ConductorChaos.Chaos;
using ConductorChaos.Playground;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Stations
{
    // The host runs the campaign tools and publishes milestones in ServiceRun.exploration.
    // Leaving and returning gives a fresh set of tools without erasing completed work.
    internal sealed class HighlandJob
    {
        internal static readonly Vector3 PotStand = new(5.8f, .73f, -8.7f);
        internal const float BayX = 5.85f, BayZ = 11;
        internal static int Target(int stop) => stop switch { 2 => 3, 1 or 6 => 2, _ => 1 };

        readonly Transform station;
        readonly int stop;
        readonly List<Rigidbody> items = new();
        readonly List<ChaosCoffeeCup> cups = new();
        Rigidbody plant;
        ChaosGoat goat;
        ChaosMess mess;
        ChaosFire fire;
        ServiceCargo cargo;
        int progress;
        float nextCheck, settled;
        bool started;

        internal HighlandJob(int index, Transform platform)
        {
            stop = index;
            station = platform;
        }

        Vector3 Floor(float x, float z) => station.TransformPoint(new Vector3(x, .76f, z));
        Vector3 Mud(int i) => Floor(5.5f + (i % 2), -8 - i * 1.8f);
        Vector3 Flame => Floor(6.6f, -11.5f);

        void Register(GameObject item)
        {
            var body = item.GetComponent<Rigidbody>();
            // Park the trolley so its wheels don't drift over the paving joints.
            if (stop == 1 && items.Count == 0) body.constraints = RigidbodyConstraints.FreezeAll;
            items.Add(body);
            if (item.TryGetComponent<ChaosCoffeeCup>(out var cup)) cups.Add(cup);
        }

        GameObject Place(string resource, float x, float z)
        {
            var item = ServiceGear.Spawn(resource, Floor(x, z) + Vector3.up * .05f, station.rotation, null);
            if (item) Register(item);
            return item;
        }

        void Start(TrainDrive train)
        {
            started = true;
            switch (stop)
            {
                case 0:
                    Place(ServiceGear.LuggagePrefix + "Flamingo", 5.6f, -10);
                    break;
                case 1:
                    ServiceGear.SpawnCoffeeCart(Floor(5.8f, -10), station.rotation, null, Register,
                        station.TransformPoint(PotStand + Vector3.up * .55f));
                    break;
                case 2:
                    Place(ServiceGear.MopResource, 5, -14);
                    mess = ChaosMess.EnsureOnServer();
                    if (mess) mess.Scrubbed += Cleaned;
                    break;
                case 3:
                    Place(ServiceGear.CatchNetResource, 5, -10);
                    goat = Place(ChaosGoat.Resource, 6, -15)?.GetComponent<ChaosGoat>();
                    break;
                case 4:
                    var cage = Place(ServiceGear.LuggagePrefix + "Birdcage", 5.5f, -8);
                    if (cage)
                    {
                        cargo = station.gameObject.AddComponent<ServiceCargo>();
                        cargo.SetBonusCargo(cage.GetComponent<Rigidbody>(), null, train);
                    }
                    break;
                case 5:
                    Place(ServiceGear.ExtinguisherResource, 5, -8);
                    fire = ChaosFire.EnsureOnServer();
                    if (fire) fire.SpotExtinguished += Doused;
                    break;
                case 6:
                    if ((progress & 1) == 0) Place(ServiceGear.LuggagePrefix + "Surfboard", 5.8f, -9);
                    if ((progress & 2) == 0)
                        plant = Place(ServiceGear.LuggagePrefix + "Plant", 6, -12)?.GetComponent<Rigidbody>();
                    break;
            }
        }

        void Cleaned(ChaosMess.Kind kind, Vector3 at)
        {
            if (kind != ChaosMess.Kind.Mud) return;
            for (int i = 0; i < 3; i++)
                if ((Mud(i) - at).sqrMagnitude < .25f) progress |= 1 << i;
        }

        void Doused(Vector3 at)
        {
            if ((Flame - at).sqrMagnitude < .25f) progress = 1;
        }

        // Completion requires a released, resting object, not just passing through the bay.
        bool Delivered(Rigidbody item)
        {
            if (!item || ServiceCargo.Held(item) || item.linearVelocity.sqrMagnitude > .25f) return false;
            Vector3 p = station.InverseTransformPoint(item.worldCenterOfMass);
            return Mathf.Abs(p.x - BayX) < 1.5f && Mathf.Abs(p.z - BayZ) < 1.5f && p.y > .72f && p.y < 2;
        }

        internal uint Tick(TrainDrive train, uint bits, bool stopped)
        {
            int shift = 3 * stop;
            int mask = (1 << Target(stop)) - 1;
            if ((bits >> shift & mask) == mask && !started) return bits;
            float distance = (train.ServiceRailPosition - station.position).sqrMagnitude;
            if (distance > 42 * 42)
            {
                if (started) Release(true);
                return bits;
            }
            if (!stopped || distance > 28 * 28 || (bits >> shift & mask) == mask) return bits;
            if (!started)
            {
                progress = (int)(bits >> shift) & mask;
                Start(train);
            }
            if (goat && goat.Current == ChaosGoat.State.Netted) progress = 1;
            if (Time.time >= nextCheck)
            {
                nextCheck = Time.time + .25f;
                switch (stop)
                {
                    case 0:
                    case 6:
                        foreach (var item in items)
                            if (Delivered(item)) progress |= item == plant ? 2 : 1;
                        break;
                    case 1:
                        int full = 0;
                        foreach (var cup in cups)
                            if (cup && cup.Upright && cup.Fill >= .85f) full++;
                        progress = (1 << Mathf.Min(2, full)) - 1;
                        break;
                    case 2 when mess:
                        for (int i = 0; i < 3; i++)
                            if ((progress & (1 << i)) == 0 && !mess.HasSpill(ChaosMess.Kind.Mud, Mud(i)))
                                mess.ServerSpill(ChaosMess.Kind.Mud, Mud(i));
                        break;
                    case 4 when cargo:
                        cargo.ObserveLoadingOnServer();
                        if (cargo.AboardCount == 0 || ServiceCargo.Held(cargo.FirstPiece)) settled = 0;
                        else if ((settled += .25f) >= .75f) progress = 1;
                        break;
                    case 5 when fire:
                        if (progress == 0 && !fire.HasSpot(Flame)) fire.ServerIgniteSpot(Flame);
                        break;
                }
                if (progress != mask && NeedsReset()) Release(true);
            }
            return (bits & ~(7u << shift)) | ((uint)progress << shift);
        }

        // A runaway goat, lost bag or empty extinguisher must not block a solo crew.
        bool NeedsReset()
        {
            if (cargo && cargo.AboardCount > 0) return false;
            bool lost = items.Count == 0;
            foreach (var item in items)
            {
                if (!item) { lost = true; continue; }
                if (ServiceCargo.Held(item)) return false;
                Vector3 p = station.InverseTransformPoint(item.position);
                if (p.y < -1 || Mathf.Abs(p.z) > 27 || p.x < 1 || p.x > 11 ||
                    (stop == 5 && item.GetComponent<ServiceGear>().Charge <= 0)) lost = true;
            }
            return lost;
        }

        internal void Release(bool despawn)
        {
            if (mess) mess.Scrubbed -= Cleaned;
            if (fire) fire.SpotExtinguished -= Doused;
            if (cargo) Object.Destroy(cargo);
            plant = null;
            if (despawn && !(stop == 4 && progress == 1))
                foreach (var item in items)
                    if (item && !ServiceCargo.Held(item) && item.TryGetComponent<NetworkObject>(out var net) && net.IsSpawned)
                        net.Despawn();
            items.Clear();
            cups.Clear();
            started = false;
            settled = 0;
        }
    }
}
