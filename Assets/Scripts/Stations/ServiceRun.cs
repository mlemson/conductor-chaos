using System.Collections;
using System.Collections.Generic;
using ConductorChaos.Playground;
using ConductorChaos.Track;
using ConductorChaos.Yard;
using Unity.Netcode;
using UnityEngine;

namespace ConductorChaos.Stations
{
    [DisallowMultipleComponent, RequireComponent(typeof(NetworkObject))]
    public sealed class ServiceRun : NetworkBehaviour
    {
        public const string IntroScene = "ServiceIntroduction";
        public const string FirstLevelScene = "ServiceLevel01";
        public const string SecondLevelScene = "ServiceLevel02";
        public const string ThirdLevelScene = "ServiceLevel03";
        public const string FourthLevelScene = "ServiceLevel04";        // winterlevel 'Over de pas' (#242)
        public const string FifthLevelScene = "ServiceLevel05";         // boslevel 'Door het woud' (#246)
        public const string SixthLevelScene = "ServiceLevel06";         // woestijnlevel 'Door de rode kloof'
        public const string SeventhLevelScene = "ServiceLevel07";       // woestijnlevel 'De goudmijnkloof'

        /// <summary>Woestijnlevels: bizonkuddes, gelaagde rode rots, cactussen en (level 7) zandstormen.</summary>
        public static bool IsDesertScene(string scene) => scene is SixthLevelScene or SeventhLevelScene;

        /// <summary>Alle dienstscènes in speelvolgorde (introductie, level 1, 2, 3).</summary>
        public static readonly string[] ServiceScenes = { IntroScene, FirstLevelScene, SecondLevelScene, ThirdLevelScene, FourthLevelScene, FifthLevelScene,
            SixthLevelScene, SeventhLevelScene };
        // Bronze limits in seconds, solo / crew. Gold and silver are optional pace targets.
        private static readonly int[][] CampaignTimeLimits =
        {
            null,
            new[] { 450, 450 },
            new[] { 780, 735 },
            new[] { 900, 845 },
            new[] { 810, 750 },
            new[] { 585, 545 },
            new[] { 535, 495 },
            new[] { 635, 590 }
        };

        public static bool IsServiceScene(string scene) => System.Array.IndexOf(ServiceScenes, scene) >= 0;

        /// <summary>Chaos die per level geleidelijk bij komt (level 1 = alleen de basis: kaartjes, oma, koffers).</summary>
        internal enum ChaosStep { Mess, BigLuggage, PaperPlanes, Coffee, Fire, Raincoat, Goat }

        /// <summary>Voor gespawnde beheerders (koffie, troep): kijkt naar de scène van de lopende dienst.</summary>
        internal static bool ActiveUnlocks(ChaosStep what) => !Active || Unlocks(Active.gameObject.scene.name, what);

        /// <summary>Vanaf welk level (1-7) deze chaos meedoet. Scènes buiten de campagne krijgen alles.</summary>
        internal static bool Unlocks(string scene, ChaosStep what)
        {
            int level = System.Array.IndexOf(ServiceScenes, scene);           // 0 = introductie
            if (level < 0) return true;
            return level >= what switch
            {
                ChaosStep.Mess or ChaosStep.BigLuggage or ChaosStep.PaperPlanes => 2,      // dweil en emmer, grote bagage
                ChaosStep.Coffee => 3,                                              // koffiekar, kan, bestellingen
                ChaosStep.Fire or ChaosStep.Raincoat => 4,                              // blusser en lasbrander, de drieling
                _ => 5                                                          // de geit en het vangnet
            };
        }
        private static readonly string[] CampaignStops = { "Whistleton", "Bumblewick", "Puddleford", "Craggleton", "Eaglecrest", "Frostbury", "Fernwood", "Redrock",
            "Goldspur" };

        internal static string PlannedStationName(string scene, ServiceStation.StationRole role)
        {
            int index = System.Array.IndexOf(ServiceScenes, scene);
            if (index < 0 || (index == 0 && role == ServiceStation.StationRole.Aankomst)) return null;
            return CampaignStops[index + (role == ServiceStation.StationRole.Aankomst ? 1 : 0)];
        }

        /// <summary>De scène na een gewonnen dienst, of null als dit het laatste level is.</summary>
        public static string NextScene(string scene)
        {
            int index = System.Array.IndexOf(ServiceScenes, scene);
            return index >= 0 && index + 1 < ServiceScenes.Length ? ServiceScenes[index + 1] : null;
        }

        public enum RunPhase { Loading, Briefing, Training, Departure, Travelling, Arrival, Won, Failed }
        internal const int TrainingDistance = 10;
        public enum Lesson { Walk, Carry, Ticket, OpenDoor, CloseDoor, Bell, Power, Drive, Finished }

        [SerializeField] private bool introduction;
        [SerializeField, Min(0)] private int extraTravelSeconds;
        [SerializeField] private ServiceStation departure;
        [SerializeField] private ServiceStation arrival;
        [SerializeField] private TrainDrive train;
        [SerializeField] private Rigidbody practiceLuggage;
        [SerializeField] private BoxCollider practiceDrop;
        [SerializeField] private ServiceObjective practiceTicket;
        [SerializeField] private ServiceObjective[] objectives;
        [Tooltip("Level 2+: alle ingestelde opdrachten tegelijk in plaats van één willekeurige.")]
        [SerializeField] private bool combineObjectives;
        [Tooltip("Kies per rit twee of drie opdrachten op het vertrekperron.")]
        [SerializeField] private bool rotateDepartureObjectives;
        [Tooltip("Tekst in de briefing, bv. LEVEL 2.")]
        [SerializeField] private string levelLabel = "LEVEL 1";
        [Tooltip("Tijdslimiet per crewgrootte voor scènes buiten de campagne. Leeg gebruikt de standaard van level 1.")]
        [SerializeField] private int[] timeLimits;

        private readonly NetworkVariable<RunPhase> phase = new();
        private const uint ExploringFlag = 1u << 31;
        private readonly NetworkVariable<uint> exploration = new();
        internal HighlandWorld Highlands { get; private set; }
        internal bool Exploring => (exploration.Value & ExploringFlag) != 0;
        internal HighlandWorld EnsureHighlands(bool server) => Highlands ??= new HighlandWorld(gameObject.scene, server);

        private void PresentHighlands(uint before, uint current)
        {
            if (!Exploring) return;
            EnsureHighlands(IsServer).Present(current);
            if ((before & ExploringFlag) != 0)
            {
                uint changed = before ^ current;
                if ((changed & HighlandWorld.SwitchMask) != 0) ChaosSounds.Play(CartoonFoley.Cue.Points, .42f);
                else if ((changed & (7u << 12)) != 0) ChaosSounds.Play(CartoonFoley.Cue.Arrive, .4f);
                else if ((current & changed) != 0) ChaosSounds.Play(CartoonFoley.Cue.Select, .34f);
            }
        }
        private readonly NetworkVariable<Lesson> lesson = new();
        private readonly NetworkVariable<int> selected = new(-1);
        private readonly NetworkVariable<int> objectiveSelection = new(-1);
        private readonly NetworkVariable<int> progress = new();
        private readonly NetworkVariable<int> cargoLoaded = new();
        private readonly NetworkVariable<int> cargoTravelled = new();
        private readonly NetworkVariable<byte> suitcaseStatus = new();
        private readonly NetworkVariable<Vector3> suitcasePosition = new();
        private readonly NetworkVariable<int> ticketAboard = new();
        private readonly NetworkVariable<int> bonusPassengers = new();
        internal int PenaltySeconds => ticketPenalty.Value;
        internal const int WrongTicketPenaltySeconds = 10;
        // Level 2 leert het dienstbord: verboden vracht kost daar tijd; vanaf level 3 eindigt de rit.
        internal const int ForbiddenFreightPenaltySeconds = 30;
        internal bool ForbiddenFreightEndsRun => gameObject.scene.name != SecondLevelScene;
        private bool[] forbiddenPenalised = System.Array.Empty<bool>();
        private readonly NetworkVariable<double> deadline = new();
        private readonly NetworkVariable<int> ticketPenalty = new();
        // The server freezes the crew's selected soundtrack duration when the timer starts.
        private readonly NetworkVariable<int> musicDuration = new();
        private readonly NetworkVariable<double> musicStart = new();
        private readonly NetworkVariable<int> resultTime = new();
        private readonly NetworkVariable<bool> bellRung = new();
        private readonly NetworkVariable<bool> doorsClosed = new();
        private readonly NetworkVariable<bool> powerOn = new();
        private readonly NetworkVariable<bool> offTrack = new();
        // Depot (#239): zonder regionale wagon zijn er geen zittende reizigers, dus geen kaartjesopdracht.
        private readonly NetworkVariable<bool> withoutPassengerCoach = new();
        // Voortgang per opdracht (index = objectives[]), voor de checklist op alle clients.
        private readonly NetworkList<int> objectiveProgress = new();
        // Per opdracht: hoeveel er nu aan boord is (vracht) of 1 = aan boord (oma); -1 = niet van toepassing.
        private readonly NetworkList<int> objectiveAboard = new();
        private readonly List<ServiceObjective> activeObjectives = new();
        private int activeFor = int.MinValue;      // voor welke 'selected' de lijst hierboven is opgebouwd
        private Vector3 initialTrainPosition;
        private float stopSeconds;
        private int breakdownsRemaining;
        private bool gearSpawned;
        // Onboard Chaos (OC-12): het grote stuk bagage van deze dienst; aangekomen = telt als BigLuggagePost post.
        private ServiceCargo bigLuggage;
        private const int BigLuggagePost = 2;
        private ServiceWaterDelivery waterDelivery;
        private readonly NetworkVariable<int> waterPercent = new();
        internal int WaterPercent => waterPercent.Value;
        private float breakdownDelay;
        private Vector2 breakdownInterval;
        private double resultReadyAt, derailResultAt;
        private const double DerailResultDelay = 3.5;
        private BoxCollider bellButton;
        private AudioClip bellSound;
        private readonly Collider[] bellContacts = new Collider[12];
        private const float BellReach = .55f;

        public static ServiceRun Active { get; private set; }
        public bool Introduction => introduction;
        public ServiceStation Departure => departure;
        public ServiceStation Arrival => arrival;
        public RunPhase Phase => phase.Value;
        internal int BonusPassengers => bonusPassengers.Value;
        private readonly NetworkVariable<byte> helpedPassengers = new();
        private readonly NetworkVariable<byte> tripletSeating = new();
        private readonly NetworkVariable<double> tripletsAt = new();

        internal int PassengerHelpBonus => ((helpedPassengers.Value & 1) != 0 ? 45 : 0) +
            ((helpedPassengers.Value & 2) != 0 ? 10 : 0);

        internal void RecordPassengerHelp(bool triplets)
        {
            if (IsServer && Phase is (RunPhase.Travelling or RunPhase.Arrival))
                helpedPassengers.Value |= (byte)(triplets ? 1 : 2);
        }

        internal void RevealTriplets()
        {
            if (IsServer) tripletsAt.Value = NetworkManager.ServerTime.Time;
        }

        internal void RecordTripletSeating(int sitting, bool coatHung)
        {
            if (IsServer) tripletSeating.Value = (byte)(sitting + (coatHung ? 4 : 0));
        }

        internal string TripletsNotice
        {
            get
            {
                if (tripletsAt.Value <= 0d || NetworkManager.ServerTime.Time - tripletsAt.Value >= 9d) return null;
                int sitting = tripletSeating.Value & 3;
                return GameLanguage.Format($"Drie kinderen in één jas! Help ze zitten ({sitting}/3) en hang de jas op.");
            }
        }
        private ServiceStop[] stops = System.Array.Empty<ServiceStop>();
        private ServiceTickets stopTickets;
        private ServiceNoticeboard noticeboard;
        private readonly NetworkVariable<int> bonusPost = new();
        internal int BonusPost => bonusPost.Value;
        private ServiceAnimalTransport animalTransport;
        private readonly NetworkVariable<int> deliveredAnimals = new();
        private readonly NetworkVariable<int> offeredAnimals = new();
        private readonly NetworkVariable<ServiceAnimalTransport.Species> offeredSpecies = new();
        internal int DeliveredAnimals => deliveredAnimals.Value;
        // Onboard Chaos (#278): bij het einde van de dienst geteld op de server, iedereen rekent er zijn kaartjes mee uit.
        private readonly NetworkVariable<byte> chaosCoffee = new(), chaosGoats = new(), chaosFires = new();
        internal int ChaosCoffee => chaosCoffee.Value;
        internal int ChaosGoats => chaosGoats.Value;
        internal int ChaosFires => chaosFires.Value;
        internal int OfferedAnimals => offeredAnimals.Value;
        internal ServiceAnimalTransport.Species OfferedSpecies => offeredSpecies.Value;
        internal bool HasStops => stops.Length != 0;
        private readonly NetworkVariable<int> manifestCard = new();
        private readonly NetworkVariable<bool> forbiddenFreight = new();
        internal ServiceManifest Manifest => new(manifestCard.Value);
        internal bool LostForForbiddenFreight => forbiddenFreight.Value;
        internal string PickupStation => HasStops && Manifest.IsReady ? stops[Manifest.PickupStop].name : "";
        private bool ManifestFreightReady => !HasStops || stops[Manifest.PickupStop].DeliveredRequired;

        internal ServiceStop NearbyStop()
        {
            if (Phase != RunPhase.Travelling) return null;
            ServiceStop result = null;
            float nearest = 42f * 42f;
            foreach (var stop in stops)
            {
                float distance = (stop.transform.position - train.ServiceRailPosition).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                result = stop;
            }
            return result;
        }
        public Lesson CurrentLesson => lesson.Value;
        public bool CombinesObjectives => combineObjectives && !introduction;
        // Level 3 kiest net als level 2 een deel van de vertrekopdrachten (zachtere opbouw); vanaf level 4 alles.
        internal bool RotatesDepartureObjectives => CombinesObjectives && (rotateDepartureObjectives || gameObject.scene.name == ThirdLevelScene);
        public string LevelLabel => string.IsNullOrWhiteSpace(levelLabel) ? "LEVEL 1" : levelLabel;
        internal TrainDrive Train => train;

        /// <summary>Eén opdracht (level 1) of, bij gecombineerde opdrachten, de eerste die nog niet af is.</summary>
        public ServiceObjective Objective
        {
            get
            {
                if (!CombinesObjectives)
                    return selected.Value >= 0 && selected.Value < (objectives?.Length ?? 0) ? objectives[selected.Value] : null;
                ServiceObjective last = null;
                foreach (var objective in ActiveObjectives)
                {
                    last = objective;
                    if (ProgressOf(objective) < objective.Target) return objective;
                }
                return last;
            }
        }

        /// <summary>Alle opdrachten van deze dienst (op server en clients dezelfde volgorde).</summary>
        public IReadOnlyList<ServiceObjective> ActiveObjectives
        {
            get
            {
                // Eén keer opbouwen (de opdrachten veranderen niet tijdens een dienst), zodat iemand die de lijst
                // doorloopt en ondertussen Objective opvraagt nooit een lijst ziet die verandert.
                int key = (CombinesObjectives ? objectiveSelection.Value : selected.Value) ^ (withoutPassengerCoach.Value ? 0x40000000 : 0);
                if (activeFor == key) return activeObjectives;
                activeFor = key;
                activeObjectives.Clear();
                if (objectives == null) return activeObjectives;
                if (CombinesObjectives)
                {
                    for (int i = 0; i < objectives.Length; i++)
                        if (Usable(objectives[i]) &&
                            (!RotatesDepartureObjectives || (i < 32 && (key & (1 << i)) != 0)))
                            activeObjectives.Add(objectives[i]);
                }
                else if (selected.Value >= 0 && selected.Value < objectives.Length && objectives[selected.Value])
                    activeObjectives.Add(objectives[selected.Value]);
                return activeObjectives;
            }
        }

        /// <summary>Voortgang van één opdracht zoals de server die laatst doorgaf.</summary>
        public int ProgressOf(ServiceObjective objective)
        {
            int index = objectives == null ? -1 : System.Array.IndexOf(objectives, objective);
            if (!CombinesObjectives) return objective && objective == Objective ? progress.Value : 0;
            return index >= 0 && index < objectiveProgress.Count ? objectiveProgress[index] : 0;
        }

        /// <summary>Aantal aan boord voor deze opdracht (vracht), of -1 als dat niet bekend is.</summary>
        public int AboardOf(ServiceObjective objective)
        {
            if (!CombinesObjectives) return objective is ServiceCargo ? cargoLoaded.Value : objective is ServiceTickets ? ticketAboard.Value : -1;
            int index = objectives == null ? -1 : System.Array.IndexOf(objectives, objective);
            return index >= 0 && index < objectiveAboard.Count ? objectiveAboard[index] : -1;
        }

        public int TotalTarget
        {
            get
            {
                if (!CombinesObjectives) return Objective ? Objective.Target : 0;
                int total = 0;
                foreach (var objective in ActiveObjectives) total += objective.Target;
                return total;
            }
        }

        public int Progress => progress.Value;
        public int CargoLoaded => cargoLoaded.Value;
        public int CargoTravelled => cargoTravelled.Value;
        internal byte SuitcaseStatus => suitcaseStatus.Value;
        internal Vector3 SuitcasePosition => suitcasePosition.Value;
        internal string SteamWarning => train ? train.SteamWarning : null;
        public bool BellRung => bellRung.Value;
        public bool DoorsClosed => doorsClosed.Value;
        public bool PowerOn => powerOn.Value;
        public bool NeedsCoal => train.HasCoalFurnace && train.FuelFraction <= 0f;
        public bool NeedsDiesel => train.HasDieselTank && train.FuelFraction <= 0f;
        public bool LowDiesel => train.HasDieselTank && train.FuelFraction < .2f;
        /// <summary>Rijdt het regionale rijtuig (met deuren en zittende reizigers) mee in deze dienst?</summary>
        public bool HasPassengerCoach => train && train.ServiceCoachVisible;
        public bool EscortDoorOpen
        {
            get
            {
                foreach (var objective in ActiveObjectives)
                    if (objective is ServiceEscort escort) return train.IsServiceDoorOpen(escort.Doorway);
                return false;
            }
        }
        internal bool CanBoardAt(Transform doorway) => train.ServiceSpeed < .22f && train.IsServiceDoorOpen(doorway);
        public bool OffTrack => offTrack.Value;
        // The server's existing clock also drives the board shutter on every peer.
        internal float BoardFraction => Mathf.Clamp01((float)(MusicStartedAt + 5d - NetworkManager.ServerTime.Time) / 5f);
        internal int BoardSeconds => HasStops && TimerRunning && Phase is (RunPhase.Departure or RunPhase.Travelling)
            ? Mathf.Clamp(Mathf.CeilToInt((float)(MusicStartedAt + 5d - NetworkManager.ServerTime.Time)), 0, 5) : 0;

        public bool TimerRunning => deadline.Value > 0;
        public int MusicDuration => musicDuration.Value;
        public double MusicStartedAt => musicStart.Value;
        internal bool CanContinue => Phase == RunPhase.Briefing ||
            (Phase is RunPhase.Won or RunPhase.Failed) && NetworkManager.ServerTime.Time >= resultReadyAt;
        internal double TimeRemaining => deadline.Value - ticketPenalty.Value - NetworkManager.ServerTime.Time;
        public int ElapsedSeconds => Phase is RunPhase.Won or RunPhase.Failed ? resultTime.Value :
            !TimerRunning ? 0 : System.Math.Max(0, (int)System.Math.Floor(MusicDuration - TimeRemaining));
        public int TimeLeft => Mathf.Max(0, MusicDuration - ElapsedSeconds);
        internal bool Overtime => TimerRunning && ElapsedSeconds > MusicDuration;

        internal bool TryApplyWrongTicketPenalty()
        {
            if (!IsServer || Phase is not (RunPhase.Departure or RunPhase.Travelling or RunPhase.Arrival)) return false;
            ticketPenalty.Value += WrongTicketPenaltySeconds;
            return true;
        }

        internal bool WaitingForBoarding
        {
            get
            {
                if (introduction || Exploring) return false;
                foreach (var objective in ActiveObjectives)
                    if (objective is ServiceTickets tickets && AboardOf(tickets) < tickets.BoardingTarget) return true;
                return false;
            }
        }

        // Keep the train at the platform while mandatory passengers still need the door.
        internal bool AllowsMotion(TrainDrive candidate) => candidate != train ||
            (doorsClosed.Value && (introduction
                ? Phase == RunPhase.Training && CurrentLesson == Lesson.Drive
                : (Phase == RunPhase.Departure && !WaitingForBoarding) || Phase is RunPhase.Travelling or RunPhase.Arrival));
        internal bool IsHandLuggage(Rigidbody item)
        {
            if (introduction) return item == practiceLuggage;
            foreach (var task in ActiveObjectives)
                if (task is ServiceCargo { Target: 1 } cargo && cargo.FirstPiece == item) return true;
            return false;
        }

        internal bool IsTrainingTrain(TrainDrive candidate) => introduction && candidate == train;

        public bool IsConfigured => departure && departure.Role == ServiceStation.StationRole.Vertrek &&
            departure.CrewSpawn && departure.Platform && departure.TrainStop && departure.DepartureBell &&
            departure.DepartureBell.TryGetComponent<BoxCollider>(out _) && train &&
            (introduction ? practiceLuggage && practiceDrop && practiceTicket && practiceTicket.IsConfigured :
                arrival && arrival.Role == ServiceStation.StationRole.Aankomst &&
                arrival.TrainStop && objectives != null && System.Array.Exists(objectives, o => o && o.IsConfigured));

        private void Start()
        {
            ServiceStation.RepairCraggletonPlatformFloors(gameObject.scene);
            ServiceStation.ApplyRouteSigns(departure, arrival);
        }

        public override void OnNetworkSpawn()
        {
            Active = this;
            exploration.OnValueChanged += PresentHighlands;
            if (IsServer && NetworkManager.TryGetComponent<PlaygroundHost>(out var host) && host.Exploring)
                exploration.Value = ExploringFlag;
            if (Exploring) PresentHighlands(0, exploration.Value);
            if (CombinesObjectives)
            {
                var found = new List<ServiceStop>(2);
                foreach (var root in gameObject.scene.GetRootGameObjects())
                    found.AddRange(root.GetComponentsInChildren<ServiceStop>());
                stops = found.ToArray();
                forbiddenPenalised = new bool[stops.Length];
                stopTickets = System.Array.Find(objectives, objective => objective is ServiceTickets) as ServiceTickets;
                if (HasStops && !noticeboard) noticeboard = ServiceNoticeboard.Place(this);
            }
            if (gameObject.scene.name == FifthLevelScene && !waterDelivery)
            {
                foreach (var source in FindObjectsByType<LiquidSource>())
                {
                    if (source.gameObject.scene != gameObject.scene || source.name != "Yard_WaterTower") continue;
                    waterDelivery = gameObject.AddComponent<ServiceWaterDelivery>();
                    waterDelivery.Setup(train, source);
                    System.Array.Resize(ref objectives, objectives.Length + 1);
                    objectives[objectives.Length - 1] = waterDelivery;
                    break;
                }
            }
            if (IsServer)
            {
                var (limit, first, interval) = gameObject.scene.name switch
                {
                    FirstLevelScene => (1, new Vector2(24f, 35f), new Vector2(45f, 60f)),
                    SecondLevelScene => (3, new Vector2(20f, 30f), new Vector2(35f, 50f)),
                    // Per level meer storingen en kortere pauzes ertussen, zodat de moeilijkheid steeds oploopt.
                    ThirdLevelScene => (5, new Vector2(18f, 26f), new Vector2(30f, 45f)),
                    FourthLevelScene => (6, new Vector2(16f, 24f), new Vector2(28f, 40f)),
                    FifthLevelScene => (7, new Vector2(15f, 22f), new Vector2(24f, 36f)),
                    SixthLevelScene => (7, new Vector2(15f, 22f), new Vector2(24f, 36f)),
                    SeventhLevelScene => (8, new Vector2(14f, 20f), new Vector2(22f, 32f)),
                    _ => (0, Vector2.zero, Vector2.zero)
                };
                breakdownsRemaining = limit;
                breakdownDelay = Random.Range(first.x, first.y);
                breakdownInterval = interval;
            }
            if (departure && departure.DepartureBell) bellButton = departure.DepartureBell.GetComponent<BoxCollider>();
            if (bellButton) AddSolidBell(bellButton);
            bellSound = Resources.Load<AudioClip>("ServiceDepartureBell");
            bellRung.OnValueChanged += PresentBell;
        }

        public override void OnNetworkDespawn()
        {
            exploration.OnValueChanged -= PresentHighlands;
            Highlands?.Dispose();
            Highlands = null;
            if (Active == this) Active = null;

            bellRung.OnValueChanged -= PresentBell;
        }

        internal bool BeginOnServer()
        {
            if (!IsServer || !IsSpawned || !IsConfigured || Phase != RunPhase.Loading) return false;
            if (Exploring)
            {
                var selection = Depot.DepotLoadout.Active;
                IReadOnlyList<Depot.WagonKind> formation = selection.FreeRide
                    ? selection.Wagons : Depot.DepotLoadout.FreeRideWagons(selection.Train);
                if (!train.PrepareServiceConsist(formation, _ => true, out _)) return false;
                withoutPassengerCoach.Value = !train.ServiceCoachVisible;
                phase.Value = RunPhase.Travelling;
                return true;
            }
            bool depot = !introduction && Depot.DepotVehicles.AppliesToScene(gameObject.scene.name);
            var loadout = depot ? Depot.DepotLoadout.ForScene(gameObject.scene.name) : null;
            // Elektrische treinen hebben geen kolen of brandstof; ze gaan vaker stuk.
            if (loadout != null && loadout.Train is Depot.TrainKind.Modern or Depot.TrainKind.Futuristic) breakdownsRemaining++;
            var plan = depot ? new List<Depot.WagonKind>(loadout.Wagons) : null;
            bool needsTank = depot && waterDelivery;
            if (needsTank && !plan.Contains(Depot.WagonKind.Tank))
            {
                int capacity = Depot.DepotCatalog.Train(loadout.Train).MaxWagons;
                if (plan.Count >= capacity)
                    plan.RemoveAt(Depot.DepotCatalog.PassengerCoachIndex(plan) == plan.Count - 1 ? plan.Count - 2 : plan.Count - 1);
                plan.Add(Depot.WagonKind.Tank);
            }
            int coachIndex = depot ? Depot.DepotCatalog.PassengerCoachIndex(plan) : -1;
            withoutPassengerCoach.Value = depot && coachIndex < 0 &&
                // Valt er zonder kaartjes niets te doen, dan rijdt het regionale rijtuig met de reizigers toch mee.
                System.Array.Exists(objectives, o => o && o.IsConfigured && o is not ServiceTickets &&
                    (!RotatesDepartureObjectives || o is ServiceEscort || o is ServiceCargo { Target: > 1 }));
            if (depot && !withoutPassengerCoach.Value && coachIndex < 0 &&
                System.Array.Exists(objectives, o => o is ServiceTickets && o.IsConfigured))
                plan.Insert(0, Depot.WagonKind.Regional);
            if (CombinesObjectives)
            {
                selected.Value = -1;
                if (RotatesDepartureObjectives) objectiveSelection.Value = PickDepartureObjectives();
                objectiveProgress.Clear();
                objectiveAboard.Clear();
                for (int i = 0; i < objectives.Length; i++)
                {
                    objectiveProgress.Add(0);
                    objectiveAboard.Add(-1);
                }
            }
            else if (!introduction)
            {
                var eligible = System.Array.FindAll(objectives, Usable);
                var objective = eligible[Random.Range(0, eligible.Length)];
                // De allereerste dienst (profiel van de host) begint altijd met kaartjes knippen, de makkelijkste opdracht.
                if (gameObject.scene.name == FirstLevelScene && !Depot.DepotProgress.LevelEverWon(1))
                    objective = System.Array.Find(eligible, o => o is ServiceTickets) ?? objective;
                selected.Value = System.Array.IndexOf(objectives, objective);
            }
            if (HasStops && !Manifest.IsReady)
            {
                bool escortRequired = false;
                foreach (var task in ActiveObjectives) escortRequired |= task is ServiceEscort;
                manifestCard.Value = ServiceManifest.Roll(stops.Length, gameObject.scene.name == SecondLevelScene, escortRequired);
            }
            for (int i = 0; i < stops.Length; i++) stops[i].PrepareOnServer(i == Manifest.PickupStop);
            if (!introduction)
                foreach (var objective in objectives)
                    if (objective is ServiceTickets tickets) tickets.AssignWrongTicket(Manifest);
            if (!introduction)
            {
                BoxCollider freightBay;
                if (depot)
                {
                    // Depot (#239): precies het treinstel van de host. Geen verplichte wagons: vracht en oma mogen
                    // in of op elke wagon mee, als ze maar fysiek van perron naar perron komen.
                    var passengerKind = coachIndex >= 0 ? plan[coachIndex] : Depot.WagonKind.Regional;
                    if (!train.PrepareServiceConsist(plan, kind => (kind == passengerKind && !withoutPassengerCoach.Value) ||
                            (needsTank && kind == Depot.WagonKind.Tank),
                            out freightBay)) return false;
                    if (needsTank && !waterDelivery.HasTank()) return false;
                }
                else
                {
                    bool coach = false, freight = false;
                    foreach (var objective in ActiveObjectives)
                    {
                        if (objective is ServiceCargo cargo)
                        {
                            coach |= !cargo.UsesFreightWagon;
                            freight |= cargo.UsesFreightWagon;
                        }
                        else coach |= objective is ServiceTickets or ServiceEscort;
                    }
                    if (!train.PrepareServiceConsist(coach, freight, out freightBay)) return false;
                }
                foreach (var objective in ActiveObjectives)
                {
                    if (objective is ServiceCargo cargo)
                    {
                        if (!depot && cargo.UsesFreightWagon) cargo.SetFreightBay(freightBay);
                        cargo.SetTrain(depot ? train : null);
                    }
                    if (objective is ServiceEscort escort) escort.SetTrain(depot ? train : null);
                    objective.BeginOnServer();
                }
                if (train.ServiceCoachVisible && IsServiceScene(gameObject.scene.name))
                {
                    int bonus = Random.Range(3, 5) + Mathf.Max(0, NetworkManager.ConnectedClientsIds.Count - 1);
                    foreach (var objective in objectives)
                        if (objective is ServiceTickets tickets && tickets.IsConfigured)
                            tickets.SpawnAtDeparture(departure.Platform, bonus, Manifest);
                }
                cargoLoaded.Value = 0;
                cargoTravelled.Value = 0;
                if (depot && !gearSpawned)
                {
                    gearSpawned = true;
                    train.InstallSnowPlow(gameObject.scene.name == FourthLevelScene && Depot.DepotProgress.OwnsSnowPlow);
                    ServiceGear.SpawnAtDeparture(departure, train, loadout.Train == Depot.TrainKind.Diesel,
                        gameObject.scene.name == FourthLevelScene);
                    var luggage = Unlocks(gameObject.scene.name, ChaosStep.BigLuggage)
                        ? ServiceGear.SpawnBigLuggage(departure, train.transform) : null;
                    // Niet elk eindstation heeft een perronzone ingesteld (level 1): dan de stopzone van de trein.
                    var arrivalZone = arrival ? (arrival.Platform ? arrival.Platform : arrival.TrainStop) : null;
                    if (luggage && arrivalZone)
                    {
                        bigLuggage = gameObject.AddComponent<ServiceCargo>();     // geen opdracht: alleen bonus
                        bigLuggage.SetBonusCargo(luggage, arrivalZone, train);
                    }
                }
                foreach (var wagon in train.CoupledWagons)
                    if (wagon && wagon.TryGetComponent<ServiceFreightWagon>(out var freight) &&
                        ServiceAnimalTransport.CanCarry(freight.Kind))
                    {
                        animalTransport = ServiceAnimalTransport.Spawn(departure, train, NetworkManager);
                        break;
                    }
                if (animalTransport != null)
                {
                    offeredAnimals.Value = animalTransport.Count;
                    offeredSpecies.Value = animalTransport.AnimalSpecies;
                }
            }
            initialTrainPosition = train.transform.position;
            phase.Value = RunPhase.Briefing;
            return true;
        }

        private bool Usable(ServiceObjective objective) => objective && objective.IsConfigured &&
            !(withoutPassengerCoach.Value && objective is ServiceTickets);

        internal void RecordWaterDelivery(LiquidSource source, LiquidTank tank)
        {
            if (IsServer && waterDelivery && Phase is (RunPhase.Travelling or RunPhase.Arrival) &&
                waterDelivery.RecordFill(source, tank)) waterPercent.Value = Mathf.FloorToInt(tank.Level * 100f);
        }

        private int PickDepartureObjectives()
        {
            var pool = new List<int>(3);
            int mask = 0;
            for (int i = 0; i < Mathf.Min(32, objectives.Length); i++)
            {
                var objective = objectives[i];
                if (!Usable(objective)) continue;
                if (objective is ServiceTickets or ServiceEscort || objective is ServiceCargo && objective.Target > 1)
                    pool.Add(i);
                // Railherstel is in level 2 een willekeurig incident; waar het een vaste opdracht is (level 3), blijft het staan.
                else if (objective is not (ServiceCargo or ServiceRepair) && (objective is not ServiceTrackRepair || !rotateDepartureObjectives))
                    mask |= 1 << i;
            }

            int count = Mathf.Min(pool.Count, gameObject.scene.name == SecondLevelScene ? 2 : Random.Range(2, 4));
            for (int i = 0; i < count; i++)
            {
                int pick = Random.Range(0, pool.Count);
                mask |= 1 << pool[pick];
                pool.RemoveAt(pick);
            }
            return mask;
        }

        public void Continue() => ContinueRpc();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void ContinueRpc(RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != NetworkManager.ServerClientId || !CanContinue) return;
            if (Phase == RunPhase.Briefing)
                phase.Value = introduction ? RunPhase.Training : RunPhase.Departure;
            else
            {
                var host = NetworkManager.GetComponent<PlaygroundHost>();
                string next = Phase == RunPhase.Won ? NextScene(gameObject.scene.name) : null;
                if (host) host.LoadServiceScene(next != null && Application.CanStreamedLevelBeLoaded(next) ? next : gameObject.scene.name);
            }
        }

        private void CheckBell()
        {
            bool readyToRing = Phase == RunPhase.Departure ||
                Phase == RunPhase.Training && CurrentLesson == Lesson.Bell;
            if (!readyToRing || bellRung.Value || !bellButton) return;
            Transform button = bellButton.transform;
            Vector3 half = Vector3.Scale(bellButton.size * .5f, button.lossyScale);
            Vector3 top = button.TransformPoint(bellButton.center) + button.up * half.y;
            int count = Physics.OverlapBoxNonAlloc(top + button.up * .035f, new Vector3(half.x * .8f, .045f, half.z * .8f),
                bellContacts, button.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hand = bellContacts[i];
                var player = hand.GetComponentInParent<PlaygroundPlayer>();
                if (!player || !player.IsSpawned || !player.IsHandCollider(hand) || !hand.attachedRigidbody) continue;
                if (Vector3.Dot(hand.attachedRigidbody.GetPointVelocity(hand.bounds.center), button.up) >= -.12f) continue;
                bellRung.Value = true;
                return;
            }
            // De knop zit op ~1 m boven het perron; staand komen de handen tot ~0,75 m en omhoog gestrekt staan ze ~1 m
            // uit elkaar, met de bel ertussen. Omhoog reiken en de bel vastpakken (grijpknop in, opgeheven hand vlakbij)
            // telt dus ook als luiden. Lage handen (koffer dragen langs de paal) tellen niet.
            float raised = bellButton.bounds.min.y - .12f;
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                if (player && player.IsSpawned && player.IsReachingFor(bellButton, BellReach, raised))
                {
                    bellRung.Value = true;
                    return;
                }
        }

        /// <summary>De bel in de scènes is alleen een trigger (de drukzone). Een vaste kopie, iets lager dan de knop, laat
        /// handen en spelers erop rusten; de bovenkant valt nog in de drukzone. Op een kind, zodat GetComponent op de
        /// knop de trigger blijft vinden.</summary>
        private static void AddSolidBell(BoxCollider button)
        {
            if (button.transform.Find("Bel (vast)")) return;
            var solid = new GameObject("Bel (vast)").AddComponent<BoxCollider>();
            solid.transform.SetParent(button.transform, false);
            solid.center = button.center - new Vector3(0f, button.size.y * .1f, 0f);
            solid.size = Vector3.Scale(button.size, new Vector3(1f, .8f, 1f));
        }

        private void PresentBell(bool previous, bool rung)
        {
            if (!rung || !bellButton || Application.isBatchMode) return;
            if (bellSound) AudioSource.PlayClipAtPoint(bellSound, bellButton.transform.position, .8f);
            StartCoroutine(DepressBell(bellButton.transform));
        }

        private static IEnumerator DepressBell(Transform button)
        {
            Vector3 resting = button.localPosition;
            button.position -= button.up * .055f;
            yield return new WaitForSeconds(.14f);
            if (button) button.localPosition = resting;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || Phase is RunPhase.Loading or RunPhase.Briefing or RunPhase.Won or RunPhase.Failed)
                return;

            doorsClosed.Value = train.ServiceDoorsClosed;
            powerOn.Value = train.ServicePowerOn;
            if (Exploring)
            {
                exploration.Value = Highlands.Interact(train, exploration.Value);
                return;
            }
            CheckBell();
            if (train.ServiceDerailed || OffTrack)
            {
                double now = NetworkManager.ServerTime.Time;
                if (!OffTrack)
                {
                    offTrack.Value = true;
                    derailResultAt = now + DerailResultDelay;
                }
                else if (now >= derailResultAt)
                    Finish(false);
                return;
            }

            if (introduction)
            {
                UpdateTraining();
                return;
            }

            if (!TimerRunning && (CrewAt(departure.Platform) || Mathf.Abs(train.ServiceSpeed) >= .22f))
                StartTimer();

            if (train.ServiceSpeed >= .22f) animalTransport?.ObserveTravel();
            if (bigLuggage)
            {
                bigLuggage.ObserveLoadingOnServer();
                if (train.ServiceSpeed >= .22f) bigLuggage.ObserveTravelOnServer();
            }
            if (Phase == RunPhase.Travelling) UpdateTrainBreakdowns();

            if (CombinesObjectives)
            {
                UpdateCombinedOnServer();
                return;
            }

            if (Objective is ServiceTickets tickets) ticketAboard.Value = tickets.BoardedCount;
            var cargo = Objective as ServiceCargo;
            if (cargo != null)
            {
                cargo.ObserveLoadingOnServer();
                cargoLoaded.Value = cargo.AboardCount;
            }

            if (!TimerRunning)
            {
                progress.Value = Mathf.Clamp(Objective.ReadProgress(false), 0, Objective.Target);
                return;
            }
            if (Phase == RunPhase.Departure && HasLeftDeparture)
                phase.Value = RunPhase.Travelling;

            bool stopped = ServiceStation.Contains(arrival.TrainStop, train.ServiceRailPosition) && train.ServiceSpeed < .22f;
            stopSeconds = stopped ? stopSeconds + Time.fixedDeltaTime : 0;
            bool docked = stopSeconds >= 1f;
            if (Phase is RunPhase.Travelling or RunPhase.Arrival)
                phase.Value = docked ? RunPhase.Arrival : RunPhase.Travelling;
            if (train.ServiceSpeed >= .22f) Objective.ObserveTravelOnServer();
            if (cargo != null)
            {
                cargoTravelled.Value = cargo.TravelledCount;
                suitcaseStatus.Value = cargo.SuitcaseStatus(Phase == RunPhase.Travelling, out var position);
                if (suitcaseStatus.Value == 1 && (position - suitcasePosition.Value).sqrMagnitude > .25f)
                    suitcasePosition.Value = position;
            }
            progress.Value = Mathf.Clamp(Objective.ReadProgress(docked), 0, Objective.Target);
            if (docked && !WaitingForBoarding && progress.Value >= Objective.Target) Finish(true);
        }

        // Level 2+: alle opdrachten tegelijk. Zelfde regels als hierboven, maar winnen pas als alles af is.
        private void UpdateCombinedOnServer()
        {
            var active = ActiveObjectives;
            ServiceCargo firstCargo = null;
            foreach (var objective in active)
                if (objective is ServiceCargo cargo)
                {
                    cargo.ObserveLoadingOnServer();
                    if (!firstCargo) firstCargo = cargo;
                    SetListValue(objectiveAboard, System.Array.IndexOf(objectives, objective), cargo.AboardCount);
                }
                else if (objective is ServiceTickets tickets)
                    SetListValue(objectiveAboard, System.Array.IndexOf(objectives, objective), tickets.BoardedCount);
            if (firstCargo) cargoLoaded.Value = firstCargo.AboardCount;

            bool docked = false;
            if (TimerRunning)
            {
                if (Phase == RunPhase.Departure && HasLeftDeparture)
                    phase.Value = RunPhase.Travelling;
                bool stopped = ServiceStation.Contains(arrival.TrainStop, train.ServiceRailPosition) && train.ServiceSpeed < .22f;
                stopSeconds = stopped ? stopSeconds + Time.fixedDeltaTime : 0;
                docked = stopSeconds >= 1f;
                if (Phase is RunPhase.Travelling or RunPhase.Arrival)
                    for (int i = 0; i < stops.Length; i++)
                        if (stops[i].UpdateOnServer(train, stopTickets, arrival.Platform, Manifest, i == Manifest.PickupStop))
                        {
                            if (!ForbiddenFreightEndsRun)
                            {
                                if (!forbiddenPenalised[i]) ticketPenalty.Value += ForbiddenFreightPenaltySeconds;
                                forbiddenPenalised[i] = true;
                                continue;
                            }
                            forbiddenFreight.Value = true;
                            Finish(false);
                            return;
                        }
                if (Phase is RunPhase.Travelling or RunPhase.Arrival)
                    phase.Value = docked ? RunPhase.Arrival : RunPhase.Travelling;
                if (train.ServiceSpeed >= .22f)
                    foreach (var objective in active) objective.ObserveTravelOnServer();
                if (firstCargo) cargoTravelled.Value = firstCargo.TravelledCount;
            }
            int total = 0;
            bool complete = active.Count > 0;
            foreach (var objective in active)
            {
                int value = Mathf.Clamp(objective.ReadProgress(docked), 0, objective.Target);
                SetListValue(objectiveProgress, System.Array.IndexOf(objectives, objective), value);
                total += value;
                if (value < objective.Target) complete = false;
            }
            progress.Value = total;
            if (TimerRunning && docked && complete && !WaitingForBoarding && ManifestFreightReady) Finish(true);
        }

        private void UpdateTrainBreakdowns()
        {
            if (breakdownsRemaining <= 0) return;
            // The interval starts after the last repair, across the entire consist.
            if (train.SteamPipeBroken || train.TryGetComponent<TrainBreakdowns>(out var engine) && engine.HasBrokenPoint) return;
            foreach (var car in train.CoupledWagons)
                if (car && car.TryGetComponent<TrainBreakdowns>(out var faults) && faults.HasBrokenPoint) return;
            breakdownDelay -= Time.fixedDeltaTime;
            if (breakdownDelay > 0f) return;

            var candidates = new List<RepairPoint>();
            if (train.TryGetComponent<TrainBreakdowns>(out var locomotive))
                locomotive.AddBreakablePoints(candidates);
            foreach (var wagon in train.CoupledWagons)
                if (wagon && wagon.TryGetComponent<TrainBreakdowns>(out var breakdowns))
                    breakdowns.AddBreakablePoints(candidates);

            if (candidates.Count == 0)
            {
                breakdownDelay = 5f;
                return;
            }

            candidates[Random.Range(0, candidates.Count)].ServerBreak();
            breakdownsRemaining--;
            breakdownDelay = Random.Range(breakdownInterval.x, breakdownInterval.y);
        }

        private bool HasLeftDeparture => (train.transform.position - initialTrainPosition).sqrMagnitude > 1f &&
            !ServiceStation.Contains(departure.TrainStop, train.ServiceRailPosition);

        private static void SetListValue(NetworkList<int> list, int index, int value)
        {
            if (index < 0 || index >= list.Count || list[index] == value) return;
            list[index] = value;
        }

        private void UpdateTraining()
        {
            switch (CurrentLesson)
            {
                case Lesson.Walk when CrewAt(departure.Platform):
                    lesson.Value = Lesson.Carry;
                    break;
                case Lesson.Carry when ServiceStation.Contains(practiceDrop, practiceLuggage.worldCenterOfMass):
                    lesson.Value = Lesson.Ticket;
                    break;
                case Lesson.Ticket when practiceTicket.ReadProgress(false) >= practiceTicket.Target:
                    lesson.Value = Lesson.OpenDoor;
                    break;
                case Lesson.OpenDoor when train.ServiceDoorOpened:
                    lesson.Value = Lesson.CloseDoor;
                    break;
                case Lesson.CloseDoor when DoorsClosed:
                    lesson.Value = Lesson.Bell;
                    break;
                case Lesson.Bell when BellRung:
                    lesson.Value = Lesson.Power;
                    break;
                case Lesson.Power when PowerOn:
                    lesson.Value = Lesson.Drive;
                    break;
                case Lesson.Drive:
                    progress.Value = Mathf.Max(progress.Value, Mathf.Min(TrainingDistance, Mathf.FloorToInt(Vector3.Distance(train.transform.position, initialTrainPosition))));
                    if (progress.Value == TrainingDistance && train.ServiceSpeed < .22f)
                    {
                        lesson.Value = Lesson.Finished;
                        Finish(true);
                    }
                    break;
            }
        }

        private bool CrewAt(BoxCollider zone)
        {
            foreach (var client in NetworkManager.ConnectedClientsList)
                if (client.PlayerObject && ServiceStation.Contains(zone, client.PlayerObject.transform.position))
                    return true;
            return false;
        }

        private void Finish(bool succeeded)
        {
            resultTime.Value = ElapsedSeconds;
            if (Overtime) succeeded = false;
            int extraPassengers = 0;
            if (succeeded && CombinesObjectives)
                foreach (var objective in objectives)
                    if (objective is ServiceTickets tickets)
                        extraPassengers += tickets.BonusBoardedCount;
            bonusPassengers.Value = extraPassengers;
            int deliveredPost = 0;
            if (succeeded)
                foreach (var stop in stops)
                    deliveredPost += stop.DeliveredPost;
            if (succeeded && bigLuggage) deliveredPost += BigLuggagePost * bigLuggage.CountBonusDelivery();
            bonusPost.Value = deliveredPost;
            deliveredAnimals.Value = succeeded && animalTransport != null ? animalTransport.CountDelivered() : 0;
            int goats = 0;
            foreach (var goat in Chaos.ChaosGoat.All)
                if (goat) goats += goat.Returned;
            chaosCoffee.Value = (byte)(succeeded && Chaos.ChaosCoffee.Current ? Mathf.Min(255, Chaos.ChaosCoffee.Current.Served) : 0);
            chaosGoats.Value = (byte)(succeeded ? Mathf.Min(255, goats) : 0);
            chaosFires.Value = (byte)(succeeded && Chaos.ChaosFire.Current ? Mathf.Min(255, Chaos.ChaosFire.Current.Extinguished) : 0);
            resultReadyAt = NetworkManager.ServerTime.Time + .75;
            phase.Value = succeeded ? RunPhase.Won : RunPhase.Failed;
        }

        /// <summary>Tijdslimiet voor deze dienst bij een crew van deze grootte (s).</summary>
        private void StartTimer()
        {
            int crew = NetworkManager.ConnectedClientsIds.Count;
            double now = NetworkManager.ServerTime.Time;
            musicStart.Value = now;
            int limit = TimeLimit(crew);
            musicDuration.Value = limit;
            deadline.Value = now + limit;
        }

        internal int TimeLimit(int crew)
        {
            int level = System.Array.IndexOf(ServiceScenes, gameObject.scene.name);
            if (level > 0) return CampaignTimeLimits[level][Mathf.Clamp(crew, 1, 2) - 1];
            if (timeLimits != null && timeLimits.Length > 0)
                return Mathf.Max(30, timeLimits[Mathf.Clamp(crew, 1, timeLimits.Length) - 1]) + extraTravelSeconds;
            return DefaultTimeLimit(crew) + extraTravelSeconds;
        }

        internal static int DefaultTimeLimit(int crew) => crew switch { <= 1 => 360, 2 => 330, 3 => 300, _ => 270 };
    }
}
