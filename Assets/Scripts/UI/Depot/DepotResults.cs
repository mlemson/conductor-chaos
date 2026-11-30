// Conductor Chaos — resultaat na een gehaalde dienst (issue #239): verdiende kaartjes, wat er vrijkwam en het volgende doel.
// Elke speler krijgt de kaartjes in zijn eigen profiel; de host kiest wat er daarna gebeurt.
using ConductorChaos.Depot;
using UnityEngine;
using UnityEngine.UI;

namespace ConductorChaos.UI.Depot
{
    internal sealed class DepotResults
    {
        private readonly Canvas canvas;
        private readonly RectTransform stage;
        public bool Visible => canvas.gameObject.activeSelf;

        public DepotResults(Transform parent)
        {
            canvas = ChaosUI.MakeCanvas(parent, GameLanguage.Text("Dienst gehaald"), true);
            canvas.sortingOrder = 51;
            var veil = ChaosUI.Panel(canvas.transform, "Sluier", Vector2.zero, Vector2.one, new Color(.08f, .055f, .067f, .62f));
            veil.GetComponent<Image>().raycastTarget = true;
            stage = ChaosUI.Rect(canvas.transform, "Resultaatvlak", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            stage.gameObject.AddComponent<StageFitter>();
            canvas.gameObject.SetActive(false);
        }

        public void Hide()
        {
            if (canvas.gameObject.activeSelf) canvas.gameObject.SetActive(false);
        }

        /// <param name="next">Volgende level-index of -1.</param>
        public void Show(RunReward reward, LevelInfo level, string from, string to, int crew, bool isHost, int next,
            System.Action goNext, System.Action again, System.Action leave)
        {
            canvas.gameObject.SetActive(true);
            DepotUi.Clear(stage);

            var left = DepotUi.Panel(stage, GameLanguage.Text("Kaartjes"), 48, 40, 720, 820, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Txt(left, GameLanguage.Text("Dienst gehaald!"), 30, 22, 440, 64, 54, ChaosUI.Paper, true);
            DepotUi.Chip(left, string.IsNullOrEmpty(to) ? GameLanguage.Text("Training af") : GameLanguage.Format($"Op tijd in {to}"), 690, 36, ChaosUI.Green, DepotUi.GreenText, "ready", 16, 38, true);
            string train = DepotCatalog.Train(DepotLoadout.ForScene(level.Scene).Train).Name;
            DepotUi.Txt(left, GameLanguage.Format($"{level.Label} · {level.Name} · crew van {crew} · {train}"), 32, 92, 660, 28, 17, ChaosUI.Muted);

            float y = 140;
            string repeat = reward.FirstWin ? null : level.Index > 0 ? GameLanguage.Text("herhaling: de helft") : GameLanguage.Text("al eerder gehaald");
            Line(left, ref y, "route", reward.FirstWin && level.Index > 0 ? GameLanguage.Text("Dienst gehaald · eerste keer") : GameLanguage.Text("Dienst gehaald"), repeat, reward.Base);
            if (level.Index > 0) Line(left, ref y, "speed-gauge", GameLanguage.Format($"Tijd over: {DepotUi.Time(reward.SecondsLeft)}"), GameLanguage.Format($"tot {DepotProgress.TimeBonusMax} bij veel tijd over"), reward.TimeBonus);
            Line(left, ref y, "ticket", GameLanguage.Format($"Opdrachten gehaald: {reward.ObjectivesDone}"), GameLanguage.Format($"{DepotProgress.TicketsPerObjective} per opdracht"), reward.ObjectiveBonus);
            if (level.Index > 0) Line(left, ref y, "wrench", reward.RepairBonus > 0 ? GameLanguage.Text("Alle storingen gerepareerd") : GameLanguage.Text("Nog iets kapot bij aankomst"), null, reward.RepairBonus);
            if (reward.ExtraPassengers > 0 || reward.PassengerHelpBonus > 0)
                Line(left, ref y, "player-group", reward.PassengerHelpBonus > 0 ? GameLanguage.Text("Reizigers geholpen") :
                    GameLanguage.Format($"Extra reizigers · {reward.ExtraPassengers}"), reward.PassengerHelpBonus > 0 && reward.ExtraPassengers > 0
                    ? GameLanguage.Format($"Inclusief {reward.ExtraPassengers} extra reizigers") :
                    reward.ExtraPassengers > 0 ? GameLanguage.Format($"{DepotProgress.TicketsPerExtraPassenger} per reiziger") : null,
                    reward.PassengerBonus + reward.PassengerHelpBonus);
            if (reward.DeliveredPost > 0)
                Line(left, ref y, "cargo", GameLanguage.Format($"Bonusvracht bezorgd · {reward.DeliveredPost}"), GameLanguage.Format($"{DepotProgress.TicketsPerPost} per stuk"), reward.PostBonus);
            if (reward.DeliveredAnimals > 0)
                Line(left, ref y, "cargo", GameLanguage.Format($"Dieren afgeleverd · {reward.DeliveredAnimals}"), null, reward.AnimalBonus);
            if (reward.ChaosBonus > 0)
                Line(left, ref y, "warning", GameLanguage.Text("Chaos aan boord opgelost"), ChaosNote(reward), reward.ChaosBonus);
            y += 10;
            DepotUi.Icon(left, "ticket", 30, y, 50);
            DepotUi.Txt(left, GameLanguage.Text("Totaal"), 92, y, 200, 50, 30, ChaosUI.Paper, true);
            DepotUi.Txt(left, "+" + DepotCatalog.FormatTickets(reward.Total), 420, y - 6, 270, 60, 46, ChaosUI.Gold, true, TextAnchor.MiddleRight);
            y += 70;
            var balance = DepotUi.Panel(left, GameLanguage.Text("Saldo"), 30, y, 660, 54, DepotUi.Background);
            DepotUi.Txt(balance, GameLanguage.Text("Je kaartjes"), 16, 0, 140, 54, 16, ChaosUI.Muted);
            DepotUi.Txt(balance, DepotCatalog.FormatTickets(reward.BalanceBefore), 150, 0, 120, 54, 22, ChaosUI.Paper, true);
            DepotUi.Txt(balance, "→", 262, 0, 30, 54, 22, ChaosUI.Muted, true, TextAnchor.MiddleCenter);
            DepotUi.Txt(balance, DepotCatalog.FormatTickets(reward.BalanceAfter), 300, 0, 140, 54, 26, ChaosUI.Gold, true);
            DepotUi.Txt(balance, GameLanguage.Text("Iedereen in de crew krijgt dit"), 420, 0, 228, 54, 13, DepotUi.DisabledText, false, TextAnchor.MiddleRight);

            float by = 730;
            if (isHost)
            {
                DepotUi.Btn(left, GameLanguage.Text("Hoofdmenu"), 30, by, 170, 60, ChaosUI.Paper, () => leave?.Invoke(), 20);
                DepotUi.Btn(left, GameLanguage.Text("Opnieuw"), 212, by, 150, 60, ChaosUI.Paper, () => again?.Invoke(), 20);
                if (next > 0)
                    DepotUi.Btn(left, GameLanguage.Format($"Naar level {next}"), 374, by, 316, 60, ChaosUI.Gold, () => goNext?.Invoke(), 25);
                else
                    DepotUi.Btn(left, GameLanguage.Text("Terug naar levels"), 374, by, 316, 60, ChaosUI.Gold, () => leave?.Invoke(), 22);
            }
            else
            {
                DepotUi.Btn(left, GameLanguage.Text("Hoofdmenu"), 30, by, 170, 60, ChaosUI.Paper, () => leave?.Invoke(), 20);
                DepotUi.Txt(left, GameLanguage.Text("Wachten tot de host het volgende level kiest…"), 220, by, 470, 60, 17, ChaosUI.Muted);
            }

            float rx = 792, rw = 760;
            float ry = 40;
            var goals = DepotUi.Panel(stage, GameLanguage.Text("Volgende doelen"), rx, ry, rw, 260, DepotUi.PanelFace, DepotUi.Edge);
            DepotUi.Txt(goals, GameLanguage.Text("Volgende doelen"), 24, 16, 400, 36, 24, ChaosUI.Paper, true);
            float gy = 64;
            int goalsShown = 0;
            foreach (var info in DepotCatalog.Trains)
            {
                if (DepotProgress.Owns(info.Kind) || goalsShown >= 2) continue;
                Goal(goals, ref gy, info.Sprite, info.Name, info.Cost);
                goalsShown++;
            }
            foreach (var info in DepotCatalog.Wagons)
            {
                if (info.HasSet || DepotProgress.Owns(info.Kind) || goalsShown >= 2) continue;
                Goal(goals, ref gy, info.Sprite, info.Name, info.Cost);
                goalsShown++;
            }
            if (goalsShown == 0) DepotUi.Txt(goals, GameLanguage.Text("Alles staat in je depot. Ga voor de beste tijd per level."), 24, 64, 700, 40, 16, ChaosUI.Muted);
        }

        /// <summary>Korte uitsplitsing van de chaosbonus, bv. "3 koffie · geit · 2 branden" (past op één regel).</summary>
        private static string ChaosNote(RunReward reward)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (reward.CoffeeServed > 0) parts.Add(GameLanguage.Format($"{reward.CoffeeServed} koffie"));
            if (reward.GoatsReturned > 0) parts.Add(GameLanguage.Text("geit"));
            if (reward.FiresOut > 0) parts.Add(reward.FiresOut == 1 ? GameLanguage.Text("1 brand") : GameLanguage.Format($"{reward.FiresOut} branden"));
            return string.Join(" · ", parts);
        }

        // 56 px per regel (was 60): met alle bonussen tegelijk (8 regels) blijft het saldo boven de knoppen.
        private static void Line(Transform parent, ref float y, string icon, string title, string note, int amount)
        {
            DepotUi.Icon(parent, icon, 30, y + 8, 34);
            DepotUi.Txt(parent, title, 76, y, 380, 52, 18, ChaosUI.Paper);
            if (note != null) DepotUi.Txt(parent, note, 380, y, 200, 52, 13, ChaosUI.Muted, false, TextAnchor.MiddleRight);
            DepotUi.Txt(parent, "+" + DepotCatalog.FormatTickets(amount), 560, y, 130, 52, 24, ChaosUI.Gold, true, TextAnchor.MiddleRight);
            DepotUi.Panel(parent, "Lijn", 30, y + 52, 660, 2, DepotUi.Tab);
            y += 56;
        }

        private static void Goal(Transform parent, ref float y, string sprite, string name, int cost)
        {
            DepotUi.Vehicle(parent, sprite, 24, y, 150, 70, true);
            DepotUi.Txt(parent, name, 196, y, 300, 26, 17, ChaosUI.Paper, true);
            int tickets = DepotProgress.Tickets;
            bool afford = tickets >= cost;
            DepotUi.Txt(parent, afford ? GameLanguage.Text("Nu te koop in het depot") : $"{DepotCatalog.FormatTickets(tickets)} / {DepotCatalog.FormatTickets(cost)}", 440, y, 296, 26, 15,
                afford ? ChaosUI.Gold : ChaosUI.Paper, true, TextAnchor.MiddleRight);
            DepotUi.Panel(parent, "Balk", 196, y + 32, 540, 16, ChaosUI.Slate);
            float fill = Mathf.Clamp01(cost <= 0 ? 1f : tickets / (float)cost);
            if (fill > 0f) DepotUi.Panel(parent, GameLanguage.Text("Voortgang"), 196, y + 32, Mathf.Max(16f, 540f * fill), 16, ChaosUI.Gold);
            y += 90;
        }
    }
}
