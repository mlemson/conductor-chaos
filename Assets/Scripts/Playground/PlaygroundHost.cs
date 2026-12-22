using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ConductorChaos.Stations;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ConductorChaos.Playground
{
    [RequireComponent(typeof(NetworkManager))]
    public sealed class PlaygroundHost : MonoBehaviour
    {
        [SerializeField] private GameObject remotePlayerPrefab;
        private const ushort SoloPort = 7777;
        internal const int Capacity = 6;
        private const string RelayProtocol = "dtls";
        private const string LobbyStateMessage = "Playground.LobbyState";
        private const string NameMessage = "Playground.Name";
        private const string NameKey = "ChaosUI.PlayerName";
        internal const int NameLength = 16;
        private readonly Dictionary<ulong, string> crewNames = new();
        private readonly List<ulong> crewIds = new(Capacity);
        internal IReadOnlyList<ulong> CrewIds => crewIds;
        internal int RosterRevision { get; private set; }
        internal ulong LocalId => manager.LocalClientId;
        internal string Nickname { get; private set; }
        private const string LobbyScene = "TrainPlayground";
        private static PlaygroundHost persistentHost;
        private NetworkManager manager;
        private UnityTransport transport;
        private bool preparingOnline;
        private string pendingHostCode;
        private float connectionDeadline;
        private bool returningToLobby;
        public enum SessionPhase : byte { Offline, Connecting, Lobby, Loading, Playing }
        public SessionPhase Phase { get; private set; }
        public string JoinCode { get; private set; }
        private string message;
        public string Message { get => GameLanguage.Text(message); private set => message = value; }
        public int PlayerCount { get; private set; }
        public bool IsHost => manager && manager.IsHost;
        public bool HasServiceScenes => Array.Exists(ServiceRun.ServiceScenes, Application.CanStreamedLevelBeLoaded);
        public bool CanStart => Phase == SessionPhase.Offline && !preparingOnline &&
                                !returningToLobby && manager && !manager.IsListening && !manager.ShutdownInProgress;

        public void Configure(GameObject prefab) => remotePlayerPrefab = prefab;

        private void Awake()
        {
            if (persistentHost && persistentHost != this)
            {
                Destroy(gameObject);
                return;
            }
            persistentHost = this;
            Nickname = CleanName(PlayerPrefs.GetString(NameKey, ""));
            // A host in another window must keep simulating the shared world, and a client must keep its connection.
            Application.runInBackground = true;
            manager = GetComponent<NetworkManager>();
            var freightPrefab = Resources.Load<GameObject>("ServiceFreightWagon");
            if (freightPrefab)
            {
                RegisterNetworkPrefab(freightPrefab);
                // Depot (#239): extra wagons gebruiken dezelfde prefab met een ander model.
                manager.PrefabHandler.AddHandler(freightPrefab, new Depot.DepotWagonHandler(freightPrefab));
            }
            var bonusPassenger = Resources.Load<GameObject>(ServiceTickets.BonusPassengerResource);
            if (bonusPassenger) RegisterNetworkPrefab(bonusPassenger);
            foreach (string gearName in ServiceGear.ResourceNames)
            {
                var gear = Resources.Load<GameObject>(gearName);
                if (gear) RegisterNetworkPrefab(gear);
            }
            foreach (string chaos in new[] { Chaos.ChaosFire.Resource, Chaos.ChaosMess.Resource, ServiceGear.MopBucketResource,
                         Chaos.ChaosCoffee.Resource, Chaos.ChaosCoffeeCup.Resource, ServiceGear.CoffeeCartResource, Chaos.ChaosGoat.Resource,
                         Chaos.PassengerToy.Resource, Stations.HighlandWorld.HoistCrateResource })
            {
                var prefab = Resources.Load<GameObject>(chaos);                      // Onboard Chaos: vuur, troep, emmer
                if (prefab) RegisterNetworkPrefab(prefab);
            }
            foreach (var luggage in ServiceGear.BigLuggage)
            {
                var prefab = Resources.Load<GameObject>(ServiceGear.LuggagePrefix + luggage.Name);
                if (prefab) RegisterNetworkPrefab(prefab);
            }
            transport = GetComponent<UnityTransport>();
            // A campaign scene load can deliver a burst of object spawns and transform updates.
            transport.MaxPacketQueueSize = Mathf.Max(transport.MaxPacketQueueSize, 1024);
            // Version 4 distinguishes portable grips from fixed anchors on the owning client.
            manager.NetworkConfig.ProtocolVersion = 4;
            manager.NetworkConfig.TickRate = (uint)Mathf.RoundToInt(1f / Time.fixedDeltaTime);
            manager.OnClientConnectedCallback += OnConnected;
            manager.OnClientDisconnectCallback += OnDisconnected;
            manager.OnTransportFailure += OnTransportFailure;
            SceneManager.sceneLoaded += AlignSceneMotion;
            manager.NetworkConfig.ConnectionApproval = true;
            manager.ConnectionApprovalCallback += ApproveConnection;
        }

        private void RegisterNetworkPrefab(GameObject prefab)
        {
            var prefabs = manager.NetworkConfig.Prefabs;
            if (prefabs.Contains(prefab)) return;
            foreach (var list in prefabs.NetworkPrefabsLists)
                if (list && list.Contains(prefab)) return;
            manager.AddNetworkPrefab(prefab);
        }

        private void Start()
        {
            if (Application.isBatchMode || Array.IndexOf(Environment.GetCommandLineArgs(), "-playground-host") >= 0)
                StartLocalTrial();
        }

        internal bool Exploring { get; private set; }

        public void StartLocal(string scene)
        {
            if (!CanStart) return;
            if (!HasServiceScenes)
            {
                StartLocalTrial();
                return;
            }
            string source = scene == HighlandRoute.Destination ? ServiceRun.FirstLevelScene : scene;
            if (!ServiceRun.IsServiceScene(source) || !Application.CanStreamedLevelBeLoaded(source))
            {
                Message = "Deze rit is niet beschikbaar in deze build.";
                return;
            }
            transport.SetConnectionData(true, "127.0.0.1", SoloPort, "127.0.0.1");
            if (!StartHost(SessionPhase.Lobby, "De solo-dienst kon niet starten.")) return;
            LoadServiceScene(scene);
            if (Phase != SessionPhase.Loading)
            {
                string failure = Message;
                Leave();
                Message = failure;
            }
        }

        private void StartLocalTrial()
        {
            if (!CanStart) return;
            transport.SetConnectionData(true, "127.0.0.1", SoloPort, "127.0.0.1");
            StartHost(SessionPhase.Playing, "Solo spelen kon niet worden gestart.");
        }

        public void HostLobby() => _ = ConnectOnline(null);

        public void JoinLobby(string code)
        {
            if (!CanStart) return;
            code = code?.Trim();
            if (string.IsNullOrEmpty(code) || code.Length < 6 || code.Length > 12)
            {
                Message = "Voer de online lobbycode van de host in.";
                return;
            }
            _ = ConnectOnline(code);
        }

        private async Task ConnectOnline(string code)
        {
            if (!CanStart) return;
            if (string.IsNullOrEmpty(Application.cloudProjectId))
            {
                Message = "Online spelen is nog niet ingesteld voor deze build.";
                Debug.LogWarning("Koppel het Unity Cloud-project via Project Settings > Services en bouw de client opnieuw.", this);
                return;
            }

            preparingOnline = true;
            Phase = SessionPhase.Connecting;
            connectionDeadline = Time.unscaledTime + 30f;
            Message = "Aanmelden bij Unity…";
            string failure = "Online aanmelden mislukt. Controleer je internetverbinding.";
            try
            {
                await UnityServices.InitializeAsync();
                if (!this || Phase != SessionPhase.Connecting) return;
                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                if (!this || Phase != SessionPhase.Connecting) return;

                if (code == null)
                {
                    Message = "Online lobby maken…";
                    failure = "De online lobby kon niet worden gemaakt.";
                    var allocation = await RelayService.Instance.CreateAllocationAsync(Capacity - 1);
                    if (!this || Phase != SessionPhase.Connecting) return;
                    string joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                    if (!this || Phase != SessionPhase.Connecting) return;
                    transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, RelayProtocol));
                    if (StartHost(SessionPhase.Connecting, failure))
                    {
                        pendingHostCode = joinCode;
                        Message = "Lobby verbinden met Relay…";
                        connectionDeadline = Time.unscaledTime + 15f;
                    }
                }
                else
                {
                    Message = "Online lobby zoeken…";
                    failure = "De online lobby is niet bereikbaar. Controleer de code en vraag de host of de lobby nog open is.";
                    var allocation = await RelayService.Instance.JoinAllocationAsync(code);
                    if (!this || Phase != SessionPhase.Connecting) return;
                    transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, RelayProtocol));
                    StartGuest();
                }
            }
            catch (Exception ex)
            {
                if (!this || Phase == SessionPhase.Offline) return;
                string error = ex is RequestFailedException request ? $"{ex.GetType().Name}, {request.ErrorCode}" : ex.GetType().Name;
                Debug.LogWarning(GameLanguage.Format($"Online sessie mislukt ({error})."), this);
                Leave();
                Message = failure;
            }
            finally
            {
                preparingOnline = false;
            }
        }

        private bool StartHost(SessionPhase phase, string failure)
        {
            if (!remotePlayerPrefab)
            {
                ResetSession("De spelersprefab ontbreekt in deze scène.");
                return false;
            }
            Phase = phase;
            Message = null;
            if (manager.StartHost())
            {
                manager.CustomMessagingManager.RegisterNamedMessageHandler(NameMessage, ReceiveName);
                crewNames[NetworkManager.ServerClientId] = Nickname;
                BroadcastLobbyState();
                return true;
            }
            ResetSession(failure);
            return false;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>QA (ontwikkelbuild): rechtstreeks verbinden met een host op dit adres, zonder Relay. Zie ChaosRemoteCheck.</summary>
        internal void JoinDirect(string address, ushort port)
        {
            if (!CanStart) return;
            transport.SetConnectionData(address, port);
            Phase = SessionPhase.Connecting;
            StartGuest();
        }
#endif

        private void StartGuest()
        {
            Message = "Verbinden met de host…";
            connectionDeadline = Time.unscaledTime + 15f;
            if (!manager.StartClient())
            {
                ResetSession("De verbinding kon niet worden gestart.");
                return;
            }
            manager.CustomMessagingManager.RegisterNamedMessageHandler(LobbyStateMessage, ReceiveLobbyState);
        }

        public void BeginGame(string scene)
        {
            if (!IsHost || Phase != SessionPhase.Lobby) return;
            if (HasServiceScenes)
            {
                LoadServiceScene(scene);
                return;
            }
            Phase = SessionPhase.Playing;
            BroadcastLobbyState();
        }

        internal void LoadServiceScene(string scene)
        {
            if (!IsHost || Phase is not (SessionPhase.Lobby or SessionPhase.Playing)) return;
            // Use the existing networked locomotive and coach from the first service.
            Exploring = scene == HighlandRoute.Destination;
            if (Exploring) scene = ServiceRun.FirstLevelScene;
            else Depot.DepotLoadout.EndFreeRide();
            if (!ServiceRun.IsServiceScene(scene)) return;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Message = "De dienstscène ontbreekt in deze build.";
                return;
            }

            // Depot (#239): clients moeten de gekozen loc kennen vóór hun scène laadt.
            Depot.DepotSync.Close();
            Depot.DepotSync.SendNow();
            var scenes = manager.SceneManager;
            scenes.OnLoadEventCompleted -= OnServiceLoaded;
            scenes.OnLoadEventCompleted += OnServiceLoaded;
            var previous = Phase;
            Phase = SessionPhase.Loading;
            if (scenes.LoadScene(scene, LoadSceneMode.Single) != SceneEventProgressStatus.Started)
            {
                scenes.OnLoadEventCompleted -= OnServiceLoaded;
                Phase = previous;
                Message = "De volgende scène kon niet laden.";
            }
            BroadcastLobbyState();
        }

        private void OnServiceLoaded(string scene, LoadSceneMode mode, List<ulong> loaded, List<ulong> timedOut)
        {
            if (!IsHost || Phase != SessionPhase.Loading) return;
            manager.SceneManager.OnLoadEventCompleted -= OnServiceLoaded;
            var run = ServiceRun.Active;
            if (!run || run.gameObject.scene.name != scene || !run.IsConfigured || !loaded.Contains(NetworkManager.ServerClientId))
            {
                Leave();
                Message = "De dienstscène heeft onvolledige stations- of routegegevens.";
                return;
            }
            foreach (ulong id in timedOut)
                if (id != NetworkManager.ServerClientId && manager.ConnectedClients.ContainsKey(id))
                    manager.DisconnectClient(id, "Je scène kon niet op tijd laden.");

            Transform spawn = Exploring ? run.Highlands.Spawn : run.Departure.CrewSpawn;
            int seat = 0;
            foreach (ulong id in loaded)
            {
                if (!manager.ConnectedClients.ContainsKey(id)) continue;
                float column = seat % 3 - 1f;
                float row = seat / 3;
                Vector3 position = spawn.position + spawn.right * column * .75f - spawn.forward * row * .8f;
                SpawnPlayer(id, position, spawn.rotation);
                seat++;
            }
            if (!run.BeginOnServer())
            {
                Leave();
                Message = "De dienst kon niet worden gestart.";
                return;
            }
            Phase = SessionPhase.Playing;
            BroadcastLobbyState();
        }

        public void Leave()
        {
            ResetSession(null);
            returningToLobby = SceneManager.GetActiveScene().name != LobbyScene;
            if (manager && manager.IsListening) manager.Shutdown();
        }

        private void ResetSession(string message)
        {
            Exploring = false;
            Phase = SessionPhase.Offline;
            JoinCode = null;
            pendingHostCode = null;
            PlayerCount = 0;
            crewNames.Clear();
            crewIds.Clear();
            RosterRevision++;
            Message = message;
        }

        private void Update()
        {
            if (!manager) return;
            // LegacyLerp renders one tick behind server time plus this offset. Negative
            // offsets push that render time ahead of incoming samples on slow links.
            if (manager.IsListening && !manager.IsServer)
                Unity.Netcode.Components.NetworkTransform.InterpolationBufferTickOffset = 1;
            if (returningToLobby && !manager.IsListening && !manager.ShutdownInProgress)
            {
                returningToLobby = false;
                SceneManager.LoadScene(LobbyScene);
                return;
            }
            if (pendingHostCode != null && IsHost &&
                transport.GetNetworkDriver().GetRelayConnectionStatus() == RelayConnectionStatus.Established)
            {
                JoinCode = pendingHostCode;
                pendingHostCode = null;
                Phase = SessionPhase.Lobby;
                Message = null;
            }
            if (Phase == SessionPhase.Connecting && Time.unscaledTime >= connectionDeadline)
            {
                Leave();
                Message = "De verbinding duurde te lang. Controleer je internetverbinding en probeer opnieuw.";
            }
            if (IsHost && manager.ConnectedClientsIds.Count != PlayerCount) BroadcastLobbyState();
        }

        private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            bool online = transport.Protocol == UnityTransport.ProtocolType.RelayUnityTransport;
            response.Approved = request.ClientNetworkId == NetworkManager.ServerClientId ||
                                (online && (Phase is SessionPhase.Connecting or SessionPhase.Lobby) &&
                                 manager.ConnectedClientsIds.Count < Capacity);
            response.CreatePlayerObject = false;
            if (!response.Approved) response.Reason = !online ? "Deze sessie is alleen voor solo spelen."
                : Phase is SessionPhase.Loading or SessionPhase.Playing ? "Deze dienst is al gestart." : "De lobby is vol.";
        }

        internal static bool NameCharacter(char c) =>
            char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '\'';

        internal static string CleanName(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var result = new System.Text.StringBuilder(NameLength);
            foreach (char c in input)
            {
                if (!NameCharacter(c) || c == ' ' && (result.Length == 0 || result[result.Length - 1] == ' ')) continue;
                result.Append(c);
                if (result.Length == NameLength) break;
            }
            return result.ToString().TrimEnd();
        }

        internal static string DisplayName(ulong id)
        {
            var host = persistentHost;
            if (host && host.crewNames.TryGetValue(id, out string name) && !string.IsNullOrEmpty(name))
            {
                foreach (var other in host.crewIds)
                    if (other != id && host.crewNames.TryGetValue(other, out string alias) &&
                        string.Equals(alias, name, StringComparison.OrdinalIgnoreCase)) return $"{name} #{id + 1}";
                return name;
            }
            return GameLanguage.Format($"Speler {id + 1}");
        }

        internal void SetNickname(string input)
        {
            string name = CleanName(input);
            if (Nickname == name) return;
            Nickname = name;
            PlayerPrefs.SetString(NameKey, name);
            PlayerPrefs.Save();
            if (Phase != SessionPhase.Lobby) return;
            if (!IsHost) { SendName(); return; }
            crewNames[NetworkManager.ServerClientId] = name;
            BroadcastLobbyState();
        }

        private void SendName()
        {
            using var writer = new FastBufferWriter(1 + 2 * NameLength, Allocator.Temp);
            WriteName(writer, Nickname);
            manager.CustomMessagingManager.SendNamedMessage(NameMessage, NetworkManager.ServerClientId, writer);
        }

        private static void WriteName(FastBufferWriter writer, string name)
        {
            writer.WriteValueSafe((byte)name.Length);
            foreach (char c in name) writer.WriteValueSafe((ushort)c);
        }

        private static bool ReadName(FastBufferReader reader, out string name)
        {
            name = "";
            if (!reader.TryBeginRead(1)) return false;
            reader.ReadValue(out byte length);
            if (length > NameLength || !reader.TryBeginRead(2 * length)) return false;
            var chars = new char[length];
            for (int i = 0; i < length; i++) { reader.ReadValue(out ushort c); chars[i] = (char)c; }
            name = CleanName(new string(chars));
            return true;
        }

        private void ReceiveName(ulong sender, FastBufferReader reader)
        {
            if (!IsHost || sender == NetworkManager.ServerClientId || !manager.ConnectedClients.ContainsKey(sender) ||
                Phase is not (SessionPhase.Lobby or SessionPhase.Connecting) || !ReadName(reader, out string name)) return;
            if (crewNames.TryGetValue(sender, out var current) && current == name) return;
            crewNames[sender] = name;
            BroadcastLobbyState();
        }

        private void BroadcastLobbyState()
        {
            PlayerCount = manager.ConnectedClientsIds.Count;
            crewIds.Clear();
            crewIds.AddRange(manager.ConnectedClientsIds);
            crewIds.Sort();
            RosterRevision++;
            using var writer = new FastBufferWriter(5 + Capacity * (9 + NameLength * 2), Allocator.Temp);
            writer.WriteValueSafe((byte)Phase);
            writer.WriteValueSafe(PlayerCount);
            foreach (ulong id in crewIds)
            {
                writer.WriteValueSafe(id);
                WriteName(writer, crewNames.TryGetValue(id, out var name) ? name : "");
            }
            foreach (ulong clientId in manager.ConnectedClientsIds)
                if (clientId != NetworkManager.ServerClientId)
                    manager.CustomMessagingManager.SendNamedMessage(LobbyStateMessage, clientId, writer);
        }

        private void ReceiveLobbyState(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || Phase == SessionPhase.Offline ||
                !reader.TryBeginRead(sizeof(byte) + sizeof(int))) return;
            reader.ReadValue(out byte serverPhase);
            reader.ReadValue(out int count);
            if (count < 1 || count > Capacity) return;
            var names = new Dictionary<ulong, string>();
            for (int i = 0; i < count; i++)
            {
                if (!reader.TryBeginRead(sizeof(ulong))) return;
                reader.ReadValue(out ulong id);
                if (!ReadName(reader, out string name) || !names.TryAdd(id, name)) return;
            }
            crewIds.Clear();
            crewNames.Clear();
            foreach (var pair in names) { crewIds.Add(pair.Key); crewNames.Add(pair.Key, pair.Value); }
            crewIds.Sort();
            PlayerCount = count;
            RosterRevision++;
            Phase = (SessionPhase)serverPhase switch
            {
                SessionPhase.Loading => SessionPhase.Loading,
                SessionPhase.Playing => SessionPhase.Playing,
                _ => SessionPhase.Lobby
            };
            Message = null;
        }

        private void OnConnected(ulong clientId)
        {
            if (!manager.IsServer)
            {
                if (clientId == manager.LocalClientId && !string.IsNullOrEmpty(Nickname)) SendName();
                return;
            }
            if (clientId == NetworkManager.ServerClientId) return;
            if (!HasServiceScenes)
            {
                Vector3 position = new Vector3(11f + 1.2f * (manager.ConnectedClientsIds.Count - 2), 0.3f, 3f);
                SpawnPlayer(clientId, position, Quaternion.identity);
            }
            BroadcastLobbyState();
        }

        private void SpawnPlayer(ulong clientId, Vector3 position, Quaternion rotation)
        {
            if (manager.ConnectedClients[clientId].PlayerObject is { IsSpawned: true } old) old.Despawn();
            var instance = Instantiate(remotePlayerPrefab, position, rotation);
            instance.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, true);
        }

        private void OnDisconnected(ulong clientId)
        {
            if (IsHost) { crewNames.Remove(clientId); return; }
            if (Phase == SessionPhase.Offline) return;
            ResetSession(string.IsNullOrEmpty(manager.DisconnectReason) ? "Verbinding met de host verbroken." : manager.DisconnectReason);
            returningToLobby = SceneManager.GetActiveScene().name != LobbyScene;
        }

        private void OnTransportFailure()
        {
            if (Phase == SessionPhase.Offline) return;
            Leave();
            Message = "De netwerkverbinding is weggevallen.";
        }

        private void AlignSceneMotion(Scene scene, LoadSceneMode mode)
        {
            if (!manager || !manager.IsClient || manager.IsServer) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var sync in root.GetComponentsInChildren<Unity.Netcode.Components.NetworkTransform>(true))
                    if (sync.Interpolate && sync.TryGetComponent<Rigidbody>(out _))
                        TrainDrive.AlignInterpolation(sync);
        }

        private void OnDestroy()
        {
            if (persistentHost == this) persistentHost = null;
            SceneManager.sceneLoaded -= AlignSceneMotion;
            if (!manager) return;
            manager.OnClientConnectedCallback -= OnConnected;
            manager.OnClientDisconnectCallback -= OnDisconnected;
            manager.OnTransportFailure -= OnTransportFailure;
            manager.ConnectionApprovalCallback -= ApproveConnection;
        }
    }
}
