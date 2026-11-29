// Conductor Chaos — levelkeuze en depot vóór een dienst (issue #239), volgens het ontwerp-canvas
// "Depot: trein & wagons kiezen". Schermen worden opnieuw opgebouwd uit de toestand (keuze, voortgang, netwerk),
// zodat wat je ziet altijd overeenkomt met wat de server straks neerzet. Bediening met muis/controller in het menu;
// in de wereld blijft alles fysiek.
using System.Collections.Generic;
using ConductorChaos.Depot;
using ConductorChaos.Playground;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace ConductorChaos.UI.Depot
{
    public sealed class DepotScreens : MonoBehaviour
    {
        public enum Mode { Hidden, Levels, Train, Wagons, Depart }

        public Mode Current { get; private set; } = Mode.Hidden;
        public System.Action OnBack;
        public System.Action<string> OnStart;

        private PlaygroundHost host;
        private Canvas canvas;
        private RectTransform stage;
        private int level = 1, selectedLevel = 1;
        private TrainKind viewedTrain;
        private bool showAllLevels, trainShop, wagonShop;
        private bool afterRun;
        private System.Action modal;
        private string toast;
        private bool toastWarning;
        private float toastUntil, nextPoll;
        private string pollSignature;
        private bool dirty;

        public static DepotScreens Create(Transform parent, PlaygroundHost host)
        {
            var go = new GameObject("Depot en levelkeuze");
            go.transform.SetParent(parent, false);
            var screens = go.AddComponent<DepotScreens>();
            screens.host = host;
            screens.Build();
            return screens;
        }

        private void Build()
        {
            canvas = ChaosUI.MakeCanvas(transform, "Depot", true);
            canvas.sortingOrder = 45;
            stage = ChaosUI.Rect(canvas.transform, "Depotvlak", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            stage.gameObject.AddComponent<StageFitter>();
            canvas.gameObject.SetActive(false);
            DepotProgress.Changed += MarkDirty;
            DepotSync.Changed += MarkDirty;
            GameLanguage.Changed += MarkDirty;
        }

        private void OnDestroy()
        {
            DepotProgress.Changed -= MarkDirty;
            DepotSync.Changed -= MarkDirty;
            GameLanguage.Changed -= MarkDirty;
        }

        private void MarkDirty() => dirty = true;

        private static bool IsCrew
        {
            get
            {
                var network = NetworkManager.Singleton;
                return network && network.IsListening && !network.IsServer;
            }
        }

        // ------------------------------------------------------------------ openen en sluiten

        public void ShowLevels()
        {
            afterRun = false;
            showAllLevels = false;
            selectedLevel = NextLevel();
            DepotSync.Close();
            SetMode(Mode.Levels);
        }

        /// <summary>Host: open het depot voor een level. afterRun = na een gewonnen dienst (scène laadt direct door).</summary>
        public void ShowDepot(int levelIndex, bool fromRun)
        {
            level = Mathf.Clamp(levelIndex, 1, DepotCatalog.Levels.Length - 1);
            var info = DepotCatalog.Levels[level];
            if (!info.CanChooseLoadout)
            {
                StartScene(info.Scene);
                return;
            }
            afterRun = fromRun;
            viewedTrain = DepotLoadout.Selection.Train;
            trainShop = wagonShop = false;
            DepotSync.Open(level);
            SetMode(Mode.Train);
        }

        /// <summary>Crew: kijk mee met het depot van de host.</summary>
        public void ShowCrewDepot()
        {
            var step = StepMode(DepotSync.Step);
            if (Current == step && level == DepotSync.LevelIndex) return;
            level = DepotSync.LevelIndex;
            SetMode(step);
        }

        public void Hide()
        {
            if (Current == Mode.Hidden) return;
            modal = null;
            SetMode(Mode.Hidden);
        }

        private void SetMode(Mode mode)
        {
            if (Current == Mode.Train && mode != Mode.Train && trainShop)
            {
                trainShop = false;
                viewedTrain = DepotLoadout.Selection.Train;
            }
            if (mode != Mode.Wagons) wagonShop = false;
            modal = null;
            Current = mode;
            canvas.gameObject.SetActive(mode != Mode.Hidden);
            if (mode is Mode.Train or Mode.Wagons or Mode.Depart && !IsCrew) DepotSync.SetStep(ModeStep(mode));
            Render();
        }

        private static int ModeStep(Mode mode) => mode == Mode.Wagons ? 1 : mode == Mode.Depart ? 2 : 0;
        private static Mode StepMode(int step) => step == 1 ? Mode.Wagons : step == 2 ? Mode.Depart : Mode.Train;

        /// <summary>Esc/terug vanuit het menu. Geeft false als het depot niets meer te sluiten heeft.</summary>
        public bool Back()
        {
            if (modal != null) { modal = null; Render(); return true; }
            if (Current == Mode.Train && trainShop) { ShowTrainShop(false); return true; }
            if (Current == Mode.Wagons && wagonShop) { wagonShop = false; Render(); return true; }
            switch (Current)
            {
                case Mode.Depart: SetMode(Mode.Wagons); return true;
                case Mode.Wagons: SetMode(Mode.Train); return true;
                case Mode.Train:
                    if (IsCrew) return false;
                    if (afterRun) { DepotSync.Close(); Hide(); return false; }
                    ShowLevels();
                    return true;
                default: return false;
            }
        }

        private void Update()
        {
            if (Current == Mode.Hidden) return;
            if (toast != null && Time.unscaledTime > toastUntil) { toast = null; dirty = true; }
            if (Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + .5f;
                string signature = $"{(host ? host.PlayerCount : 0)}|{(host ? host.Phase.ToString() : "")}|{DepotSync.ReadyClients.Count}";
                if (signature != pollSignature) { pollSignature = signature; dirty = true; }
            }
            if (dirty) Render();
        }

        private void Flash(string message, bool warning = false)
        {
            toast = message;
            toastWarning = warning;
            toastUntil = Time.unscaledTime + 2.4f;
            dirty = true;
        }

        // ------------------------------------------------------------------ opbouw

        private void Render()
        {
            dirty = false;
            DepotUi.Clear(stage);
            if (Current == Mode.Hidden) return;
            var backdrop = DepotUi.Panel(stage, "Achtergrond", -400, -200, 2400, 1300, Current == Mode.Levels
                ? new Color(DepotUi.Background.r, DepotUi.Background.g, DepotUi.Background.b, .80f) : DepotUi.Background);
            backdrop.GetComponent<Image>().raycastTarget = true;
            switch (Current)
            {
                case Mode.Levels: RenderLevels(); break;
                case Mode.Train: RenderTrain(); break;
                case Mode.Wagons: RenderWagons(); break;
                case Mode.Depart: RenderDepart(); break;
            }
            if (modal != null) modal();
            if (toast != null) RenderToast();
        }

        private void TopBar(string title, string backLabel, UnityEngine.Events.UnityAction back, bool steps)
        {
            var bar = DepotUi.Panel(stage, "Bovenbalk", -10, -10, 1620, 86, DepotUi.PanelFace, DepotUi.Edge);
            if (back != null) DepotUi.Btn(bar, backLabel, 34, 25, 126, 46, ChaosUI.Paper, back, 18);
            DepotUi.Txt(bar, title, back != null ? 178 : 34, 10, 220, 76, 30, ChaosUI.Paper, true);
            if (steps)
            {
                string[] names = { GameLanguage.Text("Trein"), "Wagons", GameLanguage.Text("Vertrek") };
                int active = ModeStep(Current);
                float x = 330;
                for (int i = 0; i < 3; i++)
                {
                    int index = i;
                    bool on = i == active;
                    float w = DepotUi.Measure(names[i], 20, true) + 42;
                    var tab = DepotUi.Panel(bar, GameLanguage.Text("Stap ") + names[i], x, 36, w, 50, on ? ChaosUI.Paper : DepotUi.Tab);
                    DepotUi.Txt(tab, names[i], 0, 0, w, 50, 20, on ? ChaosUI.Ink : ChaosUI.Muted, true, TextAnchor.MiddleCenter);
                    if (on) DepotUi.Panel(tab, "Actieve rand", 0, 46, w, 4, ChaosUI.TrainRed);
                    if (!on && !IsCrew) DepotUi.Hit(tab, () => SetMode(index == 0 ? Mode.Train : index == 1 ? Mode.Wagons : Mode.Depart));
                    x += w + 6;
                }
            }
            float right = 1586;
            if (steps && !IsCrew) right = TicketsChip(bar, right, 25);
            if (steps)
            {
                var info = DepotCatalog.Levels[level];
                string from = ServiceStationName(info.Index, false), to = ServiceStationName(info.Index, true);
                float w = Mathf.Max(DepotUi.Measure($"{info.Label} · {info.Name}", 13, false), DepotUi.Measure($"{from} → {to}", 15, false)) + 66;
                var route = DepotUi.Panel(bar, "Route", right - 12 - w, 25, w, 46, DepotUi.Background, DepotUi.Edge);
                DepotUi.Icon(route, "route", 8, 7, 32);
                DepotUi.Txt(route, $"{info.Label} · {info.Name}", 48, 4, w - 52, 20, 13, ChaosUI.Muted);
                DepotUi.Txt(route, $"{from} → {to}", 48, 21, w - 52, 22, 15, ChaosUI.Paper);
            }
            else
            {
                string crew = host && host.Phase == PlaygroundHost.SessionPhase.Lobby ? GameLanguage.Format($"Online · {host.PlayerCount} spelers") : "Solo";
                float w = DepotUi.Measure(crew, 15, false) + 62;
                var chip = DepotUi.Panel(bar, "Crew", right - 12 - w, 25, w, 46, DepotUi.Background, DepotUi.Edge);
                DepotUi.Icon(chip, "player-group", 8, 6, 34);
                DepotUi.Txt(chip, crew, 48, 0, w - 50, 46, 15, ChaosUI.Paper);
            }
        }

        private float TicketsChip(Transform bar, float right, float y)
        {
            string amount = DepotCatalog.FormatTickets(DepotProgress.Tickets);
            float w = DepotUi.Measure(amount, 26, true) + 66;
            var chip = DepotUi.Panel(bar, GameLanguage.Text("Kaartjes"), right - w, y, w, 46, DepotUi.Background, DepotUi.Edge);
            DepotUi.Icon(chip, "ticket", 6, 4, 38);
            DepotUi.Txt(chip, amount, 50, 0, w - 52, 46, 26, ChaosUI.Gold, true);
            return right - w;
        }

        private RectTransform BottomBar()
        {
            return DepotUi.Panel(stage, "Onderbalk", -10, 816, 1620, 100, DepotUi.PanelFace, DepotUi.Edge);
        }

        private static string ServiceStationName(int index, bool arrival)
        {
            string scene = DepotCatalog.Levels[index].Scene;
            return Stations.ServiceRun.PlannedStationName(scene, arrival ? Stations.ServiceStation.StationRole.Aankomst
                : Stations.ServiceStation.StationRole.Vertrek) ?? "";
        }

        // ------------------------------------------------------------------ levelkeuze

        // Links de gekozen dienst groot (foto, route, moeilijkheid, beschrijving, hoogtepunten, record), rechts een raster
        // van compacte tegels in twee kolommen. Past bij elk aantal levels; titels krimpen in plaats van af te breken.
        private void RenderLevels()
        {
            TopBar(GameLanguage.Text("Kies je dienst"), GameLanguage.Text("Terug"), () => { DepotSync.Close(); Hide(); OnBack?.Invoke(); }, false);
            var levels = DepotCatalog.Levels;
            int next = NextLevel();
            selectedLevel = Mathf.Clamp(selectedLevel, 0, levels.Length - 1);
            LevelFeature(levels[selectedLevel], selectedLevel, next, 24, 138, 620, 662);

            const float gridX = 664, gridY = 138, gridW = 912, gridH = 662, gap = 12;
            int rows = (levels.Length + 1) / 2;
            float tileW = (gridW - gap) / 2f, tileH = showAllLevels ? Mathf.Min(156f, (gridH - gap * (rows - 1)) / rows) : 208f;
            int tile = 0;
            for (int i = 0; i < levels.Length; i++)
            {
                if (!showAllLevels && i != 0 && i != next && i != next - 1) continue;
                float x = showAllLevels ? gridX + (tile % 2) * (tileW + gap) : gridX;
                float y = gridY + (showAllLevels ? tile / 2 : tile) * (tileH + gap);
                LevelTile(levels[i], i, next, x, y, showAllLevels ? tileW : gridW, tileH);
                tile++;
            }

            var bottom = BottomBar();
            DepotUi.Btn(bottom, showAllLevels ? GameLanguage.Text("Aanbevolen routes") : GameLanguage.Text("Alle routes"), 34, 18, 250, 58, ChaosUI.Paper,
                () =>
                {
                    showAllLevels = !showAllLevels;
                    if (!showAllLevels && selectedLevel != 0 && selectedLevel != next - 1) selectedLevel = next;
                    Render();
                }, 20);
            var info = levels[selectedLevel];
            bool canStart = Application.CanStreamedLevelBeLoaded(info.Scene);
            if (info.CanChooseLoadout)
                DepotUi.Btn(bottom, GameLanguage.Text("Naar het depot"), 1314, 18, 272, 58, ChaosUI.Gold, () => ShowDepot(info.Index, false), 24, canStart);
            else
                DepotUi.Btn(bottom, info.Index == 0 ? GameLanguage.Text("Start oefenrit") : GameLanguage.Text("Start dienst"), 1314, 18, 272, 58, ChaosUI.Gold,
                    () => StartScene(info.Scene), 24, canStart, "play");
        }

        private static int NextLevel()
        {
            int next = 1;
            while (next < DepotCatalog.Levels.Length - 1 && DepotProgress.LevelEverWon(next)) next++;
            return next;
        }

        private void LevelFeature(LevelInfo info, int index, int next, float x, float y, float w, float h)
        {
            bool available = Application.CanStreamedLevelBeLoaded(info.Scene);
            var card = DepotUi.Panel(stage, GameLanguage.Text("Gekozen dienst"), x, y, w, h, DepotUi.PanelFace, ChaosUI.Gold, 3);
            RoutePhoto(card, info, 14, 14, w - 28, 300, available);
            DepotUi.Chip(card, info.Label, 28, 28, ChaosUI.Paper, ChaosUI.Ink, null, 15, 32);
            LevelStatus(card, index, next, available, w - 28, 28, 15, 32);
            float inner = w - 48;
            FitTitle(card, info.Name, 24, 330, inner, 46, 34, 24);
            string from = ServiceStationName(index, false), to = ServiceStationName(index, true);
            DepotUi.Txt(card, string.IsNullOrEmpty(to) ? from : $"{from} → {to}", 24, 378, inner, 26, 18, ChaosUI.Paper, true);
            DepotUi.Txt(card, GameLanguage.Text("Moeilijkheid"), 24, 414, 120, 24, 15, ChaosUI.Muted);
            DepotUi.Segments(card, 140, 420, 220, 12, info.Difficulty, DepotCatalog.Levels.Length);
            if (index >= 2)
            {
                DepotUi.Icon(card, "route", w - 164, 412, 26);
                DepotUi.Txt(card, info.Distance, w - 134, 412, 110, 28, 15, ChaosUI.Muted, false, TextAnchor.MiddleRight);
            }
            DepotUi.Txt(card, info.Summary, 24, 452, inner, 64, 17, ChaosUI.Paper, false, TextAnchor.UpperLeft);
            int best = DepotProgress.BestSecondsLeft(index);
            if (index == 1)
                DepotUi.Chip(card, GameLanguage.Text("Depot vanaf level 2"), 24, 516, DepotUi.Background, ChaosUI.Muted, "key", 15, 38);
            if (best >= 0 && index > 0)
            {
                DepotUi.Icon(card, "speed-gauge", 22, h - 54, 30);
                DepotUi.Txt(card, GameLanguage.Format($"Beste · {DepotUi.Time(best)} over"), 60, h - 54, inner - 40, 30, 16, ChaosUI.Muted);
            }
        }

        private void LevelTile(LevelInfo info, int index, int next, float x, float y, float w, float h)
        {
            bool available = Application.CanStreamedLevelBeLoaded(info.Scene);
            bool selected = selectedLevel == index;
            var tile = DepotUi.Panel(stage, "Level " + info.Label, x, y, w, h, selected ? DepotUi.Tab : DepotUi.PanelFace,
                selected ? ChaosUI.Gold : DepotUi.Edge, selected ? 3 : 2);
            float thumb = Mathf.Round((h - 16) * 1.25f);
            RoutePhoto(tile, info, 8, 8, thumb, h - 16, available);
            DepotUi.Chip(tile, info.Label, 14, 14, ChaosUI.Paper, ChaosUI.Ink, null, 12, 24);
            float tx = thumb + 22, tw = w - tx - 14;
            FitTitle(tile, info.Name, tx, 12, tw, 32, 23, 17);
            string from = ServiceStationName(index, false), to = ServiceStationName(index, true);
            FitLine(tile, string.IsNullOrEmpty(to) ? from : $"{from} → {to}", tx, 44, tw, 22, 15, ChaosUI.Muted);
            LevelStatus(tile, index, next, available, tx, h - 40, 12, 26, false);
            int best = DepotProgress.BestSecondsLeft(index);
            if (index > 0 && best >= 0)
                DepotUi.Txt(tile, GameLanguage.Format($"Beste {DepotUi.Time(best)} over"), w - 164, h - 40, 150, 26, 13, ChaosUI.Paper, false, TextAnchor.MiddleRight);
            if (available) DepotUi.Hit(tile, () => { selectedLevel = index; Render(); });
        }

        private static void LevelStatus(Transform parent, int index, int next, bool available, float x, float y, int size, float height,
            bool rightAligned = true)
        {
            if (!available) DepotUi.Chip(parent, GameLanguage.Text("Niet in deze build"), x, y, ChaosUI.Slate, ChaosUI.Paper, "warning", size, height, rightAligned);
            else if (index > 0 && DepotProgress.LevelEverWon(index)) DepotUi.Chip(parent, GameLanguage.Text("Gehaald"), x, y, ChaosUI.Green, DepotUi.GreenText, "ready", size, height, rightAligned);
            else if (index == next) DepotUi.Chip(parent, GameLanguage.Text("Volgende"), x, y, ChaosUI.Gold, ChaosUI.Ink, null, size, height, rightAligned);
        }

        // Routefoto (Resources/Routes/<station>.png) bijgesneden op het vak; zonder foto een effen vlak met het treinpictogram.
        private static void RoutePhoto(Transform parent, LevelInfo info, float x, float y, float w, float h, bool available)
        {
            var photo = DepotUi.Panel(parent, "Foto", x, y, w, h, DepotUi.Inset);
            photo.gameObject.AddComponent<RectMask2D>();
            var texture = Resources.Load<Texture2D>("Routes/" + info.Photo);
            if (!texture)
            {
                DepotUi.Icon(photo, "train", w / 2f - 24f, h / 2f - 24f, 48, ChaosUI.Muted);
                return;
            }
            var raw = DepotUi.Box(photo, "Stationsfoto", 0, 0, w, h).gameObject.AddComponent<RawImage>();
            raw.texture = texture;
            raw.raycastTarget = false;
            float aspect = (float)texture.width / texture.height, target = w / h;
            raw.uvRect = aspect > target ? new Rect((1f - target / aspect) / 2f, 0f, target / aspect, 1f)
                : new Rect(0f, (1f - aspect / target) / 2f, 1f, aspect / target);
            if (!available) raw.color = new Color(.45f, .43f, .45f, 1f);
        }

        // Kop op één regel: eerst kleiner, pas daarna afkappen met een beletselteken.
        private static void FitTitle(Transform parent, string caption, float x, float y, float w, float h, int maxSize, int minSize)
        {
            int size = maxSize;
            while (size > minSize && DepotUi.Measure(caption, size, true) > w) size--;
            string shown = caption;
            while (shown.Length > 3 && DepotUi.Measure(shown + "…", size, true) > w) shown = shown.Substring(0, shown.Length - 1);
            if (shown != caption) shown = shown.TrimEnd() + "…";
            var text = DepotUi.Txt(parent, shown, x, y, w, h, size, ChaosUI.Paper, true);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        private static void FitLine(Transform parent, string caption, float x, float y, float w, float h, int size, Color color)
        {
            string shown = caption;
            while (shown.Length > 3 && DepotUi.Measure(shown + "…", size, false) > w) shown = shown.Substring(0, shown.Length - 1);
            if (shown != caption) shown = shown.TrimEnd() + "…";
            var text = DepotUi.Txt(parent, shown, x, y, w, h, size, color);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        private void StartScene(string scene)
        {
            OnStart?.Invoke(scene);
        }

        // ------------------------------------------------------------------ stap 1: trein

        private void RenderTrain()
        {
            bool crew = IsCrew;
            var loadout = crew ? DepotLoadout.Received : DepotLoadout.Selection;
            if (crew) viewedTrain = loadout.Train;
            TopBar("Depot", crew ? null : afterRun || trainShop ? GameLanguage.Text("Terug") : "Routes", crew ? null : (UnityEngine.Events.UnityAction)(() => Back()), true);
            var info = DepotCatalog.Train(viewedTrain);
            bool owned = crew || DepotProgress.Owns(viewedTrain);
            var choices = System.Array.FindAll(DepotCatalog.Trains, train => crew || DepotProgress.Owns(train.Kind) != trainShop);
            bool showCards = crew || trainShop || choices.Length > 1;
            float top = crew ? 142 : showCards ? 94 : 126;
            if (crew) CrewBanner();

            // Podium met de render van de trein
            float stageHeight = crew ? 404 : showCards ? 452 : 596;
            var podium = DepotUi.Panel(stage, "Podium", 24, top, 1062, stageHeight, DepotUi.Inset, DepotUi.Edge);
            var heroArea = DepotUi.Box(podium, "Foto", 2, 2, 1058, stageHeight - 4);
            heroArea.gameObject.AddComponent<RectMask2D>();
            Cover(heroArea, Resources.Load<Sprite>("Depot/hero_" + info.Sprite), 1058, stageHeight - 4, !owned);
            float plateW = DepotUi.Measure(info.Name, 34, true) + 92;
            var plate = DepotUi.Panel(podium, "Naambord", 20, stageHeight - 82, plateW, 62, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Icon(plate, "train", 12, 9, 44);
            DepotUi.Txt(plate, info.Name, 68, 0, plateW - 76, 62, 34, ChaosUI.Paper, true);

            // Gegevens
            var panel = DepotUi.Panel(stage, "Gegevens", 1104, top, 472, stageHeight, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Txt(panel, GameLanguage.Text("Treingegevens"), 24, 22, 424, 50, 28, ChaosUI.Paper, true);
            var stats = DepotUi.Panel(panel, "Waarden", 24, 86, 424, 152, DepotUi.Background);
            DepotUi.Txt(stats, GameLanguage.Text("Topsnelheid"), 18, 14, 134, 32, 18, ChaosUI.Paper);
            DepotUi.Segments(stats, 164, 25, 238, 14, info.Speed);
            DepotUi.Txt(stats, GameLanguage.Text("Optrekken"), 18, 58, 134, 32, 18, ChaosUI.Paper);
            DepotUi.Segments(stats, 164, 69, 238, 14, info.Acceleration);
            DepotUi.Txt(stats, GameLanguage.Text("Max. wagons"), 18, 102, 170, 32, 18, ChaosUI.Paper);
            DepotUi.Txt(stats, info.MaxWagons.ToString(), 362, 102, 40, 32, 22, ChaosUI.Paper, true, TextAnchor.MiddleRight);
            DepotUi.Icon(panel, info.SpecialIcon, 24, 260, 38);
            DepotUi.Txt(panel, info.SpecialTitle, 72, 258, 376, 42, 18, ChaosUI.Paper, true);
            if (!owned)
            {
                DepotUi.Chip(panel, GameLanguage.Format($"{DepotCatalog.FormatTickets(info.Cost)} kaartjes"), 24, stageHeight - 62,
                    DepotUi.Background, ChaosUI.Paper, "ticket", 18, 40);
            }

            // Kaarten
            float cardTop = top + stageHeight + 16;
            float cardHeight = 816 - 16 - cardTop;
            int cardIndex = 0;
            foreach (var train in choices)
            {
                bool mine = crew || DepotProgress.Owns(train.Kind);
                if (!showCards) break;
                bool viewing = train.Kind == viewedTrain;
                bool chosen = train.Kind == loadout.Train;
                float x = 24 + cardIndex++ * 392;
                var card = DepotUi.Panel(stage, GameLanguage.Text("Trein ") + train.Name, x, cardTop, 376, cardHeight, DepotUi.PanelFace,
                    viewing ? ChaosUI.Gold : DepotUi.Edge, viewing ? 3 : 2);
                float imageHeight = cardHeight - 100;
                DepotUi.Panel(card, "Treinvak", 3, 3, 370, imageHeight, DepotUi.Inset);
                DepotUi.Vehicle(card, train.Sprite, 20, 18, 336, imageHeight - 28, !mine);
                DepotUi.Track(card, 3, imageHeight - 10, 370);
                DepotUi.Txt(card, train.Name, 14, imageHeight + 8, 240, 32, 23, ChaosUI.Paper, true);
                if (crew)
                {
                    bool suggested = DepotSync.Suggestions.TryGetValue(NetworkManager.Singleton.LocalClientId, out var mineSuggestion) &&
                                     mineSuggestion.Type == DepotSync.SuggestTrain && mineSuggestion.Value == (byte)train.Kind;
                    var kind = train.Kind;
                    DepotUi.Btn(card, suggested ? GameLanguage.Text("Voorgesteld") : GameLanguage.Text("Stel voor"), 220, imageHeight + 14, 142, 40,
                        suggested ? ChaosUI.Green : ChaosUI.Paper,
                        () => DepotSync.Suggest(suggested ? DepotSync.SuggestNone : DepotSync.SuggestTrain, (byte)kind), 16);
                }
                else if (!mine && !DepotProgress.IsUnlocked(train.Kind))
                    DepotUi.Chip(card, GameLanguage.Format($"Na level {train.UnlockLevel}"), 362, imageHeight + 12, ChaosUI.Slate, ChaosUI.Paper, "key", 13, 30, true);
                else if (!mine && DepotProgress.CanAfford(train.Cost))
                    DepotUi.Chip(card, DepotCatalog.FormatTickets(train.Cost), 362, imageHeight + 12, ChaosUI.Paper, ChaosUI.Ink, "ticket", 13, 30, true);
                else if (!mine)
                    DepotUi.Chip(card, DepotCatalog.FormatTickets(train.Cost), 362, imageHeight + 12, ChaosUI.Slate, ChaosUI.Paper, "ticket", 13, 30, true);
                if (chosen) DepotUi.Chip(card, GameLanguage.Text("Gekozen"), 10, 10, ChaosUI.Gold, ChaosUI.Ink, null, 14, 26);
                if (!crew && DepotSync.TryGetSuggestion(DepotSync.SuggestTrain, (byte)train.Kind, out ulong by))
                    DepotUi.Chip(card, GameLanguage.Format($"{DepotSync.PlayerName(by)} stelt voor"), 366, 10, ChaosUI.Paper, ChaosUI.Ink, "player", 13, 28, true);
                if (!crew)
                {
                    var kind = train.Kind;
                    DepotUi.Hit(card, () => ViewTrain(kind));
                }
            }

            var bottom = BottomBar();
            if (crew)
            {
                CrewReady(bottom);
                return;
            }
            if (trainShop || HasTrainsForSale())
                DepotUi.Btn(bottom, trainShop ? GameLanguage.Text("Mijn treinen") : GameLanguage.Text("Treinen kopen"), 34, 18, 250, 58, ChaosUI.Paper, () => ShowTrainShop(!trainShop), 20);
            if (!trainShop)
                DepotUi.Btn(bottom, GameLanguage.Text("Wagons koppelen"), 1286, 18, 300, 58, ChaosUI.Gold, () => SetMode(Mode.Wagons), 24);
            else if (!DepotProgress.IsUnlocked(info.Kind))
                DepotUi.Btn(bottom, GameLanguage.Format($"Te koop na level {info.UnlockLevel}"), 1286, 18, 300, 58, ChaosUI.Gold, null, 18, false);
            else if (DepotProgress.CanAfford(info.Cost))
                DepotUi.Btn(bottom, GameLanguage.Text("Kopen"), 1286, 18, 300, 58, ChaosUI.Gold, () => ConfirmTrain(info.Kind), 24, true, "ticket");
            else
                DepotUi.Btn(bottom, GameLanguage.Format($"Nog {DepotCatalog.FormatTickets(info.Cost - DepotProgress.Tickets)} kaartjes nodig"), 1286, 18, 300, 58,
                    ChaosUI.Gold, null, 18, false);
        }

        private static bool HasTrainsForSale() => System.Array.Exists(DepotCatalog.Trains, train => !DepotProgress.Owns(train.Kind));

        private void ShowTrainShop(bool open)
        {
            trainShop = open;
            viewedTrain = open ? System.Array.Find(DepotCatalog.Trains, train => !DepotProgress.Owns(train.Kind)).Kind : DepotLoadout.Selection.Train;
            Render();
        }

        private void ViewTrain(TrainKind kind)
        {
            viewedTrain = kind;
            if (DepotProgress.Owns(kind) && DepotLoadout.Selection.Train != kind)
            {
                var loadout = DepotLoadout.Selection.Clone();
                loadout.Train = kind;
                var set = DepotCatalog.Train(kind).SetCoach;
                if (DepotCatalog.Wagon(set).HasSet && !loadout.Wagons.Contains(set)) loadout.Wagons.Insert(0, set);
                DepotLoadout.SetSelection(loadout);
            }
            Render();
        }

        private static void Cover(Transform parent, Sprite sprite, float w, float h, bool locked)
        {
            if (!sprite) return;
            float aspect = sprite.rect.width / sprite.rect.height;
            float iw = w, ih = w / aspect;
            if (ih < h) { ih = h; iw = h * aspect; }
            var image = DepotUi.Pic(parent, sprite, (w - iw) / 2f, (h - ih) / 2f, iw, ih, false);
            if (locked) image.color = new Color(.55f, .53f, .56f, 1f);
        }

        private void CrewBanner()
        {
            var banner = DepotUi.Panel(stage, "Crewbanner", 24, 88, 1552, 46, ChaosUI.Navy, ChaosUI.Hex("#4B4A7E"));
            DepotUi.Icon(banner, "player", 8, 5, 34);
            DepotUi.Txt(banner, GameLanguage.Text("De host stelt de trein samen"), 52, 0, 1100, 44, 16, ChaosUI.Paper);
        }

        private void CrewReady(Transform bottom)
        {
            bool ready = DepotSync.LocalReady;
            DepotUi.Btn(bottom, ready ? GameLanguage.Text("Klaar · wacht op host") : GameLanguage.Text("Ik ben klaar"), 1246, 18, 340, 58, ready ? ChaosUI.Green : ChaosUI.Gold,
                () => DepotSync.SetReady(!DepotSync.LocalReady), 22, true, ready ? "ready" : null);
        }

        // ------------------------------------------------------------------ stap 2: wagons

        private void RenderWagons()
        {
            bool crew = IsCrew;
            var loadout = crew ? DepotLoadout.Received : DepotLoadout.Selection;
            var train = DepotCatalog.Train(loadout.Train);
            TopBar("Depot", crew ? null : GameLanguage.Text("Terug"), crew ? null : (UnityEngine.Events.UnityAction)(() => Back()), true);
            float top = 92;
            if (crew) { CrewBanner(); top = 142; }

            // Treinstel
            float stripHeight = crew ? 236 : 256;
            var strip = DepotUi.Panel(stage, GameLanguage.Text("Treinstel"), 24, top, 1552, stripHeight, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Txt(strip, GameLanguage.Text("Je treinstel"), 20, 10, 400, 40, 24, ChaosUI.Paper, true);
            DepotUi.Txt(strip, $"{loadout.Wagons.Count} / {train.MaxWagons} wagons", 1226, 10, 304, 40, 18, ChaosUI.Muted, true, TextAnchor.MiddleRight);

            // Loc en wagons delen één spoorhoogte en één schaal, zodat de wielen op één lijn staan en de maten kloppen.
            float slotsTop = 56, slotHeight = stripHeight - slotsTop - 14;
            float trackY = slotHeight - (crew ? 34 : 56), imageTop = 40, imageHeight = trackY - imageTop;
            float locoX = 1552 - 16 - 262;
            int slots = train.MaxWagons;
            float slotWidth = (locoX - 16 - 12 * slots) / slots;
            float scale = Mathf.Min(DepotUi.VehicleScale(slotWidth - 20, imageHeight), DepotUi.VehicleScale(242, imageHeight));
            var loco = DepotUi.Panel(strip, GameLanguage.Text("Loc"), locoX, slotsTop, 262, slotHeight, DepotUi.Inset, DepotUi.Edge);
            DepotUi.Txt(loco, GameLanguage.Text("Loc · ") + train.Name, 12, 8, 238, 26, 14, ChaosUI.Paper, true);
            DepotUi.Vehicle(loco, train.Sprite, 10, imageTop, 242, imageHeight, false, scale);
            DepotUi.Track(loco, 2, trackY, 258);

            for (int i = 0; i < slots; i++)
            {
                int index = i;
                float x = locoX - 12 - (i + 1) * slotWidth - i * 12;
                if (i < loadout.Wagons.Count)
                {
                    var wagon = DepotCatalog.Wagon(loadout.Wagons[i]);
                    var slot = DepotUi.Panel(strip, GameLanguage.Text("Plek ") + (i + 1), x, slotsTop, slotWidth, slotHeight, DepotUi.Inset, DepotUi.Edge);
                    Badge(slot, (i + 1).ToString(), 8, 8, ChaosUI.Paper, ChaosUI.Ink);
                    FitName(slot, wagon.Name, 40, 8, slotWidth - 48, 26);
                    DepotUi.Vehicle(slot, wagon.Sprite, 10, imageTop, slotWidth - 20, imageHeight, false, scale);
                    DepotUi.Track(slot, 2, trackY, slotWidth - 4);
                    if (!crew)
                    {
                        float by = slotHeight - 42;
                        float bw = (slotWidth - 20 - 12) / 3f;
                        DepotUi.Btn(slot, "‹", 10, by, bw, 34, ChaosUI.Paper, () => MoveWagon(index, 1), 20, index < loadout.Wagons.Count - 1);
                        DepotUi.Btn(slot, "›", 16 + bw, by, bw, 34, ChaosUI.Paper, () => MoveWagon(index, -1), 20, index > 0);
                        DepotUi.Btn(slot, "×", 22 + bw * 2, by, bw, 34, ChaosUI.TrainRed, () => RemoveWagon(index), 20);
                    }
                }
                else
                {
                    var slot = DepotUi.Panel(strip, GameLanguage.Text("Lege plek ") + (i + 1), x, slotsTop, slotWidth, slotHeight, DepotUi.Background, DepotUi.Edge);
                    Badge(slot, (i + 1).ToString(), 8, 8, DepotUi.Tab, ChaosUI.Muted);
                    DepotUi.Track(slot, 2, trackY, slotWidth - 4);
                    DepotUi.Txt(slot, GameLanguage.Text("Vrije plek"), 0, imageTop + imageHeight / 2 - 24, slotWidth, 26, 18, ChaosUI.Muted, true, TextAnchor.MiddleCenter);
                    if (!crew)
                        DepotUi.Txt(slot, GameLanguage.Text("Kies hieronder een wagon"), 0, imageTop + imageHeight / 2 + 2, slotWidth, 22, 14, DepotUi.Dim, false, TextAnchor.MiddleCenter);
                }
            }

            // Wagonkeuze
            float catalogTop = top + stripHeight + 16;
            var shown = new List<WagonInfo>();
            bool hasOffers = false;
            foreach (var wagon in DepotCatalog.Wagons)
            {
                if (wagon.Hidden || !DepotCatalog.Fits(wagon.Kind, loadout.Train)) continue;
                bool owned = crew || DepotProgress.Owns(wagon.Kind);
                hasOffers |= !owned;
                if (owned != wagonShop || crew) shown.Add(wagon);
            }
            DepotUi.Txt(stage, crew ? "Wagons" : wagonShop ? GameLanguage.Text("Wagons kopen") : GameLanguage.Text("Mijn wagons"), 24, catalogTop, 400, 42, 26, ChaosUI.Paper, true);
            int columns = Mathf.Max(3, (shown.Count + 1) / 2);
            float stride = 1048f / columns;
            float gridTop = catalogTop + 56;
            int rows = Mathf.Max(1, Mathf.CeilToInt(shown.Count / (float)columns));
            float cardHeight = Mathf.Min(224, (816 - 12 - gridTop - 12 * (rows - 1)) / rows);
            for (int i = 0; i < shown.Count; i++)
            {
                var wagon = shown[i];
                float x = 24 + (i % columns) * stride, y = gridTop + (i / columns) * (cardHeight + 12);
                WagonCard(wagon, loadout, x, y, stride - 12, cardHeight, crew);
            }

            // Samenvatting
            var summary = DepotUi.Panel(stage, GameLanguage.Text("Deze dienst"), 1076, catalogTop, 500, 246, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Txt(summary, GameLanguage.Text("Laadruimte"), 20, 12, 300, 32, 23, ChaosUI.Paper, true);
            int seats = 0, crates = 0, animals = 0, tanks = 0;
            foreach (var kind in loadout.Wagons)
            {
                var w = DepotCatalog.Wagon(kind);
                seats += w.Seats; crates += w.Crates; animals += w.Animals; tanks += w.Tanks;
            }
            int coachIndex = DepotCatalog.PassengerCoachIndex(loadout.Wagons);
            bool coach = coachIndex >= 0;
            var riders = DepotUi.Panel(summary, GameLanguage.Text("Reizigers met kaartjes"), 20, 50, 460, 54, DepotUi.Background);
            DepotUi.Icon(riders, "ticket", 10, 9, 36);
            DepotUi.Txt(riders, coach ? GameLanguage.Format($"Reizigers met kaartjes · wagon {coachIndex + 1}") : GameLanguage.Text("Voor kaartjes · regionale wagon of dieselrijtuig met zijdeuren"),
                56, 0, 390, 54, 15, ChaosUI.Paper, true);
            string[] labels = { GameLanguage.Text("Zitplaatsen"), GameLanguage.Text("Kratvakken"), GameLanguage.Text("Dieren"), "Tanks" };
            int[] values = { seats, crates, animals, tanks };
            for (int i = 0; i < 4; i++)
            {
                var box = DepotUi.Panel(summary, labels[i], 20 + i * 117, 116, 109, 66, DepotUi.Background);
                DepotUi.Txt(box, values[i].ToString(), 0, 4, 109, 34, 26, ChaosUI.Paper, true, TextAnchor.MiddleCenter);
                DepotUi.Txt(box, labels[i], 0, 38, 109, 22, 12, ChaosUI.Muted, false, TextAnchor.MiddleCenter);
            }
            // Wagongewicht doet in het spel niets, dus geen 'zwaar'-balk; optrekken is die van de loc.
            DepotUi.Txt(summary, GameLanguage.Text("Optrekken"), 20, 194, 120, 26, 15, ChaosUI.Paper, true);
            DepotUi.Segments(summary, 140, 201, 220, 13, train.Acceleration, 5);
            var bottom = BottomBar();
            if (crew) { CrewReady(bottom); return; }
            if (wagonShop || hasOffers)
                DepotUi.Btn(bottom, wagonShop ? GameLanguage.Text("Mijn wagons") : GameLanguage.Text("Wagons kopen"), 34, 18, 250, 58, ChaosUI.Paper,
                    () => { wagonShop = !wagonShop; Render(); }, 20);
            if (!wagonShop) DepotUi.Btn(bottom, GameLanguage.Text("Naar vertrek"), 1286, 18, 300, 58, ChaosUI.Gold, () => SetMode(Mode.Depart), 24);
        }

        private void WagonCard(WagonInfo wagon, DepotLoadout loadout, float x, float y, float w, float h, bool crew)
        {
            int count = 0;
            foreach (var kind in loadout.Wagons) if (kind == wagon.Kind) count++;
            bool owned = crew || DepotProgress.Owns(wagon.Kind);
            bool afford = !owned && !wagon.HasSet && DepotProgress.CanAfford(wagon.Cost);
            var card = DepotUi.Panel(stage, "Wagon " + wagon.Name, x, y, w, h, DepotUi.PanelFace, count > 0 ? ChaosUI.Gold : DepotUi.Edge, count > 0 ? 3 : 2);
            float imageHeight = h - 94;
            DepotUi.Panel(card, "Wagonvak", 3, 3, w - 6, imageHeight, DepotUi.Inset);
            DepotUi.Vehicle(card, wagon.Sprite, 12, 14, w - 24, imageHeight - 22, !owned);
            DepotUi.Track(card, 3, imageHeight - 8, w - 6);
            var title = DepotUi.Txt(card, wagon.Name, 12, imageHeight + 6, w - 24, 44, 18, ChaosUI.Paper, true);
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 14;
            title.resizeTextMaxSize = 18;
            title.verticalOverflow = VerticalWrapMode.Truncate;
            float chipY = h - 40;
            if (crew)
            {
                bool suggested = DepotSync.Suggestions.TryGetValue(NetworkManager.Singleton.LocalClientId, out var mine) &&
                                 mine.Type == DepotSync.SuggestWagon && mine.Value == (byte)wagon.Kind;
                var kind = wagon.Kind;
                DepotUi.Btn(card, suggested ? GameLanguage.Text("Voorgesteld") : GameLanguage.Text("Stel voor"), 10, chipY - 2, w - 20, 34, suggested ? ChaosUI.Green : ChaosUI.Paper,
                    () => DepotSync.Suggest(suggested ? DepotSync.SuggestNone : DepotSync.SuggestWagon, (byte)kind), 15);
                return;
            }
            if (count > 0) DepotUi.Chip(card, GameLanguage.Format($"{count}× gekoppeld"), 10, chipY, ChaosUI.Gold, ChaosUI.Ink, null, 12, 28);
            else if (afford) DepotUi.Chip(card, GameLanguage.Format($"Koop · {DepotCatalog.FormatTickets(wagon.Cost)}"), 10, chipY, ChaosUI.Paper, ChaosUI.Ink, "ticket", 14, 28);
            else if (!owned) DepotUi.Chip(card, DepotCatalog.FormatTickets(wagon.Cost), 10, chipY, ChaosUI.Slate, ChaosUI.Paper, "key", 12, 28);
            else DepotUi.Chip(card, GameLanguage.Text("Koppel"), 10, chipY, ChaosUI.Paper, ChaosUI.Ink, null, 14, 28);
            string load = wagon.Seats > 0 ? GameLanguage.Format($"{wagon.Seats} zitplaatsen") : wagon.Crates > 0 ? GameLanguage.Format($"{wagon.Crates} kratvakken")
                : wagon.Animals > 0 ? GameLanguage.Format($"{wagon.Animals} dieren") : wagon.Tanks > 0 ? GameLanguage.Format($"{wagon.Tanks} tank") : "";
            DepotUi.Txt(card, load, w - 160, chipY, 148, 28, 14, ChaosUI.Muted, false, TextAnchor.MiddleRight);
            if (DepotSync.TryGetSuggestion(DepotSync.SuggestWagon, (byte)wagon.Kind, out _))
                DepotUi.Chip(card, GameLanguage.Text("Voorstel"), w - 8, 8, ChaosUI.Paper, ChaosUI.Ink, "player", 12, 26, true);
            var target = wagon;
            DepotUi.Hit(card, () => ClickWagon(target));
        }

        private static void Badge(Transform parent, string caption, float x, float y, Color face, Color ink)
        {
            var badge = DepotUi.Panel(parent, "Nummer", x, y, 26, 26, face);
            DepotUi.Txt(badge, caption, 0, 0, 26, 26, 15, ink, true, TextAnchor.MiddleCenter);
        }

        /// <summary>Naam op één regel; wordt kleiner of ingekort als hij niet past.</summary>
        private static void FitName(Transform parent, string name, float x, float y, float w, float h)
        {
            int size = 14;
            while (size > 11 && DepotUi.Measure(name, size, true) > w) size--;
            string shown = name;
            while (shown.Length > 3 && DepotUi.Measure(shown + "…", size, true) > w) shown = shown.Substring(0, shown.Length - 1);
            if (shown != name) shown = shown.TrimEnd() + "…";
            var text = DepotUi.Txt(parent, shown, x, y, w, h, size, ChaosUI.Paper, true);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        private void ClickWagon(WagonInfo wagon)
        {
            var loadout = DepotLoadout.Selection;
            if (!DepotCatalog.Fits(wagon.Kind, loadout.Train))
            {
                Flash(GameLanguage.Format($"Dit rijtuig hoort bij de {DepotCatalog.Train(wagon.Set).Name}"), true);
                return;
            }
            if (!DepotProgress.Owns(wagon.Kind))
            {
                if (DepotProgress.CanAfford(wagon.Cost)) ConfirmWagon(wagon.Kind);
                else Flash(GameLanguage.Format($"Nog {DepotCatalog.FormatTickets(wagon.Cost - DepotProgress.Tickets)} kaartjes nodig"), true);
                return;
            }
            if (loadout.Wagons.Count >= loadout.MaxWagons)
            {
                Flash(GameLanguage.Format($"Trein vol: de {DepotCatalog.Train(loadout.Train).Name} trekt max. {loadout.MaxWagons} wagons"), true);
                return;
            }
            if (DepotCatalog.IsUnique(wagon.Kind) && loadout.Wagons.Contains(wagon.Kind))
            {
                Flash(GameLanguage.Format($"Er is maar één {wagon.Name.ToLowerInvariant()} en die zit al in je treinstel"));
                return;
            }
            var next = loadout.Clone();
            next.Wagons.Add(wagon.Kind);
            DepotLoadout.SetSelection(next);
            Flash(GameLanguage.Format($"{wagon.Name} gekoppeld op plek {next.Wagons.Count}"));
            Render();
        }

        private void RemoveWagon(int index)
        {
            var next = DepotLoadout.Selection.Clone();
            if (index < 0 || index >= next.Wagons.Count) return;
            string name = DepotCatalog.Wagon(next.Wagons[index]).Name;
            next.Wagons.RemoveAt(index);
            DepotLoadout.SetSelection(next);
            Flash(GameLanguage.Format($"{name} losgekoppeld"));
            Render();
        }

        private void MoveWagon(int index, int direction)
        {
            var next = DepotLoadout.Selection.Clone();
            int other = index + direction;
            if (other < 0 || other >= next.Wagons.Count) return;
            (next.Wagons[index], next.Wagons[other]) = (next.Wagons[other], next.Wagons[index]);
            DepotLoadout.SetSelection(next);
            Render();
        }

        // ------------------------------------------------------------------ stap 3: vertrek

        private void RenderDepart()
        {
            bool crew = IsCrew;
            var loadout = crew ? DepotLoadout.Received : DepotLoadout.Selection;
            var info = DepotCatalog.Levels[level];
            int players = host ? Mathf.Max(1, host.PlayerCount) : 1;
            bool showCrew = crew || players > 1 || (host && !string.IsNullOrEmpty(host.JoinCode));
            TopBar("Depot", crew ? null : "Wagons", crew ? null : (UnityEngine.Events.UnityAction)(() => SetMode(Mode.Wagons)), true);

            float cardTop = showCrew ? 110 : 192;
            float shelfHeight = showCrew ? 196 : 256;
            var consist = DepotUi.Panel(stage, GameLanguage.Text("Treinstel"), 24, cardTop, 1040, shelfHeight + 134, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Txt(consist, crew ? GameLanguage.Text("Treinstel") : GameLanguage.Text("Jouw treinstel"), 22, 14, 720, 46, 30, ChaosUI.Paper, true);
            var shelf = DepotUi.Panel(consist, GameLanguage.Text("Perron"), 18, 68, 1004, shelfHeight, DepotUi.Inset);
            ConsistPicture(shelf, loadout, 1004, shelfHeight);
            var train = DepotCatalog.Train(loadout.Train);
            DepotUi.Txt(consist, $"{loadout.Wagons.Count} / {train.MaxWagons} wagons", 22, shelfHeight + 78, 996, 36, 20, ChaosUI.Muted);

            var route = showCrew
                ? DepotUi.Panel(stage, "Route", 24, 460, 1040, 318, DepotUi.PanelFace, DepotUi.Edge)
                : DepotUi.Panel(stage, "Route", 1080, cardTop, 496, shelfHeight + 134, DepotUi.PanelFace, DepotUi.Edge);
            float routeWidth = route.rect.width;
            float photoHeight = showCrew ? 170 : 230;
            RoutePhoto(route, info, 18, 18, routeWidth - 36, photoHeight, true);
            FitTitle(route, info.Name, 22, 28 + photoHeight, routeWidth - 44, 48, 30, 24);
            DepotUi.Txt(route, $"{ServiceStationName(level, false)} → {ServiceStationName(level, true)}",
                22, 80 + photoHeight, routeWidth - 44, 26, 18, ChaosUI.Paper);
            DepotUi.Txt(route, info.Distance, 22, 110 + photoHeight, routeWidth - 44, 26, 16, ChaosUI.Muted);
            if (showCrew) RenderDepartureCrew(players, crew);

            var bottom = BottomBar();
            if (crew) { CrewReady(bottom); return; }
            if (level == 4 && !DepotProgress.OwnsSnowPlow)
                DepotUi.Btn(bottom, GameLanguage.Format($"Sneeuwploeg · {DepotProgress.SnowPlowCost} kaartjes"), 34, 18, 384, 58, ChaosUI.Paper,
                    ConfirmSnowPlow, 20, DepotProgress.CanAfford(DepotProgress.SnowPlowCost), "wrench");
            DepotUi.Btn(bottom, GameLanguage.Text("Start dienst"), 1286, 18, 300, 58, ChaosUI.Gold, () => StartScene(info.Scene), 24, true, "play");
        }

        private void RenderDepartureCrew(int players, bool crew)
        {
            var panel = DepotUi.Panel(stage, "Crew", 1080, 110, 496, 668, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Txt(panel, "Crew", 22, 16, 220, 44, 28, ChaosUI.Paper, true);
            DepotUi.Txt(panel, GameLanguage.Format($"{Mathf.Min(1 + DepotSync.ReadyClients.Count, players)} / {players} klaar"),
                252, 16, 222, 44, 18, ChaosUI.Muted, false, TextAnchor.MiddleRight);
            var ids = new List<ulong>();
            var network = NetworkManager.Singleton;
            if (network && network.IsListening) ids.AddRange(network.ConnectedClientsIds);
            for (int i = 0; i < players && i < PlaygroundHost.Capacity; i++)
            {
                bool isReady = i == 0 || (i < ids.Count && DepotSync.ReadyClients.Contains(ids[i]));
                string name = i == 0 ? (crew ? "Host" : GameLanguage.Text("Jij")) : (i < ids.Count ? DepotSync.PlayerName(ids[i]) : GameLanguage.Format($"Speler {i + 1}"));
                var row = DepotUi.Panel(panel, GameLanguage.Text("Speler"), 22, 74 + i * 66, 452, 56, DepotUi.Background);
                DepotUi.Icon(row, "player", 10, 10, 36);
                DepotUi.Txt(row, name, 56, 0, 260, 56, 18, ChaosUI.Paper, true);
                DepotUi.Chip(row, isReady ? GameLanguage.Text("Klaar") : GameLanguage.Text("Kiest nog"), 440, 12, isReady ? ChaosUI.Green : ChaosUI.Slate,
                    ChaosUI.Paper, isReady ? "ready" : null, 14, 32, true);
            }
        }
        /// <summary>Het hele treinstel naast elkaar op één spoor, loc rechts.</summary>
        private static void ConsistPicture(Transform parent, DepotLoadout loadout, float w, float h)
        {
            var sprites = new List<(string sprite, string label)>();
            for (int i = loadout.Wagons.Count - 1; i >= 0; i--)
            {
                var wagon = DepotCatalog.Wagon(loadout.Wagons[i]);
                sprites.Add((wagon.Sprite, $"{i + 1} · {wagon.Name}"));
            }
            var train = DepotCatalog.Train(loadout.Train);
            sprites.Add((train.Sprite, GameLanguage.Text("Loc · ") + train.Name));
            // Eén schaal voor het hele treinstel (ware verhoudingen), zo groot als past; spoor en namen verticaal gecentreerd.
            float gap = 6f, total = 0f;
            var sizes = new List<float>();
            foreach (var (name, _) in sprites)
            {
                var sprite = Resources.Load<Sprite>("Depot/" + name);
                float width = sprite ? sprite.rect.width : DepotUi.RenderWidth * .8f;
                sizes.Add(width);
                total += width;
            }
            float scale = Mathf.Min((w - 48f - gap * (sprites.Count - 1)) / Mathf.Max(1f, total), DepotUi.VehicleScale(w, h - 96f));
            float vehicleHeight = DepotUi.RenderHeight * scale;
            float x = (w - total * scale - gap * (sprites.Count - 1)) / 2f;
            float trackY = (h - vehicleHeight - 50f) / 2f + vehicleHeight;
            DepotUi.Track(parent, 0, trackY, w);
            for (int i = 0; i < sprites.Count; i++)
            {
                float width = sizes[i] * scale;
                DepotUi.Vehicle(parent, sprites[i].sprite, x, trackY - vehicleHeight, width, vehicleHeight, false, scale);
                var label = DepotUi.Txt(parent, sprites[i].label, x - 6, trackY + 18, width + 12, 40, 14, i == sprites.Count - 1 ? ChaosUI.Paper : ChaosUI.Muted, true, TextAnchor.UpperCenter);
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                x += width + gap;
            }
        }

        // ------------------------------------------------------------------ ontgrendelen

        private void ConfirmSnowPlow()
        {
            modal = () => UnlockDialog(GameLanguage.Text("Sneeuwploeg"), "steam", DepotProgress.SnowPlowCost,
                GameLanguage.Text("De ploeg wordt in level 4 op je loc gezet. Duw losse sneeuw stapvoets opzij."),
                GameLanguage.Text("De handschep op het perron is gratis"), () =>
                {
                    if (!DepotProgress.BuySnowPlow()) return;
                    modal = null;
                    Flash(GameLanguage.Text("Sneeuwploeg gekocht en gemonteerd"));
                });
            Render();
        }

        private void ConfirmTrain(TrainKind kind)
        {
            var info = DepotCatalog.Train(kind);
            modal = () => UnlockDialog(info.Name, info.Sprite, info.Cost, null,
                GameLanguage.Format($"Max. {info.MaxWagons} wagons · snelheid {info.Speed} / 5"), () =>
                {
                    if (DepotProgress.Buy(kind))
                    {
                        modal = null;
                        trainShop = false;
                        ViewTrain(kind);
                        Flash(GameLanguage.Format($"{info.Name} staat in je depot"));
                    }
                });
            Render();
        }

        private void ConfirmWagon(WagonKind kind)
        {
            var info = DepotCatalog.Wagon(kind);
            modal = () => UnlockDialog(info.Name, info.Sprite, info.Cost, null,
                info.Capacity, () =>
                {
                    if (DepotProgress.Buy(kind))
                    {
                        modal = null;
                        wagonShop = false;
                        Flash(GameLanguage.Format($"{info.Name} ontgrendeld voor {DepotCatalog.FormatTickets(info.Cost)} kaartjes"));
                        Render();
                    }
                });
            Render();
        }

        private void UnlockDialog(string name, string sprite, int cost, string note, string facts, UnityEngine.Events.UnityAction confirm)
        {
            var veil = DepotUi.Panel(stage, "Sluier", -400, -200, 2400, 1300, new Color(.08f, .055f, .067f, .72f));
            veil.GetComponent<Image>().raycastTarget = true;
            var dialog = DepotUi.Panel(stage, GameLanguage.Text("Ontgrendelen"), 500, 160, 600, 560, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Icon(dialog, "key", 24, 22, 44);
            DepotUi.Txt(dialog, name + GameLanguage.Text(" kopen?"), 78, 18, 500, 52, 30, ChaosUI.Paper, true);
            DepotUi.Panel(dialog, "Treinvak", 24, 84, 552, 150, DepotUi.Inset);
            DepotUi.Vehicle(dialog, sprite, 60, 100, 480, 110);
            DepotUi.Track(dialog, 24, 214, 552);
            DepotUi.Chip(dialog, facts, 24, 248, ChaosUI.Slate, ChaosUI.Paper, null, 14, 30);
            var sums = DepotUi.Panel(dialog, GameLanguage.Text("Saldo"), 24, 290, 552, 124, DepotUi.Background);
            int balance = DepotProgress.Tickets;
            DepotUi.Txt(sums, GameLanguage.Text("Je saldo"), 18, 10, 300, 30, 17, ChaosUI.Muted);
            DepotUi.Txt(sums, DepotCatalog.FormatTickets(balance), 300, 10, 234, 30, 17, ChaosUI.Paper, true, TextAnchor.MiddleRight);
            DepotUi.Txt(sums, GameLanguage.Text("Prijs"), 18, 44, 300, 30, 17, ChaosUI.Muted);
            DepotUi.Txt(sums, "− " + DepotCatalog.FormatTickets(cost), 300, 44, 234, 30, 17, DepotUi.NegativeText, true, TextAnchor.MiddleRight);
            DepotUi.Panel(sums, "Lijn", 18, 80, 516, 2, DepotUi.Edge);
            DepotUi.Txt(sums, GameLanguage.Text("Daarna over"), 18, 84, 300, 34, 17, ChaosUI.Paper, true);
            DepotUi.Txt(sums, DepotCatalog.FormatTickets(balance - cost), 300, 84, 234, 34, 22, ChaosUI.Gold, true, TextAnchor.MiddleRight);
            if (note != null) DepotUi.Txt(dialog, note, 24, 420, 552, 44, 14, ChaosUI.Muted);
            DepotUi.Btn(dialog, GameLanguage.Text("Annuleren"), 236, 478, 160, 56, ChaosUI.Paper, () => { modal = null; Render(); }, 20);
            DepotUi.Btn(dialog, GameLanguage.Text("Kopen"), 408, 478, 168, 56, ChaosUI.Gold, confirm, 20, true, "ticket");
        }

        private void RenderToast()
        {
            float w = DepotUi.Measure(toast, 16, false) + 64;
            var panel = DepotUi.Panel(stage, "Melding", 800 - w / 2, 92, w, 46, ChaosUI.Paper, ChaosUI.Hex("#BFA58A"));
            DepotUi.Icon(panel, toastWarning ? "warning" : "ready", 8, 7, 32);
            DepotUi.Txt(panel, toast, 48, 0, w - 52, 46, 16, ChaosUI.Ink);
        }
    }
}
