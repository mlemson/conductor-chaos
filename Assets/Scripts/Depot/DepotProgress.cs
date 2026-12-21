// Conductor Chaos — depotvoortgang per speler (issue #239): kaartjes, gehaalde levels, gekochte treinen/wagons
// en de laatst gekozen samenstelling. Lokaal in PlayerPrefs; elke speler spaart in zijn eigen profiel.
using System.Collections.Generic;
using UnityEngine;

namespace ConductorChaos.Depot
{
    public sealed class RunReward
    {
        public int Base, TimeBonus, ObjectiveBonus, RepairBonus, PassengerBonus, PostBonus, AnimalBonus, PassengerHelpBonus, ChaosBonus;
        public int Elapsed, Medal;
        public int SecondsLeft, ObjectivesDone, ExtraPassengers, DeliveredPost, DeliveredAnimals;
        // Onboard Chaos (#278): bezorgde koffie, teruggebrachte geit, gebluste branden.
        public int CoffeeServed, GoatsReturned, FiresOut;
        public int Total => Base + TimeBonus + ObjectiveBonus + RepairBonus + PassengerBonus + PostBonus + AnimalBonus + PassengerHelpBonus +
            ChaosBonus;
        public int BalanceBefore, BalanceAfter;
        public bool FirstWin;
    }

    public static class DepotProgress
    {
        private const string Prefix = "Depot.";
        // Basis loopt op per level (L1 260 … L7 620); de tijdbonus is een deel van TimeBonusMax naar rato van de tijd over,
        // zodat crewgrootte en levellengte niet uitmaken. Een herhaling levert de helft, de intro alleen de eerste keer.
        public const int TicketsPerIntro = 100, TimeBonusMax = 300, TicketsPerObjective = 20, TicketsForRepairs = 40;
        public static int BaseFor(int level) => 200 + 60 * level;
        public const int TicketsPerExtraPassenger = 15, TicketsPerPost = 25, TicketsPerAnimal = 80;
        public const int TicketsPerCoffee = 10, TicketsPerGoat = 40, TicketsPerFire = 15;
        public const int SnowPlowCost = 400;
        private const string SnowPlowKey = Prefix + "SnowPlow";
        public static bool OwnsSnowPlow => PlayerPrefs.GetInt(SnowPlowKey, 0) != 0;

        public static bool BuySnowPlow()
        {
            if (OwnsSnowPlow || !CanAfford(SnowPlowCost)) return false;
            PlayerPrefs.SetInt(SnowPlowKey, 1);
            Tickets -= SnowPlowCost;
            return true;
        }

        public static event System.Action Changed;

        public static int Tickets
        {
            get => Mathf.Max(0, PlayerPrefs.GetInt(Prefix + "Tickets", 0));
            private set { PlayerPrefs.SetInt(Prefix + "Tickets", Mathf.Max(0, value)); PlayerPrefs.Save(); Changed?.Invoke(); }
        }

        public static bool LevelWon(int level) => level <= 0 || PlayerPrefs.GetInt(Prefix + "Won." + level, 0) != 0;
        // Keep old wins replayable, even on profiles with gaps from before the map.
        internal static uint CompletedRoutes()
        {
            uint mask = 0;
            for (int i = 0; i < DepotCatalog.Levels.Length; i++)
                if (LevelEverWon(i)) mask |= 1u << i;
            return mask;
        }

        internal static int NextRoute(uint completed)
        {
            int i = 0;
            while (i < DepotCatalog.Levels.Length - 1 && (completed & (1u << i)) != 0) i++;
            return i;
        }

        internal static bool RouteUnlocked(int index, uint completed) =>
            index >= 0 && index < DepotCatalog.Levels.Length &&
            (index == NextRoute(completed) || (completed & (1u << index)) != 0);

        public static bool LevelEverWon(int level) => PlayerPrefs.GetInt(Prefix + "Won." + level, 0) != 0;
        public static int BestElapsed(int level) => PlayerPrefs.GetInt(Prefix + "Elapsed." + level, -1);
        public static int BestMedal(int level) => PlayerPrefs.GetInt(Prefix + "Medal." + level, 0);
        internal static int MedalLimit(int bronze, int tier) => tier switch
        {
            3 => bronze * 4 / 5,
            2 => bronze * 9 / 10,
            _ => bronze
        };
        internal static int MedalFor(int elapsed, int bronze) =>
            bronze <= 0 || elapsed > bronze ? 0 : elapsed <= MedalLimit(bronze, 3) ? 3 : elapsed <= MedalLimit(bronze, 2) ? 2 : 1;
        internal static string MedalName(int tier) => GameLanguage.Text(tier switch
        {
            3 => "Goud", 2 => "Zilver", 1 => "Brons", _ => "Buiten tijd"
        });

        public static int BestSecondsLeft(int level) => PlayerPrefs.GetInt(Prefix + "Best." + level, -1);

        public static bool Owns(TrainKind train)
        {
            return train == TrainKind.Steam || PlayerPrefs.GetInt(Prefix + "Train." + train, 0) != 0;
        }

        public static bool Owns(WagonKind wagon)
        {
            var info = DepotCatalog.Wagon(wagon);
            if (info.HasSet) return Owns(info.Set);
            // Wagons met een prijs komen alleen vrij door ze te kopen, niet meer door levels te halen.
            return info.Cost <= 0 || PlayerPrefs.GetInt(Prefix + "Wagon." + wagon, 0) != 0;
        }

        public static bool CanAfford(int cost) => Tickets >= cost;

        public static bool IsUnlocked(TrainKind train)
        {
            int level = DepotCatalog.Train(train).UnlockLevel;
            return level <= 0 || LevelEverWon(level);
        }

        public static bool Buy(TrainKind train)
        {
            var info = DepotCatalog.Train(train);
            if (Owns(train) || !IsUnlocked(train) || !CanAfford(info.Cost)) return false;
            PlayerPrefs.SetInt(Prefix + "Train." + train, 1);
            Tickets -= info.Cost;
            return true;
        }

        public static bool Buy(WagonKind wagon)
        {
            var info = DepotCatalog.Wagon(wagon);
            if (info.HasSet || Owns(wagon) || !CanAfford(info.Cost)) return false;
            PlayerPrefs.SetInt(Prefix + "Wagon." + wagon, 1);
            Tickets -= info.Cost;
            return true;
        }

        /// <summary>Kaartjes voor een gehaalde dienst. Per run één keer aanroepen (op elke client voor zijn eigen profiel).</summary>
        /// <param name="timeLimit">De tijdslimiet van deze run (s), voor het aandeel tijd over.</param>
        public static RunReward AwardWin(int level, int secondsLeft, int timeLimit, int objectivesDone, bool allRepaired,
            int extraPassengers = 0, int deliveredPost = 0, int deliveredAnimals = 0, int animalRate = TicketsPerAnimal,
            int passengerHelp = 0, int coffeeServed = 0, int goatsReturned = 0, int firesOut = 0)
        {
            var reward = Compute(level, secondsLeft, timeLimit, objectivesDone, allRepaired, extraPassengers, deliveredPost,
                !LevelEverWon(level), deliveredAnimals, animalRate, passengerHelp, coffeeServed, goatsReturned, firesOut);
            reward.BalanceBefore = Tickets;
            PlayerPrefs.SetInt(Prefix + "Won." + level, 1);
            if (level > 0 && timeLimit > 0)
            {
                int best = BestElapsed(level);
                if (best < 0 || reward.Elapsed < best) PlayerPrefs.SetInt(Prefix + "Elapsed." + level, reward.Elapsed);
                if (reward.Medal > BestMedal(level)) PlayerPrefs.SetInt(Prefix + "Medal." + level, reward.Medal);
            }
            if (level > 0 && reward.SecondsLeft > BestSecondsLeft(level)) PlayerPrefs.SetInt(Prefix + "Best." + level, reward.SecondsLeft);

            Tickets = reward.BalanceBefore + reward.Total;
            reward.BalanceAfter = Tickets;
            return reward;
        }

        /// <summary>De beloning zelf, zonder profiel: zelfde invoer, zelfde kaartjes.</summary>
        public static RunReward Compute(int level, int secondsLeft, int timeLimit, int objectivesDone, bool allRepaired,
            int extraPassengers, int deliveredPost, bool firstWin, int deliveredAnimals = 0, int animalRate = TicketsPerAnimal,
            int passengerHelp = 0, int coffeeServed = 0, int goatsReturned = 0, int firesOut = 0)
        {
            var reward = new RunReward
            {
                SecondsLeft = System.Math.Max(0, secondsLeft),
                ObjectivesDone = System.Math.Max(0, objectivesDone),
                FirstWin = firstWin
            };
            if (level <= 0)
            {
                reward.Base = firstWin ? TicketsPerIntro : 0;
                return reward;
            }
            reward.Base = BaseFor(level);
            reward.Elapsed = System.Math.Max(0, timeLimit - reward.SecondsLeft);
            reward.Medal = MedalFor(reward.Elapsed, timeLimit);
            reward.TimeBonus = timeLimit > 0 ? (int)System.Math.Round(TimeBonusMax * System.Math.Min(1.0, reward.SecondsLeft / (double)timeLimit)) : 0;
            reward.ObjectiveBonus = reward.ObjectivesDone * TicketsPerObjective;
            reward.RepairBonus = allRepaired ? TicketsForRepairs : 0;
            reward.ExtraPassengers = System.Math.Max(0, extraPassengers);
            reward.PassengerBonus = reward.ExtraPassengers * TicketsPerExtraPassenger;
            reward.DeliveredPost = System.Math.Max(0, deliveredPost);
            reward.PostBonus = reward.DeliveredPost * TicketsPerPost;
            reward.DeliveredAnimals = System.Math.Max(0, deliveredAnimals);
            reward.AnimalBonus = reward.DeliveredAnimals * animalRate;
            reward.PassengerHelpBonus = System.Math.Max(0, passengerHelp);
            reward.CoffeeServed = System.Math.Max(0, coffeeServed);
            reward.GoatsReturned = System.Math.Max(0, goatsReturned);
            reward.FiresOut = System.Math.Max(0, firesOut);
            reward.ChaosBonus = reward.CoffeeServed * TicketsPerCoffee + reward.GoatsReturned * TicketsPerGoat +
                reward.FiresOut * TicketsPerFire;
            if (!firstWin)
            {
                reward.Base /= 2; reward.TimeBonus /= 2; reward.ObjectiveBonus /= 2;
                reward.RepairBonus /= 2; reward.PassengerBonus /= 2; reward.PostBonus /= 2; reward.AnimalBonus /= 2; reward.PassengerHelpBonus /= 2;
                reward.ChaosBonus /= 2;
            }
            return reward;
        }

        public static DepotLoadout LoadLastLoadout()
        {
            var loadout = new DepotLoadout { Train = (TrainKind)Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Last.Train", 0), 0, 3) };
            string wagons = PlayerPrefs.GetString(Prefix + "Last.Wagons", "");
            foreach (string part in wagons.Split(','))
                if (byte.TryParse(part, out byte value) && value < DepotCatalog.Wagons.Length) loadout.Wagons.Add((WagonKind)value);
            return loadout.Sanitized(false);
        }

        public static void SaveLastLoadout(DepotLoadout loadout)
        {
            PlayerPrefs.SetInt(Prefix + "Last.Train", (int)loadout.Train);
            var parts = new List<string>();
            foreach (var wagon in loadout.Wagons) parts.Add(((byte)wagon).ToString());
            PlayerPrefs.SetString(Prefix + "Last.Wagons", string.Join(",", parts));
            PlayerPrefs.Save();
        }

        /// <summary>Zet alleen de lokale campagnevoortgang terug naar een nieuw profiel.</summary>
        public static void ResetProgress()
        {
            PlayerPrefs.DeleteKey(SnowPlowKey);
            foreach (var train in DepotCatalog.Trains)
                PlayerPrefs.DeleteKey(Prefix + "Train." + train.Kind);
            foreach (var wagon in DepotCatalog.Wagons) PlayerPrefs.DeleteKey(Prefix + "Wagon." + wagon.Kind);
            for (int level = 0; level < DepotCatalog.Levels.Length; level++)
            {
                PlayerPrefs.DeleteKey(Prefix + "Won." + level);
                PlayerPrefs.DeleteKey(Prefix + "Best." + level);
                PlayerPrefs.DeleteKey(Prefix + "Elapsed." + level);
                PlayerPrefs.DeleteKey(Prefix + "Medal." + level);
            }
            PlayerPrefs.DeleteKey(Prefix + "Last.Train");
            PlayerPrefs.DeleteKey(Prefix + "Last.Wagons");
            DepotLoadout.ForgetSelection();
            Tickets = 0;
        }

        internal static void NotifyChanged() => Changed?.Invoke();
    }
}
