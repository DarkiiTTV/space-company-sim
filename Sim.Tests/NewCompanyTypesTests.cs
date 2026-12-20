using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Save;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    /// <summary>Space tourism, in-space services and ground station networks as starting company types.</summary>
    public class NewCompanyTypesTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        private static (Company company, ContractMarket market) NewGame(CompanyFocus focus, double cash = 250, GeodeticPosition? hq = null)
        {
            var company = new Company("Test", new FinancialStart { CashMillions = cash }.Create(Start, seed: 5), focus);
            if (hq.HasValue) company.Profile = new CompanyProfile("Test", LogoDesign.Default, hq.Value, "HQ", "Country", "XX");
            var market = new ContractMarket(company, Start, 11, RivalCatalog.Create(null), 25);
            return (company, market);
        }

        private static SaveData Save(Company company, ContractMarket market, DateTime now) =>
            SaveGame.Read(SaveGame.Write(new SaveData { Name = "t", SavedAtUtc = now, NowUtc = now, Company = company, Market = market }), 1);

        private static void RunMonths(Company company, ContractMarket market, int months)
        {
            for (int m = 1; m <= months; m++)
            {
                var now = Start.AddMonths(m);
                company.Advance(now);
                market.Advance(now);
            }
        }

        [Test]
        public void TheThreeNewTypesArePlayableInTheModernDayOnly()
        {
            foreach (var focus in new[] { CompanyFocus.SpaceTourism, CompanyFocus.InSpaceServices, CompanyFocus.GroundNetwork })
            {
                var info = CompanyFocusInfo.Get(focus);
                Assert.That(info.IsPlayable, info.Name);
                Assert.That(info.Strengths, Does.Not.Contain("Coming later"));
                Assert.That(info.EraProblem(GameEra.Modern), Is.Null);
                Assert.That(info.EraProblem(GameEra.SpaceRace), Is.Not.Null);
            }
            Assert.That(CompanyFocusInfo.All.All(i => i.IsPlayable));
        }

        // ----- Space tourism ----------------------------------------------------------------------------

        [Test]
        public void ATourismCompanyCanSellHopsFromDayOne()
        {
            var (company, market) = NewGame(CompanyFocus.SpaceTourism);
            var rockets = CompanyFocusInfo.Get(CompanyFocus.SpaceTourism).CreateRockets();
            Assert.That(rockets.Single().Name, Is.EqualTo("Wayfarer"));
            Assert.That(company.Facilities.WorkingLevel(FacilityKind.RocketFactory), Is.GreaterThan(0));
            Assert.That(company.CanFlyOwnRockets);
            Assert.That(market.CanSellCrew(CrewMission.Suborbital));
            Assert.That(market.CanSellCrew(CrewMission.Orbital), Is.False);
            // People are already waiting, and more of them than for an ordinary company.
            Assert.That(market.CrewSalesFor(CrewMission.Suborbital).WaitingList, Is.GreaterThan(0));
            Assert.That(company.CrewOperationsMillions(CrewMissions.Suborbital, false), Is.EqualTo(0.75 * CrewMissions.Suborbital.OperationsMillions).Within(1e-9));
        }

        [Test]
        public void TourismDepositsArePaidAtSignUpAndTheRestOnTheFlight()
        {
            var (company, market) = NewGame(CompanyFocus.SpaceTourism);
            var sales = market.CrewSalesFor(CrewMission.Suborbital);
            double cash = company.FundsMillions;
            RunMonths(company, market, 2);
            Assert.That(sales.DepositsMillions, Is.GreaterThan(0));
            double booked = company.Finances.Entries.Where(e => e.Category == LedgerCategory.CrewFlights).Sum(e => e.AmountMillions);
            Assert.That(booked, Is.EqualTo(sales.DepositsMillions).Within(1e-6), "deposits less refunds are in the books");

            int aboard = market.PassengersForNextFlight(CrewMission.Suborbital);
            Assert.That(aboard, Is.GreaterThan(0));
            double before = company.Finances.Entries.Where(e => e.Category == LedgerCategory.CrewFlights).Sum(e => e.AmountMillions);
            double heldBefore = sales.DepositsMillions;
            var result = market.FlyCrew(CrewMission.Suborbital, null, false, market.NowUtc, 0.5);
            double after = company.Finances.Entries.Where(e => e.Category == LedgerCategory.CrewFlights).Sum(e => e.AmountMillions);
            double used = heldBefore - sales.DepositsMillions;
            Assert.That(used, Is.GreaterThan(0));
            Assert.That(after - before + used, Is.EqualTo(result.RevenueMillions).Within(1e-6), "deposit plus the rest is the whole ticket");
        }

        [Test]
        public void LosingACrewRefundsEveryDeposit()
        {
            var (company, market) = NewGame(CompanyFocus.SpaceTourism);
            RunMonths(company, market, 3);
            var sales = market.CrewSalesFor(CrewMission.Suborbital);
            Assert.That(sales.DepositsMillions, Is.GreaterThan(0));
            market.FlyCrew(CrewMission.Suborbital, Core.Rockets.LaunchOutcome.Failure(1, 0.3, "the engine failed"), false, market.NowUtc, 0.99);
            Assert.That(market.CrewSales.Sum(s => s.DepositsMillions), Is.EqualTo(0).Within(1e-9));
        }

        [Test]
        public void OtherTypesTakeNoDeposits()
        {
            var company = new Company("Test", new FinancialStart { CashMillions = 250 }.Create(Start, seed: 5), CompanyFocus.LaunchProvider,
                new[] { Tech.LifeSupport, Tech.SuborbitalCapsule, Tech.Telemetry });
            var market = new ContractMarket(company, Start, 11, RivalCatalog.Create(null), 25);
            RunMonths(company, market, 2);
            Assert.That(market.CrewSalesFor(CrewMission.Suborbital).WaitingList, Is.GreaterThan(0));
            Assert.That(market.CrewSalesFor(CrewMission.Suborbital).DepositsMillions, Is.EqualTo(0));
        }

        // ----- In-space services ------------------------------------------------------------------------

        [Test]
        public void AServicesCompanyStartsWithADebrisRemoverAndWork()
        {
            var (company, market) = NewGame(CompanyFocus.InSpaceServices);
            var first = market.PlayerServicers.Single();
            Assert.That(first.Type, Is.EqualTo(ServicerType.DebrisRemover));
            Assert.That(first.Status, Is.EqualTo(ServicerStatus.Ready));
            Assert.That(company.Finances.InventoryMillions, Is.EqualTo(first.ValueMillions).Within(1e-9));
            Assert.That(market.OpenServiceJobs.Any(j => j.Kind == ServiceJobKind.DebrisRemoval));
            Assert.That(company.Facilities.WorkingLevel(FacilityKind.SatelliteFactory), Is.GreaterThan(0));
            Assert.That(market.CanBuildServicer(ServicerType.DebrisRemover));
            Assert.That(market.CanBuildServicer(ServicerType.Tanker), Is.False);
        }

        [Test]
        public void ADebrisRemoverWorksOnlyInItsPlaneAndGetsPaid()
        {
            var (company, market) = NewGame(CompanyFocus.InSpaceServices);
            var sweeper = market.PlayerServicers.Single();
            var job = market.OpenServiceJobs.First(j => j.Kind == ServiceJobKind.DebrisRemoval);

            Assert.That(market.ServicerLaunchProblem(sweeper, Coverage.GeostationaryAltitudeKm), Is.Not.Null, "low orbit only");
            Assert.That(market.ServicerLaunchProblem(sweeper, job.AltitudeKm), Is.Null);
            double off = job.InclinationDeg > 60 ? job.InclinationDeg - 20 : job.InclinationDeg + 20;
            market.ServicerLaunched(sweeper, true, job.AltitudeKm, off, Start);
            Assert.That(sweeper.InOrbit);
            Assert.That(company.Finances.InventoryMillions, Is.EqualTo(0).Within(1e-9));
            Assert.That(market.ServiceJobProblem(job, sweeper), Does.Contain("plane"));

            // A second one in the right plane can take it.
            var (company2, market2) = NewGame(CompanyFocus.InSpaceServices);
            var sweeper2 = market2.PlayerServicers.Single();
            var job2 = market2.OpenServiceJobs.First(j => j.Kind == ServiceJobKind.DebrisRemoval);
            market2.ServicerLaunched(sweeper2, true, job2.AltitudeKm, job2.InclinationDeg + 1.5, Start);
            Assert.That(market2.ServiceJobProblem(job2, sweeper2), Is.Null);
            market2.TakeServiceJob(job2, sweeper2);
            Assert.That(job2.Status, Is.EqualTo(ServiceJobStatus.Working));
            Assert.That(market2.ServiceJobProblem(market2.OpenServiceJobs.FirstOrDefault(), sweeper2), Is.Not.Null, "busy");
            double revenueBefore = company2.Finances.Entries.Where(e => e.Category == LedgerCategory.InSpaceServices).Sum(e => e.AmountMillions);
            RunMonths(company2, market2, ContractMarket.ServiceJobMonths(job2.Kind) + 1);
            Assert.That(job2.Status, Is.AnyOf(ServiceJobStatus.Done, ServiceJobStatus.Failed));
            Assert.That(sweeper2.UsesLeft, Is.EqualTo(Servicers.DebrisRemover.Uses - 1));
            Assert.That(sweeper2.JobId, Is.EqualTo(0));
            double earned = company2.Finances.Entries.Where(e => e.Category == LedgerCategory.InSpaceServices).Sum(e => e.AmountMillions) - revenueBefore;
            if (job2.Status == ServiceJobStatus.Done) Assert.That(earned, Is.EqualTo(job2.PaymentMillions).Within(1e-6));
            else Assert.That(earned, Is.EqualTo(0));
        }

        [Test]
        public void ALifeExtensionVehicleIsPaidMonthlyWhileDocked()
        {
            var company = new Company("Test", new FinancialStart { CashMillions = 400 }.Create(Start, seed: 5), CompanyFocus.InSpaceServices,
                CompanyFocusInfo.Get(CompanyFocus.InSpaceServices).StartingTech.Concat(new[] { Tech.MediumBus }));
            var market = new ContractMarket(company, Start, 11, RivalCatalog.Create(null), 25);
            Assert.That(market.CanBuildServicer(ServicerType.LifeExtension));
            var tender = market.OrderServicer(ServicerType.LifeExtension);
            Assert.That(tender.Status, Is.EqualTo(ServicerStatus.Building));
            Assert.That(market.ServicerLaunchProblem(tender, Coverage.GeostationaryAltitudeKm), Does.Contain("being built"));
            int months = market.ServicerBuildMonths(ServicerType.LifeExtension);
            RunMonths(company, market, months + 1);
            Assert.That(tender.Status, Is.EqualTo(ServicerStatus.Ready));
            Assert.That(market.ServicerLaunchProblem(tender, 600), Does.Contain("geostationary"));
            var now = market.NowUtc;
            market.ServicerLaunched(tender, true, Coverage.GeostationaryAltitudeKm, 27, now);

            var job = market.OpenServiceJobs.FirstOrDefault(j => j.Kind == ServiceJobKind.LifeExtension);
            if (job == null) Assert.Inconclusive("No life-extension job open in this seed.");
            Assert.That(market.ServiceJobProblem(job, tender), Is.Null, "any inclination works in geostationary orbit");
            market.TakeServiceJob(job, tender);
            double before = company.Finances.Entries.Where(e => e.Category == LedgerCategory.InSpaceServices).Sum(e => e.AmountMillions);
            for (int m = 1; m <= 8; m++)
            {
                var t = now.AddMonths(m);
                company.Advance(t);
                market.Advance(t);
            }
            if (job.Status == ServiceJobStatus.Failed) Assert.Inconclusive("The docking failed in this seed.");
            Assert.That(job.Status, Is.EqualTo(ServiceJobStatus.Docked));
            Assert.That(job.MonthsPaid, Is.GreaterThan(0));
            double earned = company.Finances.Entries.Where(e => e.Category == LedgerCategory.InSpaceServices).Sum(e => e.AmountMillions) - before;
            Assert.That(earned, Is.EqualTo(job.MonthsPaid * job.MonthlyMillions).Within(1e-6));
        }

        [Test]
        public void AServicerLostWithItsRocketIsWrittenOff()
        {
            var (company, market) = NewGame(CompanyFocus.InSpaceServices);
            var sweeper = market.PlayerServicers.Single();
            market.ServicerLaunched(sweeper, false, 600, 98, Start);
            Assert.That(sweeper.Status, Is.EqualTo(ServicerStatus.Lost));
            Assert.That(company.Finances.InventoryMillions, Is.EqualTo(0).Within(1e-9));
        }

        [Test]
        public void JobsKeepComingAndServicingIsSaved()
        {
            var (company, market) = NewGame(CompanyFocus.InSpaceServices);
            var sweeper = market.PlayerServicers.Single();
            var job = market.OpenServiceJobs.First(j => j.Kind == ServiceJobKind.DebrisRemoval);
            market.ServicerLaunched(sweeper, true, job.AltitudeKm, job.InclinationDeg, Start);
            market.TakeServiceJob(job, sweeper);
            RunMonths(company, market, 24);
            Assert.That(market.ServiceJobs.Count(j => j.PostedUtc > Start), Is.GreaterThan(10), "new jobs every month or two");

            var loaded = Save(company, market, market.NowUtc);
            var m2 = loaded.Market;
            Assert.That(m2.PlayerServicers.Count, Is.EqualTo(market.PlayerServicers.Count));
            var s2 = m2.PlayerServicers.Single(s => s.Id == sweeper.Id);
            Assert.That(s2.Status, Is.EqualTo(sweeper.Status));
            Assert.That(s2.UsesLeft, Is.EqualTo(sweeper.UsesLeft));
            Assert.That(s2.InclinationDeg, Is.EqualTo(sweeper.InclinationDeg).Within(1e-9));
            Assert.That(m2.ServiceJobs.Count, Is.EqualTo(market.ServiceJobs.Count));
            var j2 = m2.ServiceJobs.Single(j => j.Id == job.Id);
            Assert.That(j2.Status, Is.EqualTo(job.Status));
            Assert.That(j2.Target, Is.EqualTo(job.Target));
        }

        // ----- Ground station network -------------------------------------------------------------------

        [Test]
        public void AGroundNetworkStartsWithAHomeAndAPolarStationAndEarns()
        {
            var luxembourg = new GeodeticPosition(49.6, 6.1, 0);
            var (company, market) = NewGame(CompanyFocus.GroundNetwork, hq: luxembourg);
            Assert.That(market.GroundStations.Select(s => s.Site.Id), Is.EquivalentTo(new[] { "betzdorf", "svalbard" }));
            Assert.That(market.GroundStations.All(s => s.WorkingAntennas(Start) == 2));
            Assert.That(CompanyFocusInfo.Get(CompanyFocus.GroundNetwork).CreateRockets(), Is.Empty);
            var estimate = market.EstimateGroundMonth(Start);
            Assert.That(estimate.SoldPerDay, Is.GreaterThan(0));
            Assert.That(estimate.Utilisation, Is.InRange(0.3, 1.0));
            double cash = company.FundsMillions;
            RunMonths(company, market, 1);
            double revenue = company.Finances.Entries.Where(e => e.Category == LedgerCategory.GroundServices).Sum(e => e.AmountMillions);
            Assert.That(revenue, Is.GreaterThan(0.1), "a few hundred thousand a month to start with");
            Assert.That(market.LastGroundMonth, Is.Not.Null);
        }

        [Test]
        public void PolarSitesSeeTheMostOfTheMarket()
        {
            var (_, market) = NewGame(CompanyFocus.GroundNetwork);
            double svalbard = market.SiteQuality(GroundSites.Get("svalbard"), Start);
            double betzdorf = market.SiteQuality(GroundSites.Get("betzdorf"), Start);
            double singapore = market.SiteQuality(GroundSites.Get("singapore"), Start);
            Assert.That(svalbard, Is.GreaterThan(betzdorf));
            Assert.That(betzdorf, Is.GreaterThan(singapore));
            Assert.That(GroundSites.Fit(GroundSites.Get("svalbard"), GroundSegment.LowLeo), Is.EqualTo(0));
            Assert.That(GroundSites.Fit(GroundSites.Get("singapore"), GroundSegment.LowLeo), Is.EqualTo(1));
        }

        [Test]
        public void ACheaperPassSellsMoreUntilTheAntennasAreFull()
        {
            var (_, market) = NewGame(CompanyFocus.GroundNetwork);
            double atReference = market.EstimateGroundMonth(Start).SoldPerDay;
            market.SetPassPrice(ContractMarket.ReferencePassPriceThousands * 0.6);
            var cheap = market.EstimateGroundMonth(Start);
            Assert.That(cheap.SoldPerDay, Is.GreaterThan(atReference));
            Assert.That(cheap.SoldPerDay, Is.LessThanOrEqualTo(cheap.OfferedPerDay + 1e-9));
            market.SetPassPrice(ContractMarket.ReferencePassPriceThousands * 2);
            Assert.That(market.EstimateGroundMonth(Start).SoldPerDay, Is.LessThan(atReference));
        }

        [Test]
        public void NewStationsAndAntennasAddCapacityAndAreSaved()
        {
            var (company, market) = NewGame(CompanyFocus.GroundNetwork);
            var troll = GroundSites.Get("troll");
            double cash = company.FundsMillions;
            var station = market.BuildGroundStation(troll);
            Assert.That(company.FundsMillions, Is.EqualTo(cash - troll.CostMillions).Within(1e-6));
            Assert.That(station.WorkingAntennas(Start), Is.EqualTo(0), "being built");
            Assert.That(market.GroundStationProblem(troll), Does.Contain("already"));
            var home = market.GroundStations.First();
            market.AddAntenna(home);
            Assert.That(home.PendingAntennas, Is.EqualTo(1));
            double offeredBefore = market.EstimateGroundMonth(Start).OfferedPerDay;
            RunMonths(company, market, troll.BuildMonths + 1);
            Assert.That(home.Antennas, Is.EqualTo(3));
            Assert.That(station.WorkingAntennas(market.NowUtc), Is.EqualTo(1));
            Assert.That(market.EstimateGroundMonth(market.NowUtc).OfferedPerDay, Is.GreaterThan(offeredBefore));

            market.SetPassPrice(0.33);
            var loaded = Save(company, market, market.NowUtc).Market;
            Assert.That(loaded.GroundStations.Count, Is.EqualTo(3));
            Assert.That(loaded.GroundStations.Sum(s => s.Antennas), Is.EqualTo(market.GroundStations.Sum(s => s.Antennas)));
            Assert.That(loaded.PassPriceThousands, Is.EqualTo(0.33).Within(1e-9));
        }

        [Test]
        public void OnlyCompaniesWithGroundStationKnowHowBuildStations()
        {
            var (_, launcher) = NewGame(CompanyFocus.LaunchProvider);
            Assert.That(launcher.CanBuildGroundStations, Is.False);
            Assert.That(launcher.GroundStationProblem(GroundSites.Get("perth")), Does.Contain("Research"));
            var (_, eo) = NewGame(CompanyFocus.EarthObservation);
            Assert.That(eo.CanBuildGroundStations);
            Assert.That(eo.GroundStations, Is.Empty, "only the ground network type starts with stations");
        }
    }
}
