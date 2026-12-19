using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class ReliabilityTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static Company Launcher(double cash = 400)
        {
            var company = new Company("Reliable Co", new FinancialStart { CashMillions = cash }.Create(Start), CompanyFocus.LaunchProvider,
                team: ResearchTeam.None);
            company.Research.Learn(Tech.Telemetry);
            return company;
        }

        [Test]
        public void NewDesignsAreRiskiestAndLearnFromEveryFlight()
        {
            var skylark = RocketBlueprint.Skylark();
            double first = LaunchReliability.FailureChance(skylark, 0);
            Assert.That(first, Is.InRange(0.08, 0.15), "roughly one in ten first flights fail");
            Assert.That(LaunchReliability.FailureChance(skylark, 5), Is.LessThan(first * 0.4));
            int mature = LaunchReliability.FlightsToMature;
            Assert.That(LaunchReliability.FailureChance(skylark, mature), Is.EqualTo(first * LaunchReliability.MatureShare).Within(1e-12));
            Assert.That(LaunchReliability.FailureChance(skylark, mature + 50), Is.EqualTo(first * LaunchReliability.MatureShare).Within(1e-12),
                "a mature rocket stops getting safer");

            var bigger = new RocketBlueprint("Big", new[]
            {
                new StageBlueprint("corvid", 20, 600), new StageBlueprint("corvid-v", 2, 100), new StageBlueprint("pip-v", 1, 5),
            });
            Assert.That(LaunchReliability.FailureChance(bigger, 0), Is.GreaterThan(first), "more stages and engines, more to go wrong");

            var hired = RocketBlueprint.Skylark();
            hired.HirePriceMillions = 8;
            Assert.That(LaunchReliability.FailureChance(hired, 0), Is.EqualTo(LaunchReliability.HiredFailureChance));
        }

        [Test]
        public void RealRocketsComeWithTheirRecordAndQualityWorkHelps()
        {
            var preset = CompanyPresets.Get("rocketlab");
            var company = new Company(preset.Name, new FinancialStart { CashMillions = 500 }.Create(Start), CompanyFocus.LaunchProvider,
                preset.KnownTech, preset.Team) { Profile = preset.CreateProfile() };
            preset.SetUpFacilities(company.Facilities);
            var electron = preset.CreateRockets().First();
            Assert.That(company.FlightsOf(electron), Is.GreaterThan(50));
            Assert.That(company.Reliability(electron), Is.GreaterThan(0.98));

            var newDesign = RocketBlueprint.Skylark();
            Assert.That(company.Reliability(newDesign), Is.LessThan(0.93));

            // A quality assurance lab cuts the risk by a quarter.
            var startup = Launcher();
            double before = startup.FailureChance(newDesign);
            var factory = startup.Facilities.Get(FacilityKind.RocketFactory);
            startup.Facilities.StartModule(factory, ModuleCatalog.Get(ModuleCatalog.QualityLab), Start);
            startup.Advance(Start.AddMonths(6));
            Assert.That(startup.FailureChance(newDesign), Is.EqualTo(before * 0.75).Within(1e-12));
        }

        [Test]
        public void FailuresComeAsOftenAsTheOddsSay()
        {
            var rocket = RocketBlueprint.Pathfinder();
            var random = new Random(11);
            int failures = 0;
            const int n = 20_000;
            for (int i = 0; i < n; i++)
            {
                var outcome = LaunchReliability.Roll(random, rocket, 0.1);
                if (outcome.Succeeded) continue;
                failures++;
                Assert.That(outcome.FailedStage, Is.InRange(1, rocket.Stages.Count));
                Assert.That(outcome.FailedAtFraction, Is.InRange(0.02, 0.98));
                Assert.That(outcome.Cause, Does.Contain("stage"));
            }
            Assert.That(failures / (double)n, Is.EqualTo(0.1).Within(0.01));
        }

        [Test]
        public void TheSameFlightAlwaysGoesTheSameWay()
        {
            var a = Launcher();
            var b = Launcher();
            var rocket = RocketBlueprint.Skylark();
            for (int i = 0; i < 20; i++)
            {
                Assert.That(a.RollLaunch(rocket).Succeeded, Is.EqualTo(b.RollLaunch(rocket).Succeeded));
            }
        }

        private static LaunchPlan Plan(Company company, RocketBlueprint rocket, double payloadKg, int day) =>
            LaunchPlanner.Plan(LaunchSiteCatalog.Get("cape-canaveral"), rocket.ToDesign(), payloadKg, new LaunchTarget("LEO", 500_000, 30),
                Start.AddDays(day), company.AscentLossesMps);

        [Test]
        public void AFailedLaunchLosesTheRocketAndItsPayload()
        {
            var company = Launcher();
            company.Research.Learn(Tech.CubeSats);
            company.Research.Learn(Tech.SmallBus);
            company.Research.Learn(Tech.Comms);
            company.Facilities.AddPad("cape-canaveral", 1);
            var rocket = RocketBlueprint.Skylark();
            rocket.Tech = company.RocketTech;
            var plan = Plan(company, rocket, 100, 3);
            double cash = company.FundsMillions;
            double science = company.Research.Science;
            double total = company.LaunchTotalMillions(rocket.CostMillions, PayloadKind.Communications, 100);

            var lost = LaunchOutcome.Failure(2, 0.6, "the second stage engine failed to light");
            var record = company.RecordLaunch(plan, rocket.Name, "Relay-1", rocket.CostMillions, PayloadKind.Communications, ownRocket: true, outcome: lost);
            Assert.That(record.Success, Is.False);
            Assert.That(record.FailureCause, Does.Contain("second stage"));
            Assert.That(company.Satellites, Is.Empty, "nothing reached orbit");
            Assert.That(company.Finances.Assets.Any(a => a.Kind == AssetKind.Satellite), Is.False);
            Assert.That(company.FundsMillions, Is.EqualTo(cash - total).Within(1e-9), "the rocket and satellite are paid for and gone");
            Assert.That(company.Research.Science - science, Is.EqualTo(company.FocusInfo.SciencePerLaunch / 2).Within(1e-9));
            Assert.That(company.FlightsOf(rocket), Is.EqualTo(1), "a failure still counts as experience");

            // The next one makes it and earns the first-orbit bonus.
            var record2 = company.RecordLaunch(Plan(company, rocket, 100, 60), rocket.Name, "Relay-2", rocket.CostMillions, PayloadKind.Communications,
                ownRocket: true);
            Assert.That(record2.Success, Is.True);
            Assert.That(company.Satellites.Count, Is.EqualTo(1));
        }

        [Test]
        public void LosingAClientsPayloadCostsTheRestOfThePriceAndReputation()
        {
            var company = Launcher();
            var offer = new SeriesOffer(9_000, "Aurora Broadband", "United States", ClientKind.Company, "Aurora Gen-2", "Broadband satellites",
                300, "Broadband shell", 550, 53, 2, 3, 10, Start, Start.AddDays(40));
            var market = ContractMarket.Restore(company, 3, new RivalCompany[0], Start, 80, 0, 1, Start.AddDays(400), Start.AddMonths(1),
                new ClientContract[0], new ClientContract[0], new[] { offer });
            var launches = market.AcceptOffer(offer);
            double cash = company.FundsMillions;
            double reputation = market.PlayerReputation;

            market.FailPlayerContract(launches[0], Start.AddDays(10));
            Assert.That(launches[0].Status, Is.EqualTo(ContractStatus.Failed));
            Assert.That(company.FundsMillions, Is.EqualTo(cash), "the client pays nothing more");
            Assert.That(market.PlayerReputation, Is.EqualTo(reputation - ContractMarket.ReputationForFailure));
            Assert.That(market.NextOfSeries(offer.Id), Is.SameAs(launches[1]), "the rest of the deal still stands");

            market.RecordOwnLaunch(false);
            Assert.That(market.PlayerReputation, Is.EqualTo(reputation - 1.5 * ContractMarket.ReputationForFailure));
        }

        [Test]
        public void ProjectWingsRunResearchSideBySideAndTestLabsSpeedItUp()
        {
            var company = Launcher(800);
            var research = company.Research;
            research.AddScience(500);
            var a = TechTree.Get(Tech.LifeSupport);
            var b = TechTree.Get(Tech.CubeSats);
            research.Start(a, Start);
            Assert.That(research.WhyNot(b), Does.Contain("busy"));

            var lab = company.Facilities.Get(FacilityKind.ResearchLab);
            company.Facilities.StartModule(lab, ModuleCatalog.Get(ModuleCatalog.ProjectWing), Start);
            var now = Start.AddMonths(6).AddDays(1);
            company.Advance(now);
            Assert.That(research.Slots, Is.EqualTo(2));
            Assert.That(research.Knows(a.Id), Is.True, "the first project finished meanwhile");

            var c = TechTree.Get(Tech.GroundStations);
            research.Start(b, now);
            research.Start(c, now);
            Assert.That(research.Projects.Count, Is.EqualTo(2));
            Assert.That(research.WhyNot(TechTree.Get(Tech.SuborbitalCapsule)), Does.Contain("All 2"));

            company.Facilities.StartModule(lab, ModuleCatalog.Get(ModuleCatalog.TestStand), now);
            company.Advance(now.AddMonths(4));
            Assert.That(research.MonthsFor(TechTree.Get(Tech.HydrogenEngines)), Is.EqualTo(6 * ModuleCatalog.FasterBranchTime).Within(1e-12));
            Assert.That(research.MonthsFor(TechTree.Get(Tech.SmallBus)), Is.EqualTo(3), "only propulsion is faster");
            Assert.That(research.Knows(b.Id) && research.Knows(c.Id), Is.True);
        }
    }
}
