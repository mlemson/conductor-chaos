using System.Collections.Generic;
using ConductorChaos.Chaos;
using ConductorChaos.Playground;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ConductorChaos.Stations
{
    public sealed partial class ServiceTickets
    {
        private readonly Boarder[] raincoatKids = new Boarder[3];
        private readonly HashSet<PlaygroundPassenger> threwPlane = new();
        private Boarder disguisedRider;
        private PassengerToy looseCoat, paperPlane;
        private float secondsMovingInDisguise, revealTime, nextPlaneAt;
        private bool introducedRaincoat, settledRaincoat;

        internal static Vector2 BonusSeatPoint(int index) => BonusSeats[index];

        private void TickPassengerPranks(ServiceRun run, Transform wagon, Rigidbody coach)
        {
            float speed = Mathf.Abs(run.Train.ServiceSpeed);
            if (run.Phase == ServiceRun.RunPhase.Travelling && !introducedRaincoat &&
                disguisedRider?.Stage == Boarding.Riding && speed > .9f)
            {
                secondsMovingInDisguise += Time.fixedDeltaTime;
                if (secondsMovingInDisguise >= 5.5f) RevealRaincoat(run, wagon, coach);
            }

            if (introducedRaincoat && !settledRaincoat)
            {
                int sitting = 0, helped = 0;
                foreach (var rider in raincoatKids)
                    if (rider.Stage == Boarding.Riding)
                    {
                        sitting++;
                        if (rider.WasGuided) helped++;
                    }
                run.RecordTripletSeating(sitting, looseCoat && looseCoat.Hung);
                if (sitting == raincoatKids.Length && looseCoat && looseCoat.Hung)
                {
                    settledRaincoat = true;
                    if (helped == raincoatKids.Length) run.RecordPassengerHelp(triplets: true);
                }
            }

            if (!ServiceRun.Unlocks(gameObject.scene.name, ServiceRun.ChaosStep.PaperPlanes)) return;
            if (run.Phase != ServiceRun.RunPhase.Travelling || speed < .7f || Time.time < nextPlaneAt ||
                paperPlane && paperPlane.IsSpawned) return;
            if (nextPlaneAt <= 0f)
            {
                nextPlaneAt = Time.time + 12f;
                return;
            }
            foreach (var entry in roster)
            {
                if (entry.Stage != Boarding.Riding || !entry.Ticket || !entry.Ticket.IsSpawned) continue;
                var actor = entry.Ticket.GetComponent<PlaygroundPassenger>();
                if (!actor.ReadyToThrowPlane || threwPlane.Contains(actor)) continue;
                ThrowPaperPlane(actor, coach);
                nextPlaneAt = Time.time + 22f;
                return;
            }
            nextPlaneAt = Time.time + 4f;
        }

        private void RevealRaincoat(ServiceRun run, Transform wagon, Rigidbody coach)
        {
            var childModel = BonusPrefab();
            if (!childModel || !disguisedRider.Ticket || !disguisedRider.Ticket.IsPunched) return;
            var leader = disguisedRider.Ticket.GetComponent<PlaygroundPassenger>();
            if (leader.IsFrozen) return;
            int second = FreeSeat();
            if (second < 0) return;
            int third = FreeSeat(second);
            if (third < 0) return;
            Vector2 seat = BonusSeats[disguisedRider.Seat];
            // Keep the outer child (row ± .47, pushed sideways) clear of the end door at the last row.
            float row = Mathf.Clamp(seat.x, -1.85f, 1.85f);
            float opening = Mathf.MoveTowards(Aisle, seat.y, .18f);
            Vector3 intoAisle = wagon.forward * Mathf.Sign(Aisle - opening);

            // The empty coat and all three children come from the same end of the seat.
            looseCoat = PassengerToy.Spawn(PassengerToy.Kind.Raincoat, coach,
                wagon.TransformPoint(row, .88f, opening), leader.transform.rotation);
            if (!looseCoat) return;
            var coatBody = looseCoat.GetComponent<Rigidbody>();
            coatBody.linearVelocity = TrainDrive.GuidedBodyVelocity(coach, coatBody.position) +
                intoAisle * .9f + wagon.up * .32f;
            coatBody.angularVelocity = wagon.right * 2.2f;
            introducedRaincoat = true;
            revealTime = Time.time;
            raincoatKids[0] = disguisedRider;
            leader.GetComponent<Rigidbody>().position = wagon.TransformPoint(row, CoachFloor + .08f, opening);
            leader.RevealRaincoat();
            BeginFussing(disguisedRider, leader, coach, 0, intoAisle);

            for (int i = 1; i < raincoatKids.Length; i++)
            {
                Vector3 point = wagon.TransformPoint(row + (i == 1 ? -.47f : .47f),
                    CoachFloor + (i == 2 ? .41f : .20f), opening);
                var instance = Instantiate(childModel, point, Quaternion.LookRotation(wagon.right, wagon.up));
                SceneManager.MoveGameObjectToScene(instance.gameObject, gameObject.scene);
                var child = instance.GetComponent<PlaygroundPassenger>();
                child.SelectStopAppearance(3);
                child.SelectTripletLook(i);
                instance.Spawn(destroyWithScene: true);
                var ticket = instance.GetComponent<PassengerTicket>();
                ticket.ServerShare(disguisedRider.Ticket);
                var entry = new Boarder(ticket) { Seat = i == 1 ? second : third, SharesFare = true, Started = true, Aboard = true };
                raincoatKids[i] = entry;
                roster.Add(entry);
                child.BeginBoarding();
                BeginFussing(entry, child, coach, i, intoAisle);
            }
            run.RevealTriplets();
        }

        private static void BeginFussing(Boarder entry, PlaygroundPassenger passenger, Rigidbody coach, int index,
            Vector3 intoAisle)
        {
            entry.Triplet = index;
            entry.Stage = Boarding.Fussing;
            passenger.PoseSeated(coach);
            passenger.ReleaseFromSeat();
            var body = passenger.GetComponent<Rigidbody>();
            float sideways = index == 0 ? 0f : index == 1 ? -.52f : .52f;
            body.linearVelocity += intoAisle * .55f + coach.transform.right * sideways + coach.transform.up * .46f;
            body.angularVelocity = coach.transform.forward * (index == 1 ? 1.9f : -1.9f);
            passenger.MarkSeat(entry.Seat);
        }

        private void TickFussing(Boarder entry, PlaygroundPassenger passenger, Rigidbody body, Transform wagon,
            Rigidbody coach)
        {
            float age = Time.time - revealTime;
            Vector3 local = wagon.InverseTransformPoint(body.position);
            bool held = !body.isKinematic && passenger.IsHeld();
            bool released = entry.HeldLastTick && !held;
            entry.HeldLastTick = held;
            if (held || passenger.IsFrozen) return;

            if (released && local.y is > -.10f and < .85f && TryClaimMarkedSeat(entry, local))
            {
                entry.WasGuided = true;
                passenger.MarkSeat(-1);
                StartReseating();
                return;
            }

            if (!body.isKinematic)
            {
                Vector3 slip = body.linearVelocity - TrainDrive.GuidedBodyVelocity(coach, body.position);
                if (Mathf.Abs(local.x) > 3.3f || local.z is > -.06f or < -2.54f || local.y < -.14f)
                {
                    entry.Aboard = false;
                    entry.Stage = Boarding.Loose;
                    entry.RecoverAt = Time.time + .7f;
                    passenger.MarkSeat(-1);
                    return;
                }
                if (age < .45f || slip.sqrMagnitude > 1.4f || Vector3.Dot(body.rotation * Vector3.up, wagon.up) < .55f) return;
                passenger.StandInCoach();
            }

            if (age > 50f || ChaosFire.Current && ChaosFire.Current.IsBurning(passenger.NetworkObject))
            {
                passenger.MarkSeat(-1);
                StartReseating();
                return;
            }

            // They fan out, cross the aisle, then attempt the same stack together.
            float cycle = (age + 2.6f) % 11f;
            float stackX = .09f;
            float spacing = entry.Triplet - 1f;
            bool piling = cycle > 7f;
            float rise = piling ? Mathf.Clamp01((cycle - 7f) * .8f) * entry.Triplet * .42f : 0f;
            float stepAside = piling ? spacing * .09f : spacing * .52f;
            float along = piling ? stackX : Mathf.Sin((cycle + entry.Triplet * .85f) * .71f) * 2.27f;
            passenger.WalkInCoach(wagon, new Vector3(along, CoachFloor + rise, Aisle + stepAside * .23f), piling ? 1.6f : 1.25f);
            return;

            void StartReseating()
            {
                passenger.StandInCoach();
                entry.ReachedAisle = false;
                entry.Stage = Boarding.Reseating;
            }
        }

        private bool TryClaimMarkedSeat(Boarder current, Vector3 position)
        {
            Boarder closest = null;
            float best = .85f * .85f;
            foreach (var rider in raincoatKids)
            {
                if (rider.Stage != Boarding.Fussing || rider.Seat < 0) continue;
                Vector2 seat = BonusSeats[rider.Seat];
                float distance = (new Vector2(position.x, position.z) - seat).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                closest = rider;
            }
            if (closest == null) return false;
            if (closest != current)
            {
                (current.Seat, closest.Seat) = (closest.Seat, current.Seat);
                closest.Ticket.GetComponent<PlaygroundPassenger>().MarkSeat(closest.Seat);
            }
            return true;
        }

        private void ThrowPaperPlane(PlaygroundPassenger actor, Rigidbody coach)
        {
            var frame = coach.transform;
            Vector3 local = frame.InverseTransformPoint(actor.transform.position);
            Vector3 alongAisle = frame.right * (local.x > 0f ? -1f : 1f);
            Vector3 across = frame.forward * (local.z < Aisle ? 1f : -1f);
            Vector3 direction = (alongAisle * .92f + across * .4f).normalized;
            Vector3 reach = actor.transform.position + frame.up * .52f + across * .42f;
            Vector3 release = Vector3.Lerp(actor.PaperPlane.position, reach, .77f);
            paperPlane = PassengerToy.Spawn(PassengerToy.Kind.Plane, coach, release, Quaternion.LookRotation(direction), actor);
            if (!paperPlane) return;
            actor.SetPaperPlaneAway(true);
            threwPlane.Add(actor);
            var planeShape = paperPlane.GetComponent<Collider>();
            foreach (var own in actor.GetComponentsInChildren<Collider>(true))
                if (own && own.enabled) Physics.IgnoreCollision(own, planeShape, true);
            paperPlane.Launch(direction);
        }
    }
}
