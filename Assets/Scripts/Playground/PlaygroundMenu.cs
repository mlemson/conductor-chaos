using ConductorChaos.Depot;
using ConductorChaos.Nature;
using ConductorChaos.UI;
using ConductorChaos.UI.Depot;
using ConductorChaos.Stations;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ConductorChaos.Playground
{
    [DefaultExecutionOrder(-1000)]
    public sealed class PlaygroundMenu : MonoBehaviour
    {
        private enum Screen { Main, Routes, Game, Pause, Service }
        private const string FrameRateLimitKey = "ChaosUI.FrameRateLimit";
        private const string FrameRateKey = "ChaosUI.FrameRate";
        private const int MenuFrameRate = 30;
        // The slider runs from 30 to 240 FPS; its last step removes the limit.
        private const int MinimumFrameRate = 30, MaximumFrameRate = 240, FrameRateStep = 10;

        private static PlaygroundMenu instance;
        private Screen screen;
        private Canvas canvas;
        private RectTransform logoPanel, mainPanel, pausePanel, lobbyPanel, settingsPanel, controlsPanel, languagePanel, resetProgressPanel;
        private Text volumeText, musicVolumeText, viewDistanceText, detailDistanceText;
        private bool muted, musicEnabled;
        private int frameRate; // 0 = unlimited
        private Text frameRateText;
        private (int FrameRate, int VSync)? previousFramePacing;
        private Button playButton, resumeButton, settingsBack, controlsBack, routesBack, resetProgressButton, cancelReset;
        private RectTransform routesPanel;
        private Text routesStatus;
        private readonly Button[] routeButtons = new Button[ServiceRun.ServiceScenes.Length];
        private Button hostButton, joinButton, beginButton, leaveButton, copyButton;
        private Text lobbyStatus, lobbyAvailability, lobbyCode;
        private RectTransform lobbySeats, lobbyShare;
        private readonly Text[] lobbySeatLabels = new Text[PlaygroundHost.Capacity];
        private int displayedRoster = -1;
        private InputField joinCodeInput, nicknameInput;
        private PlaygroundHost networkHost;
        private ServicePresentation service;
        private DepotScreens depot;
        private PlaygroundHost.SessionPhase previousPhase;

        public static bool BlocksInput => instance && instance.screen != Screen.Game;
        private static Vector2 V(float x, float y) => new Vector2(x, y);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (SceneManager.GetActiveScene().name != "TrainPlayground" || instance || Application.isBatchMode) return;
            new GameObject("Playground Menu").AddComponent<PlaygroundMenu>();
        }

        private void Awake()
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat("ChaosUI.Volume", 0.8f));
            muted = PlayerPrefs.GetInt("ChaosUI.Muted", 0) != 0;
            AudioListener.pause = muted;
            musicEnabled = PlayerPrefs.GetInt(ServiceMusic.MusicEnabledKey, 1) != 0;
            // Players who had the old on/off switch enabled keep their 60 FPS.
            frameRate = PlayerPrefs.GetInt(FrameRateKey, PlayerPrefs.GetInt(FrameRateLimitKey, 0) != 0 ? 60 : 0);
            gameObject.AddComponent<ServiceMusic>();
            gameObject.AddComponent<ChaosSounds>();
            gameObject.AddComponent<TrainAnnouncer>();
            networkHost = FindAnyObjectByType<PlaygroundHost>();
            Build();
            service = new ServicePresentation(transform, networkHost);
            // Levelkeuze en depot (#239): kies dienst, trein en wagons voordat een level start.
            depot = DepotScreens.Create(transform, networkHost);
            depot.OnBack = () => SetScreen(Screen.Main);
            depot.OnStart = StartRoute;
            service.OpenDepot = level => depot.ShowDepot(level, true);
            GameLanguage.Changed += RefreshLanguage;
            SetScreen(Screen.Main);
        }

        private void Build()
        {
            canvas = ChaosUI.MakeCanvas(transform, "Conductor Chaos menu", true);
            RectTransform root = (RectTransform)canvas.transform;
            Color scrim = ChaosUI.Dark; scrim.a = 0.20f;
            ChaosUI.Panel(root, "Background", V(0, 0), V(1, 1), scrim);
            RectTransform stage = ChaosUI.Rect(root, "Menu composition", V(0, 0), V(1, 1), V(0, 0), V(0, 0));
            var fit = stage.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            root = stage;

            mainPanel = ChaosUI.MenuPanel(root, "Main menu", V(.04f, .105f), V(.31f, .745f));
            playButton = MenuAction("Play", GameLanguage.Text("Spelen"), .73f, .91f, ChaosUI.Gold, "play", ChooseLocalRoute, 34);
            hostButton = MenuAction("Host", GameLanguage.Text("Online hosten"), .565f, .70f, ChaosUI.Paper, "player-group", () => networkHost?.HostLobby(), 27);
            joinButton = MenuAction("Join", GameLanguage.Text("Deelnemen"), .40f, .535f, ChaosUI.Paper, "key", JoinLobby, 27);
            MenuAction("Settings", GameLanguage.Text("Instellingen"), .235f, .37f, ChaosUI.Paper, "options", ShowSettings, 27);
            MenuAction("Quit", GameLanguage.Text("Afsluiten"), .07f, .205f, ChaosUI.TrainRed, "quit", Application.Quit, 27);
            logoPanel = ChaosUI.MenuLogo(root, V(.055f, .709f), V(.295f, .98f));

            BuildLobby(root);
            BuildRoutes(root);

            settingsPanel = ChaosUI.MenuPanel(root, "Settings", V(.36f, .04f), V(.96f, .96f));
            // Kop en twee secties met rijen (label · bediening · waarde). Geen nep-tabbladen meer voor besturing/toegankelijkheid.
            ChaosUI.Label(settingsPanel, "Heading", GameLanguage.Text("Instellingen"), 36, ChaosUI.Paper, TextAnchor.MiddleLeft, FontStyle.Bold, V(.035f, .90f), V(.33f, .98f));
            ChaosUI.Action(settingsPanel, "Controls", GameLanguage.Text("Besturing"), V(.34f, .905f), V(.59f, .97f),
                ChaosUI.Paper, ChaosUI.Ink, ShowControls, 17, iconKey: "controls");
            SettingsSection(GameLanguage.Text("Geluid"), "audio", .83f);
            volumeText = SettingsSlider(GameLanguage.Text("Mastervolume"), .763f, AudioListener.volume, SetVolume, Mathf.RoundToInt(AudioListener.volume * 100) + "%");
            float musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(ServiceMusic.MusicVolumeKey, ServiceMusic.DefaultMusicVolume));
            musicVolumeText = SettingsSlider(GameLanguage.Text("Muziekvolume"), .696f, musicVolume, SetMusicVolume, Mathf.RoundToInt(musicVolume * 100) + "%");
            ChaosUI.Switch(SettingsRow(GameLanguage.Text("Muziek"), .629f), "Muziek aan", V(.36f, .2f), V(.45f, .8f), musicEnabled, SetMusic);
            ChaosUI.Switch(SettingsRow(GameLanguage.Text("Alle geluid"), .562f), "Geluid aan", V(.36f, .2f), V(.45f, .8f), !muted, on => SetMuted(!on));
            SettingsSection(GameLanguage.Text("Beeld"), "lantern", .479f);
            ChaosUI.Switch(SettingsRow(GameLanguage.Text("Camerabeweging"), .412f), "Camerabeweging aan", V(.36f, .2f), V(.45f, .8f),
                PlayerPrefs.GetInt("ChaosUI.CameraBob", 0) != 0, on => PlayerPrefs.SetInt("ChaosUI.CameraBob", on ? 1 : 0));
            int viewDistance = AtmosphericPerspective.ViewDistance;
            viewDistanceText = SettingsSlider(GameLanguage.Text("Zichtafstand"), .345f,
                Mathf.InverseLerp(AtmosphericPerspective.MinimumViewDistance, AtmosphericPerspective.MaximumViewDistance, viewDistance),
                SetViewDistance, $"{viewDistance} m");
            int detailDistance = DistanceDetail.Distance;
            detailDistanceText = SettingsSlider(GameLanguage.Text("Detailafstand"), .278f,
                Mathf.InverseLerp(DistanceDetail.MinimumDistance, DistanceDetail.FullDetail, detailDistance),
                SetDetailDistance, DetailDistanceLabel(detailDistance));
            ChaosUI.Switch(SettingsRow(GameLanguage.Text("Atmosferische mist"), .211f), "Atmosferische mist aan", V(.36f, .2f), V(.45f, .8f),
                AtmosphericPerspective.Enabled, AtmosphericPerspective.SetEnabled);
            frameRateText = SettingsSlider(GameLanguage.Text("FPS-limiet"), .144f, frameRate == 0 ? 1f :
                Mathf.InverseLerp(MinimumFrameRate, MaximumFrameRate + FrameRateStep, frameRate), SetFrameRateLimit, FrameRateLabel(frameRate));
            settingsBack = ChaosUI.Action(settingsPanel, "Back", GameLanguage.Text("Terug"), V(.72f, .035f), V(.965f, .125f), ChaosUI.Paper, ChaosUI.Ink, ShowLobby, 20, iconKey: "back");
            var languageRow = ChaosUI.Panel(settingsPanel, "Language", V(.035f, .043f), V(.685f, .12f),
                Color.Lerp(ChaosUI.Navy, ChaosUI.Dark, .45f));
            ChaosUI.Label(languageRow, "Label", GameLanguage.Text("Taal"), 20, ChaosUI.Paper, TextAnchor.MiddleLeft, FontStyle.Bold,
                V(.02f, 0f), V(.25f, 1f));
            LanguageButton(languageRow, GameLanguage.Language.Dutch, "Nederlands", V(.29f, .12f), V(.61f, .88f), highlightSelection: true);
            LanguageButton(languageRow, GameLanguage.Language.English, "English", V(.64f, .12f), V(.97f, .88f), highlightSelection: true);
            resetProgressButton = ChaosUI.Action(settingsPanel, "Reset progression", GameLanguage.Text("Voortgang wissen"),
                V(.61f, .905f), V(.965f, .97f), ChaosUI.TrainRed, ChaosUI.Paper, ShowResetProgress, 17);
            BuildControls(root);

            pausePanel = ChaosUI.MenuPanel(root, "Pause", V(.35f, .19f), V(.65f, .81f));
            ChaosUI.Label(pausePanel, "Heading", GameLanguage.Text("Gepauzeerd"), 32, ChaosUI.Paper, TextAnchor.MiddleCenter, FontStyle.Bold, V(.05f, .8f), V(.95f, .95f));
            resumeButton = ChaosUI.Action(pausePanel, "Resume", GameLanguage.Text("Verder spelen"), V(.08f, .62f), V(.92f, .74f), ChaosUI.Gold, ChaosUI.Ink, () => SetScreen(Screen.Game), 22, iconKey: "play");
            ChaosUI.Action(pausePanel, "Unstuck", GameLanguage.Text("Terug op de trein"), V(.08f, .47f), V(.92f, .59f), ChaosUI.Paper, ChaosUI.Ink, Unstuck, 20);
            ChaosUI.Action(pausePanel, "Settings", GameLanguage.Text("Instellingen"), V(.08f, .32f), V(.92f, .44f), ChaosUI.Paper, ChaosUI.Ink, ShowSettings, 20, iconKey: "options");
            ChaosUI.Action(pausePanel, "Main", GameLanguage.Text("Hoofdmenu"), V(.08f, .17f), V(.92f, .29f), ChaosUI.Paper, ChaosUI.Ink, () =>
            {
                if (ServiceRun.Active) networkHost?.Leave();
                SetScreen(Screen.Main);
            }, 20, iconKey: "back");
            ChaosUI.Label(pausePanel, "Notice", GameLanguage.Text("De wereld blijft actief terwijl dit menu open is."), 15, ChaosUI.Muted, TextAnchor.MiddleCenter, FontStyle.Normal, V(.05f, .02f), V(.95f, .13f));
            if (!GameLanguage.HasSelection) BuildLanguagePicker(root);
            BuildResetProgress(root);
        }

        // Read-only overview of the fixed bindings in PlaygroundPlayer.Update, PlaygroundMenu.Update and TrainAnnouncer.
        private void BuildControls(RectTransform root)
        {
            controlsPanel = ChaosUI.MenuPanel(root, "Controls", V(.36f, .04f), V(.96f, .96f));
            ChaosUI.Label(controlsPanel, "Heading", GameLanguage.Text("Besturing"), 36, ChaosUI.Paper, TextAnchor.MiddleLeft, FontStyle.Bold, V(.035f, .90f), V(.7f, .98f));
            string[,] rows =
            {
                { "Actie", "Toetsenbord en muis", "Controller (Xbox-indeling)" },
                { "Lopen", "W A S D", "Linker stick" },
                { "Rondkijken en richten", "Muis", "Rechter stick" },
                { "Linkerhand grijpen", "Linkermuisknop", "LT" },
                { "Rechterhand grijpen", "Rechtermuisknop", "RT" },
                { "Voorwerp loslaten", "Klik nogmaals", "Klik nogmaals" },
                { "Voorwerp gooien", "Houd vast en laat los", "Houd vast en laat los" },
                { "Cabineknop of hendel", "Richten + muisknop", "Richten + LT of RT" },
                { "Springen", "Spatie", "A" },
                { "Sprinten", "Shift ingedrukt", "L3 (klik linker stick)" },
                { "Bukken", "Ctrl of C ingedrukt", "B ingedrukt" },
                { "Camera in- en uitzoomen", "Scrollwiel", "D-pad omhoog en omlaag" },
                { "Omroepen naar je crew", "V ingedrukt", "LB ingedrukt" },
                { "Pauze en terug", "Esc", "Start (terug in menu: B)" },
            };
            Color rowColor = Color.Lerp(ChaosUI.Navy, ChaosUI.Dark, .45f);
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                float bottom = .83f - i * .054f;
                bool header = i == 0;
                RectTransform row = header ? ChaosUI.Rect(controlsPanel, "Columns", V(.035f, bottom), V(.965f, bottom + .05f), V(0, 0), V(0, 0))
                    : ChaosUI.Panel(controlsPanel, rows[i, 0], V(.035f, bottom), V(.965f, bottom + .05f), rowColor);
                Color ink = header ? ChaosUI.GoldLight : ChaosUI.Paper;
                FontStyle style = header ? FontStyle.Bold : FontStyle.Normal;
                ChaosUI.Label(row, "Action", GameLanguage.Text(rows[i, 0]), 18, ink, TextAnchor.MiddleLeft, FontStyle.Bold, V(.02f, 0f), V(.36f, 1f));
                ChaosUI.Label(row, "Keyboard", GameLanguage.Text(rows[i, 1]), 18, ink, TextAnchor.MiddleLeft, style, V(.37f, 0f), V(.66f, 1f));
                ChaosUI.Label(row, "Gamepad", GameLanguage.Text(rows[i, 2]), 18, ink, TextAnchor.MiddleLeft, style, V(.67f, 0f), V(.985f, 1f));
            }
            controlsBack = ChaosUI.Action(controlsPanel, "Back", GameLanguage.Text("Terug"), V(.72f, .035f), V(.965f, .125f), ChaosUI.Paper, ChaosUI.Ink, ShowSettings, 20, iconKey: "back");
            controlsPanel.gameObject.SetActive(false);
        }

        private void ShowControls()
        {
            settingsPanel.gameObject.SetActive(false);
            controlsPanel.gameObject.SetActive(true);
            Select(controlsBack);
        }

        private void BuildResetProgress(RectTransform root)
        {
            resetProgressPanel = ChaosUI.Panel(root, "Reset progression overlay", V(0, 0), V(1, 1), new Color(.08f, .055f, .067f, .75f));
            resetProgressPanel.GetComponent<Image>().raycastTarget = true;
            var dialog = ChaosUI.MenuPanel(resetProgressPanel, "Reset progression", V(.29f, .31f), V(.71f, .69f));
            ChaosUI.Label(dialog, "Heading", GameLanguage.Text("Opnieuw beginnen?"), 34, ChaosUI.Paper,
                TextAnchor.MiddleLeft, FontStyle.Bold, V(.07f, .72f), V(.93f, .91f));
            ChaosUI.Label(dialog, "Consequences", GameLanguage.Text("Je wist je kaartjes, gekochte treinen, wagons en upgrades, behaalde levels en beste tijden. Je begint opnieuw bij de intro."),
                21, ChaosUI.Paper, TextAnchor.MiddleLeft, FontStyle.Normal, V(.07f, .36f), V(.93f, .70f));
            cancelReset = ChaosUI.Action(dialog, "Cancel", GameLanguage.Text("Annuleren"), V(.07f, .09f), V(.46f, .29f),
                ChaosUI.Paper, ChaosUI.Ink, ShowSettings, 21);
            var confirm = ChaosUI.Action(dialog, "Confirm", GameLanguage.Text("Voortgang wissen"), V(.49f, .09f), V(.93f, .29f),
                ChaosUI.TrainRed, ChaosUI.Paper, ConfirmResetProgress, 20);
            cancelReset.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = confirm };
            confirm.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = cancelReset };
            resetProgressPanel.gameObject.SetActive(false);
        }

        private bool CanResetProgress => screen == Screen.Main && (!networkHost || networkHost.CanStart);

        private void ShowResetProgress()
        {
            if (!CanResetProgress) return;
            settingsPanel.gameObject.SetActive(false);
            resetProgressPanel.gameObject.SetActive(true);
            Select(cancelReset);
        }

        private void ConfirmResetProgress()
        {
            if (!CanResetProgress) { ShowSettings(); return; }
            DepotProgress.ResetProgress();
            ShowLobby();
        }

        private void BuildLanguagePicker(RectTransform root)
        {
            languagePanel = ChaosUI.MenuPanel(root, "First launch language", V(.31f, .32f), V(.69f, .68f));
            ChaosUI.Label(languagePanel, "Heading", "Kies je taal / Choose your language", 27, ChaosUI.Paper,
                TextAnchor.MiddleCenter, FontStyle.Bold, V(.04f, .61f), V(.96f, .93f));
            LanguageButton(languagePanel, GameLanguage.Language.Dutch, "Nederlands", V(.06f, .22f), V(.48f, .53f));
            LanguageButton(languagePanel, GameLanguage.Language.English, "English", V(.52f, .22f), V(.94f, .53f));
        }

        private static Button LanguageButton(Transform parent, GameLanguage.Language language, string caption,
            Vector2 min, Vector2 max, bool highlightSelection = false)
        {
            bool selected = highlightSelection && GameLanguage.Current == language;
            return ChaosUI.Action(parent, caption, caption, min, max, selected ? ChaosUI.Gold : ChaosUI.Paper,
                ChaosUI.Ink, () => GameLanguage.Choose(language), 20);
        }

        private void RefreshLanguage()
        {
            bool settingsOpen = settingsPanel.gameObject.activeSelf;
            bool controlsOpen = controlsPanel.gameObject.activeSelf;
            string code = joinCodeInput.text;
            canvas.gameObject.SetActive(false);
            Destroy(canvas.gameObject);
            Build();
            joinCodeInput.SetTextWithoutNotify(code);
            displayedRoster = -1;
            SetScreen(screen);
            if (settingsOpen) ShowSettings();
            if (controlsOpen) ShowControls();
        }

        private void BuildLobby(RectTransform root)
        {
            lobbyPanel = ChaosUI.MenuPanel(root, "Lobby", V(.595f, .105f), V(.96f, .91f));
            RectTransform heading = ChaosUI.Panel(lobbyPanel, "Heading paper", V(.045f, .855f), V(.72f, .96f), ChaosUI.Paper);
            ChaosUI.Label(heading, "Heading", GameLanguage.Text("Samen op reis"), 31, ChaosUI.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            RectTransform badge = ChaosUI.Panel(lobbyPanel, "Connection badge", V(.75f, .88f), V(.955f, .935f), ChaosUI.Dark);
            lobbyAvailability = ChaosUI.Label(badge, "Availability", "OFFLINE", 14, ChaosUI.Muted, TextAnchor.MiddleCenter, FontStyle.Bold);

            Color recess = Color.Lerp(ChaosUI.Navy, ChaosUI.Dark, .55f);
            RectTransform body = ChaosUI.Panel(lobbyPanel, "Session details", V(.045f, .265f), V(.955f, .82f), recess);
            ChaosUISpriteCatalog.Add(body, "Crew icon", "player-group", V(.04f, .82f), V(.145f, .97f), ChaosUI.Paper);
            lobbyStatus = ChaosUI.Label(body, "Status", GameLanguage.Text("Maak een online lobby of doe mee met de lobbycode van een vriend."),
                18, ChaosUI.Paper, TextAnchor.MiddleLeft, FontStyle.Normal, V(.15f, .805f), V(.965f, .99f));
            lobbyStatus.resizeTextForBestFit = true;
            lobbyStatus.resizeTextMinSize = 14;
            lobbyStatus.resizeTextMaxSize = 18;

            ChaosUI.Label(body, "Name label", GameLanguage.Text("Jouw naam"), 18, ChaosUI.GoldLight,
                TextAnchor.MiddleLeft, FontStyle.Bold, V(.065f, .645f), V(.33f, .78f));
            var field = ChaosUI.Panel(body, "Player name", V(.34f, .645f), V(.935f, .78f), ChaosUI.Paper);
            var background = field.GetComponent<Image>();
            background.raycastTarget = true;
            nicknameInput = field.gameObject.AddComponent<InputField>();
            nicknameInput.targetGraphic = background;
            nicknameInput.textComponent = ChaosUI.Label(field, "Name", "", 19, ChaosUI.Ink, TextAnchor.MiddleLeft,
                FontStyle.Bold, V(.055f, 0), V(.95f, 1));
            nicknameInput.textComponent.supportRichText = false;
            nicknameInput.textComponent.horizontalOverflow = HorizontalWrapMode.Overflow;
            nicknameInput.placeholder = ChaosUI.Label(field, "Hint", GameLanguage.Text("Kies een naam"), 17,
                ChaosUI.Ink, TextAnchor.MiddleLeft, FontStyle.Normal, V(.055f, 0), V(.95f, 1));
            nicknameInput.characterLimit = PlaygroundHost.NameLength;
            nicknameInput.onValidateInput = (_, _, c) => PlaygroundHost.NameCharacter(c) ? c : '\0';
            nicknameInput.SetTextWithoutNotify(networkHost ? networkHost.Nickname : "");
            nicknameInput.onEndEdit.AddListener(value =>
            {
                if (!networkHost) return;
                networkHost.SetNickname(value);
                nicknameInput.SetTextWithoutNotify(networkHost.Nickname);
            });

            lobbySeats = ChaosUI.Rect(body, "Player slots", V(0, 0), V(1, 1), V(0, 0), V(0, 0));
            lobbySeats.gameObject.SetActive(false);
            Color seatFace = Color.Lerp(ChaosUI.Navy, ChaosUI.Paper, .10f);
            for (int i = 0; i < lobbySeatLabels.Length; i++)
            {
                float y = .526f - i * .098f;
                RectTransform seat = ChaosUI.Panel(lobbySeats, "Player slot", V(.065f, y), V(.935f, y + .087f), seatFace);
                lobbySeatLabels[i] = ChaosUI.Label(seat, "Slot status", GameLanguage.Text("Vrije plek"), 17, ChaosUI.Muted,
                    TextAnchor.MiddleLeft, FontStyle.Normal, V(.03f, 0), V(.97f, 1));
                lobbySeatLabels[i].resizeTextForBestFit = true;
                lobbySeatLabels[i].resizeTextMinSize = 12;
                lobbySeatLabels[i].resizeTextMaxSize = 17;
            }

            RectTransform codeBox = ChaosUI.Panel(body, "Join code field", V(.065f, .36f), V(.935f, .54f), ChaosUI.Paper);
            Image codeBackground = codeBox.GetComponent<Image>();
            codeBackground.raycastTarget = true;
            joinCodeInput = codeBox.gameObject.AddComponent<InputField>();
            joinCodeInput.targetGraphic = codeBackground;
            joinCodeInput.textComponent = ChaosUI.Label(codeBox, "Code", "", 24, ChaosUI.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            joinCodeInput.placeholder = ChaosUI.Label(codeBox, "Placeholder", GameLanguage.Text("Voer lobbycode in"), 20, ChaosUI.Ink, TextAnchor.MiddleCenter);
            joinCodeInput.contentType = InputField.ContentType.Alphanumeric;
            joinCodeInput.characterLimit = 12;

            lobbyShare = ChaosUI.Panel(lobbyPanel, "Share code field", V(.045f, .153f), V(.52f, .235f), recess);
            lobbyCode = ChaosUI.Label(lobbyShare, "Share code", "", 26, ChaosUI.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            copyButton = ChaosUI.Action(lobbyPanel, "Copy code", GameLanguage.Text("Kopieer code"), V(.55f, .153f), V(.955f, .235f), ChaosUI.Paper, ChaosUI.Ink,
                () => GUIUtility.systemCopyBuffer = networkHost.JoinCode, 20, iconKey: "key");
            beginButton = ChaosUI.Action(lobbyPanel, "Begin", GameLanguage.Text("Start samen"), V(.045f, .045f), V(.52f, .125f), ChaosUI.Gold, ChaosUI.Ink,
                ChooseOnlineRoute, 21, iconKey: "play");
            leaveButton = ChaosUI.Action(lobbyPanel, "Leave", GameLanguage.Text("Verlaat sessie"), V(.55f, .045f), V(.955f, .125f), ChaosUI.Paper, ChaosUI.Ink,
                () => networkHost?.Leave(), 20, iconKey: "back");

            lobbyShare.gameObject.SetActive(false);
            copyButton.gameObject.SetActive(false);
            beginButton.gameObject.SetActive(false);
            leaveButton.gameObject.SetActive(false);
        }

        private void SettingsSection(string caption, string iconKey, float bottom)
        {
            ChaosUISpriteCatalog.Add(settingsPanel, caption + " icoon", iconKey, V(.035f, bottom + .008f), V(.085f, bottom + .062f), ChaosUI.GoldLight);
            ChaosUI.Label(settingsPanel, caption, caption, 22, ChaosUI.GoldLight, TextAnchor.MiddleLeft, FontStyle.Bold, V(.085f, bottom), V(.6f, bottom + .07f));
        }

        private RectTransform SettingsRow(string caption, float bottom)
        {
            RectTransform row = ChaosUI.Panel(settingsPanel, caption, V(.035f, bottom), V(.965f, bottom + .06f), Color.Lerp(ChaosUI.Navy, ChaosUI.Dark, .45f));
            ChaosUI.Label(row, "Label", caption, 20, ChaosUI.Paper, TextAnchor.MiddleLeft, FontStyle.Bold, V(.02f, 0f), V(.34f, 1f));
            return row;
        }

        private Text SettingsSlider(string caption, float bottom, float value, UnityEngine.Events.UnityAction<float> onChange, string shown)
        {
            RectTransform row = SettingsRow(caption, bottom);
            ChaosUI.VolumeSlider(row, V(.36f, .36f), V(.84f, .64f), value, onChange);
            return ChaosUI.Label(row, caption + " waarde", shown, 20, ChaosUI.Paper, TextAnchor.MiddleRight, FontStyle.Bold, V(.85f, 0f), V(.985f, 1f));
        }

        private Button MenuAction(string name, string caption, float bottom, float top, Color color,
            string iconKey, UnityEngine.Events.UnityAction action, int size)
        {
            Color ink = color == ChaosUI.TrainRed ? ChaosUI.Paper : ChaosUI.Ink;
            return ChaosUI.Action(mainPanel, name, caption, V(.085f, bottom), V(.915f, top),
                color, ink, action, size, action != null, iconKey);
        }

        private void ShowLobby()
        {
            lobbyPanel.gameObject.SetActive(screen == Screen.Main);
            routesPanel.gameObject.SetActive(false); // vervangen door de levelkeuze in DepotScreens (#239)
            settingsPanel.gameObject.SetActive(false);
            controlsPanel.gameObject.SetActive(false);
            resetProgressPanel.gameObject.SetActive(false);
            pausePanel.gameObject.SetActive(screen == Screen.Pause);
            Select(screen == Screen.Routes ? null :
                screen == Screen.Main ? playButton : screen == Screen.Pause ? resumeButton : null);
        }

        private void ShowSettings()
        {
            lobbyPanel.gameObject.SetActive(false);
            pausePanel.gameObject.SetActive(false);
            settingsPanel.gameObject.SetActive(true);
            controlsPanel.gameObject.SetActive(false);
            resetProgressPanel.gameObject.SetActive(false);
            resetProgressButton.interactable = CanResetProgress;
            Select(settingsBack);
        }

        private static void Select(Button button)
        {
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(button ? button.gameObject : null);
        }

        private void BuildRoutes(RectTransform root)
        {
            routesPanel = ChaosUI.MenuPanel(root, "Route picker", V(.15f, .065f), V(.85f, .935f));
            ChaosUI.Label(routesPanel, "Heading", GameLanguage.Text("Kies een rit"), 32, ChaosUI.Paper, TextAnchor.MiddleLeft,
                FontStyle.Bold, V(.045f, .875f), V(.62f, .965f));
            routesBack = ChaosUI.Action(routesPanel, "Back", GameLanguage.Text("Terug"), V(.79f, .88f), V(.95f, .955f),
                ChaosUI.Paper, ChaosUI.Ink, () => SetScreen(Screen.Main), 21, iconKey: "back");
            routesStatus = ChaosUI.Label(routesPanel, "Status", "", 17, ChaosUI.Paper, TextAnchor.MiddleCenter,
                FontStyle.Normal, V(.08f, .015f), V(.92f, .065f));

            for (int i = 0; i < ServiceRun.ServiceScenes.Length; i++)
            {
                string scene = ServiceRun.ServiceScenes[i];
                string from = ServiceRun.PlannedStationName(scene, ServiceStation.StationRole.Vertrek);
                string to = ServiceRun.PlannedStationName(scene, ServiceStation.StationRole.Aankomst);
                bool available = Application.CanStreamedLevelBeLoaded(scene);
                // raster dat met het aantal ritten meegroeit (2 kolommen tot 4 ritten, daarna 3)
                int count = ServiceRun.ServiceScenes.Length, cols = count <= 4 ? 2 : 3, rows = (count + cols - 1) / cols;
                float cellW = (.91f - .03f * (cols - 1)) / cols, cellH = (.76f - .03f * (rows - 1)) / rows;
                float left = .045f + (i % cols) * (cellW + .03f);
                float bottom = .085f + (rows - 1 - i / cols) * (cellH + .03f);
                string caption = i == 0 ? "Intro" : $"Level {i}";
                Button card = ChaosUI.Action(routesPanel, caption, "", V(left, bottom), V(left + cellW, bottom + cellH),
                    ChaosUI.Paper, ChaosUI.Ink, () => StartRoute(scene), 22, available);
                routeButtons[i] = card;
                var photoArea = ChaosUI.Panel(card.transform, "Station preview", V(.025f, .275f), V(.975f, .97f), ChaosUI.Navy);
                var texture = Resources.Load<Texture2D>("Routes/" + from);
                if (texture)
                {
                    var photo = ChaosUI.Rect(photoArea, from, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    var raw = photo.gameObject.AddComponent<RawImage>();
                    raw.texture = texture;
                    raw.raycastTarget = false;
                    if (!available) raw.color = ChaosUI.Muted;
                    var fit = photo.gameObject.AddComponent<AspectRatioFitter>();
                    fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                    fit.aspectRatio = (float)texture.width / texture.height;
                }
                else ChaosUISpriteCatalog.Add(photoArea, "Station icon", "route", V(.40f, .17f), V(.60f, .83f), ChaosUI.Muted);
                ChaosUI.Label(card.transform, "Ride", caption, 23, ChaosUI.Ink, TextAnchor.MiddleLeft, FontStyle.Bold,
                    V(.03f, .14f), V(.98f, .268f));
                ChaosUI.Label(card.transform, "Stations", available ? to == null ? GameLanguage.Format($"{from} · oefenrit") : $"{from} → {to}" : GameLanguage.Text("Niet in deze build"),
                    18, ChaosUI.Ink, TextAnchor.MiddleLeft, FontStyle.Normal, V(.03f, .022f), V(.98f, .152f));
            }
        }

        private void ChooseLocalRoute()
        {
            if (!networkHost) return;
            if (networkHost.Phase == PlaygroundHost.SessionPhase.Playing) SetScreen(Screen.Game);
            else if (networkHost.HasServiceScenes) SetScreen(Screen.Routes);
            else networkHost.StartLocal(null);
        }

        private void ChooseOnlineRoute()
        {
            if (!networkHost || !networkHost.IsHost || networkHost.Phase != PlaygroundHost.SessionPhase.Lobby) return;
            if (networkHost.HasServiceScenes) SetScreen(Screen.Routes);
            else networkHost.BeginGame(null);
        }

        private void StartRoute(string scene)
        {
            if (!networkHost) return;
            depot?.Hide();
            if (networkHost.IsHost && networkHost.Phase == PlaygroundHost.SessionPhase.Playing)
            {
                networkHost.LoadServiceScene(scene); // volgende level na een gehaalde dienst
                return;
            }
            if (networkHost.CanStart) networkHost.StartLocal(scene);
            else if (networkHost.IsHost && networkHost.Phase == PlaygroundHost.SessionPhase.Lobby) networkHost.BeginGame(scene);
            if (networkHost.Phase is PlaygroundHost.SessionPhase.Offline or PlaygroundHost.SessionPhase.Lobby && screen == Screen.Routes)
                SetScreen(Screen.Main);
        }

        private void JoinLobby()
        {
            if (!networkHost) return;
            if (string.IsNullOrEmpty(joinCodeInput.text)) joinCodeInput.ActivateInputField();
            else networkHost.JoinLobby(joinCodeInput.text);
        }

        private void UpdateLobby()
        {
            if (!networkHost) return;
            var phase = networkHost.Phase;
            bool offline = phase == PlaygroundHost.SessionPhase.Offline;
            bool inLobby = phase == PlaygroundHost.SessionPhase.Lobby;
            bool playing = phase == PlaygroundHost.SessionPhase.Playing;
            if (phase != previousPhase)
            {
                if (playing) SetScreen(Screen.Game);
                else if (offline)
                {
                    depot.Hide();
                    if (screen != Screen.Main) SetScreen(Screen.Main);
                }
                previousPhase = phase;
            }
            if (screen == Screen.Main && GameLanguage.HasSelection && !settingsPanel.gameObject.activeSelf &&
                !controlsPanel.gameObject.activeSelf && !resetProgressPanel.gameObject.activeSelf)
                lobbyPanel.gameObject.SetActive(!inLobby || networkHost.IsHost || !DepotSync.IsOpen);
            routesStatus.text = networkHost.Message;
            hostButton.interactable = joinButton.interactable = networkHost.CanStart;
            playButton.interactable = networkHost.CanStart || playing;
            joinCodeInput.gameObject.SetActive(offline);
            nicknameInput.interactable = offline || inLobby;
            bool showCode = !string.IsNullOrEmpty(networkHost.JoinCode);
            lobbyShare.gameObject.SetActive(showCode);
            lobbyCode.text = networkHost.JoinCode;
            copyButton.gameObject.SetActive(showCode);
            beginButton.gameObject.SetActive(inLobby && networkHost.IsHost);
            leaveButton.gameObject.SetActive(!offline);
            lobbyAvailability.text = inLobby ? "ONLINE" : offline ? "OFFLINE" : playing ? GameLanguage.Text("IN SPEL") : GameLanguage.Text("VERBINDEN");
            lobbyAvailability.color = inLobby ? ChaosUI.Green : ChaosUI.Muted;
            lobbySeats.gameObject.SetActive(inLobby);
            int count = networkHost.PlayerCount;
            if (inLobby && displayedRoster != networkHost.RosterRevision)
            {
                displayedRoster = networkHost.RosterRevision;
                for (int i = 0; i < lobbySeatLabels.Length; i++)
                {
                    if (i >= networkHost.CrewIds.Count)
                    {
                        lobbySeatLabels[i].text = GameLanguage.Text("Vrije plek");
                        lobbySeatLabels[i].color = ChaosUI.Muted;
                        continue;
                    }
                    ulong id = networkHost.CrewIds[i];
                    bool mine = id == networkHost.LocalId;
                    lobbySeatLabels[i].text = PlaygroundHost.DisplayName(id) +
                        (id == Unity.Netcode.NetworkManager.ServerClientId ? "   ·   Host" : "") +
                        (mine ? "   ·   " + GameLanguage.Text("Jij") : "");
                    lobbySeatLabels[i].color = mine ? ChaosUI.GoldLight : ChaosUI.Paper;
                }
            }
            lobbyStatus.text = networkHost.Message ?? (offline
                ? GameLanguage.Text("Maak een online lobby of doe mee met de lobbycode van een vriend.")
                : GameLanguage.Format($"{count} / {PlaygroundHost.Capacity} spelers verbonden") +
                  (inLobby && !networkHost.IsHost ? GameLanguage.Text("\nWachten tot de host start.") : ""));
        }
        private void SetVolume(float value) { AudioListener.volume = value; PlayerPrefs.SetFloat("ChaosUI.Volume", value); if (volumeText) volumeText.text = Mathf.RoundToInt(value * 100) + "%"; }
        private void SetMusicVolume(float value) { value = Mathf.Clamp01(value); PlayerPrefs.SetFloat(ServiceMusic.MusicVolumeKey, value); if (musicVolumeText) musicVolumeText.text = Mathf.RoundToInt(value * 100) + "%"; }
        private void SetMusic(bool on) { musicEnabled = on; PlayerPrefs.SetInt(ServiceMusic.MusicEnabledKey, on ? 1 : 0); }
        private void SetMuted(bool value) { muted = value; AudioListener.pause = value; PlayerPrefs.SetInt("ChaosUI.Muted", value ? 1 : 0); }
        private void SetViewDistance(float value)
        {
            int viewDistance = 25 * Mathf.RoundToInt(Mathf.Lerp(AtmosphericPerspective.MinimumViewDistance,
                AtmosphericPerspective.MaximumViewDistance, value) / 25f);
            AtmosphericPerspective.SetViewDistance(viewDistance);
            viewDistanceText.text = $"{viewDistance} m";
        }

        private void SetDetailDistance(float value) =>
            detailDistanceText.text = DetailDistanceLabel(DistanceDetail.SetSliderValue(value));

        private static string DetailDistanceLabel(int distance) =>
            distance == DistanceDetail.FullDetail ? GameLanguage.Text("Volledig") : $"{distance} m";

        private void SetFrameRateLimit(float value)
        {
            int chosen = FrameRateStep * Mathf.RoundToInt(Mathf.Lerp(MinimumFrameRate, MaximumFrameRate + FrameRateStep, value) / FrameRateStep);
            frameRate = chosen > MaximumFrameRate ? 0 : chosen;
            PlayerPrefs.SetInt(FrameRateKey, frameRate);
            frameRateText.text = FrameRateLabel(frameRate);
            ApplyFrameRateLimit();
        }

        private static string FrameRateLabel(int limit) => limit == 0 ? GameLanguage.Text("Onbeperkt") : $"{limit} FPS";

        private void ApplyFrameRateLimit()
        {
            if (frameRate == 0)
            {
                RestoreFramePacing();
                return;
            }

            previousFramePacing ??= (Application.targetFrameRate, QualitySettings.vSyncCount);
            QualitySettings.vSyncCount = 0; // Desktop frame rate targets need VSync disabled.
            Application.targetFrameRate = screen == Screen.Game ? frameRate : MenuFrameRate;
        }

        private void RestoreFramePacing()
        {
            if (previousFramePacing is not { } previous) return;
            Application.targetFrameRate = previous.FrameRate;
            QualitySettings.vSyncCount = previous.VSync;
            previousFramePacing = null;
        }

        private void Unstuck()
        {
            foreach (var player in FindObjectsByType<PlaygroundPlayer>())
                if (player.IsOwner && player.IsSpawned) { player.RequestUnstuck(); SetScreen(Screen.Game); break; }
        }
        private void Update()
        {
            // A direct client can join before the language picker closes. Register the
            // depot messages before the scene creates the locomotive and coach models.
            DepotSync.Tick();
            if (!GameLanguage.HasSelection) return;
            UpdateLobby();
            if (networkHost && !networkHost.IsHost && networkHost.Phase is PlaygroundHost.SessionPhase.Lobby or PlaygroundHost.SessionPhase.Playing)
            {
                // Crew: kijk live mee met het depot van de host.
                if (DepotSync.IsOpen) depot.ShowCrewDepot();
                else if (depot.Current != DepotScreens.Mode.Hidden) depot.Hide();
            }
            var run = ServiceRun.Active;
            if (ServicePresentation.IsModal(networkHost, run))
            {
                if (screen != Screen.Service) SetScreen(Screen.Service);
            }
            else if (screen == Screen.Service)
                SetScreen(networkHost && networkHost.Phase == PlaygroundHost.SessionPhase.Playing ? Screen.Game : Screen.Main);
            service.Present(networkHost, run, screen == Screen.Service, screen == Screen.Game && run, depot.Current != DepotScreens.Mode.Hidden);
            var pad = Gamepad.current;
            // Start pauses; B also goes back in menus, but in play B is held to crouch.
            bool back = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
                (pad != null && (pad.startButton.wasPressedThisFrame || (screen != Screen.Game && pad.buttonEast.wasPressedThisFrame)));
            if (!back) return;
            if (screen == Screen.Routes) { if (!depot.Back()) SetScreen(Screen.Main); }
            else if (resetProgressPanel.gameObject.activeSelf || controlsPanel.gameObject.activeSelf) ShowSettings();
            else if (screen == Screen.Service && depot.Current != DepotScreens.Mode.Hidden) depot.Back();
            else if (screen == Screen.Game) SetScreen(Screen.Pause);
            else if (settingsPanel.gameObject.activeSelf) ShowLobby();
            else if (screen == Screen.Pause) SetScreen(Screen.Game);
        }
        private void SetScreen(Screen next)
        {
            screen = next;
            ApplyFrameRateLimit();
            if (depot)
            {
                if (next == Screen.Routes) { if (depot.Current == DepotScreens.Mode.Hidden) depot.ShowLevels(); }
                else if (next != Screen.Service && (networkHost == null || networkHost.IsHost || !DepotSync.IsOpen)) depot.Hide();
            }
            canvas.gameObject.SetActive(next is Screen.Main or Screen.Routes or Screen.Pause);
            mainPanel.gameObject.SetActive(next == Screen.Main);
            logoPanel.gameObject.SetActive(next == Screen.Main);
            ShowLobby();
            if (languagePanel && !GameLanguage.HasSelection)
            {
                mainPanel.gameObject.SetActive(false);
                logoPanel.gameObject.SetActive(false);
                lobbyPanel.gameObject.SetActive(false);
                Select(languagePanel.GetComponentsInChildren<Button>()[Application.systemLanguage == SystemLanguage.Dutch ? 0 : 1]);
            }
            Cursor.lockState = next == Screen.Game ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = next != Screen.Game;
        }
        private void OnDestroy()
        {
            GameLanguage.Changed -= RefreshLanguage;
            RestoreFramePacing();
            if (instance == this) instance = null;
        }
    }
}
