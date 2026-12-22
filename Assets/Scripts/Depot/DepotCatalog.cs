// Conductor Chaos — depot: welke treinen en wagons er zijn, wat ze kunnen en hoe ze vrijkomen (issue #239).
// Alleen vaste gegevens; voortgang staat in DepotProgress, de keuze voor een dienst in DepotLoadout.
using System.Collections.Generic;
using ConductorChaos.Stations;

namespace ConductorChaos.Depot
{
    public enum TrainKind : byte { Steam, Diesel, Modern, Futuristic }

    public enum WagonKind : byte { Flatbed, Regional, Cargo, Cattle, Tank, DieselCoach, ModernCoach, FuturisticCoach, DieselCoachDoors, DiningCar }

    public sealed class TrainInfo
    {
        public TrainKind Kind;
        private string name;
        public string Name { get => GameLanguage.Text(name); set => name = value; }
        public string Era, Short, Description, SpecialTitle, SpecialText, SpecialIcon, Sprite;
        public int Speed, Acceleration, MaxWagons, Cost;
        public int UnlockLevel;   // te koop zodra dit level één keer gehaald is (0 = meteen)
        public float MaximumSpeed, AccelerationRate;
        public string[] Breakdowns;
    }

    public sealed class WagonInfo
    {
        public WagonKind Kind;
        private string name;
        public string Name { get => GameLanguage.Text(name); set => name = value; }
        public string Capacity, Sprite, Category;
        public int Seats, Crates, Animals, Tanks, Cost, Weight;
        public bool HasSet, Hidden;   // Hidden: model blijft bestaan, maar niet in de shop of samenstelling
        public TrainKind Set;
        public string[] Breakdowns;
    }

    public sealed class LevelInfo
    {
        public int Index;
        private string name;
        public string Name { get => GameLanguage.Text(name); set => name = value; }
        public string Scene, Label, Summary, Distance, Photo;
        public int Difficulty;
        public string[] Highlights;
        public bool UsesDepot => Index > 0;
        public bool CanChooseLoadout => Index >= 2;
    }

    public static class DepotCatalog
    {
        public const string CategoryPassengers = "Passagiers";
        public const string CategoryGoods = "Goederen";
        public const string CategoryAnimals = "Dieren";
        public const string CategoryLiquid = "Vloeistof";

        public static readonly TrainInfo[] Trains =
        {
            new TrainInfo
            {
                Kind = TrainKind.Steam, Name = "Stoomloc", Era = "Stoom · loc met kolenwagen", Short = "Stoom · startloc",
                Description = "De trouwe rode stoomloc waar elke crew mee begint. Traag, maar vergevingsgezind.",
                SpecialTitle = "Kolen scheppen", SpecialText = "Houd de ketel bij vanaf de kolenwagen, anders zakt de druk.", SpecialIcon = "coal",
                Speed = 2, Acceleration = 2, MaxWagons = 3, Cost = 0, MaximumSpeed = 6f, AccelerationRate = 2f,
                Breakdowns = new[] { "Stoomleiding" }, Sprite = "steam"
            },
            new TrainInfo
            {
                Kind = TrainKind.Diesel, Name = "Diesel '60", Era = "Jaren 60 · loc met dieselrijtuig", Short = "Jaren 60",
                Description = "Geen kolen scheppen meer, wel tanken. Iets sneller dan stoom en zonder oververhitte ketel.",
                SpecialTitle = "Dieseltank", SpecialText = "De tank raakt leeg: neem jerrycans mee of tank bij aan de pomp op het perron.", SpecialIcon = "speed-gauge",
                Speed = 3, Acceleration = 3, MaxWagons = 4, Cost = 1000, MaximumSpeed = 8f, AccelerationRate = 2.4f,
                Breakdowns = new[] { "Dakventilator", "Motorluik", "Aspot", "Remslang" }, Sprite = "diesel"
            },
            new TrainInfo
            {
                Kind = TrainKind.Modern, Name = "Moderne Express", Era = "2020 · stuurstand met modern rijtuig", Short = "2020",
                Description = "Snel en elektrisch, met brede schuifdeuren. Geen brandstof, maar vaker storingen onderweg.",
                SpecialTitle = "Stroomafnemer", SpecialText = "Valt de stroomafnemer uit, dan staat de trein stil tot iemand hem repareert.", SpecialIcon = "speed-gauge",
                Speed = 4, Acceleration = 4, MaxWagons = 5, Cost = 2500, UnlockLevel = 4, MaximumSpeed = 10f, AccelerationRate = 2.8f,
                Breakdowns = new[] { "Stroomafnemer", "Omvormer", "Aspot", "Remslang" }, Sprite = "modern"
            },
            new TrainInfo
            {
                Kind = TrainKind.Futuristic, Name = "Futuristische Express", Era = "2040 · stuurstand met futuristisch rijtuig", Short = "2040",
                Description = "Het snelste wat het depot heeft. Geen brandstof, wel de meeste storingen.",
                SpecialTitle = "Energiecel", SpecialText = "Valt de energiecel uit, dan staat de trein stil tot iemand hem repareert.", SpecialIcon = "speed-gauge",
                Speed = 5, Acceleration = 5, MaxWagons = 6, Cost = 6000, UnlockLevel = 6, MaximumSpeed = 12f, AccelerationRate = 3.2f,
                Breakdowns = new[] { "Stroomafnemer", "Energiecel", "Aspot", "Remslang" }, Sprite = "futur"
            },
        };

        public static readonly WagonInfo[] Wagons =
        {
            new WagonInfo { Kind = WagonKind.Regional, Name = "Regionale wagon", Capacity = "Hier zitten de reizigers met kaartjes", Category = CategoryPassengers,
                Seats = 8, Sprite = "regional", Weight = 1, Breakdowns = new string[0] },
            new WagonInfo { Kind = WagonKind.Flatbed, Name = "Open goederenwagon", Capacity = "Kratten in de open bak", Category = CategoryGoods,
                Crates = 4, Sprite = "flatbed", Weight = 1, Breakdowns = new string[0] },
            new WagonInfo { Kind = WagonKind.Cargo, Name = "Gesloten goederenwagon", Capacity = "Lege laadruimte met grote schuifdeuren", Category = CategoryGoods,
                Crates = 4, Sprite = "cargo", Weight = 1, Breakdowns = new[] { "Grendelkast", "Aspot", "Remslang" } },
            new WagonInfo { Kind = WagonKind.Cattle, Name = "Veewagen", Capacity = "Hooi en ruimte voor dieren", Category = CategoryAnimals,
                Animals = 3, Sprite = "cattle", Cost = 600, Weight = 1, Breakdowns = new string[0] },
            new WagonInfo { Kind = WagonKind.Tank, Name = "Ketelwagon", Hidden = true, Capacity = "Eén tank voor water of olie", Category = CategoryLiquid,
                Tanks = 1, Sprite = "tank", Cost = 1200, Weight = 2, Breakdowns = new[] { "Afsluiter", "Aspot", "Remslang" } },
            new WagonInfo { Kind = WagonKind.DieselCoach, Name = "Dieselrijtuig zonder deuren", Hidden = true, Capacity = "Extra zitplaatsen", Category = CategoryPassengers,
                Seats = 10, Sprite = "diesel_coach", HasSet = true, Set = TrainKind.Diesel, Weight = 1, Breakdowns = new[] { "Dakventilator", "Aspot", "Remslang" } },
            new WagonInfo { Kind = WagonKind.DieselCoachDoors, Name = "Dieselrijtuig", Capacity = "Hier zitten de reizigers met kaartjes", Category = CategoryPassengers,
                Seats = 10, Sprite = "diesel_coach", HasSet = true, Set = TrainKind.Diesel, Weight = 1, Breakdowns = new[] { "Dakventilator", "Aspot", "Remslang" } },
            new WagonInfo { Kind = WagonKind.ModernCoach, Name = "Modern rijtuig", Capacity = "Extra zitplaatsen", Category = CategoryPassengers,
                Seats = 12, Sprite = "modern_coach", HasSet = true, Set = TrainKind.Modern, Weight = 1, Breakdowns = new[] { "Aircon", "Aspot", "Remslang" } },
            // Onboard Chaos (#276): bar met koffieketel en tafeltjes; de koffiekar staat hier, kopjes schuiven in bochten.
            new WagonInfo { Kind = WagonKind.DiningCar, Name = "Restauratiewagon", Capacity = "Koffie en broodjes; kopjes schuiven in de bocht", Category = CategoryPassengers,
                Sprite = "dining", Cost = 900, Weight = 1, Breakdowns = new[] { "Dakventilator", "Aspot", "Remslang" } },
            new WagonInfo { Kind = WagonKind.FuturisticCoach, Name = "Futuristisch rijtuig", Capacity = "Extra zitplaatsen", Category = CategoryPassengers,
                Seats = 12, Sprite = "futur_coach", HasSet = true, Set = TrainKind.Futuristic, Weight = 1, Breakdowns = new[] { "Koeler", "Aspot", "Remslang" } },
        };

        public static readonly LevelInfo[] Levels =
        {
            new LevelInfo { Index = 0, Scene = ServiceRun.IntroScene, Label = "INTRO", Name = "Je eerste werkdag", Photo = "Whistleton",
                Summary = "Oefen de bediening zonder tijdslimiet.", Distance = "Korte oefenrit", Difficulty = 1,
                Highlights = new[] { "Briefingruimte", "Oefenen met de crew" } },
            new LevelInfo { Index = 1, Scene = ServiceRun.FirstLevelScene, Label = "LEVEL 1", Name = "Eerste dienst", Photo = "Bumblewick",
                Summary = "Eén opdracht per rit.", Distance = "Korte rit", Difficulty = 2,
                Highlights = new[] { "Emplacement met kraan", "Wissel kan kapot" } },
            new LevelInfo { Index = 2, Scene = ServiceRun.SecondLevelScene, Label = "LEVEL 2", Name = "Langs de kloof", Photo = "Puddleford",
                Summary = "Meerdere opdrachten en incidenten onderweg.", Distance = "± 690 m", Difficulty = 3,
                Highlights = new[] { "Diepe kloof", "Stenen boogbrug" } },
            new LevelInfo { Index = 3, Scene = ServiceRun.ThirdLevelScene, Label = "LEVEL 3", Name = "Over de hoogvlakte", Photo = "Craggleton",
                Summary = "Over de viaducten en de bergkam, met een laatste klim naar Eaglecrest.", Distance = "± 1,9 km", Difficulty = 4,
                Highlights = new[] { "Viaduct van 72 m", "Sneeuwgrens" } },
            new LevelInfo { Index = 4, Scene = ServiceRun.FourthLevelScene, Label = "LEVEL 4", Name = "Over de pas", Photo = "Frostbury",
                Summary = "Klim door de sneeuw naar de tunnel en daal af naar het ijsdal.", Distance = "± 1,7 km", Difficulty = 5,
                Highlights = new[] { "Haarspeldbochten", "Sneeuwlawines" } },
            new LevelInfo { Index = 5, Scene = ServiceRun.FifthLevelScene, Label = "LEVEL 5", Name = "Door het woud", Photo = "Fernwood",
                Summary = "Dicht loofbos, stammen op het spoor en twee bruggen onder tijdsdruk.", Distance = "± 950 m", Difficulty = 6,
                Highlights = new[] { "Rollende boomstammen", "Beukenbos" } },
            new LevelInfo { Index = 6, Scene = ServiceRun.SixthLevelScene, Label = "LEVEL 6", Name = "Door de rode kloof", Photo = "Redrock",
                Summary = "De woestijn in: langs de rode kloof, steenlawines en een schraagbrug over het ravijn.", Distance = "± 650 m", Difficulty = 7,
                Highlights = new[] { "Bizonkudde", "Rotsboog" } },
            new LevelInfo { Index = 7, Scene = ServiceRun.SeventhLevelScene, Label = "LEVEL 7", Name = "De goudmijnkloof", Photo = "Goldspur",
                Summary = "Over smalle richels naar de goudmijn, door zandstorm en twee kuddes.", Distance = "± 850 m", Difficulty = 8,
                Highlights = new[] { "Zandstorm", "Goudmijn" } },
        };

        /// <summary>Vaste samenstelling voor de intro en de eerste dienst.</summary>
        public static readonly WagonKind[] StarterWagons = { WagonKind.Regional, WagonKind.Flatbed };

        public static TrainInfo Train(TrainKind kind) => Trains[(int)kind];

        public static WagonInfo Wagon(WagonKind kind)
        {
            foreach (var wagon in Wagons) if (wagon.Kind == kind) return wagon;
            return Wagons[0];
        }

        public static LevelInfo LevelForScene(string scene)
        {
            foreach (var level in Levels) if (level.Scene == scene) return level;
            return null;
        }

        /// <summary>Het regionale rijtuig is het ene rijtuig van de lijn, met de zittende reizigers erin: maximaal één.</summary>
        public static bool IsUnique(WagonKind kind) => kind is WagonKind.Regional or WagonKind.DieselCoachDoors or WagonKind.DiningCar;

        public static int PassengerCoachIndex(List<WagonKind> wagons)
        {
            int regional = wagons.IndexOf(WagonKind.Regional);
            return regional >= 0 ? regional : wagons.IndexOf(WagonKind.DieselCoachDoors);
        }

        /// <summary>Set-rijtuigen passen alleen achter hun eigen loc; de rest overal.</summary>
        public static bool Fits(WagonKind wagon, TrainKind train)
        {
            var info = Wagon(wagon);
            return !info.HasSet || info.Set == train;
        }

        public static IEnumerable<string> BreakdownsOf(TrainKind train, IEnumerable<WagonKind> wagons)
        {
            foreach (var part in Train(train).Breakdowns) yield return part;
            foreach (var wagon in wagons)
                foreach (var part in Wagon(wagon).Breakdowns) yield return part;
        }

        public static string FormatTickets(int amount) => amount.ToString("N0", GameLanguage.Culture);
    }
}
