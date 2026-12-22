// Conductor Chaos — host+remote-rooktest voor losse spullen (QA, zonder scherm). Start dezelfde build twee keer met
//   ConductorChaos.exe -batchmode -nographics -loose-items-host   -logFile host.log
//   ConductorChaos.exe -batchmode -nographics -loose-items-client -logFile client.log
// De client stuurt echte invoer (rennen, pakken, opladen, gooien); de host meet. Verder: oma herkenbaar en terug in de
// trein, spullen blijven liggen tijdens het rijden, en de schuifdeur van de gesloten goederenwagon.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ConductorChaos.Depot;
using ConductorChaos.Playground;
using ConductorChaos.Stations;
using ConductorChaos.Track;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

internal sealed class LooseItemsSmoke : MonoBehaviour
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Command = "loose-smoke";
    private NetworkManager network;
    private int failures;
    // client: wat de host vraagt
    private bool run, hold;
    private float yaw, pitch;
    private byte click;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var args = Environment.GetCommandLineArgs();
        bool server = args.Contains("-loose-items-host");
        if (!server && !args.Contains("-loose-items-client")) return;
        var host = FindAnyObjectByType<PlaygroundHost>();
        host.enabled = false;
        var probe = new GameObject("Loose items smoke test").AddComponent<LooseItemsSmoke>();
        DontDestroyOnLoad(probe);
        probe.StartCoroutine(server ? probe.Host(host) : probe.Client(host));
    }

    private void Connect(PlaygroundHost host)
    {
        network = host.GetComponent<NetworkManager>();
        network.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 47669, "127.0.0.1");
        network.ConnectionApprovalCallback = (_, response) => { response.Approved = true; response.CreatePlayerObject = false; };
    }

    private IEnumerator Client(PlaygroundHost host)
    {
        yield return null;
        Connect(host);
        network.StartClient();
        yield return Until(() => network.IsConnectedClient, 40);
        network.CustomMessagingManager.RegisterNamedMessageHandler(Command, (_, reader) =>
        {
            reader.ReadValueSafe(out run);
            reader.ReadValueSafe(out hold);
            reader.ReadValueSafe(out click);
            reader.ReadValueSafe(out yaw);
            reader.ReadValueSafe(out pitch);
        });
        float bestCharge = 0f, door = 0f;
        while (network && network.IsConnectedClient)
        {
            var me = PlaygroundPlayer.SpawnedPlayers.FirstOrDefault(p => p && p.IsOwner);
            if (me)
            {
                Set(me, "automatedInput", true);
                Set(me, "rightClicks", click);
                Call(me, "SendInput", run ? Vector2.up : Vector2.zero, yaw, pitch, false, hold, run, false, 0f);
                bestCharge = Mathf.Max(bestCharge, me.ThrowCharge);
            }
            foreach (var wagon in FindObjectsByType<ServiceFreightWagon>())
                if (RepairPoint.FindDeep(wagon.transform, "SlideDoor_Near") is { } leaf) door = Mathf.Max(door, leaf.localPosition.x);
            yield return null;
        }
        Check(bestCharge > .9f, $"client ziet zijn eigen worp opladen ({bestCharge:P0})");
        Check(door > 1.8f, $"client ziet de schuifdeur open ({door:F2} m)");
        Finish("CLIENT");
    }

    private IEnumerator Host(PlaygroundHost host)
    {
        yield return null;
        Connect(host);
        var loadout = new DepotLoadout();
        loadout.Wagons.Add(WagonKind.Regional);
        loadout.Wagons.Add(WagonKind.Cargo);
        typeof(DepotLoadout).GetField("selection", Members).SetValue(null, loadout.Sanitized(false));
        Call(host, "StartHost", PlaygroundHost.SessionPhase.Lobby, "Loose items smoke transport failed");
        yield return Until(() => network.ConnectedClientsIds.Count == 2, 40);
        yield return new WaitForSecondsRealtime(.8f);
        host.LoadServiceScene(ServiceRun.SecondLevelScene);
        yield return Until(() => ServiceRun.Active && ServiceRun.Active.Phase == ServiceRun.RunPhase.Briefing &&
            PlaygroundPlayer.SpawnedPlayers.Count == 2, 60);
        var service = ServiceRun.Active;
        service.Continue();
        yield return new WaitForSecondsRealtime(2.5f);
        var train = service.Train;
        var remote = PlaygroundPlayer.SpawnedPlayers.First(p => !p.IsOwner);
        var mine = PlaygroundPlayer.SpawnedPlayers.First(p => p.IsOwner);

        // --- oma: vaste kleding, en niemand anders draagt die
        var elderly = FindObjectsByType<PlaygroundPassenger>().Where(p => p.IsSpawned).ToArray();
        var oma = elderly.FirstOrDefault(p => p.IsEscort);
        byte Look(PlaygroundPassenger p) => Value<NetworkVariable<byte>>(p, "look").Value;
        Check(oma && Look(oma) == 0, "oma draagt haar vaste kleding");
        Check(!elderly.Any(p => p != oma && p.TravellerType == 2 && Look(p) == 0),
            $"geen andere oudere reiziger ziet eruit als oma ({elderly.Count(p => p != oma && p.TravellerType == 2)} anderen)");

        // --- rennen: snelheid blijft, het op en neer stuiteren niet
        Vector3 platform = service.Departure.Platform.bounds.center;
        platform.y = service.Departure.Platform.bounds.max.y;
        Vector3 along = service.Departure.Platform.bounds.size.x > service.Departure.Platform.bounds.size.z ? Vector3.right : Vector3.forward;
        float heading = Quaternion.LookRotation(along).eulerAngles.y;
        Vector3 runway = Vector3.zero;
        for (int i = 0; i < 400 && runway == Vector3.zero; i++)
        {
            Vector3 size = service.Departure.Platform.bounds.size;
            Vector3 across = Vector3.Cross(Vector3.up, along);
            Vector3 spot = Floor(platform + along * (Mathf.Abs(Vector3.Dot(size, along)) * ((i % 40) / 40f - .5f)) +
                across * (Mathf.Abs(Vector3.Dot(size, across)) * ((i / 40) / 10f - .45f)));
            bool clear = !Physics.CapsuleCast(spot + Vector3.up * .5f, spot + Vector3.up * 1.2f, .4f, along, 9f, ~0, QueryTriggerInteraction.Ignore) &&
                !Physics.CheckCapsule(spot + Vector3.up * .5f, spot + Vector3.up * 1.2f, .4f, ~0, QueryTriggerInteraction.Ignore);
            for (int m = 0; m <= 9 && clear; m++) clear = Mathf.Abs(Floor(spot + along * m).y - spot.y) < .06f;
            if (clear) runway = spot;
        }
        Check(runway != Vector3.zero, $"vrije baan van 9 m gevonden op het perron {runway}");
        if (runway == Vector3.zero) runway = Floor(platform);
        var bounce = new float[2];
        var pace = new float[2];
        for (int i = 0; i < 2; i++)
        {
            Set(remote, "sprintHop", i == 0 ? 2.05f : .6f);
            Place(remote, runway);
            Place(mine, runway - along * 2f);
            Order(false, false, 0, heading, 0f);
            yield return new WaitForSeconds(1f);
            Order(true, false, 0, heading, 0f);
            yield return new WaitForSeconds(.7f);
            float low = float.MaxValue, high = float.MinValue, start = Time.time;
            Vector3 from = remote.transform.position;
            while (Time.time - start < 1.3f)
            {
                low = Mathf.Min(low, remote.transform.position.y);
                high = Mathf.Max(high, remote.transform.position.y);
                yield return new WaitForFixedUpdate();
            }
            bounce[i] = high - low;
            pace[i] = Vector3.ProjectOnPlane(remote.transform.position - from, Vector3.up).magnitude / (Time.time - start);
            Order(false, false, 0, heading, 0f);
        }
        Check(bounce[1] < .08f && bounce[1] < bounce[0] * .6f, $"rennen stuitert minder: {bounce[0] * 100f:F0} cm -> {bounce[1] * 100f:F0} cm");
        Check(pace[1] > pace[0] * .85f, $"rensnelheid blijft: {pace[0]:F1} -> {pace[1]:F1} m/s");

        // --- pakken, opladen, gooien, omgooien (kool en moersleutel)
        var wrench = FindObjectsByType<RepairWrench>().First(w => w.IsSpawned).Body;
        var coalBodies = Value<List<Rigidbody>>(train, "coalBodies");
        byte id = 0;
        foreach (bool coal in new[] { true, false })
        {
            if (coal && coalBodies.Count == 0) { Check(false, "geen kolen op deze trein"); continue; }
            var item = coal ? coalBodies[0] : wrench;
            string name = coal ? "kool" : "moersleutel";
            foreach (float power in new[] { 0f, .5f, 1.2f })
            {
                Vector3 spot = runway;
                Place(remote, spot);
                Place(mine, Floor(spot + along * (power > 1f ? 2.6f : 7f)));
                Order(false, false, 0, heading, 8f);
                yield return new WaitForSeconds(1.2f);
                ServiceGear.Unstow(item);
                if (coal) TrainDrive.WakeGrippedCoal(item);
                var hand = Field(typeof(PlaygroundPlayer), "right").GetValue(remote);
                id = (byte)(id + 1);
                Order(false, true, id, heading, 8f);
                double until = Time.realtimeSinceStartupAsDouble + 4;
                while (!Holds(remote, item) && Time.realtimeSinceStartupAsDouble < until)
                {
                    // Dwars voor de hand, met wat ruimte: een voorwerp dat de hand al raakt, telt niet voor de greep.
                    if (RepairPoint.FindDeep(item.transform, "Wrench_Head") is { } head)
                        item.rotation = Quaternion.FromToRotation(head.position - item.position, Vector3.Cross(Vector3.up, along)) * item.rotation;
                    item.position = (Vector3)hand.GetType().GetProperty("HandPosition").GetValue(hand) + along * (coal ? .13f : .3f);
                    item.angularVelocity = Vector3.zero;
                    item.linearVelocity = Vector3.zero;
                    yield return new WaitForSeconds(.06f);
                }
                Check(Holds(remote, item), $"client pakt {name}");
                Order(false, false, id, heading, 8f);
                yield return new WaitForSeconds(.5f);
                Check(Holds(remote, item), $"{name} blijft in de hand na loslaten van de muis");
                id = (byte)(id + 1);
                Order(false, true, id, heading, 8f);
                yield return new WaitForSeconds(power <= 0f ? .06f : power);
                Order(false, false, id, heading, 8f);
                float top = 0f, tilt = 1f, thrown = Time.time;
                while (Time.time - thrown < 1.5f)
                {
                    if (!Holds(remote, item)) top = Mathf.Max(top, item.linearVelocity.magnitude);
                    tilt = Mathf.Min(tilt, mine.transform.up.y);
                    yield return new WaitForFixedUpdate();
                }
                Debug.Log($"LOOSE ITEMS {name}: {power:F1} s opladen -> {top:F1} m/s");
                if (power <= 0f) Check(top < 4.5f, $"tik laat {name} gewoon vallen ({top:F1} m/s)");
                else if (power < 1f) Check(top > 4f && top < 12f, $"half opgeladen {name} gaat halfhard ({top:F1} m/s)");
                else
                {
                    Check(top > (coal ? 13f : 8f), $"vol opgeladen {name} gaat hard ({top:F1} m/s)");
                    Check(tilt < .5f, $"{name} gooit de medespeler om (rechtop {tilt:F2})");
                    yield return new WaitForSeconds(3f);
                    Check(mine.transform.up.y > .85f, $"medespeler staat weer ({mine.transform.up.y:F2})");
                }
            }
        }

        // --- reiziger om en weer op
        oma.ServerKnockOver(along);
        float low2 = 1f, hit = Time.time;
        while (Time.time - hit < 1.5f) { low2 = Mathf.Min(low2, oma.transform.up.y); yield return new WaitForFixedUpdate(); }
        yield return new WaitForSeconds(5f);
        Check(low2 < .5f && oma.transform.up.y > .8f, $"reiziger valt om ({low2:F2}) en staat op ({oma.transform.up.y:F2})");

        // --- schuifdeur van de gesloten goederenwagon
        var wagon = train.CoupledWagons.First(w => w && w.TryGetComponent<ServiceFreightWagon>(out var f) && f.Kind == WagonKind.Cargo);
        var doors = wagon.GetComponent<TrainBreakdowns>();
        var list = Value<TrainVehicleDoors>(doors, "doors");
        var openings = Value<NetworkList<float>>(doors, "openings");
        int near = Enumerable.Range(0, list.Count).FirstOrDefault(i => list.Name(i) == "SlideDoor_Near");
        openings[near] = 1f;
        yield return new WaitForSeconds(1f);
        Check(doors.IsDoorOpen("SlideDoor_Near"), "schuifdeur van de goederenwagon gaat open");
        openings[near] = 0f;

        // --- rijden: losse spullen blijven liggen, ook met open deur
        var cargoFloor = wagon.transform;
        var ride = new List<Rigidbody> { wrench };
        ride.AddRange(FindObjectsByType<ServiceGear>().Where(g => g.IsSpawned && g.Kind != ServiceGear.GearKind.FuelNozzle).Select(g => g.Body).Take(3));
        ride.AddRange(coalBodies.Take(2));
        for (int i = 0; i < ride.Count; i++)
        {
            ServiceGear.Unstow(ride[i]);
            if (coalBodies.Contains(ride[i])) TrainDrive.WakeGrippedCoal(ride[i]);
            ride[i].position = cargoFloor.TransformPoint(new Vector3(-1.2f + i * .8f, .45f, -1.3f));
            ride[i].linearVelocity = ride[i].angularVelocity = Vector3.zero;
        }
        yield return new WaitForSeconds(2f);
        var rest = ride.Select(r => cargoFloor.InverseTransformPoint(r.position)).ToArray();
        Set(service, "breakdownsRemaining", 0);
        Call(service, "StartTimer");
        Value<NetworkVariable<bool>>(service, "bellRung").Value = true;
        yield return new WaitForSeconds(.3f);
        if (ServiceIncidents.Active) Value<NetworkVariable<int>>(ServiceIncidents.Active, "planned").Value = 0;
        foreach (var route in FindObjectsByType<ServiceSwitchRoute>())
        {
            var switches = Value<TrackSwitch[]>(route, "switches");
            var diverges = Value<bool[]>(route, "mainDiverges");
            for (int i = 0; i < switches.Length; i++)
                if (switches[i]) Value<NetworkVariable<bool>>(switches[i], "diverging").Value = diverges[i];
        }
        foreach (var pile in FindObjectsByType<LowTrackObstacle>()) pile.gameObject.SetActive(false);
        Value<NetworkVariable<ServiceRun.RunPhase>>(service, "phase").Value = ServiceRun.RunPhase.Travelling;
        Value<NetworkVariable<bool>>(train, "powered").Value = true;
        var fuel = Value<NetworkVariable<float>>(train, "fuel");
        float depart = Time.time, fastest = 0f, turned = 0f, facing = train.transform.eulerAngles.y;
        Time.timeScale = 2f;
        float nextTrace = 0f;
        while (Time.time - depart < 60f)
        {
            fuel.Value = 3f;
            // optrekken, rijden, vol remmen en weer optrekken
            Set(train, "leverOffset", Time.time - depart is > 40f and < 46f ? 0f : .13f);
            fastest = Mathf.Max(fastest, train.ServiceSpeed);
            if (Time.time >= nextTrace)
            {
                nextTrace = Time.time + 4f;
                Debug.Log($"LOOSE ITEMS rit {Time.time - depart:F0} s, {train.ServiceSpeed:F1} m/s: " + string.Join(" | ", ride.Select((r, i) =>
                    $"{(cargoFloor.InverseTransformPoint(r.position) - rest[i]):F2}")));
            }
            turned += Mathf.Abs(Mathf.DeltaAngle(facing, train.transform.eulerAngles.y));
            facing = train.transform.eulerAngles.y;
            yield return new WaitForFixedUpdate();
        }
        Time.timeScale = 1f;
        for (int i = 0; i < ride.Count; i++)
        {
            float moved = Vector3.Distance(rest[i], cargoFloor.InverseTransformPoint(ride[i].position));
            Check(moved < 1f, $"{ride[i].name} blijft in de wagon liggen ({moved:F2} m verschoven; top {fastest:F1} m/s, {turned:F0} graden bocht)");
        }

        // --- loslaten tijdens het rijden: het voorwerp houdt de snelheid van de speler
        var gear = ride.Select(r => r.GetComponent<ServiceGear>()).FirstOrDefault(g => g && g.AimsInHand);
        if (gear)
        {
            var arm = new GameObject("proefhand").transform;
            Vector3 speed = train.ServiceSpeed * Vector3.right;
            var body = remote.GetComponent<Rigidbody>();
            body.linearVelocity = speed;
            gear.TryHold(remote, arm);
            gear.Release(arm);
            Check((gear.Body.linearVelocity - body.linearVelocity).magnitude < .5f, $"losgelaten gereedschap rijdt mee ({gear.Body.linearVelocity.magnitude:F1} m/s)");
            Destroy(arm.gameObject);
        }

        // --- achtergebleven gereedschap en oma komen terug
        var omaBody = oma.GetComponent<Rigidbody>();
        omaBody.isKinematic = false;
        omaBody.position = train.transform.position + Vector3.up * .5f - train.transform.right * 1f;
        yield return new WaitForSeconds(1.2f);
        foreach (var body in new[] { wrench, omaBody })
        {
            body.position = train.transform.position + train.transform.forward * 60f + train.transform.right * 45f + Vector3.up * 12f;
            body.linearVelocity = Vector3.zero;
        }
        yield return new WaitForSeconds(1.5f);
        Check(train.DistanceToTrain(wrench.position) < 8f, $"moersleutel komt terug in de trein ({train.DistanceToTrain(wrench.position):F0} m)");
        Check(train.DistanceToTrain(omaBody.position) < 8f, $"oma komt terug in de trein ({train.DistanceToTrain(omaBody.position):F0} m)");
        network.Shutdown();
        yield return new WaitForSecondsRealtime(1f);
        Finish("HOST");
    }

    private static bool Holds(PlaygroundPlayer player, Rigidbody item) => player.TryGetControlHand(item, out _, out _, out _);

    private static Vector3 Floor(Vector3 near) =>
        Physics.Raycast(near + Vector3.up * 1.2f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : near;

    private static void Place(PlaygroundPlayer player, Vector3 floor)
    {
        var root = player.GetComponent<Rigidbody>();
        Vector3 move = floor + Vector3.up * .05f - root.position;
        foreach (var part in player.GetComponentsInChildren<Rigidbody>())
        {
            part.position += move;
            if (!part.isKinematic) part.linearVelocity = part.angularVelocity = Vector3.zero;
        }
    }

    private void Order(bool sprint, bool press, byte id, float direction, float look)
    {
        using var writer = new FastBufferWriter(32, Allocator.Temp);
        writer.WriteValueSafe(sprint);
        writer.WriteValueSafe(press);
        writer.WriteValueSafe(id);
        writer.WriteValueSafe(direction);
        writer.WriteValueSafe(look);
        network.CustomMessagingManager.SendNamedMessage(Command, network.ConnectedClientsIds.First(c => c != NetworkManager.ServerClientId), writer);
    }

    private void Check(bool pass, string what)
    {
        if (!pass) failures++;
        Debug.Log($"LOOSE ITEMS {(pass ? "ok" : "FAIL")} {what}");
    }

    private void Finish(string role)
    {
        Debug.Log($"LOOSE ITEMS {(failures == 0 ? "PASS" : "FAILED")} {role} ({failures} fout)");
        Application.Quit(failures == 0 ? 0 : 1);
    }

    private static IEnumerator Until(Func<bool> check, float timeout)
    {
        double until = Time.realtimeSinceStartupAsDouble + timeout;
        yield return new WaitUntil(() => check() || Time.realtimeSinceStartupAsDouble >= until);
        if (check()) yield break;
        Debug.Log("LOOSE ITEMS FAILED wachttijd verstreken");
        Application.Quit(1);
    }

    private static T Value<T>(object obj, string field) => (T)Field(obj.GetType(), field).GetValue(obj);
    private static void Set(object obj, string field, object value) => Field(obj.GetType(), field).SetValue(obj, value);
    private static object Call(object obj, string method, params object[] args) => obj.GetType().GetMethod(method, Members).Invoke(obj, args);

    private static FieldInfo Field(Type type, string name)
    {
        for (; type != null; type = type.BaseType)
            if (type.GetField(name, Members) is { } field) return field;
        throw new MissingFieldException(name);
    }
}
#endif
