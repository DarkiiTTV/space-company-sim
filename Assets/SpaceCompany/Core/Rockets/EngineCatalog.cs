using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Rockets
{
    public enum PropellantType
    {
        /// <summary>Refined kerosene and liquid oxygen: dense, cheap, moderate efficiency.</summary>
        Kerolox,
        /// <summary>Liquid methane and liquid oxygen: good efficiency, reusable-friendly.</summary>
        Methalox,
        /// <summary>Liquid hydrogen and liquid oxygen: highest efficiency, bulky tanks.</summary>
        Hydrolox,
        /// <summary>Propane and liquid oxygen: denser and colder-stored than kerosene, simple to handle.</summary>
        Propalox,
    }

    /// <summary>
    /// An engine model the player can put on a stage. Generic engines (no <see cref="Maker"/>) have
    /// original names and are open to every company that researches them; real engines belong to their real-world maker;
    /// engines a maker sells to anyone (<see cref="SoldToAll"/>) can be bought without research, and the maker is paid
    /// for every one that flies.
    /// </summary>
    public sealed class EngineModel
    {
        public EngineModel(string id, string name, PropellantType propellant, double thrustSeaLevelN, double thrustVacuumN,
            double ispSeaLevelS, double ispVacuumS, double massKg, double costMillions, string description,
            string maker = null, bool soldToAll = false)
        {
            Id = id;
            Name = name;
            Propellant = propellant;
            ThrustSeaLevelN = thrustSeaLevelN;
            ThrustVacuumN = thrustVacuumN;
            IspSeaLevelS = ispSeaLevelS;
            IspVacuumS = ispVacuumS;
            MassKg = massKg;
            CostMillions = costMillions;
            Description = description;
            Maker = maker;
            SoldToAll = soldToAll;
        }

        public string Id { get; }
        public string Name { get; }
        public PropellantType Propellant { get; }
        public double ThrustSeaLevelN { get; }
        public double ThrustVacuumN { get; }
        public double IspSeaLevelS { get; }
        public double IspVacuumS { get; }
        public double MassKg { get; }
        public double CostMillions { get; }
        public string Description { get; }

        /// <summary>Id of the company that builds this engine, or null for a generic engine anyone can research.</summary>
        public string Maker { get; }

        /// <summary>
        /// The maker sells it to any company: no research needed, but it costs the maker's list price (company discounts
        /// don't apply) and the maker is paid for each engine flown. A company that owns the maker builds it in-house for less.
        /// </summary>
        public bool SoldToAll { get; }

        /// <summary>Whether a company started from <paramref name="presetId"/> (null for a custom start-up) may use it.</summary>
        public bool AvailableTo(string presetId) => Maker == null || Maker == presetId || SoldToAll;

        /// <summary>Vacuum-optimised engines have no useful thrust at sea level and can't be used on a first stage.</summary>
        public bool IsVacuumOnly => ThrustSeaLevelN <= 0;
    }

    public static class EngineCatalog
    {
        public static IReadOnlyList<EngineModel> All { get; } = new List<EngineModel>
        {
            new EngineModel("pip", "Pip", PropellantType.Kerolox, 75_000, 85_000, 270, 305, 120, 0.25,
                "Small pump-fed kerosene engine for light launchers."),
            new EngineModel("pip-v", "Pip-V", PropellantType.Kerolox, 0, 92_000, 0, 330, 140, 0.35,
                "Pip with a large vacuum nozzle for upper stages."),
            new EngineModel("corvid", "Corvid", PropellantType.Kerolox, 850_000, 930_000, 282, 311, 1_000, 1.2,
                "Workhorse kerosene booster engine."),
            new EngineModel("corvid-v", "Corvid-V", PropellantType.Kerolox, 0, 950_000, 0, 340, 1_100, 1.6,
                "Corvid with a vacuum nozzle for upper stages."),
            new EngineModel("halyard", "Halyard", PropellantType.Hydrolox, 0, 110_000, 0, 450, 300, 4.0,
                "Efficient hydrogen upper-stage engine for high-energy orbits."),
            new EngineModel("tempest", "Tempest", PropellantType.Methalox, 2_200_000, 2_450_000, 327, 350, 1_600, 3.0,
                "Large methane engine for heavy boosters."),
            new EngineModel("tempest-v", "Tempest-V", PropellantType.Methalox, 0, 2_500_000, 0, 375, 1_900, 3.6,
                "Tempest with a vacuum nozzle."),

            // Real engines, for the real-company starts. Thrust and Isp are approximate public figures;
            // masses that aren't published and all costs are game estimates.
            new EngineModel("merlin-1d", "Merlin 1D", PropellantType.Kerolox, 845_000, 914_000, 282, 311, 470, 1.0,
                "SpaceX's kerosene booster engine; nine of them power a Falcon 9 first stage.", "spacex"),
            new EngineModel("merlin-vac", "Merlin Vacuum", PropellantType.Kerolox, 0, 981_000, 0, 348, 490, 1.5,
                "Merlin with a large vacuum nozzle for the Falcon 9 second stage.", "spacex"),
            new EngineModel("rutherford", "Rutherford", PropellantType.Kerolox, 24_900, 26_000, 303, 311, 35, 0.15,
                "Rocket Lab's small 3D-printed engine with battery-driven electric pumps.", "rocketlab"),
            new EngineModel("rutherford-vac", "Rutherford Vacuum", PropellantType.Kerolox, 0, 25_800, 0, 343, 40, 0.2,
                "Rutherford with a vacuum nozzle for Electron's second stage.", "rocketlab"),
            new EngineModel("be-4", "BE-4", PropellantType.Methalox, 2_400_000, 2_650_000, 310, 340, 2_100, 4.0,
                "Blue Origin's big methane engine; seven lift New Glenn.", "blueorigin"),
            new EngineModel("be-3u", "BE-3U", PropellantType.Hydrolox, 0, 710_000, 0, 445, 900, 4.5,
                "Blue Origin's hydrogen upper-stage engine.", "blueorigin"),
            new EngineModel("reaver", "Reaver", PropellantType.Kerolox, 184_000, 201_000, 296, 311, 220, 0.4,
                "Firefly's kerosene booster engine; four power the Alpha first stage.", "firefly"),
            new EngineModel("lightning", "Lightning", PropellantType.Kerolox, 0, 70_100, 0, 322, 120, 0.5,
                "Firefly's upper-stage engine for Alpha.", "firefly"),
            new EngineModel("aquila", "Aquila", PropellantType.Propalox, 75_000, 84_000, 290, 320, 150, 0.35,
                "Isar Aerospace's propane engine; nine on the Spectrum first stage.", "isar"),
            new EngineModel("aquila-vac", "Aquila Vacuum", PropellantType.Propalox, 0, 94_000, 0, 340, 170, 0.45,
                "Aquila with a vacuum nozzle for Spectrum's second stage.", "isar"),

            // Engines Corvane Propulsion (a fictional engine maker) sells to any company. List prices include its margin.
            new EngineModel("kite", "Corvane Kite", PropellantType.Kerolox, 120_000, 132_000, 292, 316, 180, 0.55,
                "Corvane's off-the-shelf small kerosene engine. Bought, not researched: Corvane is paid for every one you fly.",
                CorvaneId, soldToAll: true),
            new EngineModel("kite-v", "Corvane Kite Vacuum", PropellantType.Kerolox, 0, 140_000, 0, 338, 200, 0.7,
                "Kite with a vacuum nozzle for upper stages, bought from Corvane.", CorvaneId, soldToAll: true),
            new EngineModel("osprey", "Corvane Osprey", PropellantType.Methalox, 1_050_000, 1_160_000, 318, 344, 1_250, 2.6,
                "Corvane's medium methane booster engine, bought from Corvane for each rocket you build.", CorvaneId, soldToAll: true),
            new EngineModel("osprey-v", "Corvane Osprey Vacuum", PropellantType.Methalox, 0, 1_200_000, 0, 368, 1_450, 3.2,
                "Osprey with a vacuum nozzle for upper stages, bought from Corvane.", CorvaneId, soldToAll: true),
            new EngineModel("lantern", "Corvane Lantern", PropellantType.Hydrolox, 0, 250_000, 0, 455, 450, 5.5,
                "Corvane's hydrogen upper-stage engine for high orbits, bought from Corvane.", CorvaneId, soldToAll: true),
        };

        /// <summary>The engine maker that sells engines to every company.</summary>
        public const string CorvaneId = "corvane";

        /// <summary>
        /// Share of an engine's list price it costs its maker to build: a company that owns the maker pays this, and the
        /// maker keeps the rest of each sale as margin.
        /// </summary>
        public const double InHouseShare = 0.6;

        /// <summary>Engines a company may use: the generic ones, its own real engines, and engines sold to anyone.</summary>
        public static IReadOnlyList<EngineModel> AvailableTo(string presetId)
        {
            var list = new List<EngineModel>();
            foreach (var e in All)
            {
                if (e.AvailableTo(presetId)) list.Add(e);
            }
            return list;
        }

        public static EngineModel Get(string id)
        {
            foreach (var e in All)
            {
                if (e.Id == id) return e;
            }
            throw new ArgumentException("Unknown engine: " + id, nameof(id));
        }

        /// <summary>Tank structure as a fraction of the propellant it holds.</summary>
        public static double TankMassFraction(PropellantType propellant)
        {
            switch (propellant)
            {
                case PropellantType.Hydrolox: return 0.11;
                case PropellantType.Methalox: return 0.06;
                default: return 0.05;
            }
        }

        /// <summary>Tank cost in millions of dollars per tonne of propellant.</summary>
        public static double TankCostPerTonneMillions(PropellantType propellant)
        {
            switch (propellant)
            {
                case PropellantType.Hydrolox: return 0.012;
                case PropellantType.Methalox: return 0.005;
                default: return 0.004;
            }
        }
    }
}
