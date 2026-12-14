// Conductor Chaos — de samenstelling voor een dienst (issue #239): welke loc en welke wagons in welke volgorde.
// De host kiest; de server zet precies dit treinstel op het vertrekspoor. Clients krijgen dezelfde keuze via DepotSync,
// zodat ze bij het laden van de scène dezelfde loc tonen.
using System.Collections.Generic;
using Unity.Netcode;

namespace ConductorChaos.Depot
{
    public sealed class DepotLoadout
    {
        public TrainKind Train = TrainKind.Steam;
        /// <summary>Vrij rijden door het Bergland: elke loc mag mee, ook een die nog niet gekocht is. Niet opgeslagen.</summary>
        public bool FreeRide;
        public readonly List<WagonKind> Wagons = new();

        /// <summary>De keuze die de host in het depot maakt (alleen lokaal).</summary>
        public static DepotLoadout Selection
        {
            get => selection ??= DepotProgress.LoadLastLoadout().Sanitized(true);
            private set => selection = value;
        }
        private static DepotLoadout selection;
        /// <summary>De keuze zoals de host die doorstuurde (clients).</summary>
        public static DepotLoadout Received { get; internal set; } = new DepotLoadout().Sanitized(false);

        /// <summary>De loadout voor de geladen dienst: de host gebruikt zijn eigen keuze, clients wat de host stuurde.</summary>
        public static DepotLoadout Active
        {
            get
            {
                var network = NetworkManager.Singleton;
                return network && network.IsListening && !network.IsServer ? Received : Selection;
            }
        }

        internal static DepotLoadout ForScene(string scene)
        {
            if (Active.FreeRide) return Active;
            var level = DepotCatalog.LevelForScene(scene);
            if (level == null || level.CanChooseLoadout) return Active;
            var starter = new DepotLoadout();
            starter.Wagons.AddRange(DepotCatalog.StarterWagons);
            return starter;
        }

        public static void SetSelection(DepotLoadout loadout)
        {
            Selection = loadout.Sanitized(true);
            DepotProgress.SaveLastLoadout(Selection);
            DepotSync.MarkDirty();
        }

        // Both the picker and the host use this formation. The steam tender is part of the locomotive.
        internal static WagonKind[] FreeRideWagons(TrainKind train) => train switch
        {
            TrainKind.Diesel => new[] { WagonKind.DieselCoachDoors, WagonKind.DiningCar, WagonKind.Cargo },
            TrainKind.Modern => new[] { WagonKind.ModernCoach, WagonKind.DiningCar, WagonKind.ModernCoach },
            TrainKind.Futuristic => new[] { WagonKind.FuturisticCoach, WagonKind.FuturisticCoach, WagonKind.FuturisticCoach },
            _ => new[] { WagonKind.Regional, WagonKind.Cattle, WagonKind.Flatbed }
        };

        /// <summary>Host: kies de loc voor vrij rijden; de gewone depotkeuze blijft bewaard.</summary>
        public static void StartFreeRide(TrainKind train)
        {
            Selection = new DepotLoadout { Train = train, FreeRide = true };
            Selection.Wagons.AddRange(FreeRideWagons(train));
            DepotSync.MarkDirty();
        }

        /// <summary>Terug naar de opgeslagen depotkeuze zodra er geen vrije rit meer start.</summary>
        internal static void EndFreeRide()
        {
            if (selection is { FreeRide: true }) ForgetSelection();
        }

        internal static void ForgetSelection()
        {
            selection = null;
            DepotSync.MarkDirty();
        }

        public DepotLoadout Clone()
        {
            var copy = new DepotLoadout { Train = Train, FreeRide = FreeRide };
            copy.Wagons.AddRange(Wagons);
            return copy;
        }

        public int MaxWagons => DepotCatalog.Train(Train).MaxWagons;

        /// <summary>Maakt de samenstelling geldig: loc en wagons in bezit (alleen als checkOwnership), set-rijtuigen achter hun
        /// eigen loc, hooguit één regionaal rijtuig en niet meer dan de loc trekt.</summary>
        public DepotLoadout Sanitized(bool checkOwnership)
        {
            var result = new DepotLoadout { Train = Train, FreeRide = FreeRide };
            checkOwnership &= !FreeRide;
            if (checkOwnership && !DepotProgress.Owns(result.Train)) result.Train = TrainKind.Steam;
            foreach (var saved in Wagons)
            {
                // Oude samenstellingen met het rijtuig zonder deuren krijgen het standaard dieselrijtuig.
                var wagon = saved == WagonKind.DieselCoach ? WagonKind.DieselCoachDoors : saved;
                if (!DepotCatalog.Fits(wagon, result.Train) || DepotCatalog.Wagon(wagon).Hidden) continue;
                if (checkOwnership && !DepotProgress.Owns(wagon)) continue;
                if (DepotCatalog.IsUnique(wagon) && result.Wagons.Contains(wagon)) continue;
                result.Wagons.Add(wagon);
            }
            int max = result.MaxWagons;
            if (result.Wagons.Count > max) result.Wagons.RemoveRange(max, result.Wagons.Count - max);
            return result;
        }

        public void Write(FastBufferWriter writer)
        {
            writer.WriteValueSafe((byte)((byte)Train | (FreeRide ? FreeRideBit : 0)));
            writer.WriteValueSafe((byte)Wagons.Count);
            foreach (var wagon in Wagons) writer.WriteValueSafe((byte)wagon);
        }

        public static DepotLoadout Read(FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte train);
            reader.ReadValueSafe(out byte count);
            var loadout = new DepotLoadout { Train = (TrainKind)System.Math.Min(train & ~FreeRideBit, 3), FreeRide = (train & FreeRideBit) != 0 };
            for (int i = 0; i < count && i < 8; i++)
            {
                reader.ReadValueSafe(out byte wagon);
                if (wagon < DepotCatalog.Wagons.Length) loadout.Wagons.Add((WagonKind)wagon);
            }
            return loadout.Sanitized(false);
        }

        public bool SameAs(DepotLoadout other)
        {
            if (other == null || other.Train != Train || other.FreeRide != FreeRide || other.Wagons.Count != Wagons.Count) return false;
            for (int i = 0; i < Wagons.Count; i++) if (Wagons[i] != other.Wagons[i]) return false;
            return true;
        }

        public const int ByteSize = 2 + 8;
        private const int FreeRideBit = 0x80; // in the train byte, so the message size stays the same
    }
}
