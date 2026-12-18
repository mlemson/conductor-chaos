using System.Collections.Generic;
using ConductorChaos.Playground;
using ConductorChaos.Track;
using UnityEngine;
using UnityEngine.SceneManagement;
using static ConductorChaos.Stations.HighlandRoute;

namespace ConductorChaos.Stations
{
    internal sealed class HighlandWorld
    {
        const int PieceSteps = 8;
        const int PiecesPerSpan = Samples / PieceSteps;
        const int SwitchBit = 24;
        internal const uint SwitchMask = 3u << SwitchBit;
        readonly TrackPiece[][] rails = new TrackPiece[3][];
        readonly GameObject root;
        readonly HighlandScenery scenery;
        readonly HighlandWeather weather;
        readonly List<(BoxCollider target, Transform flag, int bit)> controls = new();
        readonly bool[] held = new bool[2];
        readonly StationSign[] indicators = new StationSign[2];
        readonly List<HighlandJob> jobs = new();
        uint state;
        internal TrackPiece First => rails[0][0];
        internal Transform Spawn { get; }
        internal string Score { get; private set; }

        internal HighlandWorld(Scene scene, bool server)
        {
            root = new GameObject("Bergland");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = Offset;
            if (server) LayTrack();
            scenery = new HighlandScenery(root.transform);
            scenery.Build();
            weather = root.AddComponent<HighlandWeather>();
            for (int i=0; i<Stops.Length; i++)
            {
                var stop = Stops[i];
                var path = Lines[stop.line];
                int index = stop.knot*Samples;
                Vector3 forward = path[index+1]-path[index];
                forward.y = 0;
                var platform = scenery.Station(i, path[index], forward.normalized);
                if (server) jobs.Add(new HighlandJob(i, platform.parent));
                if (i == 0) { Spawn = platform; DockCrane(platform.parent, server); }
                if (i == 0 || i == 3)
                {
                    int fork = i == 0 ? 0 : 1;
                    indicators[fork] = scenery.Lever(SwitchBit+fork, controls);
                }
            }
        }

        internal const string HoistCrateResource = "HighlandHoistCrate";

        // The Baaihaven yard crane works: every peer moves the scene's networked Yard_Crane onto the decorative
        // model's spot and drops that model, and the server sets a ring crate under the hook.
        static void DockCrane(Transform station, bool server)
        {
            var decor = station.Find("crane");
            var crane = Object.FindAnyObjectByType<ConductorChaos.Yard.YardCrane>();
            if (!decor || !crane) return;
            crane.transform.SetPositionAndRotation(decor.position, decor.rotation);
            Object.Destroy(decor.gameObject);
            Physics.SyncTransforms();
            if (!server) return;
            var asset = Resources.Load<GameObject>(HoistCrateResource);
            Transform tip = null;
            foreach (var node in crane.GetComponentsInChildren<Transform>(true))
                if (node.name == "Point_HookTip") tip = node;
            if (!asset || !tip) return;
            Vector3 below = tip.position;
            float nearest = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(tip.position, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(crane.transform) && hit.distance < nearest) (nearest, below) = (hit.distance, hit.point);
            var crate = Object.Instantiate(asset, below + Vector3.up * .02f, decor.rotation);
            crate.GetComponent<Unity.Netcode.NetworkObject>().Spawn(true);
        }

        // Only the server advances trains. The visual mesh uses precisely the same samples.
        void LayTrack()
        {
            for (int line=0; line<Lines.Length; line++)
            {
                var path = Lines[line];
                var pieces = rails[line] = new TrackPiece[(path.Length-1)/PieceSteps];
                for (int i=0; i<pieces.Length; i++)
                {
                    var holder = new GameObject("Rail").transform;
                    holder.SetParent(root.transform, false);
                    int start = i*PieceSteps, end = start+PieceSteps;
                    var piece = pieces[i] = holder.gameObject.AddComponent<TrackPiece>();
                    piece.pathPoints = new Transform[PieceSteps+1];
                    for (int j=0; j<=PieceSteps; j++)
                        piece.pathPoints[j] = Point(path[start+j]);
                    piece.start = piece.pathPoints[0];
                    piece.end = piece.pathPoints[^1];
                    piece.startForward = Point(path[start] + Direction(start));
                    piece.endForward = Point(path[end] + Direction(end));
                    if (i>0) pieces[i-1].next = piece;

                    Transform Point(Vector3 p)
                    {
                        var point = new GameObject("Path").transform;
                        point.SetParent(holder,false);
                        point.localPosition = p;
                        return point;
                    }
                    Vector3 Direction(int k)
                    {
                        int last = path.Length-1;
                        if (line != 0 && (k == 0 || k == last))
                        {
                            int join = line == 1 ? (k == 0 ? FirstFork : FirstMerge) : (k == 0 ? SecondFork : SecondMerge);
                            return (Lines[0][join*Samples+1]-Lines[0][join*Samples-1]).normalized;
                        }
                        return (path[k==last ? 1 : k+1]-path[k==0 ? last-1 : k-1]).normalized;
                    }
                }
            }
            rails[0][^1].next = First;
            rails[1][^1].next = rails[0][FirstMerge*PiecesPerSpan];
            rails[2][^1].next = rails[0][SecondMerge*PiecesPerSpan];
        }

        bool reverseRails;
        // Locomotive assets can face either way on the local X axis. Orient the
        // sockets to put the chimney towards Duinlicht and the wagons behind it.
        internal float Orient(bool reverse)
        {
            if (!reverse) return 0;
            reverseRails = true;
            foreach (var line in rails)
            {
                for (int i=0;i<line.Length;i++)
                {
                    var p = line[i];
                    Vector3 outgoing = p.end.position-p.endForward.position;
                    Vector3 incoming = p.start.position-p.startForward.position;
                    (p.start,p.end) = (p.end,p.start);
                    p.startForward.position = p.start.position+outgoing;
                    p.endForward.position = p.end.position+incoming;
                    System.Array.Reverse(p.pathPoints);
                    if (i>0) p.next = line[i-1];
                }
            }
            First.next = rails[0][^1];
            rails[1][0].next = rails[0][FirstFork*PiecesPerSpan-1];
            rails[2][0].next = rails[0][SecondFork*PiecesPerSpan-1];
            return First.Length;
        }

        bool Divert(int fork) => (state & (1u << (SwitchBit+fork))) != 0;
        internal TrackPiece Route(TrackPiece from, bool forward, TrackPiece fallback)
        {
            if (reverseRails) forward = !forward;
            for (int fork=0; fork<2; fork++)
            {
                int entry = (fork==0 ? FirstFork : SecondFork)*PiecesPerSpan;
                int exit = (fork==0 ? FirstMerge : SecondMerge)*PiecesPerSpan;
                var branch = rails[fork+1];
                var main = rails[0];
                if (forward && from==branch[^1]) return main[exit];
                if (forward && from==main[entry-1]) return Divert(fork) ? branch[0] : main[entry];
                if (!forward && from==main[exit]) return Divert(fork) ? branch[^1] : main[exit-1];
                if (!forward && from==branch[0]) return main[entry-1];
            }
            return fallback;
        }

        // Levers are at stops well before the points. Require a stationary engine beside
        // the platform, so a player left behind cannot reroute the rear of a passing train.
        internal uint Interact(TrainDrive train, uint bits)
        {
            bool stopped = Mathf.Abs(train.ServiceSpeed) <= .18f;
            foreach (var job in jobs) bits = job.Tick(train, bits, stopped);
            if (!stopped) return bits;
            var rail = train.ServiceRailPosition;
            foreach (var control in controls)
            {
                uint mask = 1u << control.bit;
                if ((control.target.transform.position-rail).sqrMagnitude > 42*42) continue;
                bool pressed = false;
                foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                    if (player && player.IsSpawned && player.IsReachingFor(control.target,.43f))
                    {
                        pressed = true;
                        break;
                    }
                int fork = control.bit-SwitchBit;
                if (pressed && !held[fork]) bits ^= mask;
                held[fork] = pressed;
            }
            return bits;
        }

        int Done(int stop)
        {
            uint mask = (state >> (3*stop)) & 7;
            return (int)((mask&1) + ((mask>>1)&1) + (mask>>2));
        }
        string DestinationFor(int fork) => fork == 0 ? (Divert(0) ? GameLanguage.Text("Doorsteek") : "Duinlicht") :
            (Divert(1) ? "Spiegelmeer" : "Wolkenpas");

        internal void Present(uint value)
        {
            state = value;
            int complete = 0;
            for (int i=0; i<Stops.Length; i++) if (Done(i)==HighlandJob.Target(i)) complete++;
            Score = complete + "/" + Stops.Length;
            foreach (var c in controls)
            {
                bool on = (state & (1u<<c.bit)) != 0;
                c.flag.localRotation = Quaternion.Euler(0,0,on ? -34 : 34);
            }
            for (int fork=0; fork<2; fork++)
                if (indicators[fork] && indicators[fork].Text != DestinationFor(fork)) indicators[fork].Text = DestinationFor(fork);
        }

        internal string Guidance(TrainDrive train)
        {
            Vector3 p = train.ServiceRailPosition-Offset;
            for (int i=0; i<Stops.Length; i++)
            {
                var stop = Stops[i];
                if ((Lines[stop.line][stop.knot*Samples]-p).sqrMagnitude > 28*28) continue;
                string lever = i==0 || i==3 ? GameLanguage.Format($"  Wissel naar {DestinationFor(i==0 ? 0 : 1)} (rode hendel).") : "";
                if (Mathf.Abs(train.ServiceSpeed)>.18f) return GameLanguage.Format($"{stop.name}  ·  Stop voor een opdracht.") + lever;
                int target = HighlandJob.Target(i);
                string job = Done(i)==target ? GameLanguage.Text("Klaar!") : GameLanguage.Text(stop.job) +
                    (target > 1 ? $" ({Done(i)}/{target})" : "");
                return stop.name + "  ·  " + job + lever;
            }
            int line = 0, nearest = 0;
            float best = float.MaxValue;
            for (int l=0; l<Lines.Length; l++)
                for (int k=0; k<Lines[l].Length; k+=2)
                {
                    float d = (Lines[l][k]-p).sqrMagnitude;
                    if (d>=best) continue;
                    best=d;
                    nearest=k;
                    line=l;
                }
            float distance = 0;
            for (int n=0; n<Lines[0].Length; n++)
            {
                if (line==0 && nearest==FirstFork*Samples && Divert(0)) { line=1; nearest=0; }
                if (line==0 && nearest==SecondFork*Samples && Divert(1)) { line=2; nearest=0; }
                if (nearest==Lines[line].Length-1)
                {
                    nearest = (line==1 ? FirstMerge : line==2 ? SecondMerge : 0)*Samples;
                    line=0;
                }
                foreach (var stop in Stops)
                    if (stop.line==line && stop.knot*Samples==nearest)
                        return GameLanguage.Format($"Volgende halte  ·  {stop.name}   {Mathf.RoundToInt(distance)} m");
                distance += Vector3.Distance(Lines[line][nearest],Lines[line][nearest+1]);
                nearest++;
            }
            return GameLanguage.Text("Vrij rijden");
        }

        internal void Dispose()
        {
            foreach (var job in jobs) job.Release(false);
            if (weather) weather.enabled = false; // restore light and sky before scenery hands its skybox back
            scenery.Dispose();
            if (root) Object.Destroy(root);
        }
    }
}
