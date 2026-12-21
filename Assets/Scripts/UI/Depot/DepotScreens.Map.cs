using ConductorChaos.Depot;
using ConductorChaos.Stations;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ConductorChaos.UI.Depot
{
    public sealed partial class DepotScreens
    {
        ModelRailway railway;
        RectTransform routeDetails, routeAction;
        Button confirmRoute;
        Text mapHint;
        RectTransform freeRidePicker;
        int lastHostStop;
        readonly Button[] stops = new Button[DepotCatalog.Levels.Length];
        readonly Text[] votes = new Text[DepotCatalog.Levels.Length];

        void RenderLevels()
        {
            TopBar(GameLanguage.Text("Kies je dienst"), IsCrew ? null : GameLanguage.Text("Terug"),
                IsCrew ? null : (UnityEngine.Events.UnityAction)(() => { Hide(); OnBack?.Invoke(); }), false);
            DepotUi.Btn(stage, IsCrew ? "Vrij rijden voorstellen" : "Vrij rijden  ·  Bergland", 568, 14, 410, 48,
                ChaosUI.Gold, () =>
                {
                    if (!DepotSync.OnMap) return;
                    if (IsCrew) DepotSync.Suggest(DepotSync.SuggestExplore, 0);
                    else ShowFreeRidePicker();
                }, 21, Application.CanStreamedLevelBeLoaded(ServiceRun.FirstLevelScene), "route");
            var map = DepotUi.Box(stage, "Modelspoorbaan", 16, 88, 1152, 716);
            railway = map.gameObject.AddComponent<ModelRailway>();
            lastHostStop = DepotSync.LevelIndex;
            railway.Build(lastHostStop);
            for (int i = 0; i < stops.Length; i++)
            {
                int index = i;
                Vector2 pos = ModelRailway.LabelAt(i);
                bool unlocked = DepotSync.CanTravel(i);
                string name = (i == 0 ? "Intro" : i.ToString()) + "  " + ServiceStationName(i,false);
                // Offset the signs at the two switchbacks to keep the approaching train visible.
                float shift = i == 3 ? 61 : i == 4 ? -29 : i == 7 ? 27 : 0;
                var button = DepotUi.Btn(map, name, pos.x-78+shift, pos.y+25, 156, 36,
                    ChaosUI.Paper, () => Visit(index), 17, true, unlocked ? null : "key");
                stops[i] = button;
                if (!unlocked)
                    foreach (var icon in button.GetComponentsInChildren<Image>())
                        if (icon != button.image) icon.color = ChaosUI.Paper;
                // Extend pointer target over the station. Keep one focusable button per stop.
                var hit = DepotUi.Panel(button.transform, "Perron", 14-shift, -91, 128, 91, Color.clear);
                hit.GetComponent<Image>().raycastTarget = true;
                var count = DepotUi.Panel(button.transform, "Voorstellen", 135, -16, 33, 30, ChaosUI.TrainRed);
                votes[i] = DepotUi.Txt(count, "", 0, 0, 33, 30, 18, ChaosUI.Paper, true, TextAnchor.MiddleCenter);
            }
            routeDetails = DepotUi.Box(stage, "Dienst", 1182, 88, 402, 716);
            var bottom = BottomBar();
            mapHint = DepotUi.Txt(bottom, "", 36, 15, 1210, 64, 21, ChaosUI.Paper, true);
            routeAction = DepotUi.Box(bottom, "Vertrek", 1274, 17, 308, 58);
            RefreshMap();
        }

        void Visit(int index)
        {
            if (!DepotSync.OnMap) return;
            selectedLevel = index;
            if (!DepotSync.CanTravel(index)) ChaosSounds.Play(CartoonFoley.Cue.Locked, .36f);
            else if (IsCrew)
            {
                DepotSync.Suggest(DepotSync.SuggestRoute, (byte)index);
                ChaosSounds.Play(CartoonFoley.Cue.Select, .31f);
            }
            else DepotSync.SelectRoute(index);
            dirty = true;
        }

        void RefreshMap()
        {
            if (!DepotSync.OnMap) return;
            int destination = DepotSync.LevelIndex;
            if (destination != lastHostStop)
            {
                selectedLevel = lastHostStop = destination;
                railway.Travel(destination);
            }
            int next = DepotProgress.NextRoute(DepotSync.Completed);
            for (int i = 0; i < stops.Length; i++)
            {
                int count = 0;
                foreach (var vote in DepotSync.Suggestions.Values)
                    if (vote.Type == DepotSync.SuggestRoute && vote.Value == i) count++;
                votes[i].transform.parent.gameObject.SetActive(count != 0);
                votes[i].text = count.ToString();
                bool open = DepotSync.CanTravel(i);
                stops[i].image.color = !open ? ChaosUI.Slate : i == destination ? ChaosUI.Gold :
                    (DepotSync.Completed & (1u << i)) != 0 ? ChaosUI.Green : ChaosUI.Paper;
                stops[i].GetComponentInChildren<Text>().color = open ? ChaosUI.Ink : ChaosUI.Paper;
            }

            DepotUi.Clear(routeDetails);
            DepotUi.Clear(routeAction);
            confirmRoute = null;
            var info = DepotCatalog.Levels[selectedLevel];
            bool available = Application.CanStreamedLevelBeLoaded(info.Scene);
            bool unlocked = DepotSync.CanTravel(selectedLevel);
            var card = DepotUi.Panel(routeDetails, "Dienstkaart", 0, 0, 402, 716, DepotUi.PanelFace, DepotUi.Edge);
            RoutePhoto(card, info, 12, 12, 378, 220, available);
            DepotUi.Chip(card, info.Label, 22, 23, ChaosUI.Paper, ChaosUI.Ink, null, 16, 34);
            LevelStatus(card, selectedLevel, next, available, 380, 23, 15, 34);
            FitTitle(card, info.Name, 22, 246, 358, 45, 31, 21);
            string from = ServiceStationName(selectedLevel, false), to = ServiceStationName(selectedLevel, true);
            FitLine(card, string.IsNullOrEmpty(to) ? from : from + "  -  " + to, 22, 293, 358, 32, 20, ChaosUI.Paper);
            DepotUi.Txt(card, GameLanguage.Text("Moeilijkheid"), 22, 350, 169, 30, 17, ChaosUI.Muted);
            DepotUi.Segments(card, 184, 358, 190, 13, info.Difficulty, stops.Length);
            DepotUi.Txt(card, info.Summary, 22, 399, 358, 116, 19, ChaosUI.Paper, false, TextAnchor.UpperLeft);
            DepotUi.Txt(card, info.Distance, 22, 524, 358, 35, 18, ChaosUI.Muted);
            int best = DepotProgress.BestElapsed(selectedLevel);
            if (best >= 0 && selectedLevel != 0)
                DepotUi.Txt(card, DepotProgress.MedalName(DepotProgress.BestMedal(selectedLevel)) + "   ·   " + GameLanguage.Text("Beste tijd") + "  " + DepotUi.Time(best), 22, 563, 358, 32, 18, ChaosUI.Gold);
            var footer = DepotUi.Panel(card, "Status", 14, 618, 374, 84, DepotUi.Background);
            string status = !available ? GameLanguage.Text("Niet in deze build") :
                !unlocked ? GameLanguage.Text("Voltooi eerst") + "  " + DepotCatalog.Levels[next].Label :
                IsCrew ? GameLanguage.Text("De host kiest de dienst.") :
                info.Index == 1 ? GameLanguage.Text("Depot vanaf level 2") :
                GameLanguage.Text("Volgende halte") + "  " + from;
            DepotUi.Txt(footer, status, 16, 6, 342, 72, 19, unlocked ? ChaosUI.Paper : ChaosUI.Gold, true, TextAnchor.MiddleCenter);

            mapHint.text = IsCrew ? GameLanguage.Text("Kies een station om het voor te stellen. De host bestuurt de trein.") :
                GameLanguage.Text("Kies een station op de kaart.");
            if (!IsCrew && DepotSync.Suggestions.Count > 0)
            {
                var proposal = new System.Text.StringBuilder(GameLanguage.Text("Voorstel") + "   ");
                foreach (var vote in DepotSync.Suggestions.Values)
                {
                    if (vote.Type == DepotSync.SuggestExplore)
                    {
                        proposal.Append(DepotSync.PlayerName(vote.Client)).Append("  /  ").Append(GameLanguage.Text("Vrij rijden")).Append("     ");
                        continue;
                    }
                    if (vote.Type != DepotSync.SuggestRoute) continue;
                    proposal.Append(DepotSync.PlayerName(vote.Client)).Append("  /  ")
                        .Append(ServiceStationName(vote.Value, false)).Append("      ");
                }
                mapHint.text = proposal.ToString();
                mapHint.resizeTextForBestFit = true;
                mapHint.resizeTextMinSize = 14;
                mapHint.resizeTextMaxSize = 21;
            }
            if (!IsCrew && unlocked && selectedLevel == destination)
            {
                string label = info.CanChooseLoadout ? "Naar het depot" : selectedLevel == 0 ? "Start oefenrit" : "Start dienst";
                confirmRoute = DepotUi.Btn(routeAction, GameLanguage.Text(label), 0, 0, 308, 58, ChaosUI.Gold, ConfirmRoute, 23, true, "play");
            }
            else if (IsCrew)
                DepotUi.Txt(routeAction, "Host   /   " + ServiceStationName(destination, false), 0, 0, 308, 58, 20, ChaosUI.Gold, true, TextAnchor.MiddleRight);
            else DepotUi.Btn(routeAction, GameLanguage.Text("Terug naar de trein"), 0, 0, 308, 58, ChaosUI.Paper, () => Visit(destination), 20);
        }

        /// <summary>Host: vóór vrij rijden een loc kiezen. Elke loc mag mee, ook een die nog niet gekocht is.</summary>
        void ShowFreeRidePicker()
        {
            CloseFreeRidePicker();
            var veil = DepotUi.Panel(stage, "Sluier vrij rijden", -400, -200, 2400, 1300, new Color(.08f, .055f, .067f, .72f));
            veil.GetComponent<Image>().raycastTarget = true;
            freeRidePicker = veil;
            var dialog = DepotUi.Panel(veil, "Vrij rijden", 570, 380, 1260, 500, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Icon(dialog, "route", 24, 22, 44);
            DepotUi.Txt(dialog, GameLanguage.Text("Kies je trein voor het Bergland"), 78, 18, 1150, 52, 30, ChaosUI.Paper, true);
            DepotUi.Txt(dialog, GameLanguage.Text("Alle treinen zijn beschikbaar. Je krijgt automatisch drie bijpassende wagons."), 24, 74, 1212, 30, 17, ChaosUI.Muted);
            Button first = null;
            for (int i = 0; i < DepotCatalog.Trains.Length; i++)
            {
                var train = DepotCatalog.Trains[i];
                var kind = train.Kind;
                var card = DepotUi.Panel(dialog, GameLanguage.Text("Trein ") + train.Name, 24 + i * 307, 116, 291, 290, DepotUi.Inset, DepotUi.Edge);
                DepotUi.Vehicle(card, train.Sprite, 14, 8, 263, 115);
                var wagons = DepotLoadout.FreeRideWagons(kind);
                for (int j = 0; j < wagons.Length; j++)
                    DepotUi.Vehicle(card, DepotCatalog.Wagon(wagons[j]).Sprite, 9 + j * 92, 136, 89, 55);
                DepotUi.Track(card, 0, 196, 291);
                var pick = DepotUi.Btn(card, train.Name, 12, 222, 267, 56, ChaosUI.Gold, () => StartFreeRide(kind), 20, true, "play");
                if (!first) first = pick;
            }
            DepotUi.Btn(dialog, GameLanguage.Text("Annuleren"), 1076, 424, 160, 56, ChaosUI.Paper, CloseFreeRidePicker, 20);
            if (EventSystem.current && first) EventSystem.current.SetSelectedGameObject(first.gameObject);
        }

        void CloseFreeRidePicker()
        {
            if (freeRidePicker) Destroy(freeRidePicker.gameObject);
            freeRidePicker = null;
        }

        void StartFreeRide(TrainKind train)
        {
            CloseFreeRidePicker();
            if (IsCrew || !DepotSync.OnMap) return;
            DepotLoadout.StartFreeRide(train);
            StartScene(HighlandRoute.Destination);
        }

        void UpdateMapControls()
        {
            if (confirmRoute && confirmRoute.interactable == railway.Moving) confirmRoute.interactable = !railway.Moving;
            var events = EventSystem.current;
            if (!events) return;
            var focus = events.currentSelectedGameObject;
            if (!focus || !focus.activeInHierarchy || !focus.transform.IsChildOf(stage))
                events.SetSelectedGameObject(stops[selectedLevel].gameObject);
        }

        void ConfirmRoute()
        {
            if (IsCrew || !DepotSync.OnMap || railway.Moving || selectedLevel != DepotSync.LevelIndex ||
                !DepotSync.CanTravel(selectedLevel)) return;
            var info = DepotCatalog.Levels[selectedLevel];
            if (info.CanChooseLoadout) ShowDepot(info.Index, false);
            else StartScene(info.Scene);
        }
    }
}
