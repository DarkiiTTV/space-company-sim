using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Save;
using SpaceCompany.Core.Spacecraft;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    /// <summary>Satellite designs: parts unlocked by research, and what they change in orbit.</summary>
    public class SatelliteDesignTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company Operator(double cash = 2_000) =>
            new Company("Net Co", new FinancialStart { CashMillions = cash }.Create(Start), CompanyFocus.SatelliteOperator, team: ResearchTeam.None);

        /// <summary>Buys satellites of a design from a maker, delivered by the given day, so they can be launched.</summary>
        private static double Stock(Company company, SatelliteDesign design, int count, DateTime arrives)
        {
            double cost = company.DesignListCostMillions(design, count) * Company.MakerMarkup;
            company.AddBoughtOrder(design, count, cost, "kettleby", "Kettleby Space", Start, arrives);
            company.Advance(arrives);
            return cost;
        }

        private static SatelliteDesign Best(PayloadKind kind, double kg)
        {
            var design = new SatelliteDesign("Best", kind, kg);
            foreach (var slot in SatellitePartCatalog.SlotsFor(kind)) design.SetPart(slot, SatellitePartCatalog.For(slot, kind).Last().Id);
            return design;
        }

        [Test]
        public void EveryPartIsUnlockedByARealResearchNode()
        {
            foreach (var part in SatellitePartCatalog.All)
            {
                if (part.Requires != null) Assert.That(TechTree.Exists(part.Requires), part.Id);
            }
            foreach (var kind in new[] { PayloadKind.Communications, PayloadKind.EarthImaging })
            {
                foreach (var slot in SatellitePartCatalog.SlotsFor(kind))
                {
                    Assert.That(SatellitePartCatalog.Basic(slot, kind).Requires, Is.Null, $"{kind} {slot} has a free part");
                    Assert.That(SatellitePartCatalog.For(slot, kind).Count(), Is.GreaterThan(1), $"{kind} {slot} has something to research");
                }
            }
            Assert.That(TechTree.All.Any(n => n.Branch == TechBranch.Payloads && n.Era == 1), Is.True);
        }

        [Test]
        public void BetterPartsNeedResearch()
        {
            var op = Operator();
            var basic = new SatelliteDesign("Basic", PayloadKind.Communications, 300);
            Assert.That(op.DesignProblem(basic, 300), Is.Null);

            var best = Best(PayloadKind.Communications, 300);
            Assert.That(op.DesignProblem(best, 300), Does.Contain("research"));
            foreach (var part in best.Parts.Where(p => p.Requires != null)) op.Research.Learn(part.Requires);
            Assert.That(op.DesignProblem(best, 300), Is.Null);
            Assert.That(op.DesignProblem(best, 50_000), Does.Contain("bus"));
            Assert.Throws<ArgumentException>(() => basic.SetPart(SatelliteSlot.Payload, "camera"), "a camera doesn't go on a comsat");
        }

        [Test]
        public void ResearchedPartsCarryMoreCoverMoreAnswerFasterAndLastLonger()
        {
            var basic = new SatelliteDesign("Basic", PayloadKind.Communications, 300).Performance(550);
            var best = Best(PayloadKind.Communications, 300).Performance(550);
            Assert.That(basic.CapacityFactor, Is.EqualTo(1));
            Assert.That(basic.LifeYears, Is.EqualTo(7));
            Assert.That(best.CapacityFactor, Is.GreaterThan(2.5));
            Assert.That(best.ElevationReliefDeg, Is.GreaterThan(5));
            Assert.That(best.LatencyBonus, Is.GreaterThanOrEqualTo(0.08));
            Assert.That(best.LifeYears, Is.GreaterThan(15));
            Assert.That(best.CostFactor, Is.GreaterThan(basic.CostFactor));

            var basicShell = new Shell(550, 53, 100, 300, 0, basic.CapacityFactor, basic.ElevationReliefDeg, basic.LatencyBonus);
            var bestShell = new Shell(550, 53, 100, 300, 0, best.CapacityFactor, best.ElevationReliefDeg, best.LatencyBonus);
            Assert.That(Coverage.CapacityUnits(bestShell), Is.GreaterThan(2.5 * Coverage.CapacityUnits(basicShell)));
            Assert.That(Coverage.FootprintDeg(bestShell, NetworkProduct.Broadband), Is.GreaterThan(Coverage.FootprintDeg(basicShell, NetworkProduct.Broadband)));
            var europe = NetworkRegions.Get("europe");
            Assert.That(Coverage.InRegion(new[] { bestShell }, europe, NetworkProduct.Broadband).Availability,
                Is.GreaterThan(Coverage.InRegion(new[] { basicShell }, europe, NetworkProduct.Broadband).Availability));
            Assert.That(Coverage.LatencyFactor(basicShell), Is.LessThan(1));
            Assert.That(Coverage.LatencyFactor(bestShell), Is.EqualTo(1));
        }

        [Test]
        public void MediumOrbitRadiationNeedsHardenedElectronics()
        {
            var design = new SatelliteDesign("MEO", PayloadKind.Communications, 1_000);
            Assert.That(design.Performance(8_000).LifeYears, Is.EqualTo(design.Performance(550).LifeYears / 2).Within(1e-9));
            design.SetPart(SatelliteSlot.Shielding, "rad-hard");
            Assert.That(design.Performance(8_000).LifeYears, Is.EqualTo(7).Within(1e-9));
            Assert.That(design.Performance(550).LifeYears, Is.EqualTo(7.7).Within(1e-9));
        }

        [Test]
        public void BetterCamerasEarnMore()
        {
            var op = Operator();
            op.Research.Learn(Tech.Imaging);
            var basic = new SatelliteDesign("Imager", PayloadKind.EarthImaging, 200);
            var radar = new SatelliteDesign("Radar", PayloadKind.EarthImaging, 200);
            radar.SetPart(SatelliteSlot.Payload, "radar");
            Assert.That(op.DesignIncomeMillions(radar), Is.EqualTo(op.DesignIncomeMillions(basic) * 1.9).Within(1e-9));
            Assert.That(op.DesignUnitCostMillions(radar), Is.GreaterThan(op.DesignUnitCostMillions(basic)));
        }

        [Test]
        public void ALaunchedDesignKeepsItsPerformanceInOrbit()
        {
            var op = Operator();
            op.Research.Learn(Tech.PhasedArrays);
            op.Research.Learn(Tech.ElectricPropulsion);
            var design = new SatelliteDesign("Array sat", PayloadKind.Communications, 300);
            design.SetPart(SatelliteSlot.Payload, "phased-array");
            design.SetPart(SatelliteSlot.Propulsion, "hall-thrusters");

            var site = LaunchSiteCatalog.Get("cape-canaveral");
            var hired = LaunchMarket.Vehicles().Last();
            var plan = LaunchPlanner.Plan(site, hired.ToDesign(), 300 * 10, new LaunchTarget("LEO", 1_200_000, 53), Start.AddDays(1));
            Assume.That(plan.CanReachOrbit, plan.Problem);
            double cash = op.FundsMillions;
            Assert.Throws<InvalidOperationException>(() =>
                op.RecordLaunch(plan, hired.Name, "Array 1", hired.CostMillions, PayloadKind.TestMass, count: 10, design: design), "none built yet");
            double satellites = Stock(op, design, 10, Start.AddDays(1));
            Assert.That(op.StoredCount(design), Is.EqualTo(10));
            op.RecordLaunch(plan, hired.Name, "Array 1", hired.CostMillions, PayloadKind.TestMass, count: 10, design: design);
            Assert.That(op.FundsMillions, Is.EqualTo(cash - hired.CostMillions - satellites).Within(1e-6));
            Assert.That(op.StoredCount(design), Is.EqualTo(0));
            Assert.That(op.Finances.InventoryMillions, Is.EqualTo(0).Within(1e-9));

            var sats = op.Satellites.Single();
            Assert.That(sats.Kind, Is.EqualTo(PayloadKind.Communications), "the design decides the kind");
            Assert.That(sats.DesignName, Is.EqualTo("Array sat"));
            Assert.That(sats.Performance.CapacityFactor, Is.EqualTo(1.35).Within(1e-9));
            Assert.That(sats.Performance.LifeYears, Is.EqualTo(10));
            Assert.That(sats.InService(Start.AddYears(9)), Is.True);
            Assert.That(sats.InService(Start.AddYears(11)), Is.False);
            Assert.That(sats.ServiceCapacity, Is.EqualTo(10 * (1 + (int)Math.Floor(0.3 * 3 * 1.35))));

            // Changing the design afterwards doesn't change what is already flying.
            design.SetPart(SatelliteSlot.Payload, "fixed-beams");
            Assert.That(op.Satellites.Single().Performance.CapacityFactor, Is.EqualTo(1.35).Within(1e-9));

            var shell = op.NetworkShells(Start.AddDays(2)).Single();
            Assert.That(shell.CapacityFactor, Is.EqualTo(1.35).Within(1e-9));
            Assert.That(shell.ElevationReliefDeg, Is.EqualTo(5));

            // A second batch of another design in the same orbit is a separate shell.
            var plan2 = LaunchPlanner.Plan(site, hired.ToDesign(), 300 * 10, new LaunchTarget("LEO", 1_200_000, 53), Start.AddDays(40));
            var basic = new SatelliteDesign("Basic", PayloadKind.Communications, 300);
            Stock(op, basic, 10, Start.AddDays(40));
            op.RecordLaunch(plan2, hired.Name, "Basic 1", hired.CostMillions, PayloadKind.Communications, count: 10, design: basic);
            Assert.That(op.NetworkShells(Start.AddDays(41)).Count, Is.EqualTo(2));
        }

        [Test]
        public void CompaniesGetAStarterDesignForWhatTheyCanBuild()
        {
            var op = Operator();
            op.Advance(Start.AddDays(1));
            Assert.That(op.SatelliteDesigns.Count(d => d.Kind == PayloadKind.Communications), Is.EqualTo(1));
            Assert.That(op.SatelliteDesigns.Any(d => d.Kind == PayloadKind.EarthImaging), Is.False, "operators don't know imaging yet");

            op.Research.Learn(Tech.Imaging);
            op.Advance(Start.AddDays(2));
            Assert.That(op.SatelliteDesigns.Count(d => d.Kind == PayloadKind.EarthImaging), Is.EqualTo(1));

            var launcher = new Company("Rockets Co", new FinancialStart { CashMillions = 100 }.Create(Start), CompanyFocus.LaunchProvider, team: ResearchTeam.None);
            launcher.Advance(Start.AddDays(1));
            Assert.That(launcher.SatelliteDesigns, Is.Empty);
        }

        [Test]
        public void RealCompanyStartsKnowNoPayloads()
        {
            foreach (var id in new[] { "spacex", "rocketlab", "blueorigin", "firefly", "isar" })
            {
                var preset = CompanyPresets.Get(id);
                Assume.That(preset, Is.Not.Null, id);
                foreach (var tech in preset.KnownTech)
                {
                    var branch = TechTree.Get(tech).Branch;
                    Assert.That(branch, Is.Not.EqualTo(TechBranch.Satellites).And.Not.EqualTo(TechBranch.Payloads), $"{id} knows {tech}");
                }
            }
        }

        [Test]
        public void DesignsAndSatellitePartsAreSavedAndLoaded()
        {
            var op = Operator();
            op.Research.Learn(Tech.PhasedArrays);
            op.Advance(Start.AddDays(1));
            var design = new SatelliteDesign("Array sat", PayloadKind.Communications, 420);
            design.SetPart(SatelliteSlot.Payload, "phased-array");
            op.AddSatelliteDesign(design);
            op.RestoreSatellite(new OwnedSatellite("Array 1", PayloadKind.Communications, 420, Start, 30, 1_200, 53, 0,
                design.Performance(1_200), design.Name));
            var market = new ContractMarket(op, Start, 3, RivalCatalog.Create(null), 50);

            var data = new SaveData { Name = "Designs", SavedAtUtc = Start, NowUtc = Start.AddDays(1), Company = op, Market = market };
            string text = SaveGame.Write(data);
            var loaded = SaveGame.Read(text, 3);
            Assert.That(SaveGame.Write(loaded), Is.EqualTo(text));

            var back = loaded.Company.SatelliteDesigns.Single(d => d.Name == "Array sat");
            Assert.That(back.MassKg, Is.EqualTo(420));
            Assert.That(back.Part(SatelliteSlot.Payload).Id, Is.EqualTo("phased-array"));
            var sats = loaded.Company.Satellites.Single();
            Assert.That(sats.DesignName, Is.EqualTo("Array sat"));
            Assert.That(sats.Performance.CapacityFactor, Is.EqualTo(1.35).Within(1e-9));
            Assert.That(sats.Performance.ElevationReliefDeg, Is.EqualTo(5));
            Assert.That(loaded.Market.Network.RivalNetwork("spacex").Shells.All(s => s.LatencyBonus > 0), Is.True, "SpaceX keeps its laser links");
        }

        [Test]
        public void SatellitesFromOlderSavesStayStandard()
        {
            var op = Operator();
            op.RestoreSatellite(new OwnedSatellite("Old", PayloadKind.Communications, 300, Start, 5));
            var market = new ContractMarket(op, Start, 3, new RivalCompany[0], 50);
            string text = SaveGame.Write(new SaveData { Name = "Old", SavedAtUtc = Start, NowUtc = Start, Company = op, Market = market });
            // Strip what newer saves write about parts.
            int at = text.IndexOf("\"design\"", StringComparison.Ordinal);
            Assume.That(at, Is.GreaterThan(0));
            var json = Json.Parse(text);
            var satellite = json["company"]["satellites"][0];
            Assert.That(satellite.Has("performance"), Is.True);
            var loaded = SaveGame.Read(text.Replace("\"performance\"", "\"oldPerformance\""), 3);
            var sats = loaded.Company.Satellites.Single();
            Assert.That(sats.Performance.CapacityFactor, Is.EqualTo(1));
            Assert.That(sats.Performance.LifeYears, Is.EqualTo(SatelliteEconomics.LifeYears));
        }
    }
}
