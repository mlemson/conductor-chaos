// Conductor Chaos — rooktest van alle diensten zonder scherm (QA). Start een build met
//   ConductorChaos.exe -batchmode -nographics -level-smoke [scène] [-level-smoke-train Modern] [-level-smoke-speed 4] -logFile pad
// of gebruik Tools > Conductor Chaos > QA > Level-rooktest. Per level: scène laadt en de dienst begint (consist, opdrachten),
// de server zet wissels goed en zet incidenten en willekeurige storingen uit, rijdt op kruissnelheid naar het eindstation
// en meet de rijtijd tegen de tijdslimiet. Onderweg één storing: stroom kapot moet de trein stilzetten, een remslang afremmen.
// Gamefeel test dit niet; opdrachten (kaartjes, vracht, oma) worden niet gespeeld.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ConductorChaos.Depot;
using ConductorChaos.Playground;
using ConductorChaos.Stations;
using ConductorChaos.Track;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

internal sealed class LevelSmoke : MonoBehaviour
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    // Stoom: hendel ≈ 68%, onder de oververhitting van de ketel. Andere treinen: 95%, net onder de bochtregel (96%).
    private const float SteamCruise = .13f, PowerCruise = .18f;
    private readonly List<string> errors = new();
    private readonly List<string> summary = new();
    private int failures;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var args = Environment.GetCommandLineArgs();
        int flag = Array.IndexOf(args, "-level-smoke");
        if (flag < 0) return;
        string only = flag + 1 < args.Length && !args[flag + 1].StartsWith("-") ? args[flag + 1] : null;
        var host = FindAnyObjectByType<PlaygroundHost>();
        if (!host) { Debug.LogError("LEVEL SMOKE FAIL geen PlaygroundHost in de startscène"); Application.Quit(1); return; }
        host.enabled = false;
        var probe = new GameObject("Level smoke test").AddComponent<LevelSmoke>();
        DontDestroyOnLoad(probe);
        probe.StartCoroutine(probe.Run(host, only, Arg(args, "-level-smoke-train"), float.TryParse(Arg(args, "-level-smoke-speed"), out float s) ? s : 4f));
    }

    private static string Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private IEnumerator Run(PlaygroundHost host, string only, string trainName, float speed)
    {
        Application.logMessageReceived += (message, _, type) =>
        {
            if (type is LogType.Error or LogType.Exception && !message.StartsWith("LEVEL SMOKE")) errors.Add(message.Split('\n')[0]);
        };
        yield return null;
        var network = host.GetComponent<NetworkManager>();
        network.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 47667, "127.0.0.1");
        network.ConnectionApprovalCallback = (_, response) => { response.Approved = true; response.CreatePlayerObject = false; };
        if (!(bool)Call(host, "StartHost", PlaygroundHost.SessionPhase.Lobby, "Level smoke transport failed"))
        {
            Debug.LogError("LEVEL SMOKE FAIL host start");
            Application.Quit(1);
            yield break;
        }
        if (trainName != null && Enum.TryParse(trainName, true, out TrainKind kind))
        {
            // Alleen voor deze test, niet in het profiel: loc + regionale wagon + gesloten goederenwagon (heeft storingspunten).
            var loadout = new DepotLoadout { Train = kind };
            loadout.Wagons.Add(WagonKind.Regional);
            loadout.Wagons.Add(WagonKind.Cargo);
            typeof(DepotLoadout).GetField("selection", Members).SetValue(null, loadout.Sanitized(false));
        }

        foreach (string scene in ServiceRun.ServiceScenes)
        {
            if (only != null && scene != only) continue;
            if (!Application.CanStreamedLevelBeLoaded(scene)) { Report(scene, false, "scène zit niet in de build"); continue; }
            errors.Clear();
            Time.timeScale = 1f;
            yield return new WaitForSecondsRealtime(.5f);
            host.LoadServiceScene(scene);
            yield return Level(scene, speed);
        }
        Time.timeScale = 1f;
        foreach (string line in summary) Debug.Log(line);
        Debug.Log($"LEVEL SMOKE DONE {summary.Count - failures}/{summary.Count} geslaagd");
        Application.Quit(failures == 0 ? 0 : 1);
    }

    private IEnumerator Level(string scene, float speed)
    {
        double until = Time.realtimeSinceStartupAsDouble + 90;
        yield return new WaitUntil(() => ServiceRun.Active && ServiceRun.Active.gameObject.scene.name == scene &&
            ServiceRun.Active.Phase != ServiceRun.RunPhase.Loading || Time.realtimeSinceStartupAsDouble > until);
        var run = ServiceRun.Active;
        if (!run || run.gameObject.scene.name != scene || run.Phase != ServiceRun.RunPhase.Briefing)
        {
            Report(scene, false, "dienst komt niet in de briefing (IsConfigured of treinstel faalt)");
            yield break;
        }
        string objectives = string.Join(", ", run.ActiveObjectives.Select(o => o.Title));
        run.Continue();
        yield return new WaitUntil(() => run.Phase != ServiceRun.RunPhase.Briefing || Time.realtimeSinceStartupAsDouble > until);
        if (run.Introduction)
        {
            Report(scene, run.Phase == ServiceRun.RunPhase.Training, $"training start, fouten {errors.Count}");
            yield break;
        }

        var train = run.Train;
        int limit = run.TimeLimit(1);
        Call(run, "StartTimer");
        Set(run, "breakdownsRemaining", 0);
        Value<NetworkVariable<bool>>(run, "bellRung").Value = true;
        yield return new WaitForSecondsRealtime(.3f);               // incidenten plannen bij vertrek
        string incidents = "geen";
        if (ServiceIncidents.Active)
        {
            var planned = Value<NetworkVariable<int>>(ServiceIncidents.Active, "planned");
            incidents = $"0x{planned.Value:X}";
            planned.Value = 0;
        }
        foreach (var route in FindObjectsByType<ServiceSwitchRoute>())
        {
            var switches = Value<TrackSwitch[]>(route, "switches");
            var diverges = Value<bool[]>(route, "mainDiverges");
            for (int i = 0; i < switches.Length; i++)
                if (switches[i]) Value<NetworkVariable<bool>>(switches[i], "diverging").Value = diverges[i];
        }
        foreach (var point in FindObjectsByType<RepairPoint>())
            if (point.IsSpawned && point.IsBroken && !point.GetComponentInParent<TrainDrive>()) yield return Repair(point);
        // Sneeuw en stammen op het spoor ruimt de crew met de schep; de test ruimt ze vooraf.
        int cleared = 0;
        foreach (var pile in FindObjectsByType<LowTrackObstacle>())
        {
            pile.gameObject.SetActive(false);
            cleared++;
        }
        Value<NetworkVariable<ServiceRun.RunPhase>>(run, "phase").Value = ServiceRun.RunPhase.Travelling;
        Value<NetworkVariable<bool>>(train, "powered").Value = true;

        Time.timeScale = speed;
        float start = Time.time, cruise = 0f, stillSince = -1f;
        bool breakdownChecked = false;
        var blockers = new List<string>();
        string breakdown = "geen storingspunt op dit treinstel";
        var fuel = Value<NetworkVariable<float>>(train, "fuel");
        Vector3 stop = run.Arrival.TrainStop.bounds.center;
        until = Time.realtimeSinceStartupAsDouble + limit * 1.5f / speed + 30;
        while (run.Phase == ServiceRun.RunPhase.Travelling && Time.realtimeSinceStartupAsDouble < until)
        {
            fuel.Value = 3f;
            float distance = Vector3.Distance(train.ServiceRailPosition, stop);
            bool inside = ServiceStation.Contains(run.Arrival.TrainStop, train.ServiceRailPosition);
            Set(train, "leverOffset", inside ? 0f : distance < 15f + train.ServiceSpeed * 3f ? .05f : train.HasCoalFurnace ? SteamCruise : PowerCruise);
            cruise = Mathf.Max(cruise, train.ServiceSpeed);
            // Staat de trein met hendel open stil, dan noteren wat hem tegenhoudt en dat weghalen (max. 6 keer).
            stillSince = !inside && train.ServiceSpeed < .05f ? stillSince < 0f ? Time.time : stillSince : -1f;
            if (stillSince >= 0f && Time.time - stillSince > 6f && blockers.Count < 6)
            {
                blockers.Add(Unblock(train));
                stillSince = -1f;
            }
            if (!breakdownChecked && Time.time - start > 25f && distance > 120f)
            {
                breakdownChecked = true;
                yield return CheckBreakdown(train, cruise, result => breakdown = result);
            }
            yield return new WaitForFixedUpdate();
        }
        float drive = Time.time - start;
        Time.timeScale = 1f;
        bool arrived = run.Phase == ServiceRun.RunPhase.Arrival;
        string why = arrived ? "aangekomen" : run.OffTrack ? "ONTSPOORD" : run.LostForForbiddenFreight ? "AFGEBROKEN: verboden vracht aan boord" :
            $"niet aangekomen ({run.Phase}, {Vector3.Distance(train.ServiceRailPosition, stop):F0} m van de halte, tijd over {run.TimeLeft} s)";
        Report(scene, arrived && errors.Count == 0 && !breakdown.StartsWith("FOUT"),
            $"{why}; {DepotLoadout.ForScene(scene).Train}; rijtijd {drive:F0} s van {limit} s solo ({drive / limit:P0}); topsnelheid {cruise:F1} m/s; " +
            $"opdrachten: {objectives}; incidenten gepland {incidents}; sneeuw/stammen geruimd {cleared}; " +
            $"vast: {(blockers.Count == 0 ? "nooit" : string.Join(" | ", blockers))}; storing: {breakdown}; fouten {errors.Count}" +
            (errors.Count > 0 ? $" (eerste: {errors[0]})" : ""));
    }

    // Vraagt de trein zelf (RailMovementBlocked) wat hem tegenhoudt, noemt het en haalt het weg zodat de rit door kan.
    private static string Unblock(TrainDrive train)
    {
        var body = train.LocomotiveBody;
        var piece = Value<TrackPiece>(train, "track");
        float along = Value<float>(train, "distance");
        string where = piece ? piece.name : "?";
        var near = FindObjectsByType<TrackSwitch>().OrderBy(s => (s.transform.position - train.ServiceRailPosition).sqrMagnitude).FirstOrDefault();
        if (near && (near.transform.position - train.ServiceRailPosition).sqrMagnitude < 40f * 40f)
            where += $", wissel {near.name} {(near.IsDiverging ? "afbuigend" : "rechtdoor")}{(near.IsBroken ? " KAPOT" : "")}";
        object[] step = { piece, along, .5f };
        bool more = (bool)typeof(TrainDrive).GetMethod("AdvanceOnRail", Members).Invoke(train, step);
        if (!more) return $"{where}: einde van het spoor";
        float lead = (float)typeof(TrainDrive).GetMethod("FrontExtent", Members).Invoke(train, new object[] { body });
        var check = typeof(TrainDrive).GetMethods(Members).First(m => m.Name == "RailMovementBlocked" && m.GetParameters().Length == 7);
        object[] args = { body, piece, along, step[0], step[1], lead, null };
        if (!(bool)check.Invoke(train, args)) return $"{where}: niet geblokkeerd (snelheid {train.ServiceSpeed:F2} m/s)";
        if (args[6] is Rigidbody loose && loose)
        {
            loose.gameObject.SetActive(false);
            return $"{where}: {loose.name} ({loose.mass:F0} kg) weggehaald";
        }
        // Vast obstakel zonder Rigidbody vlak voor de loc: dat is een fout in het level. Zelfde sweep als de trein.
        object[] probe = { step[0], step[1], lead, null };
        Vector3 from = (Vector3)typeof(TrainDrive).GetMethod("RailProbePoint", Members).Invoke(train, probe);
        var facing = (Quaternion)probe[3];
        var names = new List<string>();
        foreach (var hit in Physics.BoxCastAll(from - facing * Vector3.forward * .6f, new Vector3(1.05f, .55f, .06f), facing * Vector3.forward,
                     facing, 1.2f, ~0, QueryTriggerInteraction.Ignore))
        {
            var collider = hit.collider;
            if (collider.attachedRigidbody || collider is TerrainCollider || collider.GetComponentInParent<TrackPiece>() ||
                collider.GetComponentInParent<PlaygroundPlayer>()) continue;
            names.Add(Path(collider.transform));
            collider.enabled = false;
        }
        return $"{where}: VAST OBSTAKEL {(names.Count > 0 ? string.Join(", ", names.Distinct()) : "onbekend")} uitgezet";
    }

    private static string Path(Transform t)
    {
        string path = t.name;
        for (int i = 0; i < 3 && t.parent; i++) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }

    // Breekt één onderhoudspunt van de trein en kijkt of de snelheid zakt zoals TrainBreakdowns.SpeedFactor belooft.
    private IEnumerator CheckBreakdown(TrainDrive train, float cruise, Action<string> result)
    {
        var points = new List<RepairPoint>();
        if (train.LocomotiveBody) points.AddRange(train.LocomotiveBody.GetComponentsInChildren<RepairPoint>(true));
        foreach (var wagon in train.CoupledWagons) if (wagon) points.AddRange(wagon.GetComponentsInChildren<RepairPoint>(true));
        var power = points.FirstOrDefault(p => p.IsSpawned && TrainBreakdowns.PartKey(p.name) is "Pantograph" or "PowerCell");
        var brake = points.FirstOrDefault(p => p.IsSpawned && TrainBreakdowns.PartKey(p.name) == "BrakeHose");
        var point = power ? power : brake;
        if (!point) yield break;
        point.ServerBreak();
        float start = Time.time;
        float limit = power ? .3f : cruise * .6f;
        yield return new WaitUntil(() => train.ServiceSpeed <= limit || Time.time - start > 12f);
        string part = TrainBreakdowns.PartKey(point.name);
        result(train.ServiceSpeed <= limit
            ? $"{part} kapot → {train.ServiceSpeed:F1} m/s (verwacht ≤ {limit:F1})"
            : $"FOUT {part} kapot maar nog {train.ServiceSpeed:F1} m/s (verwacht ≤ {limit:F1})");
        yield return Repair(point);
    }

    private static IEnumerator Repair(RepairPoint point)
    {
        for (int i = 0; i < 40 && point.IsBroken; i++)
        {
            point.ServerHit(point.MinImpactSpeed + .5f);
            yield return new WaitForSeconds(.25f);
        }
    }

    private void Report(string scene, bool pass, string detail)
    {
        if (!pass) failures++;
        string line = $"LEVEL SMOKE {(pass ? "PASS" : "FAIL")} {scene}: {detail}";
        summary.Add(line);
        if (pass) Debug.Log(line); else Debug.LogWarning(line);
    }

    private static T Value<T>(object obj, string field) => (T)Field(obj.GetType(), field).GetValue(obj);
    private static void Set(object obj, string field, object value) => Field(obj.GetType(), field).SetValue(obj, value);
    private static object Call(object obj, string method, params object[] args) => obj.GetType().GetMethod(method, Members).Invoke(obj, args);

    private static FieldInfo Field(Type type, string name)
    {
        for (; type != null; type = type.BaseType)
        {
            var field = type.GetField(name, Members);
            if (field != null) return field;
        }
        throw new MissingFieldException(name);
    }
}
