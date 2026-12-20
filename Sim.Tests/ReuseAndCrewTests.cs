using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Save;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class ReuseAndCrewTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;
        private static LaunchSite Cape => LaunchSiteCatalog.Get("cape-canaveral");

        /// <summary>The SpaceX start: Falcon 9 lands its boosters, and a fleet is already flying.</summary>
        private static (Company company, ContractMarket market, RocketBlueprint falcon) SpaceX()
        {
            var preset = CompanyPresets.Get("spacex");
            var company = new Company(preset.Name, preset.CreateFinances().Create(Start, seed: 3), CompanyFocus.LaunchProvider,
                preset.KnownTech, preset.Team) { Profile = preset.CreateProfile(), RealRocketsPricedIn = true };
            preset.SetUpCompany(company);
            var market = new ContractMarket(company, Start, 9, RivalCatalog.Create(preset.Id), RivalCatalog.StartingReputation(preset.Id));
            var falcon = preset.CreateRockets().First();
            falcon.Tech = company.RocketTech;
            return (company, market, falcon);
        }

        private static LaunchPlan Plan(Company company, RocketBlueprint rocket, double kg, DateTime when) =>
            LaunchPlanner.Plan(Cape, rocket.ToDesign(), kg, new LaunchTarget("LEO", 500_000, 30), when, company.AscentLossesMps);

        // ----- Reusable rockets -------------------------------------------------------------------------

        [Test]
        public void LandingTheBoosterCostsSomePayload()
        {
            var falcon = CompanyPresets.Get("spacex").CreateRockets().First();
            Assert.That(falcon.RecoverFirstStage, Is.True, "SpaceX lands its boosters");
            var expendable = falcon.Clone();
            expendable.RecoverFirstStage = false;
            var ascent = LaunchBudget.ToCircularOrbit(Cape.Position.LatitudeDeg, 300_000, 28.5);
            double recovered = PayloadCalculator.MaxPayloadKg(falcon.ToDesign(), ascent.DeltaVMps);
            double thrown = PayloadCalculator.MaxPayloadKg(expendable.ToDesign(), ascent.DeltaVMps);
            Assert.That(recovered / thrown, Is.InRange(0.75, 0.92), "real Falcon 9: about 17.5 t landed against 22.8 t expendable");
            Assert.That(falcon.Clone().RecoverFirstStage, Is.True, "a copy keeps the setting");
        }

        [Test]
        public void ALandedBoosterFliesAgainForAFractionOfItsCost()
        {
            var (company, _, falcon) = SpaceX();
            Assert.That(company.CanRecoverBoosters, Is.True);
            Assert.That(company.Boosters.Count, Is.EqualTo(12), "the day-one fleet");
            Assert.That(company.BoosterLife, Is.EqualTo(Company.RapidReuseBoosterLifeFlights));
            Assert.That(company.NextBooster(falcon).Serial, Is.EqualTo(1067), "the fleet leader flies first");

            double reflight = company.FlightCostMillions(falcon);
            double fresh = company.NewBoosterFlightCostMillions(falcon);
            Assert.That(reflight, Is.EqualTo(company.ReflightCostMillions(falcon)).Within(1e-9));
            Assert.That(reflight, Is.LessThan(fresh * 0.5), "most of a Falcon 9 is its first stage");
            Assert.That(fresh, Is.GreaterThan(falcon.CostMillions), "a landing needs recovery ships");

            // A newcomer without rapid reuse pays more to refurbish.
            var newcomer = new Company("Newcomer", 500);
            newcomer.Research.Learn(Tech.LandingLegs);
            Assert.That(newcomer.BoosterRefurbishmentShare, Is.EqualTo(Company.RefurbishmentShare));
            Assert.That(company.BoosterRefurbishmentShare, Is.LessThan(Company.RefurbishmentShare));
        }

        [Test]
        public void EachFlightTakesABoosterAndMayLoseIt()
        {
            var (company, _, falcon) = SpaceX();
            int flightsBefore = company.Boosters.First(b => b.Serial == 1067).Flights;
            var when = Start.AddDays(2);
            var record = company.RecordLaunch(Plan(company, falcon, 5_000, when), falcon.Name, "Test", company.FlightCostMillions(falcon),
                PayloadKind.TestMass, ownRocket: true, LaunchOutcome.Success, rocket: falcon);
            Assert.That(record.BoosterSerial, Is.EqualTo(1067));
            Assert.That(record.BoosterFlight, Is.EqualTo(flightsBefore + 1));
            Assert.That(record.BoosterLanded, Is.Not.Null);
            var booster = company.Boosters.First(b => b.Serial == 1067);
            Assert.That(booster.Flights, Is.EqualTo(flightsBefore + 1));
            Assert.That(booster.Lost, Is.EqualTo(record.BoosterLanded == false));

            // A first stage that fails takes its booster with it.
            when = when.AddDays(40);
            var leader = company.NextBooster(falcon);
            var failed = company.RecordLaunch(Plan(company, falcon, 5_000, when), falcon.Name, "Test 2", company.FlightCostMillions(falcon),
                PayloadKind.TestMass, ownRocket: true, LaunchOutcome.Failure(1, 0.2, "an engine shut down"), rocket: falcon);
            Assert.That(failed.BoosterLanded, Is.False);
            Assert.That(leader.Lost, Is.True);
            Assert.That(company.FlyableBoosters(falcon.Name), Does.Not.Contain(leader));
        }

        [Test]
        public void LandingsGetSaferWithPractice()
        {
            var newcomer = new Company("Newcomer", 500);
            newcomer.Research.Learn(Tech.AutonomousLanding);
            var (spacex, _, _) = SpaceX();
            Assert.That(newcomer.LandingFailureChance, Is.GreaterThan(0.1), "first landings often go wrong");
            Assert.That(spacex.LandingFailureChance, Is.LessThan(0.03), "hundreds of landings behind it");
        }

        [Test]
        public void AHopperCanLandItsOnlyStage()
        {
            var hopper = new RocketBlueprint("Hopper", new[] { new StageBlueprint("corvid", 1, 15) }) { RecoverFirstStage = true };
            Assert.That(hopper.IsValid, Is.True);
            var newcomer = new Company("Hopper Co", 500);
            Assert.That(newcomer.RecoveryProblem(hopper), Is.Not.Null, "landing needs the research");
            newcomer.Research.Learn(Tech.LandingLegs);
            newcomer.Research.Learn(Tech.AutonomousLanding);
            Assert.That(newcomer.RecoveryProblem(hopper), Is.Null);
            Assert.That(Company.RecoveryCostMillions(hopper), Is.LessThan(Company.RecoveryOperationsMillions), "a small booster flies back to the pad");
        }

        [Test]
        public void BoostersAndLandingsAreSaved()
        {
            var (company, market, falcon) = SpaceX();
            var when = Start.AddDays(2);
            company.RecordLaunch(Plan(company, falcon, 5_000, when), falcon.Name, "Test", company.FlightCostMillions(falcon),
                PayloadKind.TestMass, ownRocket: true, LaunchOutcome.Success, rocket: falcon);
            var data = new SaveData { Name = "Reuse", SavedAtUtc = when, NowUtc = when, Company = company, Market = market };
            data.Blueprints.Add(falcon);
            string text = SaveGame.Write(data);
            var loaded = SaveGame.Read(text, 1);
            Assert.That(SaveGame.Write(loaded), Is.EqualTo(text));
            Assert.That(loaded.Blueprints.Single().RecoverFirstStage, Is.True);
            Assert.That(loaded.Company.Boosters.Select(b => (b.Serial, b.Flights, b.Lost)),
                Is.EqualTo(company.Boosters.Select(b => (b.Serial, b.Flights, b.Lost))));
            var launch = loaded.Company.Launches.Last();
            Assert.That(launch.BoosterSerial, Is.EqualTo(1067));
            Assert.That(launch.BoosterLanded, Is.EqualTo(company.Launches.Last().BoosterLanded));
        }

        // ----- Crewed flights -------------------------------------------------------------------------

        [Test]
        public void AHopGoesUpAndComesBackDown()
        {
            var hopper = new RocketBlueprint("Hopper", new[] { new StageBlueprint("corvid", 1, 15) });
            var plan = LaunchPlanner.PlanSuborbital(Cape, hopper.ToDesign(), CrewMissions.Suborbital.CapsuleKg, 107_000, Start);
            Assert.That(plan.IsSuborbital, Is.True);
            Assert.That(plan.CanReachOrbit, Is.True, plan.Problem);
            Assert.That(plan.Orbit, Is.Null);
            Assert.That(plan.Ascent.DeltaVMps, Is.InRange(1_800, 2_300), "about 1.4 km/s to coast up to 107 km, plus losses");
            Assert.That(plan.AscentDurationS / 60, Is.InRange(8, 14), "a New Shepard flight lasts about 11 minutes");

            var tooSmall = new RocketBlueprint("Pop", new[] { new StageBlueprint("pip", 1, 2) });
            Assert.That(LaunchPlanner.PlanSuborbital(Cape, tooSmall.ToDesign(), CrewMissions.Suborbital.CapsuleKg, 107_000, Start).CanReachOrbit, Is.False);
        }

        [Test]
        public void PeopleFlyOnlyOnProvenRocketsOfYourOwn()
        {
            var (company, market, falcon) = SpaceX();
            Assert.That(market.HumanRatingProblem(falcon), Is.Null, "Falcon 9 has hundreds of flights");
            var brandNew = new RocketBlueprint("Brand New", falcon.Stages.Select(s => s.Clone()));
            Assert.That(market.HumanRatingProblem(brandNew), Does.Contain("3 more times"));
            var hired = RocketBlueprint.Skylark();
            hired.HirePriceMillions = 8;
            Assert.That(market.HumanRatingProblem(hired), Does.Contain("your own"));
            Assert.That(market.CrewFlightProblem(CrewMission.Orbital, brandNew, test: true), Is.Null, "test flights need no rating");
            Assert.That(market.CrewFlightProblem(CrewMission.Suborbital, falcon, test: false), Is.Null.Or.Contain("waiting"),
                "SpaceX knows the suborbital capsule through its first-era human flight research");
        }

        [Test]
        public void CheaperTicketsAndABetterNameFillTheWaitingList()
        {
            var (_, market, _) = SpaceX();
            Assert.That(market.CanSellCrew(CrewMission.Orbital), Is.True);
            Assert.That(market.CrewSalesFor(CrewMission.Orbital).WaitingList, Is.GreaterThan(0), "people are waiting on day one");
            double atList = market.CrewSignUpsPerMonth(CrewMission.Orbital);
            market.SetTicketPrice(CrewMission.Orbital, CrewMissions.Orbital.ReferenceTicketMillions / 2);
            Assert.That(market.CrewSignUpsPerMonth(CrewMission.Orbital), Is.EqualTo(atList * Math.Pow(2, ContractMarket.CrewPriceElasticity)).Within(1e-9));
            market.SetTicketPrice(CrewMission.Orbital, 1e9);
            Assert.That(market.CrewSalesFor(CrewMission.Orbital).TicketMillions,
                Is.EqualTo(CrewMissions.Orbital.ReferenceTicketMillions * ContractMarket.MaxTicketShare), "prices stay within reason");

            // A month of sign-ups.
            market.SetTicketPrice(CrewMission.Orbital, CrewMissions.Orbital.ReferenceTicketMillions);
            double before = market.CrewSalesFor(CrewMission.Orbital).WaitingList;
            market.Advance(Start.AddMonths(1).AddDays(1));
            double after = market.CrewSalesFor(CrewMission.Orbital).WaitingList;
            Assert.That(after, Is.EqualTo(before * (1 - ContractMarket.CrewDropOutPerMonth) + market.CrewSignUpsPerMonth(CrewMission.Orbital)).Within(0.05));

            // A newcomer can't sell seats until it has the capsule.
            var newcomer = new Company("Newcomer", 500);
            var other = new ContractMarket(newcomer, Start, 4, RivalCatalog.Create(null), 25);
            Assert.That(other.CanSellCrew(CrewMission.Suborbital), Is.False);
            Assert.That(other.CrewSignUpsPerMonth(CrewMission.Suborbital), Is.EqualTo(0));
            Assert.That(other.CrewFlightProblem(CrewMission.Suborbital, null, test: false), Does.Contain("Suborbital capsule"));
            Assert.That(other.CrewMarketShare(CrewMission.Orbital), Is.LessThan(1), "SpaceX already sells seats to orbit");
        }

        [Test]
        public void PassengersPayWhenTheyGetThere()
        {
            var (company, market, _) = SpaceX();
            var sales = market.CrewSalesFor(CrewMission.StationVisit);
            sales.WaitingList = 6;
            double rep = market.PlayerReputation;
            double booked = company.Finances.CurrentQuarter.Total(LedgerCategory.CrewFlights);
            var result = market.FlyCrew(CrewMission.StationVisit, LaunchOutcome.Success, test: false, Start.AddDays(3), escapeRoll: 0.5);
            Assert.That(result.Passengers, Is.EqualTo(4), "four seats");
            Assert.That(result.RevenueMillions, Is.EqualTo(4 * sales.TicketMillions).Within(1e-9));
            Assert.That(company.Finances.CurrentQuarter.Total(LedgerCategory.CrewFlights) - booked, Is.EqualTo(result.RevenueMillions).Within(1e-9));
            Assert.That(sales.WaitingList, Is.EqualTo(2).Within(1e-9));
            Assert.That(sales.Flights, Is.EqualTo(1));
            Assert.That(market.PlayerReputation, Is.EqualTo(Math.Min(99, rep + ContractMarket.ReputationForCrewFlight)).Within(1e-9));
        }

        [Test]
        public void TheLaunchEscapeUsuallySavesTheCrewButNotAlways()
        {
            var (_, market, _) = SpaceX();
            var failure = LaunchOutcome.Failure(1, 0.2, "an engine shut down");
            market.CrewSalesFor(CrewMission.Orbital).WaitingList = 8;
            double rep = market.PlayerReputation;
            var aborted = market.FlyCrew(CrewMission.Orbital, failure, test: false, Start, escapeRoll: 0.2);
            Assert.That(aborted.Aborted, Is.True);
            Assert.That(aborted.RevenueMillions, Is.EqualTo(0));
            Assert.That(market.PlayerReputation, Is.EqualTo(rep - ContractMarket.ReputationForCrewAbort).Within(1e-9));
            Assert.That(market.CrewConfidence, Is.LessThan(1));
            Assert.That(market.CrewGrounded, Is.False);

            rep = market.PlayerReputation;
            var lost = market.FlyCrew(CrewMission.Orbital, failure, test: false, Start, escapeRoll: 0.99);
            Assert.That(lost.CrewSafe, Is.False);
            Assert.That(market.CrewLost, Is.EqualTo(lost.Passengers));
            Assert.That(market.PlayerReputation, Is.EqualTo(Math.Max(5, rep - ContractMarket.ReputationForCrewLoss)).Within(1e-9));
            Assert.That(market.CrewGrounded, Is.True);
            Assert.That(market.CrewSales.All(s => s.WaitingList == 0), Is.True);
            Assert.That(market.CrewFlightProblem(CrewMission.Orbital, null, test: false), Does.Contain("Grounded"));

            // A test flight risks no one.
            var test = market.FlyCrew(CrewMission.Orbital, failure, test: true, Start, escapeRoll: 0.99);
            Assert.That(test.CrewSafe, Is.True);
            Assert.That(test.Passengers, Is.EqualTo(0));
        }

        [Test]
        public void TheCrewBusinessIsSaved()
        {
            var (company, market, falcon) = SpaceX();
            market.SetTicketPrice(CrewMission.Suborbital, 0.9);
            market.CrewSalesFor(CrewMission.Orbital).WaitingList = 8;
            market.FlyCrew(CrewMission.Orbital, LaunchOutcome.Failure(1, 0.2, "an engine shut down"), test: false, Start, escapeRoll: 0.99);
            market.CrewSalesFor(CrewMission.StationVisit).WaitingList = 3.5;
            var data = new SaveData { Name = "Crew", SavedAtUtc = Start, NowUtc = Start, Company = company, Market = market };
            data.Blueprints.Add(falcon);
            string text = SaveGame.Write(data);
            var loaded = SaveGame.Read(text, 1);
            Assert.That(SaveGame.Write(loaded), Is.EqualTo(text));
            var m = loaded.Market;
            Assert.That(m.CrewSalesFor(CrewMission.Suborbital).TicketMillions, Is.EqualTo(0.9).Within(1e-9));
            Assert.That(m.CrewSalesFor(CrewMission.StationVisit).WaitingList, Is.EqualTo(3.5).Within(1e-9));
            Assert.That(m.CrewGroundedUntilUtc, Is.EqualTo(market.CrewGroundedUntilUtc));
            Assert.That(m.CrewLost, Is.EqualTo(4));
            Assert.That(m.CrewConfidence, Is.EqualTo(market.CrewConfidence).Within(1e-9));
        }

        [Test]
        public void ACrewedFlightBooksTheRocketAndTheCapsule()
        {
            var (company, market, falcon) = SpaceX();
            var info = CrewMissions.Orbital;
            var plan = LaunchPlanner.Plan(Cape, falcon.ToDesign(), info.CapsuleKg, new LaunchTarget(info.Name, info.AltitudeKm * 1000, 28.6),
                Start.AddDays(2), company.AscentLossesMps);
            Assert.That(plan.CanReachOrbit, Is.True, plan.Problem);
            double cash = company.FundsMillions;
            double rocket = company.FlightCostMillions(falcon);
            company.RecordLaunch(plan, falcon.Name, "Orbital trip", rocket, PayloadKind.TestMass, ownRocket: true, LaunchOutcome.Success,
                rocket: falcon, payloadCostMillions: info.OperationsMillions);
            Assert.That(company.Launches.Last().CostMillions, Is.EqualTo(rocket + info.OperationsMillions).Within(1e-9));
            Assert.That(cash - company.FundsMillions, Is.GreaterThanOrEqualTo(rocket + info.OperationsMillions - 1e-6));
        }
    }
}
