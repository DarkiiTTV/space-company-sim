using System;
using System.Linq;
using NUnit.Framework;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Orbits;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Save;
using SpaceCompany.Core.World;

namespace SpaceCompany.Tests
{
    public class SaveGameTests
    {
        private static readonly DateTime Start = Company.DefaultStartUtc;

        [Test]
        public void JsonReadsBackWhatItWrote()
        {
            var json = Json.Object()
                .Set("text", "Quote \" backslash \\ newline \n tab \t accent \u00e9 control \u0001")
                .Set("third", 1.0 / 3)
                .Set("tiny", 1e-300)
                .Set("big", -123456789.125)
                .Set("infinite", double.PositiveInfinity)
                .Set("yes", true)
                .Set("nothing", (string)null)
                .Set("when", new DateTime(2027, 3, 4, 5, 6, 7, DateTimeKind.Utc).AddTicks(1234))
                .Set("list", Json.Array().Add("a").Add(Json.Of(2)).Add(Json.Object().Set("x", 1)));

            var back = Json.Parse(json.ToString());
            Assert.That(back["text"].AsString(), Is.EqualTo(json["text"].AsString()));
            Assert.That(back["third"].AsDouble(), Is.EqualTo(1.0 / 3));
            Assert.That(back["tiny"].AsDouble(), Is.EqualTo(1e-300));
            Assert.That(back["big"].AsDouble(), Is.EqualTo(-123456789.125));
            Assert.That(back["infinite"].AsDouble(), Is.EqualTo(double.PositiveInfinity));
            Assert.That(back["yes"].AsBool(), Is.True);
            Assert.That(back["nothing"].IsNull, Is.True);
            Assert.That(back["when"].AsDate(), Is.EqualTo(new DateTime(2027, 3, 4, 5, 6, 7, DateTimeKind.Utc).AddTicks(1234)));
            Assert.That(back["when"].AsDate().Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(back["list"].Count, Is.EqualTo(3));
            Assert.That(back["list"][2]["x"].AsInt(), Is.EqualTo(1));
            Assert.That(back["missing"]["deeper"].AsInt(7), Is.EqualTo(7), "missing keys give the fallback");
            Assert.Throws<FormatException>(() => Json.Parse("{\"a\": }"));
        }

        [Test]
        public void NotASaveFileIsRefused()
        {
            Assert.Throws<FormatException>(() => SaveGame.Read("", 1));
            Assert.Throws<FormatException>(() => SaveGame.Read("{\"hello\": 1}", 1));
            Assert.Throws<FormatException>(() => SaveGame.Read("{\"game\": \"Space Company\", \"format\": 999}", 1));
        }

        /// <summary>A real-company game a few months in, with something going on in every system.</summary>
        private static SaveData PlayedGame()
        {
            var preset = CompanyPresets.Get("rocketlab");
            var books = preset.CreateFinances().Create(Start, seed: 5);
            var company = new Company(preset.Name, books, CompanyFocus.LaunchProvider, preset.KnownTech, preset.Team)
            {
                Profile = preset.CreateProfile(),
                RealRocketsPricedIn = true,
            };
            preset.SetUpFacilities(company.Facilities);
            var market = new ContractMarket(company, Start, 7, RivalCatalog.Create(preset.Id), RivalCatalog.StartingReputation(preset.Id));

            // Bid on a couple of launch jobs at a price that should win.
            foreach (var c in market.Open.Where(c => c.Type == ContractType.Launch).Take(2)) market.PlaceBid(c, c.BudgetMillions * 0.5);

            // A loan, an investor, a building upgrade and a research project.
            books.TakeLoan(books.LoanOffers.First());
            books.AcceptEquity(books.EquityOffers.First());
            company.Facilities.StartModule(company.Facilities.Get(FacilityKind.ResearchLab), ModuleCatalog.Get(ModuleCatalog.ProjectWing), Start);
            company.Facilities.SetMaintenance(company.Facilities.Get(FacilityKind.MissionControl), false);

            var now = Start;
            for (int day = 1; day <= 200; day += 5)
            {
                now = Start.AddDays(day);
                company.Advance(now);
                market.Advance(now);
                // Buy a small launch company along the way.
                if (day == 101) market.Acquire(market.Rivals.First(r => r.Id == "kestrel"), new[] { "Electron" });
                if (company.Research.HasFreeSlot)
                {
                    var node = TechTree.All.FirstOrDefault(n => company.Research.WhyNot(n) == null);
                    if (node != null) company.Research.Start(node, now);
                }
            }
            // A second module is still going up when the game is saved.
            company.Facilities.StartModule(company.Facilities.Get(FacilityKind.ResearchLab), ModuleCatalog.Get(ModuleCatalog.Computing), now);

            // One of its own rockets flies a satellite from its pad.
            company.Research.Learn(Tech.CubeSats);
            company.Research.Learn(Tech.SmallBus);
            company.Research.Learn(Tech.Comms);
            var electron = preset.CreateRockets().First();
            electron.Tech = company.RocketTech;
            var site = LaunchSiteCatalog.Get("mahia");
            var plan = LaunchPlanner.Plan(site, electron.ToDesign(), 150, new LaunchTarget("LEO", 500_000, 45), now, company.AscentLossesMps);
            company.RecordLaunch(plan, electron.Name, "Pathway-1", electron.CostMillions, PayloadKind.Communications, ownRocket: true);

            var data = new SaveData
            {
                Name = "Before the big launch",
                SavedAtUtc = new DateTime(2026, 12, 18, 23, 0, 0, DateTimeKind.Utc),
                NowUtc = now,
                SpeedIndex = 2,
                Company = company,
                Market = market,
            };
            data.Blueprints.AddRange(preset.CreateRockets());
            data.Orbits.Add(new SatelliteInfo("Pathway-1", company.Name, plan.Orbit));
            return data;
        }

        [Test]
        public void AGameReadsBackExactlyAsItWasSaved()
        {
            var saved = PlayedGame();
            string text = SaveGame.Write(saved);
            var loaded = SaveGame.Read(text, 99);

            // Writing the loaded game again gives the very same file: nothing was lost or changed.
            Assert.That(SaveGame.Write(loaded), Is.EqualTo(text));

            var a = saved.Company;
            var b = loaded.Company;
            Assert.That(loaded.Name, Is.EqualTo("Before the big launch"));
            Assert.That(loaded.NowUtc, Is.EqualTo(saved.NowUtc));
            Assert.That(loaded.SpeedIndex, Is.EqualTo(2));
            Assert.That(b.Name, Is.EqualTo(a.Name));
            Assert.That(b.PresetId, Is.EqualTo("rocketlab"));
            Assert.That(b.RealRocketsPricedIn, Is.True);
            Assert.That(b.Profile.Logo.Background, Is.EqualTo(a.Profile.Logo.Background));
            Assert.That(b.Profile.Headquarters.LatitudeDeg, Is.EqualTo(a.Profile.Headquarters.LatitudeDeg));

            Assert.That(b.FundsMillions, Is.EqualTo(a.FundsMillions));
            Assert.That(b.Finances.Debt, Is.EqualTo(a.Finances.Debt));
            Assert.That(b.Finances.NetWorth, Is.EqualTo(a.Finances.NetWorth));
            Assert.That(b.Finances.Valuation, Is.EqualTo(a.Finances.Valuation));
            Assert.That(b.Finances.PlayerStakePercent, Is.EqualTo(a.Finances.PlayerStakePercent));
            Assert.That(b.Finances.Reports.Count, Is.EqualTo(a.Finances.Reports.Count));
            Assert.That(b.Finances.CurrentQuarter.Revenue, Is.EqualTo(a.Finances.CurrentQuarter.Revenue));
            Assert.That(b.Finances.Recurring.Count, Is.EqualTo(a.Finances.Recurring.Count), "research salaries and upkeep aren't doubled");
            Assert.That(b.Finances.LoanOffers.Count, Is.EqualTo(a.Finances.LoanOffers.Count));

            Assert.That(b.Research.Known, Is.EquivalentTo(a.Research.Known));
            Assert.That(b.Research.Science, Is.EqualTo(a.Research.Science));
            Assert.That(b.Research.Active, Is.EqualTo(a.Research.Active));
            Assert.That(b.Research.ActiveEndUtc, Is.EqualTo(a.Research.ActiveEndUtc));
            Assert.That(b.RocketTech.Signature, Is.EqualTo(a.RocketTech.Signature), "real rockets keep their tuned prices");

            var lab = b.Facilities.Get(FacilityKind.ResearchLab);
            Assert.That(lab.AddingModule, Is.EqualTo(a.Facilities.Get(FacilityKind.ResearchLab).AddingModule));
            Assert.That(lab.Modules, Is.EqualTo(a.Facilities.Get(FacilityKind.ResearchLab).Modules));
            Assert.That(b.Research.Projects.Select(p => p.Node), Is.EqualTo(a.Research.Projects.Select(p => p.Node)));
            Assert.That(b.Facilities.Get(FacilityKind.MissionControl).MaintenanceOn, Is.False);
            Assert.That(b.Facilities.PadAt("mahia").LastLaunchUtc, Is.EqualTo(saved.NowUtc));
            Assert.That(b.Facilities.MonthlyUpkeepMillions, Is.EqualTo(a.Facilities.MonthlyUpkeepMillions));
            Assert.That(b.Launches.Count, Is.EqualTo(1));
            Assert.That(b.Satellites.Single().Name, Is.EqualTo("Pathway-1"));

            var ma = saved.Market;
            var mb = loaded.Market;
            Assert.That(ma.Closed.Count, Is.GreaterThan(5), "the test game has some history");
            Assert.That(ma.Rivals.Sum(r => r.BacklogCount), Is.GreaterThan(0), "rivals have work in hand");
            Assert.That(a.Finances.Reports.Count(r => !r.IsEstimate), Is.GreaterThan(0), "a quarter closed during play");
            Assert.That(mb.Open.Select(c => c.Id), Is.EqualTo(ma.Open.Select(c => c.Id)));
            Assert.That(mb.Closed.Select(c => c.Status), Is.EqualTo(ma.Closed.Select(c => c.Status)));
            Assert.That(mb.PlayerActive.Count(), Is.EqualTo(ma.PlayerActive.Count()));
            Assert.That(mb.PlayerReputation, Is.EqualTo(ma.PlayerReputation));
            Assert.That(mb.Rivals.Select(r => r.BacklogCount), Is.EqualTo(ma.Rivals.Select(r => r.BacklogCount)));
            Assert.That(mb.Rivals.Select(r => r.Reputation), Is.EqualTo(ma.Rivals.Select(r => r.Reputation)));
            Assert.That(mb.Rivals.Select(r => r.MarketCapMillions), Is.EqualTo(ma.Rivals.Select(r => r.MarketCapMillions)), "every company's books");
            Assert.That(mb.Rivals.Select(r => r.ResearchItem.MonthlyMillions), Is.EqualTo(ma.Rivals.Select(r => r.ResearchItem.MonthlyMillions)));
            Assert.That(mb.Acquisitions.Single().CompanyName, Is.EqualTo("Kestrel Launch Services"));
            Assert.That(mb.Rivals.Any(r => r.Id == "kestrel"), Is.False, "a company you bought stays yours");
            Assert.That(b.AcquiredHeritage, Is.EqualTo(a.AcquiredHeritage));
            Assert.That(b.AcquiredHeritage.ContainsKey("Kestrel"), Is.True);
            Assert.That(b.ResearchBudgetMillions, Is.EqualTo(a.ResearchBudgetMillions));
            Assert.That(b.Finances.SentimentBase, Is.EqualTo(a.Finances.SentimentBase));
            Assert.That(b.Finances.BusinessGrowth, Is.EqualTo(a.Finances.BusinessGrowth));

            Assert.That(loaded.Blueprints.Select(bp => bp.Name), Is.EqualTo(saved.Blueprints.Select(bp => bp.Name)));
            Assert.That(loaded.Blueprints[0].Stages[0].PropellantTonnes, Is.EqualTo(saved.Blueprints[0].Stages[0].PropellantTonnes));
            Assert.That(loaded.Orbits.Single().Orbit.SemiMajorAxisM, Is.EqualTo(saved.Orbits[0].Orbit.SemiMajorAxisM));

            var summary = SaveGame.ReadSummary(text);
            Assert.That(summary.CompanyName, Is.EqualTo("Rocket Lab"));
            Assert.That(summary.GameDateUtc, Is.EqualTo(saved.NowUtc));
            Assert.That(summary.CashMillions, Is.EqualTo(a.FundsMillions));
        }

        [Test]
        public void ALoadedGameCarriesOnLikeTheOriginal()
        {
            var saved = PlayedGame();
            var loaded = SaveGame.Read(SaveGame.Write(saved), 99);
            var later = saved.NowUtc.AddMonths(14);

            // The company's own books, research and buildings run the same way from here (the market's luck is fresh).
            saved.Company.Advance(later);
            loaded.Company.Advance(later);
            Assert.That(loaded.Company.FundsMillions, Is.EqualTo(saved.Company.FundsMillions).Within(1e-9));
            Assert.That(loaded.Company.Research.Science, Is.EqualTo(saved.Company.Research.Science).Within(1e-9));
            Assert.That(loaded.Company.Research.Known, Is.EquivalentTo(saved.Company.Research.Known));
            Assert.That(loaded.Company.Facilities.All.Select(f => f.Condition), Is.EqualTo(saved.Company.Facilities.All.Select(f => f.Condition)));
            Assert.That(loaded.Company.Facilities.Get(FacilityKind.ResearchLab).Count(ModuleCatalog.ProjectWing),
                Is.EqualTo(saved.Company.Facilities.Get(FacilityKind.ResearchLab).Count(ModuleCatalog.ProjectWing)).And.GreaterThan(0),
                "the module finished after loading");
            Assert.That(loaded.Company.Research.Slots, Is.EqualTo(saved.Company.Research.Slots));

            // The market keeps running: contracts close, rivals fly, the player's work comes due.
            Assert.DoesNotThrow(() => loaded.Market.Advance(later));
            Assert.That(loaded.Market.Open.Count, Is.GreaterThan(0));
            Assert.That(loaded.Market.Open.Select(c => c.Id).Distinct().Count(), Is.EqualTo(loaded.Market.Open.Count), "new contracts get new ids");
            Assert.That(loaded.Market.Open.Min(c => c.Id), Is.GreaterThan(0));
        }
    }
}
