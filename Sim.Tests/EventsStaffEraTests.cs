using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Save;
using SpaceCompany.Core.Spacecraft;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class EventsStaffEraTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;
        private static readonly DateTime Race = Eras.SpaceRaceStartUtc;

        private static (Company company, ContractMarket market) NewGame(CompanyFocus focus = CompanyFocus.LaunchProvider, double cash = 500)
        {
            var company = new Company("Test", new FinancialStart { CashMillions = cash }.Create(Start, seed: 5), focus);
            var market = new ContractMarket(company, Start, 11, RivalCatalog.Create(null), 25);
            return (company, market);
        }

        private static (Company company, ContractMarket market) SpaceRaceGame(CompanyFocus focus = CompanyFocus.LaunchProvider)
        {
            var info = CompanyFocusInfo.Get(focus);
            var known = info.StartingTech.Where(t => TechHistory.YearOf(t) <= 1961).ToList();
            var company = new Company("Pioneer", new FinancialStart { CashMillions = 300 }.Create(Race, seed: 5), focus, known) { Era = GameEra.SpaceRace };
            var market = new ContractMarket(company, Race, 11, RivalCatalog.Create(null, GameEra.SpaceRace), 25, GameEra.SpaceRace);
            return (company, market);
        }

        private static SaveData Save(Company company, ContractMarket market, DateTime now) =>
            SaveGame.Read(SaveGame.Write(new SaveData { Name = "t", SavedAtUtc = now, NowUtc = now, Company = company, Market = market }), 1);

        // ----- World events -----------------------------------------------------------------------------

        [Test]
        public void ABudgetCutShrinksAGovernmentsContracts()
        {
            var (_, market) = NewGame();
            var cut = market.StartEvent(WorldEventKind.BudgetCut, market.NowUtc);
            Assert.That(cut, Is.Not.Null);
            string country = cut.Countries.Single();
            Assert.That(market.GovernmentBudgetFactor(country), Is.EqualTo(1 + cut.Strength).Within(1e-9));
            Assert.That(cut.Strength, Is.InRange(-0.4, -0.2));
            Assert.That(market.GovernmentBudgetFactor("Nowhere"), Is.EqualTo(1));
            Assert.That(market.ActiveEvents, Does.Contain(cut));
        }

        [Test]
        public void AGroundedRivalNeitherBidsNorFlies()
        {
            var (_, market) = NewGame();
            var rival = market.Rivals.First(r => r.Launches);
            Assert.That(market.IsGrounded(rival), Is.False);
            WorldEvent defect = null;
            for (int i = 0; i < 20 && (defect == null || !market.IsGrounded(rival)); i++)
                defect = market.StartEvent(WorldEventKind.EngineDefect, market.NowUtc);
            var grounded = market.Rivals.Where(market.IsGrounded).ToList();
            Assert.That(grounded, Is.Not.Empty, "an engine flaw grounds the rockets that fly those engines");
            var hired = LaunchMarket.Vehicles().FirstOrDefault(v => grounded.Any(g => g.Name == v.Provider));
            if (hired != null) Assert.That(market.GroundingProblem(hired), Does.Contain("grounded"), "its rockets can't be hired either");
        }

        [Test]
        public void AShortageRaisesBuildCostsAndInvestorMoodMovesValues()
        {
            var (company, market) = NewGame();
            double satellite = company.SatelliteCostMillions(PayloadKind.EarthImaging, 200);
            var shortage = market.StartEvent(WorldEventKind.SupplyShortage, market.NowUtc);
            Assert.That(market.CostFactor, Is.EqualTo(1 + shortage.Strength).Within(1e-9));
            Assert.That(company.SatelliteCostMillions(PayloadKind.EarthImaging, 200), Is.EqualTo(satellite * market.CostFactor).Within(1e-6));

            double before = company.Finances.Sentiment;
            market.StartEvent(WorldEventKind.InvestorBoom, market.NowUtc);
            Assert.That(company.Finances.MoodFactor, Is.GreaterThan(1));
            Assert.That(company.Finances.Sentiment, Is.GreaterThanOrEqualTo(before));
            Assert.That(market.Rivals.All(r => r.Books.MoodFactor == company.Finances.MoodFactor), Is.True, "investors' mood moves every company");
        }

        [Test]
        public void ASolarStormKnocksOutSatellitesButHardenedOnesFareBetter()
        {
            var (company, market) = NewGame(CompanyFocus.SatelliteOperator);
            var soft = new SatelliteDesign("Soft", PayloadKind.EarthImaging, 200);
            var hard = new SatelliteDesign("Hard", PayloadKind.EarthImaging, 200);
            hard.SetPart(SatelliteSlot.Shielding, "rad-hard");
            company.AddSatelliteDesign(soft);
            company.AddSatelliteDesign(hard);
            company.RestoreSatellite(new OwnedSatellite("Soft group", PayloadKind.EarthImaging, 200, Start, 400, 550, 97.6, designName: "Soft"));
            company.RestoreSatellite(new OwnedSatellite("Hard group", PayloadKind.EarthImaging, 200, Start, 400, 550, 97.6, designName: "Hard"));
            var (mine, _) = market.SolarStormDamage(0.2, Start);
            int softLeft = company.Satellites.Where(s => s.DesignName == "Soft").Sum(s => s.Count);
            int hardLeft = company.Satellites.Where(s => s.DesignName == "Hard").Sum(s => s.Count);
            Assert.That(mine, Is.GreaterThan(0));
            Assert.That(400 - softLeft, Is.GreaterThan(2 * (400 - hardLeft)), "radiation-hardened satellites lose far fewer");
            Assert.That(softLeft + hardLeft, Is.EqualTo(800 - mine));
        }

        [Test]
        public void EventsComeAndGoAndAreSaved()
        {
            var (company, market) = NewGame();
            int started = 0, ended = 0;
            market.WorldEventStarted += _ => started++;
            market.WorldEventEnded += _ => ended++;
            for (int m = 1; m <= 120; m++)
            {
                company.Advance(Start.AddMonths(m));
                market.Advance(Start.AddMonths(m));
            }
            Assert.That(started, Is.InRange(8, 40), "a few events a year");
            Assert.That(ended, Is.GreaterThan(0));
            Assert.That(market.Events.All(e => e.Kind != WorldEventKind.News), Is.True, "history only happens in a space-race game");

            var now = Start.AddMonths(120);
            var loaded = Save(company, market, now).Market;
            Assert.That(loaded.Events.Select(e => (e.Id, e.Kind, e.Title, e.EndUtc)),
                Is.EqualTo(market.Events.Select(e => (e.Id, e.Kind, e.Title, e.EndUtc))));
            Assert.That(loaded.CostFactor, Is.EqualTo(market.CostFactor).Within(1e-9));
        }

        // ----- Staff ------------------------------------------------------------------------------------

        [Test]
        public void HiringALeadCostsABonusAndSpeedsUpTheirBranch()
        {
            var (company, _) = NewGame();
            company.RefreshCandidates(Start);
            Assert.That(company.Candidates.Count, Is.EqualTo(Company.CandidateCount));
            var lead = company.Candidates.FirstOrDefault(c => c.Post == StaffPost.PropulsionLead) ??
                       company.Candidates.First(c => StaffPosts.Branch(c.Post) != null);
            var branch = StaffPosts.Branch(lead.Post).Value;
            var node = TechTree.All.First(n => n.Branch == branch);
            double monthsBefore = company.Research.MonthsFor(node);
            double cash = company.FundsMillions;
            company.Hire(lead, Start);
            Assert.That(company.FundsMillions, Is.EqualTo(cash - lead.SalaryMillions * Company.SigningMonths).Within(1e-6));
            Assert.That(company.InPost(lead.Post), Is.SameAs(lead));
            Assert.That(company.Research.MonthsFor(node), Is.LessThan(monthsBefore));
            Assert.That(company.Finances.Recurring.Single(r => r.Name == "Key staff").MonthlyMillions, Is.EqualTo(lead.SalaryMillions).Within(1e-4));
        }

        [Test]
        public void GuidanceAndPropulsionLeadsMakeLaunchesSafer()
        {
            var (company, _) = NewGame();
            double before = company.FailureMultiplier;
            var guidance = new StaffMember(90, "Test Person", "France", StaffPost.GuidanceLead, 10, 0.12);
            company.RestoreStaff(new[] { guidance }, Enumerable.Empty<StaffMember>(), Start, Start);
            Assert.That(company.FailureMultiplier, Is.EqualTo(before * 0.85).Within(1e-9));
        }

        [Test]
        public void UnderpaidStaffWarnThenLeaveUnlessRaised()
        {
            var (company, _) = NewGame();
            var lead = new StaffMember(91, "Test Person", "Japan", StaffPost.StructuresLead, 8, 0.05);
            company.RestoreStaff(new[] { lead }, Enumerable.Empty<StaffMember>(), Start, Start);
            Assert.That(lead.WantsRaise, Is.True);
            int warned = 0;
            string reason = null;
            company.StaffWantsRaise += _ => warned++;
            company.StaffLeft += (_, why) => reason = why;
            for (int m = 1; m <= 36 && reason == null; m++) company.Advance(Start.AddMonths(m));
            Assert.That(warned, Is.EqualTo(1));
            Assert.That(reason, Does.Contain("rival"));
            Assert.That(company.Staff, Is.Empty);

            var kept = new StaffMember(92, "Another Person", "Japan", StaffPost.StructuresLead, 8, 0.05);
            company.RestoreStaff(new[] { kept }, Enumerable.Empty<StaffMember>(), Start.AddMonths(36), Start.AddMonths(36));
            company.GiveRaise(kept);
            Assert.That(kept.WantsRaise, Is.False);
            Assert.That(kept.SalaryMillions, Is.EqualTo(kept.MarketSalaryMillions));
        }

        [Test]
        public void StaffAreSaved()
        {
            var (company, market) = NewGame();
            company.HireStartingStaff(Start, established: true);
            Assert.That(company.Staff.Count, Is.GreaterThanOrEqualTo(4));
            var loaded = Save(company, market, Start).Company;
            Assert.That(loaded.Staff.Select(s => (s.Id, s.Name, s.Post, s.Skill, s.SalaryMillions)),
                Is.EqualTo(company.Staff.Select(s => (s.Id, s.Name, s.Post, s.Skill, s.SalaryMillions))));
            Assert.That(loaded.Candidates.Count, Is.EqualTo(company.Candidates.Count));
            Assert.That(loaded.StaffSalariesMillions, Is.EqualTo(company.StaffSalariesMillions).Within(1e-9));
            Assert.That(loaded.FailureMultiplier, Is.EqualTo(company.FailureMultiplier).Within(1e-9));
        }

        // ----- The 1961 start ---------------------------------------------------------------------------

        [Test]
        public void TechnologyArrivesAsHistoryDid()
        {
            Assert.That(TechHistory.YearOf(Tech.KeroseneEngines), Is.LessThanOrEqualTo(1961));
            Assert.That(TechHistory.YearOf(Tech.MethaneEngines), Is.GreaterThan(1990));
            Assert.That(TechHistory.YearOf(Tech.LandingLegs), Is.GreaterThanOrEqualTo(TechHistory.YearOf(Tech.AutonomousLanding)),
                "never before what it needs");
            Assert.That(TechTree.All.All(n => TechHistory.YearOf(n.Id) <= TechHistory.LastYear), Is.True, "everything by the modern start");

            var (company, _) = SpaceRaceGame();
            var methane = TechTree.Get(Tech.MethaneEngines);
            company.Research.Learn(Tech.MediumKerosene);
            Assert.That(company.Research.IsAvailable(methane), Is.False);
            Assert.That(company.Research.WhyNot(methane), Does.Contain("Not possible yet"));
            var (modern, _) = NewGame();
            modern.Research.Learn(Tech.MediumKerosene);
            Assert.That(modern.Research.IsAvailable(methane), Is.True, "no waiting in the modern day");
        }

        [Test]
        public void ASpaceRaceGameHasThe1960sWorld()
        {
            var (company, market) = SpaceRaceGame();
            Assert.That(market.Era, Is.EqualTo(GameEra.SpaceRace));
            Assert.That(market.Rivals.Select(r => r.Id), Does.Contain("hartwell").And.Contain("calloway").And.Not.Contain("spacex"));
            foreach (var v in market.Rivals.SelectMany(r => r.Vehicles))
            {
                Assert.That(v.Blueprint.IsValid, Is.True, v.Name);
                Assert.That(v.Sites.All(s => s.IsOpenIn(1961)), Is.True, $"{v.Name} flies from a range open in 1961");
            }
            foreach (var hired in LaunchMarket.Vehicles(GameEra.SpaceRace))
            {
                Assert.That(market.Rivals.Any(r => r.Name == hired.Provider), Is.True, $"{hired.Name} is flown by a rival");
                var best = LaunchCapability.Best(new[] { hired }, LaunchSiteCatalog.All.Where(s => s.IsOpenIn(1961)), 300, 28.5);
                Assert.That(best.CapacityKg, Is.GreaterThan(100), hired.Name);
            }
            Assert.That(market.Open, Is.Not.Empty);
            Assert.That(market.Open.All(c => !c.PayloadType.Contains("Broadband") && !c.PayloadType.Contains("Internet")), Is.True);
            Assert.That(market.Network.DemandFactor, Is.EqualTo(0), "no satellite internet to sell in 1961");
            Assert.That(market.CanSellCrew(CrewMission.Suborbital), Is.False, "no space tourists in the 1960s");
            Assert.That(company.Research.Known, Does.Not.Contain(Tech.FrictionStirWelding));
            Assert.That(LaunchSiteCatalog.Nearest(new SpaceCompany.Core.Geo.GeodeticPosition(48.8, 2.3, 0), 1961).IsOpenIn(1961), Is.True);
            Assert.That(LaunchSiteCatalog.Get("kourou").IsOpenIn(1961), Is.False);
        }

        [Test]
        public void HistoryAndProgrammesUnfoldInASpaceRaceGame()
        {
            var (company, market) = SpaceRaceGame();
            for (int m = 1; m <= 30; m++)
            {
                company.Advance(Race.AddMonths(m));
                market.Advance(Race.AddMonths(m));
            }
            Assert.That(market.Events.Any(e => e.HistoryId == "moon-pledge"), Is.True, "the Moon pledge of May 1961");
            Assert.That(market.Programmes.Select(p => p.Id), Does.Contain("h-weather").And.Contain("h-lunar"));
            Assert.That(market.Programmes.Select(p => p.Id), Does.Not.Contain("iss"), "the modern programmes wait for 2027");
            Assert.That(ProgrammeCatalog.SpaceRaceSchedule.Single(s => s.id == "iss").months, Is.EqualTo(ProgrammeCatalog.SpaceRaceToModernMonths));
            Assert.That(market.Open.All(c => c.PayloadKg < 3_000), Is.True, "early satellites are small");
        }

        [Test]
        public void ASpaceRaceGameIsSaved()
        {
            var (company, market) = SpaceRaceGame();
            var now = Race.AddMonths(6);
            company.Advance(now);
            market.Advance(now);
            var loaded = Save(company, market, now);
            Assert.That(loaded.Company.Era, Is.EqualTo(GameEra.SpaceRace));
            Assert.That(loaded.Market.Era, Is.EqualTo(GameEra.SpaceRace));
            Assert.That(loaded.Market.Rivals.Select(r => r.Id), Is.EqualTo(market.Rivals.Select(r => r.Id)));
            Assert.That(loaded.Company.Research.IsAvailable(TechTree.Get(Tech.MethaneEngines)), Is.False);
        }

        [Test]
        public void OrbitalCrewsNeedAnAstronautInCommand()
        {
            var preset = CompanyPresets.Get("spacex");
            var company = new Company(preset.Name, preset.CreateFinances().Create(Start, seed: 3), CompanyFocus.LaunchProvider,
                preset.KnownTech, preset.Team) { Profile = preset.CreateProfile(), RealRocketsPricedIn = true };
            preset.SetUpCompany(company);
            var market = new ContractMarket(company, Start, 9, RivalCatalog.Create(preset.Id), RivalCatalog.StartingReputation(preset.Id));
            var falcon = preset.CreateRockets().First();
            falcon.Tech = company.RocketTech;
            Assert.That(market.CrewFlightProblem(CrewMission.Orbital, falcon, test: false), Does.Contain("astronaut"));
            var astronaut = new StaffMember(93, "Test Flyer", "United States", StaffPost.Astronaut, 6, 0.06);
            company.RestoreStaff(new[] { astronaut }, Enumerable.Empty<StaffMember>(), Start, Start);
            Assert.That(market.CrewFlightProblem(CrewMission.Orbital, falcon, test: false), Is.Null.Or.Not.Contain("astronaut"));
            var result = market.FlyCrew(CrewMission.Orbital, null, false, Start, 0.5);
            Assert.That(result.ReachedSpace, Is.True);
            Assert.That(astronaut.Flights, Is.EqualTo(1));
            Assert.That(astronaut.Skill, Is.GreaterThan(6));
        }
    }
}
