using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Research;

namespace SpaceCompany.Core.Spacecraft
{
    using Math = System.Math;

    /// <summary>The places on a satellite where the designer picks a part.</summary>
    public enum SatelliteSlot
    {
        /// <summary>Antennas for a communications satellite, the camera or radar for an imaging one.</summary>
        Payload,
        Power,
        Propulsion,
        Shielding,
        /// <summary>Communications only: how traffic gets to the ground.</summary>
        Links,
        /// <summary>Communications only: what happens to the signal on board.</summary>
        Processing,
    }

    /// <summary>One choice for one slot. Its effects multiply together over the whole satellite.</summary>
    public sealed class SatellitePart
    {
        internal SatellitePart(string id, string name, SatelliteSlot slot, PayloadKind? kind, string requires, string effect)
        {
            Id = id;
            Name = name;
            Slot = slot;
            Kind = kind;
            Requires = requires;
            Effect = effect;
        }

        public string Id { get; }
        public string Name { get; }
        public SatelliteSlot Slot { get; }

        /// <summary>Only for this kind of satellite, or null for any.</summary>
        public PayloadKind? Kind { get; }

        /// <summary>Research node it needs, or null if it's always available.</summary>
        public string Requires { get; }

        /// <summary>What it does, in a sentence.</summary>
        public string Effect { get; }

        public double CostFactor { get; internal set; } = 1;
        public double CapacityFactor { get; internal set; } = 1;
        public double IncomeFactor { get; internal set; } = 1;
        public double ElevationReliefDeg { get; internal set; }
        public double LatencyBonus { get; internal set; }

        /// <summary>Propulsion: years of station keeping it carries (0 for other slots).</summary>
        public double LifeYears { get; internal set; }

        /// <summary>Shielding: life multiplier in low and geostationary orbit, and in the radiation belts of medium orbit.</summary>
        public double LifeFactor { get; internal set; } = 1;
        public double MediumOrbitLifeFactor { get; internal set; } = 1;

        public bool FitsOn(PayloadKind kind) => Kind == null || Kind == kind;
    }

    /// <summary>Every satellite part in the game.</summary>
    public static class SatellitePartCatalog
    {
        private static readonly List<SatellitePart> Parts = new List<SatellitePart>();

        public static IReadOnlyList<SatellitePart> All => Parts;

        static SatellitePartCatalog()
        {
            const PayloadKind C = PayloadKind.Communications, I = PayloadKind.EarthImaging;

            // Communications payloads: capacity, and how low in the sky dishes still work (coverage).
            Add("fixed-beams", "Fixed-beam antennas", SatelliteSlot.Payload, C, null, "Simple antennas pointed at the ground.");
            Add("phased-array", "Phased-array antennas", SatelliteSlot.Payload, C, Tech.PhasedArrays,
                "35% more capacity; dishes work 5\u00b0 lower in the sky, so each satellite covers more ground.", cost: 1.2, capacity: 1.35, relief: 5);
            Add("multibeam", "Multibeam V-band arrays", SatelliteSlot.Payload, C, Tech.MultibeamArrays,
                "90% more capacity; dishes work 8\u00b0 lower in the sky.", cost: 1.4, capacity: 1.9, relief: 8);

            // Imaging payloads: what the pictures sell for.
            Add("camera", "Medium-resolution camera", SatelliteSlot.Payload, I, null, "Pictures good enough for farms, maps and weather.");
            Add("high-res-optics", "High-resolution optics", SatelliteSlot.Payload, I, Tech.HighResOptics,
                "Sharper pictures: 45% more income.", cost: 1.25, income: 1.45);
            Add("radar", "Synthetic aperture radar", SatelliteSlot.Payload, I, Tech.Radar,
                "Sees through clouds and at night: 90% more income.", cost: 1.45, income: 1.9);

            // Power: more power drives more transmitters.
            Add("body-solar", "Body-mounted solar cells", SatelliteSlot.Power, null, null, "Cells on the satellite's sides. Enough for the basics.");
            Add("deployable-arrays", "Deployable solar arrays", SatelliteSlot.Power, null, Tech.DeployableArrays,
                "15% more capacity, 10% more imaging income.", cost: 1.08, capacity: 1.15, income: 1.1);
            Add("high-efficiency-power", "Triple-junction arrays and batteries", SatelliteSlot.Power, null, Tech.HighEfficiencyPower,
                "30% more capacity, 20% more imaging income.", cost: 1.15, capacity: 1.3, income: 1.2);

            // Propulsion: how long a satellite keeps its slot before it has to be retired.
            Add("no-propulsion", "No propulsion", SatelliteSlot.Propulsion, null, null, "Cheapest, but drifts and is done after 5 years.", cost: 0.95, life: 5);
            Add("cold-gas", "Cold-gas thrusters", SatelliteSlot.Propulsion, null, null, "Enough gas for 7 years.", life: 7);
            Add("hall-thrusters", "Hall-effect thrusters", SatelliteSlot.Propulsion, null, Tech.ElectricPropulsion,
                "Electric thrusters: 10 years in service.", cost: 1.1, life: 10);
            Add("ion-engines", "High-power ion engines", SatelliteSlot.Propulsion, null, Tech.IonEngines,
                "15 years in service.", cost: 1.2, life: 15);

            // Shielding: the radiation belts between about 2,000 and 20,000 km wear out ordinary electronics fast.
            Add("standard-parts", "Standard electronics", SatelliteSlot.Shielding, null, null,
                "Fine in low and geostationary orbit; in medium orbit's radiation belts it lasts half as long.", mediumLife: 0.5);
            Add("rad-hard", "Radiation-hardened electronics", SatelliteSlot.Shielding, null, Tech.RadHard,
                "Full life in medium orbit, 10% longer elsewhere.", cost: 1.12, lifeFactor: 1.1, mediumLife: 1);

            // Links: how traffic reaches the ground (and so the delay customers feel).
            Add("bent-pipe", "Relay through ground gateways", SatelliteSlot.Links, C, null, "Traffic goes straight down to the nearest gateway.");
            Add("laser-links", "Laser inter-satellite links", SatelliteSlot.Links, C, Tech.LaserLinks,
                "Traffic hops between satellites by laser: the quickest connection, and 10% more capacity.", cost: 1.12, capacity: 1.1, latency: 0.05);

            // Processing.
            Add("transparent", "Transparent transponders", SatelliteSlot.Processing, C, null, "Signals are amplified and sent back down as they came.");
            Add("digital-processing", "On-board digital processing", SatelliteSlot.Processing, C, Tech.DigitalPayloads,
                "Routes traffic in orbit: 20% more capacity and a quicker connection.", cost: 1.12, capacity: 1.2, latency: 0.03);
        }

        private static void Add(string id, string name, SatelliteSlot slot, PayloadKind? kind, string requires, string effect,
            double cost = 1, double capacity = 1, double income = 1, double relief = 0, double latency = 0, double life = 0,
            double lifeFactor = 1, double mediumLife = 1)
        {
            Parts.Add(new SatellitePart(id, name, slot, kind, requires, effect)
            {
                CostFactor = cost, CapacityFactor = capacity, IncomeFactor = income, ElevationReliefDeg = relief, LatencyBonus = latency,
                LifeYears = life, LifeFactor = lifeFactor, MediumOrbitLifeFactor = mediumLife,
            });
        }

        public static SatellitePart Get(string id) => Parts.FirstOrDefault(p => p.Id == id);

        /// <summary>The slots a kind of satellite has, in the order the designer shows them.</summary>
        public static IReadOnlyList<SatelliteSlot> SlotsFor(PayloadKind kind) =>
            kind == PayloadKind.Communications
                ? new[] { SatelliteSlot.Payload, SatelliteSlot.Power, SatelliteSlot.Propulsion, SatelliteSlot.Shielding, SatelliteSlot.Links, SatelliteSlot.Processing }
                : new[] { SatelliteSlot.Payload, SatelliteSlot.Power, SatelliteSlot.Propulsion, SatelliteSlot.Shielding };

        public static IEnumerable<SatellitePart> For(SatelliteSlot slot, PayloadKind kind) => Parts.Where(p => p.Slot == slot && p.FitsOn(kind));

        /// <summary>The basic part for a slot: needs no research.</summary>
        public static SatellitePart Basic(SatelliteSlot slot, PayloadKind kind) =>
            slot == SatelliteSlot.Propulsion ? Get("cold-gas") : For(slot, kind).First(p => p.Requires == null);

        public static string SlotName(SatelliteSlot slot)
        {
            switch (slot)
            {
                case SatelliteSlot.Payload: return "Payload";
                case SatelliteSlot.Power: return "Power";
                case SatelliteSlot.Propulsion: return "Propulsion";
                case SatelliteSlot.Shielding: return "Electronics";
                case SatelliteSlot.Links: return "Links";
                default: return "Processing";
            }
        }
    }

    /// <summary>
    /// A satellite the company designed: its kind, its mass and a part in each slot. Mass sets the size (capacity grows
    /// with it, and so does the launch); the parts multiply what each tonne does, how long it lasts and what it costs.
    /// </summary>
    public sealed class SatelliteDesign
    {
        private readonly Dictionary<SatelliteSlot, string> _parts = new Dictionary<SatelliteSlot, string>();

        public SatelliteDesign(string name, PayloadKind kind, double massKg)
        {
            if (kind != PayloadKind.Communications && kind != PayloadKind.EarthImaging) throw new ArgumentException("Only communications and imaging satellites are designed.", nameof(kind));
            Name = name;
            Kind = kind;
            MassKg = massKg;
            foreach (var slot in SatellitePartCatalog.SlotsFor(kind)) _parts[slot] = SatellitePartCatalog.Basic(slot, kind).Id;
        }

        public string Name { get; set; }
        public PayloadKind Kind { get; }

        /// <summary>Mass of one satellite.</summary>
        public double MassKg { get; set; }

        /// <summary>Bumped on every change, so screens know to redraw.</summary>
        public int Version { get; private set; }

        public SatellitePart Part(SatelliteSlot slot) =>
            _parts.TryGetValue(slot, out var id) ? SatellitePartCatalog.Get(id) ?? SatellitePartCatalog.Basic(slot, Kind) : null;

        public IEnumerable<SatellitePart> Parts => SatellitePartCatalog.SlotsFor(Kind).Select(Part);

        public void SetPart(SatelliteSlot slot, string partId)
        {
            var part = SatellitePartCatalog.Get(partId);
            if (part == null || part.Slot != slot || !part.FitsOn(Kind)) throw new ArgumentException($"{partId} doesn't fit the {slot} slot.", nameof(partId));
            _parts[slot] = partId;
            Version++;
        }

        public void SetMass(double massKg)
        {
            MassKg = Math.Max(1, massKg);
            Version++;
        }

        public SatelliteDesign Copy(string name)
        {
            var copy = new SatelliteDesign(name, Kind, MassKg);
            foreach (var pair in _parts) copy._parts[pair.Key] = pair.Value;
            return copy;
        }

        /// <summary>The first part the company doesn't know how to build, or null if it can build them all.</summary>
        public SatellitePart MissingPart(ResearchState research) =>
            Parts.FirstOrDefault(p => p.Requires != null && !research.Knows(p.Requires));

        /// <summary>
        /// How a satellite of this design performs at this altitude. <paramref name="expertise"/> gives the builder's mastery
        /// (0 to 1) of a part's technology: a mastered part does up to a quarter more than when new, and its extra cost
        /// shrinks by up to a quarter. Basic parts need no research and don't change.
        /// </summary>
        public SatellitePerformance Performance(double altitudeKm, Func<string, double> expertise = null)
        {
            double baseLife = SatellitePartCatalog.Get("cold-gas").LifeYears;
            double cost = 1, capacity = 1, income = 1, relief = 0, latency = 0, life = baseLife, lifeFactor = 1;
            bool medium = altitudeKm > Coverage.LowOrbitMaxKm && altitudeKm < Coverage.GeostationaryAltitudeKm - 500;
            foreach (var p in Parts)
            {
                double e = p.Requires != null && expertise != null ? Math.Max(0, Math.Min(1, expertise(p.Requires))) : 0;
                double boost = 1 + ResearchState.MaxExpertiseBonus * e;
                cost *= 1 + (p.CostFactor - 1) * (p.CostFactor > 1 ? 1 - ResearchState.MaxExpertiseBonus * e : 1);
                capacity *= 1 + (p.CapacityFactor - 1) * boost;
                income *= 1 + (p.IncomeFactor - 1) * boost;
                relief += p.ElevationReliefDeg * boost;
                latency += p.LatencyBonus * boost;
                if (p.Slot == SatelliteSlot.Propulsion) life = p.LifeYears > baseLife ? baseLife + (p.LifeYears - baseLife) * boost : p.LifeYears;
                double f = medium ? p.MediumOrbitLifeFactor : p.LifeFactor;
                lifeFactor *= f > 1 ? 1 + (f - 1) * boost : f;
            }
            return new SatellitePerformance(capacity, relief, latency, life * lifeFactor, income, cost);
        }
    }

    /// <summary>What a built satellite does: kept with it in orbit, so redesigning later doesn't change satellites already flying.</summary>
    public readonly struct SatellitePerformance
    {
        public SatellitePerformance(double capacityFactor, double elevationReliefDeg, double latencyBonus, double lifeYears, double incomeFactor = 1,
            double costFactor = 1)
        {
            CapacityFactor = capacityFactor;
            ElevationReliefDeg = elevationReliefDeg;
            LatencyBonus = latencyBonus;
            LifeYears = lifeYears;
            IncomeFactor = incomeFactor;
            CostFactor = costFactor;
        }

        /// <summary>Satellites from before the designer, rivals' satellites and other undesigned ones.</summary>
        public static SatellitePerformance Standard => new SatellitePerformance(1, 0, 0, SatelliteEconomics.LifeYears);

        /// <summary>Capacity per tonne, relative to the basic design.</summary>
        public double CapacityFactor { get; }

        /// <summary>How many degrees lower in the sky users' dishes still work (a wider footprint).</summary>
        public double ElevationReliefDeg { get; }

        /// <summary>Added to how customers rate the delay (see <see cref="Coverage.LatencyFactor(double, double)"/>).</summary>
        public double LatencyBonus { get; }

        public double LifeYears { get; }

        /// <summary>Imaging income relative to the basic camera.</summary>
        public double IncomeFactor { get; }

        /// <summary>Build cost relative to a basic satellite of the same mass.</summary>
        public double CostFactor { get; }

        /// <summary>The same satellite with a different lifespan.</summary>
        public SatellitePerformance WithLife(double lifeYears) =>
            new SatellitePerformance(CapacityFactor, ElevationReliefDeg, LatencyBonus, lifeYears, IncomeFactor, CostFactor);
    }
}
