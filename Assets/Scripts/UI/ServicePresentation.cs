using ConductorChaos.Depot;
using ConductorChaos.Nature;
using ConductorChaos.Playground;
using ConductorChaos.Stations;
using ConductorChaos.UI.Depot;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ConductorChaos.UI
{
    internal sealed class ServicePresentation
    {
        private readonly GameObject modal, hud, warningPanel;
        private readonly Text warningText;
        private readonly DepotResults results;
        private readonly ObjectiveCard objectiveCard;
        private readonly System.Collections.Generic.List<ObjectiveCard.Row> rows = new();
        private readonly PlaygroundHost host;
        private ServiceRun rewardedRun;
        private RunReward reward;
        /// <summary>Host na een gehaalde dienst: open het depot voor het volgende level.</summary>
        internal System.Action<int> OpenDepot;
        private readonly Text engineMeters;
        private readonly Image modalBadge, boilerFace;
        private readonly RectTransform taskPanel;
        private readonly Text taskHeader, tipsHeader, duration, boardClock;
        private readonly Image boardBar;
        private readonly RectTransform directions, directionArrow;
        private readonly Text destination;
        private readonly Text[] tasks = new Text[8];
        private readonly Image[] symbols = new Image[8];
        private readonly Text kicker, heading, detail, route, actionText, waitText;
        private readonly Button advance, leave;
        private float nextUpdate;
        private ServiceRun weatherWarningRun;
        private float weatherWarningUntil;

        private static Vector2 V(float x, float y) => new(x, y);

        internal ServicePresentation(Transform parent, PlaygroundHost host)
        {
            var overlay = ChaosUI.MakeCanvas(parent, "Dienstbriefing en resultaat", true);
            overlay.sortingOrder = 50;
            var scrim = ChaosUI.Dark;
            scrim.a = .52f;
            ChaosUI.Panel(overlay.transform, "Scrim", V(0, 0), V(1, 1), scrim);
            var stage = ChaosUI.Rect(overlay.transform, "Dienstcompositie", V(0, 0), V(1, 1), Vector2.zero, Vector2.zero);
            var fit = stage.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            var card = ChaosUI.MenuPanel(stage, "Dienstkaart", V(.145f, .095f), V(.855f, .905f));
            var badge = ChaosUI.Panel(card, "Sectie", V(.045f, .865f), V(.56f, .955f), ChaosUI.Paper);
            modalBadge = badge.GetComponent<Image>();
            kicker = Label(badge, "Sectie", 21, ChaosUI.Ink, V(.03f, 0), V(.97f, 1));
            heading = Label(card, "Titel", 38, ChaosUI.Paper, V(.04f, .755f), V(.94f, .86f));
            route = Label(card, "Route", 20, ChaosUI.GoldLight, V(.04f, .69f), V(.95f, .763f));
            var clock = ChaosUI.Panel(card, "Ritduur", V(.71f, .865f), V(.955f, .955f), ChaosUI.Dark);
            ChaosUISpriteCatalog.Add(clock, "Meter", "speed-gauge", V(.045f,.17f), V(.235f,.83f), ChaosUI.Gold);
            duration = Label(clock, "Tijd", 25, ChaosUI.Gold, V(.23f,0), V(1,1));
            duration.alignment = TextAnchor.MiddleCenter;
            duration.resizeTextForBestFit = true;
            duration.resizeTextMinSize = 15;
            duration.resizeTextMaxSize = 25;
            route.resizeTextForBestFit = true;
            route.resizeTextMinSize = 14;
            route.resizeTextMaxSize = 20;
            taskPanel = ChaosUI.Panel(card, "Dienstlijst", V(.045f,.203f), V(.485f,.675f), ChaosUI.Paper);
            taskHeader = Label(taskPanel, "Opdrachten", 19, ChaosUI.TrainRedDark, V(.035f,.84f), V(.97f,.99f));
            for (int i = 0; i < tasks.Length; i++)
            {
                symbols[i] = ChaosUI.Rect(taskPanel, "Pictogram", V(0,0), V(1,1), Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
                symbols[i].preserveAspect = true;
                symbols[i].raycastTarget = false;
                tasks[i] = Label(taskPanel, "Taak", 20, ChaosUI.Ink, V(0,0), V(1,1));
                tasks[i].resizeTextForBestFit = true;
                tasks[i].resizeTextMinSize = 14;
                tasks[i].resizeTextMaxSize = 20;
            }
            var paper = ChaosUI.Panel(card, "Ritinfo", V(.5f,.203f), V(.955f,.675f), ChaosUI.Dark);
            tipsHeader = Label(paper, "Onderweg", 19, ChaosUI.Gold, V(.035f,.84f), V(.97f,.99f));
            detail = Label(paper, "Details", 21, ChaosUI.Paper, V(.035f,.04f), V(.965f,.83f), FontStyle.Normal);
            detail.alignment = TextAnchor.UpperLeft;
            detail.resizeTextForBestFit = true;
            detail.resizeTextMinSize = 14;
            detail.resizeTextMaxSize = 21;
            advance = ChaosUI.Action(card, GameLanguage.Text("Verder"), GameLanguage.Text("Verder"), V(.045f, .045f), V(.59f, .165f),
                ChaosUI.Gold, ChaosUI.Ink, () => ServiceRun.Active?.Continue(), 25, iconKey: "play");
            actionText = advance.GetComponentInChildren<Text>();
            leave = ChaosUI.Action(card, "Verlaten", "Terug naar menu", V(.615f, .045f), V(.955f, .165f),
                ChaosUI.Paper, ChaosUI.Ink, () => host?.Leave(), 19, iconKey: "back");
            waitText = Label(card, "Wachten", 17, ChaosUI.Muted, V(.055f, .065f), V(.59f, .19f));
            modal = overlay.gameObject;
            modal.SetActive(false);

            var inGame = ChaosUI.MakeCanvas(parent, "Dienst-HUD", false);
            inGame.sortingOrder = 22;
            // Linksboven: compacte opdrachtkaart met rode kop, klok, volgende stap en afvinklijst (#239).
            objectiveCard = new ObjectiveCard(inGame.transform);
            directions = ChaosUI.Panel(inGame.transform, "Route naar perron 1", V(.41f, .055f), V(.59f, .125f), ChaosUI.Navy, 2, ChaosUI.Gold);
            directionArrow = ChaosUIIcon.Add(directions, "Richting", ChaosUIIcon.Symbol.Direction,
                V(.025f,.08f), V(.215f,.92f), ChaosUI.Gold).rectTransform;
            destination = Label(directions, "Bestemming", 20, ChaosUI.Paper, V(.21f,0), V(1,1));
            directions.gameObject.SetActive(false);
            // Rechtsboven: hooguit één waarschuwing tegelijk.
            var warning = ChaosUI.Panel(inGame.transform, "Waarschuwing", V(.66f, .895f), V(.985f, .975f), ChaosUI.TrainRed, 2, ChaosUI.TrainRedDark);
            ChaosUISpriteCatalog.Add(warning, "Waarschuwingsicoon", "warning", V(.02f, .12f), V(.13f, .88f), Color.white);
            warningText = ChaosUI.Label(warning, "Melding", "", 17, DepotUi.RedText, TextAnchor.MiddleLeft, FontStyle.Bold, V(.14f, .04f), V(.98f, .96f));
            warningText.resizeTextForBestFit = true;
            warningText.resizeTextMinSize = 11;
            warningText.resizeTextMaxSize = 17;
            warningPanel = warning.gameObject;
            warningPanel.SetActive(false);
            var boiler = ChaosUI.Panel(inGame.transform, "Ketel en kolen", V(.80f, .835f), V(.985f, .885f),
                ChaosUI.Dark, 2, DepotUi.Edge);
            boilerFace = boiler.GetChild(0).GetComponent<Image>();
            var countdown = ChaosUI.Panel(inGame.transform, "Dienstbord", V(.365f,.87f), V(.635f,.96f), ChaosUI.Dark);
            boardClock = Label(countdown, "Sluiting", 21, ChaosUI.Paper, V(.02f,.16f), V(.98f,1));
            boardClock.alignment = TextAnchor.MiddleCenter;
            boardBar = ChaosUI.Panel(countdown, "Leestijd", V(.04f,.08f), V(.96f,.15f), ChaosUI.Gold).GetComponent<Image>();
            countdown.gameObject.SetActive(false);
            engineMeters = ChaosUI.Label(boiler, "Ketel en kolen", "", 17, ChaosUI.Paper, TextAnchor.MiddleCenter);
            boiler.gameObject.SetActive(false);
            hud = inGame.gameObject;
            hud.SetActive(false);
            results = new DepotResults(parent);
            this.host = host;
        }

        internal static bool IsModal(PlaygroundHost host, ServiceRun run) => host &&
            (host.Phase == PlaygroundHost.SessionPhase.Loading ||
             host.Phase == PlaygroundHost.SessionPhase.Playing && run &&
             run.Phase is ServiceRun.RunPhase.Briefing or ServiceRun.RunPhase.Won or ServiceRun.RunPhase.Failed);

        internal void Present(PlaygroundHost host, ServiceRun run, bool showModal, bool showHud, bool depotOpen = false)
        {
            bool won = run && host && host.Phase == PlaygroundHost.SessionPhase.Playing && run.Phase == ServiceRun.RunPhase.Won;
            if (won && rewardedRun != run) Reward(run);
            if (!won) rewardedRun = null;
            if (won && showModal && !depotOpen)
            {
                if (!results.Visible) ShowResults(host, run);
                showModal = false;
            }
            else results.Hide();
            if (depotOpen) showModal = false;
            bool modalChanged = modal.activeSelf != showModal;
            bool hudChanged = hud.activeSelf != showHud;
            if (modalChanged) modal.SetActive(showModal);
            if (hudChanged) hud.SetActive(showHud);
            if (!showModal && !showHud) return;

            if (!modalChanged && !hudChanged && Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + .10f;
            if (showModal)
            {
                PresentModal(host, run);
                if (EventSystem.current && !EventSystem.current.currentSelectedGameObject)
                    EventSystem.current.SetSelectedGameObject(advance.isActiveAndEnabled && advance.interactable
                        ? advance.gameObject : leave.gameObject);
            }
            if (showHud) PresentHud(run);
        }

        // ---------------------------------------------------------------- resultaat en kaartjes (#239)

        private void Reward(ServiceRun run)
        {
            rewardedRun = run;
            var level = DepotCatalog.LevelForScene(run.gameObject.scene.name);
            int done = 0;
            if (run.Introduction) done = 0;
            else if (run.CombinesObjectives)
            {
                foreach (var objective in run.ActiveObjectives) if (run.ProgressOf(objective) >= objective.Target) done++;
            }
            else if (run.Objective && run.Progress >= run.Objective.Target) done = 1;
            bool repaired = run.Train && !run.Train.SteamPipeBroken;
            if (run.Train)
                foreach (var point in run.Train.GetComponentsInChildren<Track.RepairPoint>())
                    if (point.IsSpawned && point.IsBroken) repaired = false;
            if (run.Train)
                foreach (var wagon in run.Train.CoupledWagons)
                    if (wagon)
                        foreach (var point in wagon.GetComponentsInChildren<Track.RepairPoint>())
                            if (point.IsSpawned && point.IsBroken) repaired = false;
            reward = DepotProgress.AwardWin(level != null ? level.Index : 0, run.TimeLeft, run.MusicDuration, done, repaired,
                run.BonusPassengers, run.BonusPost, run.DeliveredAnimals, ServiceAnimalTransport.TicketsPerAnimal(run.OfferedAnimals),
                run.PassengerHelpBonus, run.ChaosCoffee, run.ChaosGoats, run.ChaosFires);
        }

        private void ShowResults(PlaygroundHost host, ServiceRun run)
        {
            if (reward == null) return;
            var level = DepotCatalog.LevelForScene(run.gameObject.scene.name) ?? DepotCatalog.Levels[0];
            string next = ServiceRun.NextScene(run.gameObject.scene.name);
            var nextLevel = next != null && Application.CanStreamedLevelBeLoaded(next) ? DepotCatalog.LevelForScene(next) : null;
            if (host.IsHost && nextLevel != null && !DepotProgress.RouteUnlocked(nextLevel.Index, DepotProgress.CompletedRoutes()))
                nextLevel = null;
            string scene = run.gameObject.scene.name;
            results.Show(reward, level, run.Departure ? run.Departure.StationName : "", run.Arrival && !run.Introduction ? run.Arrival.StationName : "",
                host.PlayerCount, host.IsHost, nextLevel != null ? nextLevel.Index : -1,
                () => { if (nextLevel != null) OpenDepot?.Invoke(nextLevel.Index); },
                () => host.LoadServiceScene(scene),
                () => host.Leave());
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        }

        private void PresentModal(PlaygroundHost host, ServiceRun run)
        {
            bool loading = host.Phase == PlaygroundHost.SessionPhase.Loading || !run;
            bool briefing = !loading && run.Phase == ServiceRun.RunPhase.Briefing;
            bool won = !loading && run.Phase == ServiceRun.RunPhase.Won;
            bool intro = !loading && run.Introduction;
            modalBadge.color = loading || briefing ? ChaosUI.Paper : won ? ChaosUI.Green : ChaosUI.TrainRed;
            kicker.color = !loading && !briefing && !won ? ChaosUI.Paper : ChaosUI.Ink;
            kicker.text = loading ? GameLanguage.Text("SAMEN OP REIS") : briefing ? "BRIEFING  /  " + (intro ? GameLanguage.Text("HOOFDSTATION") : run.LevelLabel) :
                won ? GameLanguage.Text("DIENST GESLAAGD") : GameLanguage.Text("DIENST AFGEBROKEN");
            heading.text = loading ? GameLanguage.Text("Even geduld…") : briefing && intro ? GameLanguage.Text("Je eerste werkdag") :
                briefing ? (run.CombinesObjectives ? DepotCatalog.LevelForScene(run.gameObject.scene.name)?.Name ?? GameLanguage.Text("Dienst") : run.Objective?.Title ?? GameLanguage.Text("Eerste dienst")) :
                won ? GameLanguage.Text("Goed gewerkt, conducteurs!") :
                run.OffTrack ? GameLanguage.Text("De trein is ontspoord") : run.LostForForbiddenFreight ? GameLanguage.Text("Verboden vracht meegenomen") : GameLanguage.Text("Aangekomen buiten de bronstijd");
            route.text = loading ? GameLanguage.Text("De crew laadt dezelfde scène.") : intro ? GameLanguage.Format($"{run.Departure.StationName}  ·  Oefenrit zonder tijdslimiet") :
                $"{run.Departure.StationName}   →   {run.Arrival.StationName}";
            taskPanel.gameObject.SetActive(briefing);
            duration.transform.parent.gameObject.SetActive(briefing);
            detail.transform.parent.GetComponent<RectTransform>().anchorMin = V(briefing ? .5f : .045f, .203f);
            tipsHeader.text = loading ? GameLanguage.Text("Even geduld…") : GameLanguage.Text("Ritinfo");
            if (briefing)
            {
                int bronze = run.TimeLimit(host.PlayerCount);
                duration.text = intro ? GameLanguage.Text("Vrij") : DepotProgress.MedalName(1) + "  " + FormatTime(bronze);
                if (!intro)
                {
                    route.text += "     ·     " + DepotProgress.MedalName(3) + " " + FormatTime(DepotProgress.MedalLimit(bronze, 3)) +
                        "     ·     " + DepotProgress.MedalName(2) + " " + FormatTime(DepotProgress.MedalLimit(bronze, 2));
                    tipsHeader.text = GameLanguage.Text("Haal brons om verder te gaan");
                }
                taskHeader.text = GameLanguage.Text("Opdrachten");
                int count = intro ? 4 : run.ActiveObjectives.Count;
                for (int i = 0; i < tasks.Length; i++)
                {
                    bool visible = i < count;
                    tasks[i].gameObject.SetActive(visible);
                    symbols[i].gameObject.SetActive(visible);
                    if (!visible) continue;
                    var objective = intro ? null : run.ActiveObjectives[i];
                    var (title, icon) = intro ? i switch
                    {
                        0 => (GameLanguage.Text("Breng de koffer naar het vak"), "suitcase"),
                        1 => (GameLanguage.Text("Knip een kaartje"), "ticket"),
                        2 => (GameLanguage.Text("Bedien de deur en de bel"), "door"),
                        _ => (GameLanguage.Text("Rijd 10 meter en stop"), "train")
                    } : (objective is ServiceTickets ? GameLanguage.Text("Controleer en laat instappen") : objective.Title, objective.Icon);
                    tasks[i].text = title;
                    var sprite = ChaosUISpriteCatalog.Find(objective switch
                    {
                        ServiceTickets => "ticket",
                        ServiceSwitchRoute => "controls",
                        ServiceTrackRepair => "wrench",
                        ServiceCargo { Target: 1 } => "suitcase",
                        ServiceCargo => "train",
                        ServiceEscort => "player",
                        _ => icon
                    });
                    symbols[i].sprite = sprite ? sprite : ChaosUISpriteCatalog.Find("route");
                    float y = .82f - (i + .5f) * Mathf.Min(.215f, .8f / count);
                    symbols[i].rectTransform.anchorMin = V(.045f, y - .045f);
                    symbols[i].rectTransform.anchorMax = V(.121f, y + .045f);
                    tasks[i].rectTransform.anchorMin = V(.13f, y - .05f);
                    tasks[i].rectTransform.anchorMax = V(.99f, y + .05f);
                }
                detail.text = intro ? GameLanguage.Text("Draai je op de blauwe mat om. Loop door de brede boog de hal in en volg de pijl naar perron 1. Eén speler kan de oefening voor de hele crew afronden.")
                    : BriefingNotes(run);
            }
            else detail.text = loading ? GameLanguage.Format($"Verbonden crew  ·  {host.PlayerCount}") :
                intro ? GameLanguage.Text("Start de training opnieuw.") :
                GameLanguage.Format($"Opdrachten   {run.Progress}/{run.TotalTarget}") + "\n" +
                GameLanguage.Text("Rittijd") + "   " + FormatTime(run.ElapsedSeconds) + "     ·     " +
                DepotProgress.MedalName(1) + "   " + FormatTime(run.MusicDuration) +
                (run.Overtime && !run.OffTrack && !run.LostForForbiddenFreight
                    ? "\n" + GameLanguage.Text("Probeer opnieuw en haal minstens brons om verder te gaan.") : "");
            advance.gameObject.SetActive(!loading && host.IsHost);
            advance.interactable = !loading && run.CanContinue;
            string next = won ? ServiceRun.NextScene(run.gameObject.scene.name) : null;
            bool hasNext = next != null && Application.CanStreamedLevelBeLoaded(next);
            actionText.text = briefing ? (intro ? GameLanguage.Text("Begin training") : GameLanguage.Text("Begin dienst")) :
                hasNext ? (next == ServiceRun.FirstLevelScene ? GameLanguage.Text("Naar level 1") : next == ServiceRun.SecondLevelScene ? GameLanguage.Text("Naar level 2") :
                    next == ServiceRun.ThirdLevelScene ? GameLanguage.Text("Naar level 3") : next == ServiceRun.FourthLevelScene ? GameLanguage.Text("Naar level 4") : next == ServiceRun.FifthLevelScene ? GameLanguage.Text("Naar level 5") :
                    next == ServiceRun.SixthLevelScene ? GameLanguage.Text("Naar level 6") : next == ServiceRun.SeventhLevelScene ? GameLanguage.Text("Naar level 7") : GameLanguage.Text("Volgende dienst")) :
                GameLanguage.Text("Opnieuw spelen");
            waitText.text = loading ? GameLanguage.Text("Wachten op de crew…") : GameLanguage.Text("Wachten op de host…");
            waitText.gameObject.SetActive(!advance.gameObject.activeSelf);
            leave.gameObject.SetActive(true);
        }

        private static string AnimalBriefing(ServiceRun run)
        {
            int count = run.OfferedAnimals;
            string animals = run.OfferedSpecies switch
            {
                ServiceAnimalTransport.Species.Cow => count == 1 ? GameLanguage.Text("1 koe") : GameLanguage.Format($"{count} koeien"),
                ServiceAnimalTransport.Species.Sheep => count == 1 ? GameLanguage.Text("1 schaap") : GameLanguage.Format($"{count} schapen"),
                _ => count == 1 ? GameLanguage.Text("1 bizonkalf") : GameLanguage.Format($"{count} bizonkalveren")
            };
            int tickets = ServiceAnimalTransport.TicketsPerAnimal(count);
            return run.OfferedSpecies switch
            {
                ServiceAnimalTransport.Species.Cow => GameLanguage.Format($"Bonus · Breng {animals} naar {run.Arrival.StationName}. +{tickets} per dier."),
                ServiceAnimalTransport.Species.Sheep => GameLanguage.Format($"Bonus · Zet {animals} op de trein. +{tickets} per afgeleverd dier."),
                _ => GameLanguage.Format($"Bonus · Vervoer {animals} veilig naar {run.Arrival.StationName}. +{tickets} per dier.")
            };
        }

        private string WalkingHint(ServiceRun run)
        {
            // Grand Whistleton: the crew wing opens into the hall at z=18.
            // Pass between the café tables and the kiosk before aiming for the arch at x=5.6.
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
            {
                if (!player || !player.IsOwner) continue;
                Transform station = run.Departure.transform;
                Vector3 p = station.InverseTransformPoint(player.transform.position);
                bool inWing = p.x > 11.6f && p.z > 9f;
                bool atExit = p.z < 10f;
                Vector3 point = inWing && (p.z < 15f || p.z > 21f) ? new Vector3(14f, 0, 18f)
                    : inWing ? new Vector3(8f, 0, 18f)
                    : p.z > 15f && p.x > 8f ? new Vector3(7.5f, 0, 17.8f)
                    : p.z > 11.5f ? new Vector3(5.6f, 0, 11f)
                    : new Vector3(5.6f, 0, 4f);
                Vector3 delta = station.TransformPoint(point) - player.transform.position;
                var camera = Camera.main;
                Vector3 forward = camera ? camera.transform.forward : player.transform.forward;
                forward.y = delta.y = 0;
                float angle = Vector3.SignedAngle(forward, delta, Vector3.up);
                directionArrow.localRotation = Quaternion.Euler(0, 0, 90f - angle);
                directions.gameObject.SetActive(true);
                destination.text = GameLanguage.Text(inWing ? "Stationshal" : "Perron 1");
                if (inWing) return GameLanguage.Text(Mathf.Abs(angle) > 120f
                    ? "Draai je om. Loop door de brede boog naar de stationshal."
                    : "Loop door de brede boog naar de stationshal.");
                return GameLanguage.Text(atExit ? "Loop naar de rode trein op perron 1." : "Volg de pijl door de hal naar de borden PERRONS.");
            }
            return GameLanguage.Text("Volg de pijl naar perron 1.");
        }

        private void PresentHud(ServiceRun run)
        {
            if (!run.Introduction || run.CurrentLesson != ServiceRun.Lesson.Walk) directions.gameObject.SetActive(false);
            int remaining = run.BoardSeconds;
            boardClock.transform.parent.gameObject.SetActive(remaining > 0);
            if (remaining > 0)
            {
                boardClock.text = GameLanguage.Format($"Dienstbord sluit over {remaining} s");
                boardBar.rectTransform.anchorMax = V(.04f + .92f * run.BoardFraction, .15f);
            }
            if (run.Exploring && run.Highlands != null)
            {
                engineMeters.transform.parent.gameObject.SetActive(false);
                warningPanel.SetActive(false);
                rows.Clear();
                var world = run.Highlands;
                objectiveCard.Show(GameLanguage.Text("Bergland"), "route", world.Score, false, world.Guidance(run.Train), rows);
                return;
            }
            bool showEngine = false, byFiller = false;
            if (run.Train && (run.Train.HasCoalFurnace || run.Train.HasDieselTank))
                foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                {
                    if (!player || !player.IsOwner) continue;
                    Vector3 position = player.transform.position;
                    bool inCabin = run.Train.TryGetCabin(position, .12f, out _);
                    byFiller = !inCabin && run.Train.HasDieselTank && run.Train.NearDieselFiller(position);
                    showEngine = inCabin || byFiller;
                    break;
                }
            engineMeters.transform.parent.gameObject.SetActive(showEngine);
            if (showEngine)
            {
                boilerFace.color = run.Train.InRedZone ? ChaosUI.TrainRedDark : ChaosUI.Dark;
                int fuel = Mathf.RoundToInt(run.Train.FuelFraction * 100f);
                engineMeters.text = run.Train.HasDieselTank ? $"Diesel {fuel}%"
                    : GameLanguage.Format($"Kolen {fuel}%   ·   Hitte {Mathf.RoundToInt(run.Train.HeatFraction * 100f)}%");
                if (byFiller) engineMeters.text += "\n" + GameLanguage.Text("Houd de tuit bij de gele dop.");
            }
            rows.Clear();
            if (run.Introduction)
            {
                string lesson = run.CurrentLesson switch
                {
                    ServiceRun.Lesson.Walk => WalkingHint(run),
                    ServiceRun.Lesson.Carry => GameLanguage.Text("Klik om de koffer te pakken. Klik met dezelfde knop om hem in het vak los te laten."),
                    ServiceRun.Lesson.Ticket => GameLanguage.Text("Klik om de tang te pakken. Raak het kaartje met de bek en knijp met de andere muisknop."),
                    ServiceRun.Lesson.OpenDoor => GameLanguage.Text("Grijp de handgreep en schuif de deur open."),
                    ServiceRun.Lesson.CloseDoor => GameLanguage.Text("Schuif de deur weer dicht."),
                    ServiceRun.Lesson.Power => GameLanguage.Text("Druk in de cabine op de startknop."),
                    ServiceRun.Lesson.Bell => GameLanguage.Text("Druk de gele belknop op het perron omlaag."),
                    ServiceRun.Lesson.Drive when !run.DoorsClosed => GameLanguage.Text("De deur staat nog open. Schuif hem dicht."),
                    ServiceRun.Lesson.Drive when !run.PowerOn => GameLanguage.Text("Druk in de cabine op de startknop."),
                    ServiceRun.Lesson.Drive when run.Progress >= ServiceRun.TrainingDistance => GameLanguage.Text("Zet de hendel in het midden en kom tot stilstand."),
                    _ => GameLanguage.Format($"Rijd vooruit. ({run.Progress}/{ServiceRun.TrainingDistance} m)")
                };
                string lessonIcon = run.CurrentLesson switch
                {
                    ServiceRun.Lesson.Carry => "suitcase",
                    ServiceRun.Lesson.Ticket => "ticket",
                    ServiceRun.Lesson.OpenDoor or ServiceRun.Lesson.CloseDoor => "door",
                    ServiceRun.Lesson.Power => "play",
                    _ => "train"
                };
                objectiveCard.Show(GameLanguage.Format($"Oefening {(int)run.CurrentLesson + 1}"), lessonIcon, GameLanguage.Text("Vrij"), false, lesson, rows);
                if (warningPanel.activeSelf) warningPanel.SetActive(false);
                return;
            }

            string warning = run.SteamWarning ?? (ServiceIncidents.Active ? ServiceIncidents.Active.Warning : null) ?? SuitcaseWarning(run) ??
                             ColdWarning() ?? BreakdownNotice.For(run) ?? run.TripletsNotice ?? WeatherWarning(run) ?? StopNotice(run);
            if (warningPanel.activeSelf != (warning != null)) warningPanel.SetActive(warning != null);
            if (warning != null) warningText.text = warning;
            foreach (var objective in run.ActiveObjectives)
                if (objective is ServiceTickets)
                    rows.Add(new ObjectiveCard.Row(GameLanguage.Text("Reizigers aan boord"), Mathf.Max(0, run.AboardOf(objective)), objective.Target));
                else rows.Add(new ObjectiveCard.Row(objective is ServiceWaterDelivery ? $"{objective.Title} · {run.WaterPercent}% / 40%" : objective.Title,
                    run.ProgressOf(objective), objective.Target));
            string icon = run.Objective ? run.Objective.Icon : "route";
            if (!ChaosUISpriteCatalog.Find(icon)) icon = "route";
            string step = run.CombinesObjectives ? CombinedStep(run) : NextServiceStep(run);
            if (run.WaitingForBoarding)
                foreach (var task in run.ActiveObjectives)
                    if (task is ServiceTickets && Done(run, task) && run.AboardOf(task) < task.Target)
                        step = run.Phase == ServiceRun.RunPhase.Departure
                            ? GameLanguage.Text("Houd de deur open voor de reizigers.") + Count(Mathf.Max(0, run.AboardOf(task)), task.Target)
                            : GameLanguage.Text("Help de reizigers terug aan boord.");
            int elapsed = run.ElapsedSeconds;
            string clock = run.TimerRunning
                ? DepotProgress.MedalName(DepotProgress.MedalFor(elapsed, run.MusicDuration)) + "  " + FormatTime(elapsed)
                : GameLanguage.Text("Klaar?");
            objectiveCard.Show(run.LevelLabel, icon, clock, run.Overtime, step, rows);
        }

        private string WeatherWarning(ServiceRun run)
        {
            var weather = LevelWeather.Active;
            if (!weather || !weather.AffectsRails) return null;
            if (weatherWarningRun != run)
            {
                weatherWarningRun = run;
                weatherWarningUntil = Time.unscaledTime + 5f;
            }
            if (Time.unscaledTime >= weatherWarningUntil) return null;
            return weather.IsStorm ? GameLanguage.Text("Onweer · rem eerder op nat spoor")
                : GameLanguage.Text("Natte rails · rem eerder");
        }

        private static string StopNotice(ServiceRun run)
        {
            var stop = run.NearbyStop();
            if (!stop) return null;
            if (run.Train.ServiceSpeed >= .22f)
                return run.HasPassengerCoach ? GameLanguage.Format($"{stop.name} · stop voor reizigers en vracht")
                    : GameLanguage.Format($"{stop.name} · stop voor vracht");
            return run.HasPassengerCoach ? GameLanguage.Format($"{stop.name} · controleer kaartjes en vracht")
                : GameLanguage.Format($"{stop.name} · controleer de vracht voor vertrek");
        }

        // Winter (#243): dezelfde melding voor oma en de overige reizigers.
        private static readonly System.Collections.Generic.List<PlaygroundPassenger> passengers = new();
        private static float nextPassengerScan;

        private static string ColdWarning()
        {
            if (!ConductorChaos.Nature.WinterLevel.Active) return null;
            if (Time.unscaledTime > nextPassengerScan)
            {
                nextPassengerScan = Time.unscaledTime + 1f;
                passengers.Clear();
                passengers.AddRange(Object.FindObjectsByType<PlaygroundPassenger>());
            }
            bool chilly = false;
            foreach (var passenger in passengers)
            {
                if (!passenger || !passenger.IsSpawned) continue;
                if (passenger.IsFrozen) return GameLanguage.Text("Reiziger bevroren · houd vast om te ontdooien");
                chilly |= passenger.Cold >= .7f;
            }
            return chilly ? GameLanguage.Text("Reizigers krijgen het koud") : null;
        }

        private static string SuitcaseWarning(ServiceRun run)
        {
            if (run.SuitcaseStatus == 2) return GameLanguage.Text("De koffer viel onder het spoor en ligt weer in de trein.");
            if (run.SuitcaseStatus != 1) return null;
            foreach (var player in PlaygroundPlayer.SpawnedPlayers)
                if (player && player.IsOwner)
                {
                    Vector3 direction = run.SuitcasePosition - player.transform.position;
                    string heading = Vector3.Dot(direction, player.transform.forward) < 0f ? GameLanguage.Text("achter") : GameLanguage.Text("voor");
                    return GameLanguage.Format($"Koffer uit de trein, {Mathf.RoundToInt(direction.magnitude)} m {heading} je.");
                }
            return GameLanguage.Text("Koffer uit de trein gevallen.");
        }

        // Korte stappen: wat nu fysiek moet gebeuren. Geen toetsen, alleen handen.
        private static string Count(int done, int target) => target > 1 ? $" ({Mathf.Max(0, done)}/{target})" : "";

        private static string BoardEscort(ServiceRun run, ServiceEscort escort) => !run.HasPassengerCoach
            ? GameLanguage.Text(escort.IsGrandpa ? "Help opa met je handen de trein in." : "Help oma met je handen de trein in.")
            : run.EscortDoorOpen
                ? GameLanguage.Text(escort.IsGrandpa ? "Help opa met je handen de wagon in." : "Help oma met je handen de wagon in.")
                : GameLanguage.Text(escort.IsGrandpa ? "Open de wagondeur voor opa." : "Open de wagondeur voor oma.");

        private static string AlightEscort(ServiceRun run, ServiceEscort escort) => run.HasPassengerCoach && !run.EscortDoorOpen
            ? GameLanguage.Text(escort.IsGrandpa ? "Open de wagondeur voor opa." : "Open de wagondeur voor oma.")
            : GameLanguage.Text(escort.IsGrandpa ? "Help opa naar het perron." : "Help oma naar het perron.");

        private static string LoadCargo(ServiceObjective objective, int aboard) => objective.Target == 1
            ? GameLanguage.Text("Zet de rode koffer in de trein.") : GameLanguage.Text("Zet de vracht in of op de trein.") + Count(aboard, objective.Target);

        private static string UnloadCargo(ServiceObjective objective, int done) => objective.Target == 1
            ? GameLanguage.Text("Zet de koffer in het groene vak op het perron.") : GameLanguage.Text("Zet de vracht in het gele vak.") + Count(done, objective.Target);

        private static string NextServiceStep(ServiceRun run)
        {
            var objective = run.Objective;
            if (run.Phase == ServiceRun.RunPhase.Departure)
            {
                if (!run.TimerRunning) return GameLanguage.Text("Loop naar het vertrekperron.");
                if (objective is ServiceTickets && run.Progress < objective.Target)
                    return GameLanguage.Text("Knip de kaartjes.") + Count(run.Progress, objective.Target);
                if (objective is ServiceTickets tickets && run.AboardOf(tickets) < tickets.BoardingTarget)
                    return GameLanguage.Text("Houd de deur open voor de reizigers.") + Count(run.AboardOf(tickets), tickets.BoardingTarget);
                if (objective is ServiceCargo && run.CargoLoaded < objective.Target) return LoadCargo(objective, run.CargoLoaded);
                if (objective is ServiceEscort escort && run.Progress == 0) return BoardEscort(run, escort);
            }
            if (run.Phase == ServiceRun.RunPhase.Arrival)
            {
                if (objective is ServiceTickets && !Done(run, objective))
                    return GameLanguage.Format($"Controleer de resterende kaartjes in {run.Departure.StationName}.") + Count(run.Progress, objective.Target);
                if (objective is ServiceCargo && run.Progress < objective.Target)
                    return run.CargoTravelled < objective.Target ? GameLanguage.Text("Er reisde nog vracht niet mee. Laad in en rijd een stukje.")
                        : UnloadCargo(objective, run.Progress);
                if (objective is ServiceEscort escort && run.Progress < objective.Target) return AlightEscort(run, escort);
            }
            if (objective is ServiceRepair repair && run.Progress < objective.Target && !repair.IsBroken)
                return GameLanguage.Text("Duw de wisselhendel naar rechtdoor.");
            if (!run.DoorsClosed) return GameLanguage.Text("Schuif de wagondeuren dicht.");
            if (!run.PowerOn) return GameLanguage.Text("Druk op de startknop in de cabine.");
            if (run.NeedsCoal) return GameLanguage.Text("Schep kolen in de vuurkist.");
            if (run.NeedsDiesel) return GameLanguage.Text("Tank leeg: tank bij met de pompslang op het perron of een jerrycan (gele vuldop).");
            if (objective is ServiceRepair broken && run.Progress < objective.Target)
                return run.Phase == ServiceRun.RunPhase.Departure ? GameLanguage.Text("Neem de moersleutel mee naar de kapotte wissel.")
                    : GameLanguage.Text("Tik met de moersleutel op de gele bout.") + Count(broken.Hits, broken.RequiredHits);
            return GameLanguage.Format($"Stop langs het perron van {run.Arrival.StationName}.");
        }

        // ---------------------------------------------------------------- level 2+: alle opdrachten tegelijk
        private static string TicketInstructions => GameLanguage.Text("Knip de crème kaartjes met de donkerblauwe strook. ") +
            GameLanguage.Format($"Een verkeerd kaartje knippen kost {ServiceRun.WrongTicketPenaltySeconds} seconden. Open de perrondeur voor de reizigers.");

        private static string BriefingNotes(ServiceRun run)
        {
            var notes = new System.Collections.Generic.List<string>();
            notes.Add(run.HasStops ? GameLanguage.Text("Lees het dienstbord. Zodra iemand het perron bereikt, heb je nog 5 seconden.")
                : GameLanguage.Text("De klok start op het perron of zodra de trein rijdt."));
            foreach (var task in run.ActiveObjectives)
            {
                if (task is ServiceTickets)
                {
                    notes.Add(run.HasStops ? GameLanguage.Text("Controleer kaartcode en reizigerstype. Laat de reizigers instappen. Fout geknipt? +10 s.") : TicketInstructions);
                    break;
                }
            }
            if (!run.CombinesObjectives && run.Objective is not ServiceTickets) notes.Add(run.Objective?.Instructions);
            if (run.HasStops) notes.Add(run.ForbiddenFreightEndsRun ? GameLanguage.Text("Met verboden vracht eindigt de rit.")
                : GameLanguage.Format($"Verboden vracht meenemen kost {ServiceRun.ForbiddenFreightPenaltySeconds} seconden."));
            string tip = run.gameObject.scene.name switch
            {
                ServiceRun.SecondLevelScene => GameLanguage.Text("Let op de gele borden voor steenslag en spoorschade."),
                ServiceRun.ThirdLevelScene => GameLanguage.Text("Neem gas terug op de gemarkeerde doorsteek."),
                ServiceRun.FourthLevelScene => GameLanguage.Text("Pak de sneeuwschuiver op het perron. Houd bevroren reizigers vast om ze op te warmen."),
                ServiceRun.FifthLevelScene => GameLanguage.Text("Stop onder de watertoren. Open het luik, laat de pijp zakken en draai de kraan open. Lever minstens 40% water."),
                ServiceRun.SixthLevelScene => GameLanguage.Text("Rem voor de kudde en de scherpe bochten langs de kloof."),
                ServiceRun.SeventhLevelScene => GameLanguage.Text("Rem voor bochten. Let op obstakels in de zandstorm en bij de mijn."),
                _ => null
            };
            if (tip != null) notes.Add(tip);
            if (run.Train && run.Train.HasDieselTank) notes.Add(GameLanguage.Text("Houd de tuit bij de gele dop."));
            if (LevelWeather.Active is { AffectsRails: true }) notes.Add(GameLanguage.Text("Rem vroeg op nat spoor."));
            if (run.OfferedAnimals > 0) notes.Add(AnimalBriefing(run));
            return string.Join(notes.Count > 4 ? "\n" : "\n\n", notes);
        }

        private static bool Done(ServiceRun run, ServiceObjective objective) => run.ProgressOf(objective) >= objective.Target;

        // De belangrijkste volgende stap over alle opdrachten heen, in de volgorde waarin je ze tegenkomt.
        private static string CombinedStep(ServiceRun run)
        {
            var objectives = run.ActiveObjectives;
            if (run.Phase == ServiceRun.RunPhase.Departure)
            {
                if (!run.TimerRunning) return run.HasStops ? GameLanguage.Text("Lees het dienstbord in de vertrekhal.") : GameLanguage.Text("Loop naar het vertrekperron.");
                foreach (var objective in objectives)
                {
                    if (objective is ServiceTickets tickets)
                    {
                        if (!Done(run, objective)) return GameLanguage.Text(run.HasStops
                            ? "Knip alleen als kaartcode én reizigerstype kloppen." : "Knip de kaartjes.") + Count(run.ProgressOf(objective), objective.Target);
                        if (run.AboardOf(objective) < tickets.BoardingTarget)
                            return GameLanguage.Text("Houd de deur open voor de reizigers.") + Count(run.AboardOf(objective), tickets.BoardingTarget);
                    }
                    if (objective is ServiceCargo && run.AboardOf(objective) < objective.Target)
                        return LoadCargo(objective, run.AboardOf(objective));
                    if (objective is ServiceEscort escort && run.ProgressOf(objective) == 0) return BoardEscort(run, escort);
                }
            }
            if (run.Phase == ServiceRun.RunPhase.Arrival)
                foreach (var objective in objectives)
                {
                    if (objective is ServiceTickets && !Done(run, objective))
                        return GameLanguage.Format($"Controleer de resterende kaartjes in {run.Departure.StationName}.") + Count(run.ProgressOf(objective), objective.Target);
                    if (objective is ServiceCargo && !Done(run, objective)) return UnloadCargo(objective, run.ProgressOf(objective));
                    if (objective is ServiceEscort escort && !Done(run, objective)) return AlightEscort(run, escort);
                }
            if (run.HasStops && run.Phase == ServiceRun.RunPhase.Arrival && run.Progress >= run.TotalTarget)
                return GameLanguage.Text("De vracht van de tussenhalte ontbreekt. Breng die mee naar dit perron.");
            if (!run.DoorsClosed) return GameLanguage.Text("Schuif de wagondeuren dicht.");
            if (!run.PowerOn) return GameLanguage.Text("Druk op de startknop in de cabine.");
            if (run.NeedsCoal) return GameLanguage.Text("Het vuur is uit: schep kolen in de vuurkist.");
            if (run.NeedsDiesel) return GameLanguage.Text("De diesel is op: giet een jerrycan leeg boven de gele vuldop.");
            if (run.LowDiesel) return GameLanguage.Text("Diesel bijna op: giet een jerrycan leeg boven de gele vuldop.");
            foreach (var objective in objectives)
            {
                if (objective is ServiceRepair repair && !Done(run, objective))
                    return repair.IsBroken ? GameLanguage.Text("Tik met de moersleutel op de gele bout van de wissel.") + Count(repair.Hits, repair.RequiredHits)
                        : GameLanguage.Text("Duw de wisselhendel naar rechtdoor.");
                if (objective is ServiceTrackRepair rail && !Done(run, objective) && rail.IsBroken)
                    return GameLanguage.Text("Pak de moersleutel, kijk omlaag en tik met de kop op de gele bout.") + Count(rail.Hits, rail.RequiredHits);
                if (objective is ServiceWaterDelivery && run.WaterPercent < 40)
                    return GameLanguage.Text("Vul de ketelwagon bij de watertoren in de beukenlaan.");
            }
            return GameLanguage.Format($"Stop langs het perron van {run.Arrival.StationName}.");
        }

        private static string FormatTime(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

        private static Text Label(Transform parent, string name, int size, Color color, Vector2 min, Vector2 max,
            FontStyle style = FontStyle.Bold) =>
            ChaosUI.Label(parent, name, "", size, color, TextAnchor.MiddleLeft, style, min, max);
    }
}
