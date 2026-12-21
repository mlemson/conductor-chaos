// Conductor Chaos — host+remote-rooktest voor Onboard Chaos (alleen in de Editor en ontwikkelbuilds).
//   ConductorChaos.exe -playground-join 127.0.0.1:7779 -chaos-remote-check -logFile pad
// De client verbindt rechtstreeks met een host (zonder Relay) en logt elke seconde wat hij van de server-autoritatieve
// chaos ziet: vlammen, vlekken, geiten (en hun toestand), koffiebestellingen en kopjes in de hand. Na 12 s rent hij
// 2,5 s vooruit (eigen input), zodat de host kan zien dat de server over uitglijden en voetsporen beslist.
// Regels beginnen met CHAOS_REMOTE, zodat ze makkelijk uit het log te halen zijn.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Reflection;
using ConductorChaos.Playground;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Chaos
{
    internal sealed class ChaosRemoteCheck : MonoBehaviour
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int join = Array.IndexOf(args, "-playground-join");
            if (join < 0 || join + 1 >= args.Length) return;
            var parts = args[join + 1].Split(':');
            if (parts.Length != 2 || !ushort.TryParse(parts[1], out ushort port)) return;
            var probe = new GameObject("ChaosRemoteCheck").AddComponent<ChaosRemoteCheck>();
            DontDestroyOnLoad(probe.gameObject);
            probe.StartCoroutine(probe.Run(parts[0], port, Array.IndexOf(args, "-chaos-remote-check") >= 0));
        }

        private IEnumerator Run(string address, ushort port, bool check)
        {
            PlaygroundHost host = null;
            while (!(host = FindAnyObjectByType<PlaygroundHost>())) yield return null;
            yield return new WaitForSecondsRealtime(1f);
            host.JoinDirect(address, port);
            Debug.Log($"CHAOS_REMOTE join {address}:{port}");
            float until = Time.realtimeSinceStartup + 20f;
            PlaygroundPlayer me = null;
            while (Time.realtimeSinceStartup < until && !(me = Mine())) yield return null;
            Debug.Log($"CHAOS_REMOTE connected={(bool)me} client={NetworkManager.Singleton.LocalClientId}");
            if (!check || !me) yield break;
            float start = Time.realtimeSinceStartup;
            uint sequence = 900000;
            var send = typeof(PlaygroundPlayer).GetMethod("SendInputRpc", Members);
            while (Time.realtimeSinceStartup - start < 75f && NetworkManager.Singleton && NetworkManager.Singleton.IsConnectedClient)
            {
                float t = Time.realtimeSinceStartup - start;
                bool run = t >= 12f && t < 14.5f;
                // Eigen input zoals het toetsenbord dat stuurt: vooruit en sprinten.
                send?.Invoke(me, new object[] { ++sequence, run ? Vector2.up : Vector2.zero, me.transform.eulerAngles.y, 0f,
                    false, false, run, false, 0f, (byte)0, (byte)0 });
                if (Mathf.Repeat(t, 1f) < Time.unscaledDeltaTime) Report(me, t);
                yield return null;
            }
            Debug.Log("CHAOS_REMOTE done");
        }

        private static PlaygroundPlayer Mine()
        {
            foreach (var p in PlaygroundPlayer.SpawnedPlayers)
                if (p && p.IsOwner) return p;
            return null;
        }

        private static void Report(PlaygroundPlayer me, float t)
        {
            int flames = 0, mess = 0, goats = 0, bubbles = 0, inHand = 0;
            foreach (var v in FindObjectsByType<ChaosFlameVisual>(FindObjectsInactive.Exclude))
                if (v.transform.localScale.y > .05f && !v.GetComponentInParent<Stations.ServiceGear>()) flames++;
            if (ChaosMess.Current)
            {
                var visuals = typeof(ChaosMess).GetField("visuals", Members)?.GetValue(ChaosMess.Current) as System.Collections.IDictionary;
                mess = visuals?.Count ?? 0;
            }
            string goatStates = "";
            foreach (var g in ChaosGoat.All)
                if (g) { goats++; goatStates += g.Current + (g.transform.Find("Body/Head/Ticket") is { } tk && tk.gameObject.activeInHierarchy ? "+kaartje" : "") + " "; }
            foreach (var go in FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            {
                if (go.name == "Koffiebestelling") bubbles++;
                else if (go.name == "Koffie in de hand") inHand++;
            }
            Debug.Log($"CHAOS_REMOTE t={t:F0} pos={me.transform.position:F1} panic={me.IsPanicking} slip={me.IsSlipping} " +
                      $"flames={flames} mess={mess} goats={goats} [{goatStates.Trim()}] orders={bubbles} served={inHand}");
        }
    }
}
#endif
