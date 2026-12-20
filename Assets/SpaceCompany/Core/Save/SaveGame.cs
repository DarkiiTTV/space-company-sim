using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Spacecraft;
using SpaceCompany.Core.Orbits;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Save
{
    /// <summary>Everything a saved game holds.</summary>
    public sealed class SaveData
    {
        /// <summary>The name the player gave the save.</summary>
        public string Name { get; set; } = "Save";

        /// <summary>Real-world time the save was made.</summary>
        public DateTime SavedAtUtc { get; set; }

        /// <summary>Game time.</summary>
        public DateTime NowUtc { get; set; }

        /// <summary>Game speed (an index into <see cref="Time.GameClock.WarpLevels"/>).</summary>
        public int SpeedIndex { get; set; } = 1;

        public Company Company { get; set; }
        public ContractMarket Market { get; set; }

        /// <summary>The player's own rocket designs (hired rockets aren't saved; they come from the catalog).</summary>
        public List<RocketBlueprint> Blueprints { get; } = new List<RocketBlueprint>();

        /// <summary>Satellites the player's launches put on the globe.</summary>
        public List<SatelliteInfo> Orbits { get; } = new List<SatelliteInfo>();
    }

    /// <summary>The few facts the load list shows, read without rebuilding the whole game.</summary>
    public sealed class SaveSummary
    {
        public string Name { get; set; }
        public string CompanyName { get; set; }
        public string PresetId { get; set; }
        public CompanyFocus Focus { get; set; }
        public DateTime GameDateUtc { get; set; }
        public DateTime SavedAtUtc { get; set; }
        public double CashMillions { get; set; }
    }

    /// <summary>
    /// Writes a game to JSON text and reads it back. The file is plain JSON so it can be looked at (and, if need
    /// be, mended) in a text editor. Enums are stored by name, so adding new values later keeps old saves loading.
    /// </summary>
    public static class SaveGame
    {
        public const int FormatVersion = 2;

        // ----- Writing ---------------------------------------------------------------------------------

        public static string Write(SaveData data)
        {
            if (data?.Company == null) throw new ArgumentException("Nothing to save: there is no company.", nameof(data));
            var company = data.Company;
            var root = Json.Object()
                .Set("format", FormatVersion)
                .Set("game", "Space Company")
                .Set("summary", Json.Object()
                    .Set("name", data.Name)
                    .Set("company", company.Name)
                    .Set("presetId", company.PresetId)
                    .Set("focus", company.Focus.ToString())
                    .Set("gameDate", data.NowUtc)
                    .Set("savedAt", data.SavedAtUtc)
                    .Set("cash", company.FundsMillions))
                .Set("clock", Json.Object().Set("now", data.NowUtc).Set("speed", data.SpeedIndex))
                .Set("company", WriteCompany(company))
                .Set("finances", WriteFinances(company.Finances))
                .Set("blueprints", WriteBlueprints(data.Blueprints))
                .Set("market", data.Market != null ? WriteMarket(data.Market) : Json.Null)
                .Set("orbits", WriteOrbits(data.Orbits));
            return root.ToString();
        }

        private static Json WriteCompany(Company company)
        {
            var research = company.Research;
            var startingTech = Json.Array();
            foreach (var id in company.StartingTech.OrderBy(s => s, StringComparer.Ordinal)) startingTech.Add(id);
            var known = Json.Array();
            foreach (var id in research.Known.OrderBy(s => s, StringComparer.Ordinal)) known.Add(id);

            var buildings = Json.Array();
            foreach (var f in company.Facilities.All)
            {
                buildings.Add(Json.Object()
                    .Set("kind", f.Kind.ToString())
                    .Set("site", f.SiteId)
                    .Set("level", f.Level)
                    .Set("condition", f.Condition)
                    .Set("maintenance", f.MaintenanceOn)
                    .Set("upgradingTo", f.UpgradingTo)
                    .Set("upgradeDone", f.UpgradeDoneUtc)
                    .Set("lastLaunch", f.LastLaunchUtc)
                    .Set("modules", Strings(f.Modules))
                    .Set("adding", f.AddingModule?.Id));
            }
            var startModules = Json.Array();
            foreach (var pair in company.Facilities.StartModules.OrderBy(p => p.Key))
            {
                startModules.Add(Json.Object().Set("kind", pair.Key.ToString()).Set("modules", Strings(pair.Value)));
            }
            var experience = Json.Array();
            foreach (var pair in research.Experience.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                if (pair.Value > 0) experience.Add(Json.Object().Set("id", pair.Key).Set("months", pair.Value));
            }
            var projects = Json.Array();
            foreach (var project in research.Projects)
            {
                projects.Add(Json.Object().Set("id", project.Node.Id).Set("start", project.StartUtc).Set("end", project.EndUtc));
            }

            var launches = Json.Array();
            foreach (var l in company.Launches)
            {
                var launch = Json.Object()
                    .Set("flight", l.FlightNumber)
                    .Set("rocket", l.RocketName)
                    .Set("site", l.SiteName)
                    .Set("payload", l.PayloadName)
                    .Set("time", l.LaunchUtc)
                    .Set("cost", l.CostMillions)
                    .Set("success", l.Success)
                    .Set("cause", l.FailureCause)
                    .Set("own", l.OwnRocket);
                if (l.BoosterSerial > 0)
                {
                    launch.Set("booster", l.BoosterSerial).Set("boosterFlight", l.BoosterFlight).Set("landed", l.BoosterLanded == true);
                }
                launches.Add(launch);
            }
            var boosters = Json.Array();
            foreach (var b in company.Boosters)
            {
                boosters.Add(Json.Object().Set("serial", b.Serial).Set("rocket", b.RocketName).Set("flights", b.Flights).Set("lost", b.Lost));
            }
            var satellites = Json.Array();
            foreach (var s in company.Satellites)
            {
                satellites.Add(Json.Object()
                    .Set("name", s.Name)
                    .Set("kind", s.Kind.ToString())
                    .Set("kg", s.MassKg)
                    .Set("launched", s.LaunchUtc)
                    .Set("count", s.Count)
                    .Set("altitudeKm", s.AltitudeKm)
                    .Set("inclination", s.InclinationDeg)
                    .Set("longitude", s.LongitudeDeg)
                    .Set("design", s.DesignName)
                    .Set("performance", Json.Object()
                        .Set("capacity", s.Performance.CapacityFactor)
                        .Set("relief", s.Performance.ElevationReliefDeg)
                        .Set("ping", s.Performance.LatencyBonus)
                        .Set("life", s.Performance.LifeYears)
                        .Set("income", s.Performance.IncomeFactor)
                        .Set("cost", s.Performance.CostFactor)));
            }
            var designs = Json.Array();
            foreach (var d in company.SatelliteDesigns)
            {
                var parts = Json.Object();
                foreach (var part in d.Parts) parts.Set(part.Slot.ToString(), part.Id);
                designs.Add(Json.Object().Set("name", d.Name).Set("kind", d.Kind.ToString()).Set("kg", d.MassKg).Set("parts", parts));
            }

            var heritage = Json.Array();
            foreach (var pair in company.AcquiredHeritage.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                heritage.Add(Json.Object().Set("rocket", pair.Key).Set("flights", pair.Value));
            }

            return Json.Object()
                .Set("name", company.Name)
                .Set("focus", company.Focus.ToString())
                .Set("realRocketsPricedIn", company.RealRocketsPricedIn)
                .Set("startingTech", startingTech)
                .Set("profile", company.Profile != null ? WriteProfile(company.Profile) : Json.Null)
                .Set("research", Json.Object()
                    .Set("known", known)
                    .Set("science", research.Science)
                    .Set("team", research.Team.ToString())
                    .Set("homeBranch", research.HomeBranch?.ToString())
                    .Set("experience", experience)
                    .Set("projects", projects))
                .Set("facilities", Json.Object().Set("buildings", buildings).Set("startModules", startModules))
                .Set("launches", launches)
                .Set("boosters", boosters)
                .Set("satellites", satellites)
                .Set("satelliteDesigns", designs)
                .Set("production", WriteProduction(company))
                .Set("era", Eras.Id(company.Era))
                .Set("staff", WriteStaff(company))
                .Set("engineMakers", Strings(company.EngineMakers.OrderBy(m => m, StringComparer.Ordinal)))
                .Set("heritage", heritage);
        }

        private static Json WriteStaff(Company company)
        {
            Json People(IEnumerable<StaffMember> people)
            {
                var list = Json.Array();
                foreach (var m in people)
                {
                    list.Add(Json.Object()
                        .Set("id", m.Id).Set("name", m.Name).Set("country", m.Country).Set("post", m.Post.ToString())
                        .Set("skill", m.Skill).Set("salary", m.SalaryMillions).Set("hired", m.HiredUtc)
                        .Set("flights", m.Flights).Set("underpaid", m.MonthsUnderpaid));
                }
                return list;
            }
            return Json.Object()
                .Set("members", People(company.Staff))
                .Set("candidates", People(company.Candidates))
                .Set("candidatesUtc", company.CandidatesUtc)
                .Set("monthUtc", company.StaffMonthUtc);
        }

        private static void ReadStaff(Json st, Company company)
        {
            if (st.Kind != JsonKind.Object) return;
            List<StaffMember> People(Json list)
            {
                var people = new List<StaffMember>();
                foreach (var m in list.Items)
                {
                    var post = m["post"].AsEnum(StaffPost.Astronaut);
                    people.Add(new StaffMember(m["id"].AsInt(people.Count + 1), m["name"].AsString("Someone"), m["country"].AsString(""), post,
                        System.Math.Max(1, System.Math.Min(10, m["skill"].AsDouble(5))), System.Math.Max(0, m["salary"].AsDouble()))
                    {
                        HiredUtc = m["hired"].AsDate(),
                        Flights = System.Math.Max(0, m["flights"].AsInt()),
                        MonthsUnderpaid = System.Math.Max(0, m["underpaid"].AsInt()),
                    });
                }
                return people;
            }
            company.RestoreStaff(People(st["members"]), People(st["candidates"]), st["candidatesUtc"].AsNullableDate(), st["monthUtc"].AsNullableDate());
        }

        /// <summary>Satellite orders and storage; designs are named by their place in the company's list.</summary>
        private static Json WriteProduction(Company company)
        {
            var designs = company.SatelliteDesigns.ToList();
            var orders = Json.Array();
            foreach (var o in company.Orders)
            {
                int index = designs.IndexOf(o.Design);
                if (index < 0) continue;
                var order = Json.Object()
                    .Set("id", o.Id)
                    .Set("design", index)
                    .Set("count", o.Count)
                    .Set("built", o.Built)
                    .Set("cost", o.CostMillions)
                    .Set("ordered", o.OrderedUtc)
                    .Set("work", o.WorkDone);
                if (o.Bought) order.Set("maker", o.MakerId).Set("makerName", o.MakerName).Set("delivery", o.DeliveryUtc);
                orders.Add(order);
            }
            var stored = Json.Array();
            foreach (var st in company.Stored)
            {
                int index = designs.IndexOf(st.Design);
                if (index >= 0) stored.Add(Json.Object().Set("design", index).Set("count", st.Count).Set("value", st.ValueMillions));
            }
            return Json.Object().Set("updated", company.ProductionUpdatedUtc).Set("orders", orders).Set("stored", stored);
        }

        private static void ReadProduction(Json p, Company company)
        {
            if (p.Kind != JsonKind.Object) return;
            var designs = company.SatelliteDesigns;
            SatelliteDesign Design(Json item)
            {
                int index = item["design"].AsInt(-1);
                return index >= 0 && index < designs.Count ? designs[index] : null;
            }
            var orders = new List<ProductionOrder>();
            foreach (var o in p["orders"].Items)
            {
                var design = Design(o);
                int count = o["count"].AsInt();
                if (design == null || count < 1) continue;
                var order = new ProductionOrder(o["id"].AsInt(orders.Count + 1), design, count, System.Math.Max(0, o["cost"].AsDouble()),
                    o["ordered"].AsDate(), o["maker"].AsString(), o["makerName"].AsString(), o["delivery"].AsNullableDate())
                {
                    Built = System.Math.Max(0, System.Math.Min(count - 1, o["built"].AsInt())),
                    WorkDone = System.Math.Max(0, o["work"].AsDouble()),
                };
                orders.Add(order);
            }
            var stored = new List<StoredSatellites>();
            foreach (var st in p["stored"].Items)
            {
                var design = Design(st);
                int count = st["count"].AsInt();
                if (design == null || count < 1 || stored.Any(x => x.Design == design)) continue;
                stored.Add(new StoredSatellites(design, count, System.Math.Max(0, st["value"].AsDouble())));
            }
            company.RestoreProduction(orders, stored, p["updated"].AsNullableDate());
        }

        private static Json Strings(IEnumerable<string> values)
        {
            var array = Json.Array();
            foreach (var v in values) array.Add(v);
            return array;
        }

        private static Json WriteProfile(CompanyProfile p)
        {
            var logo = p.Logo;
            return Json.Object()
                .Set("name", p.Name)
                .Set("logo", Json.Object()
                    .Set("shape", logo.Shape.ToString())
                    .Set("symbol", logo.Symbol.ToString())
                    .Set("background", logo.Background.Hex)
                    .Set("foreground", logo.Foreground.Hex)
                    .Set("border", logo.Border)
                    .Set("wordmark", logo.Wordmark)
                    .Set("layout", logo.Layout.ToString())
                    .Set("lettering", logo.Lettering.ToString())
                    .Set("spacing", logo.Spacing.ToString())
                    .Set("accent", logo.Accent.ToString())
                    .Set("nameColor", logo.NameColor.Hex))
                .Set("hq", Json.Object()
                    .Set("lat", p.Headquarters.LatitudeDeg)
                    .Set("lon", p.Headquarters.LongitudeDeg)
                    .Set("height", p.Headquarters.HeightM))
                .Set("place", p.HqPlace)
                .Set("country", p.HqCountry)
                .Set("iso", p.HqCountryIso)
                .Set("presetId", p.PresetId);
        }

        private static Json WriteFinances(CompanyFinances books)
        {
            var entries = Json.Array();
            foreach (var e in books.Entries)
            {
                entries.Add(Json.Object().Set("t", e.Utc).Set("cat", e.Category.ToString()).Set("amount", e.AmountMillions).Set("note", e.Note));
            }
            var assets = Json.Array();
            foreach (var a in books.Assets)
            {
                assets.Add(Json.Object()
                    .Set("name", a.Name)
                    .Set("kind", a.Kind.ToString())
                    .Set("acquired", a.AcquiredUtc)
                    .Set("cost", a.CostMillions)
                    .Set("life", a.UsefulLifeYears)
                    .Set("revenue", a.MonthlyRevenueMillions)
                    .Set("depreciated", a.AccumulatedDepreciation)
                    .Set("retired", a.IsRetired));
            }
            var loans = Json.Array();
            foreach (var l in books.Loans)
            {
                loans.Add(Json.Object()
                    .Set("lender", l.Lender)
                    .Set("principal", l.PrincipalMillions)
                    .Set("balance", l.BalanceMillions)
                    .Set("rate", l.AnnualRatePercent)
                    .Set("term", l.TermQuarters)
                    .Set("paid", l.QuartersPaid)
                    .Set("taken", l.TakenUtc));
            }
            var owners = Json.Array();
            foreach (var s in books.CapTable)
            {
                owners.Add(Json.Object().Set("name", s.Name).Set("percent", s.Percent).Set("player", s.IsPlayer));
            }
            var recurring = Json.Array();
            foreach (var r in books.Recurring)
            {
                recurring.Add(Json.Object()
                    .Set("name", r.Name)
                    .Set("cat", r.Category.ToString())
                    .Set("monthly", r.MonthlyMillions)
                    .Set("start", r.StartUtc));
            }
            var reports = Json.Array();
            foreach (var q in books.Reports) reports.Add(WriteReport(q));
            var history = Json.Array();
            foreach (var p in books.History)
            {
                history.Add(Json.Object()
                    .Set("t", p.Utc)
                    .Set("cash", p.Cash)
                    .Set("debt", p.Debt)
                    .Set("netWorth", p.NetWorth)
                    .Set("valuation", p.Valuation)
                    .Set("estimate", p.IsEstimate));
            }

            return Json.Object()
                .Set("start", books.StartUtc)
                .Set("now", books.NowUtc)
                .Set("cash", books.Cash)
                .Set("seed", books.Seed)
                .Set("nextMonth", books.NextMonthUtc)
                .Set("public", books.IsPublic)
                .Set("premium", books.MarketPremiumMillions)
                .Set("inventory", books.InventoryMillions)
                .Set("sentimentBase", books.SentimentBase)
                .Set("growth", books.BusinessGrowth)
                .Set("entries", entries)
                .Set("assets", assets)
                .Set("loans", loans)
                .Set("owners", owners)
                .Set("recurring", recurring)
                .Set("reports", reports)
                .Set("current", WriteReport(books.CurrentQuarter))
                .Set("history", history);
        }

        private static Json WriteReport(QuarterReport q)
        {
            var totals = Json.Object();
            foreach (var pair in q.Totals.OrderBy(p => p.Key)) totals.Set(pair.Key.ToString(), pair.Value);
            return Json.Object()
                .Set("year", q.Quarter.Year)
                .Set("quarter", q.Quarter.Quarter)
                .Set("open", q.IsOpen)
                .Set("estimate", q.IsEstimate)
                .Set("cashStart", q.CashStart)
                .Set("cashEnd", q.CashEnd)
                .Set("debtEnd", q.DebtEnd)
                .Set("assetsEnd", q.AssetsEnd)
                .Set("netWorthEnd", q.NetWorthEnd)
                .Set("valuationEnd", q.ValuationEnd)
                .Set("totals", totals);
        }

        private static Json WriteBlueprints(IEnumerable<RocketBlueprint> blueprints)
        {
            var list = Json.Array();
            foreach (var bp in blueprints ?? Enumerable.Empty<RocketBlueprint>())
            {
                if (bp == null || bp.IsHired) continue;
                var stages = Json.Array();
                foreach (var s in bp.Stages)
                {
                    stages.Add(Json.Object().Set("engine", s.EngineId).Set("engines", s.EngineCount).Set("tonnes", s.PropellantTonnes));
                }
                var blueprint = Json.Object().Set("name", bp.Name).Set("stages", stages);
                if (bp.RecoverFirstStage) blueprint.Set("recover", true);
                list.Add(blueprint);
            }
            return list;
        }

        private static Json WriteMarket(ContractMarket market)
        {
            var open = Json.Array();
            foreach (var c in market.Open) open.Add(WriteContract(c));
            var closed = Json.Array();
            foreach (var c in market.Closed) closed.Add(WriteContract(c));
            var rivals = Json.Array();
            foreach (var r in market.Rivals)
            {
                var backlog = Json.Array();
                foreach (var c in r.Backlog) backlog.Add(Json.Of(c.Id));
                var services = Json.Array();
                foreach (var c in r.Services) services.Add(Json.Of(c.Id));
                var fleet = Json.Array();
                foreach (var f in r.Fleet)
                {
                    fleet.Add(Json.Object().Set("name", f.NamePrefix).Set("kind", f.Kind.ToString()).Set("kg", f.MassKg).Set("count", f.Count));
                }
                rivals.Add(Json.Object()
                    .Set("id", r.Id)
                    .Set("reputation", r.Reputation)
                    .Set("launchesThisYear", r.LaunchesThisYear)
                    .Set("launchesTotal", r.LaunchesTotal)
                    .Set("failures", r.Failures)
                    .Set("won", r.ContractsWon)
                    .Set("revenue", r.ContractRevenueMillions)
                    .Set("backlog", backlog)
                    .Set("services", services)
                    .Set("fleet", fleet)
                    .Set("orders", r.OrdersPlaced)
                    .Set("spentWithSuppliers", r.SpentWithSuppliersMillions)
                    .Set("salesToCompanies", r.SalesToCompaniesMillions)
                    .Set("books", r.Books != null ? WriteFinances(r.Books) : Json.Null));
            }
            var bought = Json.Array();
            foreach (var a in market.Acquisitions)
            {
                bought.Add(Json.Object().Set("id", a.CompanyId).Set("name", a.CompanyName).Set("time", a.Utc).Set("price", a.PriceMillions));
            }
            var offers = Json.Array();
            foreach (var o in market.Offers)
            {
                offers.Add(Json.Object()
                    .Set("id", o.Id)
                    .Set("client", o.ClientName)
                    .Set("country", o.ClientCountry)
                    .Set("clientKind", o.ClientKind.ToString())
                    .Set("program", o.ProgramName)
                    .Set("payloadType", o.PayloadType)
                    .Set("kg", o.PayloadKg)
                    .Set("orbit", o.OrbitName)
                    .Set("altitudeKm", o.AltitudeKm)
                    .Set("inclination", o.InclinationDeg)
                    .Set("launches", o.Launches)
                    .Set("intervalMonths", o.IntervalMonths)
                    .Set("pricePerLaunch", o.PricePerLaunchMillions)
                    .Set("offered", o.OfferedUtc)
                    .Set("expires", o.ExpiresUtc));
            }
            return Json.Object()
                .Set("now", market.NowUtc)
                .Set("reputation", market.PlayerReputation)
                .Set("won", market.PlayerContractsWon)
                .Set("nextId", market.NextId)
                .Set("nextPost", market.NextPostUtc)
                .Set("nextMonth", market.NextMonthUtc)
                .Set("open", open)
                .Set("closed", closed)
                .Set("offers", offers)
                .Set("rivals", rivals)
                .Set("acquired", bought)
                .Set("engineSales", market.PlayerEngineSalesMillions)
                .Set("enginePurchases", market.PlayerEnginePurchasesMillions)
                .Set("programmes", WriteProgrammes(market))
                .Set("crew", WriteCrew(market))
                .Set("servicing", WriteServicing(market))
                .Set("ground", WriteGround(market))
                .Set("era", Eras.Id(market.Era))
                .Set("events", WriteEvents(market))
                .Set("network", market.Network != null ? WriteNetwork(market.Network) : Json.Null);
        }

        private static Json WriteEvents(ContractMarket market)
        {
            var list = Json.Array();
            foreach (var e in market.Events)
            {
                var countries = Json.Array();
                foreach (var c in e.Countries) countries.Add(c);
                list.Add(Json.Object()
                    .Set("id", e.Id)
                    .Set("kind", e.Kind.ToString())
                    .Set("title", e.Title)
                    .Set("text", e.Text)
                    .Set("start", e.StartUtc)
                    .Set("end", e.EndUtc)
                    .Set("countries", countries)
                    .Set("strength", e.Strength)
                    .Set("company", e.CompanyId)
                    .Set("rocket", e.Rocket)
                    .Set("history", e.HistoryId)
                    .Set("ended", e.Ended)
                    .Set("player", e.AffectsPlayer));
            }
            return list;
        }

        private static void ReadEvents(Json m, ContractMarket market)
        {
            var events = new List<WorldEvent>();
            foreach (var e in m["events"].Items)
            {
                if (!Enum.TryParse(e["kind"].AsString(""), out WorldEventKind kind)) continue;
                var start = e["start"].AsDate();
                var item = new WorldEvent(e["id"].AsInt(), kind, e["title"].AsString(""), e["text"].AsString(""), start, e["end"].AsDate(start))
                {
                    Countries = e["countries"].Items.Select(c => c.AsString()).Where(c => c != null).ToArray(),
                    Strength = e["strength"].AsDouble(),
                    CompanyId = e["company"].AsString(),
                    Rocket = e["rocket"].AsString(),
                    HistoryId = e["history"].AsString(),
                    Ended = e["ended"].AsBool(),
                    AffectsPlayer = e["player"].AsBool(),
                };
                events.Add(item);
            }
            market.RestoreEvents(events);
        }

        private static Json WriteCrew(ContractMarket market)
        {
            var sales = Json.Array();
            foreach (var s in market.CrewSales)
            {
                sales.Add(Json.Object()
                    .Set("mission", s.Mission.ToString())
                    .Set("ticket", s.TicketMillions)
                    .Set("waiting", s.WaitingList)
                    .Set("flights", s.Flights)
                    .Set("passengers", s.Passengers)
                    .Set("deposits", s.DepositsMillions));
            }
            return Json.Object()
                .Set("confidence", market.CrewConfidence)
                .Set("groundedUntil", market.CrewGroundedUntilUtc)
                .Set("lost", market.CrewLost)
                .Set("sales", sales);
        }

        private static void ReadCrew(Json m, ContractMarket market)
        {
            if (!m.Has("crew")) return;
            var crew = m["crew"];
            var sales = new List<(CrewMission, double, double, int, int, double)>();
            foreach (var s in crew["sales"].Items)
            {
                if (!Enum.TryParse(s["mission"].AsString(""), out CrewMission mission)) continue;
                sales.Add((mission, s["ticket"].AsDouble(), s["waiting"].AsDouble(), s["flights"].AsInt(), s["passengers"].AsInt(),
                    s["deposits"].AsDouble()));
            }
            market.RestoreCrew(crew["confidence"].AsDouble(1), crew["groundedUntil"].AsNullableDate(), crew["lost"].AsInt(), sales);
        }

        private static Json WriteServicing(ContractMarket market)
        {
            var servicers = Json.Array();
            foreach (var s in market.PlayerServicers)
            {
                servicers.Add(Json.Object()
                    .Set("id", s.Id)
                    .Set("type", s.Type.ToString())
                    .Set("name", s.Name)
                    .Set("status", s.Status.ToString())
                    .Set("ready", s.ReadyUtc)
                    .Set("launched", s.LaunchedUtc)
                    .Set("retire", s.RetireUtc)
                    .Set("altitudeKm", s.AltitudeKm)
                    .Set("inclination", s.InclinationDeg)
                    .Set("uses", s.UsesLeft)
                    .Set("job", s.JobId)
                    .Set("value", s.ValueMillions)
                    .Set("why", s.RetiredWhy));
            }
            var jobs = Json.Array();
            foreach (var j in market.ServiceJobs)
            {
                jobs.Add(Json.Object()
                    .Set("id", j.Id)
                    .Set("kind", j.Kind.ToString())
                    .Set("client", j.ClientName)
                    .Set("country", j.Country)
                    .Set("target", j.Target)
                    .Set("altitudeKm", j.AltitudeKm)
                    .Set("inclination", j.InclinationDeg)
                    .Set("posted", j.PostedUtc)
                    .Set("expires", j.ExpiresUtc)
                    .Set("payment", j.PaymentMillions)
                    .Set("monthly", j.MonthlyMillions)
                    .Set("months", j.Months)
                    .Set("status", j.Status.ToString())
                    .Set("servicer", j.ServicerId)
                    .Set("started", j.StartedUtc)
                    .Set("arrival", j.ArrivalUtc)
                    .Set("paid", j.MonthsPaid)
                    .Set("takenBy", j.TakenBy));
            }
            return Json.Object()
                .Set("servicers", servicers)
                .Set("jobs", jobs)
                .Set("nextServicer", market.NextServicerId)
                .Set("nextJob", market.NextServiceJobId);
        }

        private static void ReadServicing(Json m, ContractMarket market)
        {
            if (!m.Has("servicing")) return;
            var data = m["servicing"];
            var servicers = new List<Servicer>();
            foreach (var s in data["servicers"].Items)
            {
                if (!Enum.TryParse(s["type"].AsString(""), out ServicerType type)) continue;
                var servicer = ContractMarket.RestoreServicer(s["id"].AsInt(), type, s["name"].AsString("Servicer"));
                servicer.Status = s["status"].AsEnum(ServicerStatus.Ready);
                servicer.ReadyUtc = s["ready"].AsDate();
                servicer.LaunchedUtc = s["launched"].AsNullableDate();
                servicer.RetireUtc = s["retire"].AsNullableDate();
                servicer.AltitudeKm = s["altitudeKm"].AsDouble();
                servicer.InclinationDeg = s["inclination"].AsDouble();
                servicer.UsesLeft = s["uses"].AsInt();
                servicer.JobId = s["job"].AsInt();
                servicer.ValueMillions = s["value"].AsDouble();
                servicer.RetiredWhy = s["why"].AsString();
                servicers.Add(servicer);
            }
            var jobs = new List<ServiceJob>();
            foreach (var j in data["jobs"].Items)
            {
                if (!Enum.TryParse(j["kind"].AsString(""), out ServiceJobKind kind)) continue;
                var posted = j["posted"].AsDate();
                var job = ContractMarket.RestoreServiceJob(j["id"].AsInt(), kind, j["client"].AsString("Client"), j["country"].AsString(""),
                    j["target"].AsString(""), j["altitudeKm"].AsDouble(), j["inclination"].AsDouble(), posted, j["expires"].AsDate(posted),
                    j["payment"].AsDouble(), j["monthly"].AsDouble(), j["months"].AsInt());
                job.Status = j["status"].AsEnum(ServiceJobStatus.Open);
                job.ServicerId = j["servicer"].AsInt();
                job.StartedUtc = j["started"].AsNullableDate();
                job.ArrivalUtc = j["arrival"].AsNullableDate();
                job.MonthsPaid = j["paid"].AsInt();
                job.TakenBy = j["takenBy"].AsString();
                jobs.Add(job);
            }
            market.RestoreServicing(servicers, jobs, data["nextServicer"].AsInt(1), data["nextJob"].AsInt(1));
        }

        private static Json WriteGround(ContractMarket market)
        {
            var stations = Json.Array();
            foreach (var s in market.GroundStations)
            {
                stations.Add(Json.Object()
                    .Set("site", s.Site.Id)
                    .Set("ready", s.ReadyUtc)
                    .Set("antennas", s.Antennas)
                    .Set("pending", s.PendingAntennas)
                    .Set("pendingReady", s.PendingReadyUtc));
            }
            return Json.Object()
                .Set("price", market.PassPriceThousands)
                .Set("stations", stations);
        }

        private static void ReadGround(Json m, ContractMarket market)
        {
            if (!m.Has("ground")) return;
            var data = m["ground"];
            var stations = new List<(string, DateTime, int, int, DateTime)>();
            foreach (var s in data["stations"].Items)
            {
                var ready = s["ready"].AsDate();
                stations.Add((s["site"].AsString(""), ready, s["antennas"].AsInt(1), s["pending"].AsInt(), s["pendingReady"].AsDate(ready)));
            }
            market.RestoreGround(data["price"].AsDouble(), stations);
        }

        private static Json WriteProgrammes(ContractMarket market)
        {
            var list = Json.Array();
            foreach (var p in market.Programmes.Reverse())
            {
                var lots = Json.Array();
                foreach (var lot in p.Lots)
                {
                    var awards = Json.Array();
                    foreach (var a in lot.Awards)
                    {
                        awards.Add(Json.Object()
                            .Set("company", a.CompanyId)
                            .Set("name", a.CompanyName)
                            .Set("price", a.PriceMillions)
                            .Set("start", a.StartUtc)
                            .Set("end", a.EndUtc)
                            .Set("paid", a.MonthsPaid)
                            .Set("paused", a.MonthsPaused)
                            .Set("series", a.SeriesId)
                            .Set("finished", a.Finished));
                    }
                    lots.Add(Json.Object()
                        .Set("id", lot.Id)
                        .Set("close", lot.BidsCloseUtc)
                        .Set("retries", lot.Retries)
                        .Set("abandoned", lot.Abandoned)
                        .Set("playerBid", lot.PlayerBidMillions.HasValue ? Json.Of(lot.PlayerBidMillions.Value) : Json.Null)
                        .Set("bids", lot.BidCount)
                        .Set("awards", awards));
                }
                list.Add(Json.Object().Set("id", p.Id).Set("announced", p.AnnouncedUtc).Set("lots", lots));
            }
            return Json.Object().Set("epoch", market.ProgrammeEpochUtc).Set("list", list);
        }

        private static void ReadProgrammes(Json m, ContractMarket market)
        {
            if (!m.Has("programmes")) return;
            var root = m["programmes"];
            var programmes = new List<Programme>();
            foreach (var item in root["list"].Items)
            {
                var programme = ProgrammeCatalog.Create(item["id"].AsString(), item["announced"].AsDate());
                if (programme == null) continue;
                foreach (var l in item["lots"].Items)
                {
                    var lot = programme.Lot(l["id"].AsString());
                    if (lot == null) continue;
                    lot.BidsCloseUtc = l["close"].AsDate(lot.BidsCloseUtc);
                    lot.Retries = l["retries"].AsInt();
                    lot.Abandoned = l["abandoned"].AsBool();
                    lot.PlayerBidMillions = l["playerBid"].IsNull ? (double?)null : l["playerBid"].AsDouble();
                    lot.BidCount = l["bids"].AsInt();
                    foreach (var a in l["awards"].Items)
                    {
                        string company = a["company"].AsString();
                        if (company == null) continue;
                        lot.Awards.Add(new LotAward(company, a["name"].AsString(company), a["price"].AsDouble(), a["start"].AsDate(), a["end"].AsDate())
                        {
                            MonthsPaid = a["paid"].AsInt(),
                            MonthsPaused = a["paused"].AsInt(),
                            SeriesId = a["series"].AsInt(),
                            Finished = a["finished"].AsBool(),
                        });
                    }
                }
                programmes.Add(programme);
            }
            market.RestoreProgrammes(root["epoch"].AsDate(market.ProgrammeEpochUtc), programmes);
        }

        private static Json WriteNetwork(ConnectivityMarket network)
        {
            var potential = Json.Array();
            foreach (var r in NetworkRegions.All)
            {
                potential.Add(Json.Object().Set("id", r.Id).Set("broadband", network.RawBroadbandPotential(r.Id)).Set("iot", network.RawIotPotential(r.Id)));
            }
            var rivals = Json.Array();
            foreach (var op in network.Rivals) rivals.Add(WriteNetworkOperator(op));
            return Json.Object()
                .Set("potential", potential)
                .Set("milestones", Strings(network.MilestonesReached.OrderBy(m => m, StringComparer.Ordinal)))
                .Set("player", WriteNetworkOperator(network.Player))
                .Set("rivals", rivals);
        }

        private static Json WriteNetworkOperator(NetworkOperator op)
        {
            var shells = Json.Array();
            foreach (var sh in op.Shells)
            {
                shells.Add(Json.Object().Set("alt", sh.AltitudeKm).Set("inc", sh.InclinationDeg).Set("count", sh.Count).Set("kg", sh.MassKg)
                    .Set("lon", sh.LongitudeDeg).Set("capacity", sh.CapacityFactor).Set("relief", sh.ElevationReliefDeg).Set("ping", sh.LatencyBonus));
            }
            var offers = Json.Array();
            foreach (var o in op.Offers)
            {
                if (!o.Open && o.OpensUtc == null && o.Subscribers <= 0 && o.IotDevices <= 0 && System.Math.Abs(o.PriceUsd - o.Region.ReferencePriceUsd) < 0.5) continue;
                offers.Add(Json.Object()
                    .Set("id", o.RegionId)
                    .Set("open", o.Open)
                    .Set("opened", o.OpenedUtc)
                    .Set("opens", o.OpensUtc)
                    .Set("price", o.PriceUsd)
                    .Set("startPrice", o.StartPriceUsd)
                    .Set("subscribers", o.Subscribers)
                    .Set("iot", o.IotDevices)
                    .Set("quarterAgo", o.SubscribersQuarterAgo));
            }
            return Json.Object()
                .Set("id", op.Id)
                .Set("name", op.Name)
                .Set("sellsIot", op.SellsIot)
                .Set("iotPrice", op.IotPriceUsd)
                .Set("growth", op.GrowthPerMonth)
                .Set("target", op.TargetSatellites)
                .Set("growthShell", op.GrowthShell)
                .Set("shells", op.IsPlayer ? Json.Array() : shells)
                .Set("offers", offers);
        }

        private static ConnectivityMarket ReadNetwork(Json n, string playerName)
        {
            var network = new ConnectivityMarket(playerName);
            foreach (var p in n["potential"].Items)
            {
                string id = p["id"].AsString();
                if (NetworkRegions.Get(id) != null) network.SetPotential(id, p["broadband"].AsDouble(), p["iot"].AsDouble());
            }
            foreach (var m in n["milestones"].Items) network.MilestonesReached.Add(m.AsString());
            ReadNetworkOperator(n["player"], network.Player);
            foreach (var r in n["rivals"].Items)
            {
                var op = new NetworkOperator(r["id"].AsString("rival"), r["name"].AsString("Rival"), isPlayer: false);
                ReadNetworkOperator(r, op);
                foreach (var sh in r["shells"].Items)
                {
                    int count = sh["count"].AsInt();
                    if (count <= 0) continue;
                    double altitude = sh["alt"].AsDouble(550);
                    // Saved before satellite designs: SpaceX's low-orbit satellites already had laser links.
                    double ping = sh.Has("ping") ? sh["ping"].AsDouble() : altitude < Coverage.LowOrbitMaxKm ? RivalNetworkCatalog.SpaceXLatencyBonus : 0;
                    op.Shells.Add(new Shell(altitude, sh["inc"].AsDouble(), count, sh["kg"].AsDouble(500), sh["lon"].AsDouble(),
                        sh["capacity"].AsDouble(1), sh["relief"].AsDouble(), ping));
                }
                network.AddRestoredRival(op);
            }
            return network;
        }

        private static void ReadNetworkOperator(Json o, NetworkOperator op)
        {
            op.SellsIot = o["sellsIot"].AsBool(true);
            op.IotPriceUsd = o["iotPrice"].AsDouble(NetworkRegions.IotBasePriceUsd);
            op.GrowthPerMonth = o["growth"].AsInt();
            op.TargetSatellites = o["target"].AsInt();
            op.GrowthShell = o["growthShell"].AsInt();
            foreach (var saved in o["offers"].Items)
            {
                var offer = op.Offer(saved["id"].AsString());
                if (offer == null) continue;
                offer.Open = saved["open"].AsBool();
                offer.OpenedUtc = saved["opened"].AsDate();
                offer.OpensUtc = saved["opens"].AsNullableDate();
                offer.PriceUsd = saved["price"].AsDouble(offer.Region.ReferencePriceUsd);
                offer.StartPriceUsd = saved["startPrice"].AsDouble(offer.PriceUsd);
                offer.Subscribers = saved["subscribers"].AsDouble();
                offer.IotDevices = saved["iot"].AsDouble();
                offer.SubscribersQuarterAgo = saved["quarterAgo"].AsDouble(offer.Subscribers);
            }
        }

        private static Json WriteContract(ClientContract c) =>
            Json.Object()
                .Set("id", c.Id)
                .Set("type", c.Type.ToString())
                .Set("client", c.ClientName)
                .Set("country", c.ClientCountry)
                .Set("clientKind", c.ClientKind.ToString())
                .Set("payload", c.PayloadName)
                .Set("payloadType", c.PayloadType)
                .Set("kg", c.PayloadKg)
                .Set("orbit", c.OrbitName)
                .Set("altitudeKm", c.AltitudeKm)
                .Set("inclination", c.InclinationDeg)
                .Set("budget", c.BudgetMillions)
                .Set("posted", c.PostedUtc)
                .Set("bidsClose", c.BidsCloseUtc)
                .Set("windowMonths", c.LaunchWindowMonths)
                .Set("satelliteKind", c.SatelliteKind.ToString())
                .Set("buildMonths", c.BuildMonths)
                .Set("status", c.Status.ToString())
                .Set("winnerId", c.WinnerId)
                .Set("winnerName", c.WinnerName)
                .Set("price", c.PriceMillions)
                .Set("awarded", c.AwardedUtc)
                .Set("due", c.LaunchByUtc)
                .Set("done", c.LaunchedUtc)
                .Set("scheduled", c.ScheduledLaunchUtc)
                .Set("buildDone", c.BuildDoneUtc)
                .Set("nextPayment", c.NextPaymentUtc)
                .Set("playerBid", c.PlayerBidMillions)
                .Set("bidCount", c.BidCount)
                .Set("seriesId", c.SeriesId)
                .Set("seriesIndex", c.SeriesIndex)
                .Set("seriesCount", c.SeriesCount)
                .Set("clientId", c.ClientId)
                .Set("count", c.Count)
                .Set("cargo", c.CargoValueMillions);

        private static Json WriteOrbits(IEnumerable<SatelliteInfo> orbits)
        {
            var list = Json.Array();
            foreach (var s in orbits ?? Enumerable.Empty<SatelliteInfo>())
            {
                var o = s.Orbit;
                list.Add(Json.Object()
                    .Set("name", s.Name)
                    .Set("owner", s.Owner)
                    .Set("semiMajorAxisM", o.SemiMajorAxisM)
                    .Set("eccentricity", o.Eccentricity)
                    .Set("inclination", o.InclinationDeg)
                    .Set("raan", o.RaanDeg)
                    .Set("argPeriapsis", o.ArgumentOfPeriapsisDeg)
                    .Set("meanAnomaly", o.MeanAnomalyAtEpochDeg)
                    .Set("epoch", o.EpochUtc));
            }
            return list;
        }

        // ----- Reading ---------------------------------------------------------------------------------

        /// <summary>The load list's facts about a save. Throws <see cref="FormatException"/> for a file that isn't a save.</summary>
        public static SaveSummary ReadSummary(string text)
        {
            var root = Parse(text);
            var s = root["summary"];
            return new SaveSummary
            {
                Name = s["name"].AsString("Save"),
                CompanyName = s["company"].AsString("Company"),
                PresetId = s["presetId"].AsString(),
                Focus = s["focus"].AsEnum(CompanyFocus.LaunchProvider),
                GameDateUtc = s["gameDate"].AsDate(root["clock"]["now"].AsDate()),
                SavedAtUtc = s["savedAt"].AsDate(),
                CashMillions = s["cash"].AsDouble(),
            };
        }

        /// <summary>Rebuilds a saved game. Throws <see cref="FormatException"/> if the file can't be read.</summary>
        /// <param name="marketSeed">Luck for the market from here on (contracts posted and won after loading).</param>
        public static SaveData Read(string text, int marketSeed)
        {
            var root = Parse(text);
            var data = new SaveData
            {
                Name = root["summary"]["name"].AsString("Save"),
                SavedAtUtc = root["summary"]["savedAt"].AsDate(),
            };

            var clock = root["clock"];
            data.NowUtc = clock["now"].AsDate(Company.DefaultStartUtc);
            data.SpeedIndex = clock["speed"].AsInt(1);

            var books = ReadFinances(root["finances"], data.NowUtc);
            var orbits = new Dictionary<string, (double, double)>();
            foreach (var orbit in ReadOrbits(root["orbits"]))
            {
                if (orbit.Name != null) orbits[orbit.Name] = (orbit.Orbit.SemiMajorAxisM / 1000 - Orbits.Earth.RadiusM / 1000, orbit.Orbit.InclinationDeg);
            }
            var company = ReadCompany(root["company"], root["finances"]["recurring"], books, orbits);
            if (root["format"].AsInt() < 2)
            {
                // Communications satellites used to earn a flat income; they now earn through the company's network.
                foreach (var satellite in company.Satellites.Where(x => x.Kind == PayloadKind.Communications))
                {
                    foreach (var asset in books.Assets.Where(a => a.Kind == AssetKind.Satellite && a.Name == satellite.Name)) asset.MonthlyRevenueMillions = 0;
                }
            }
            // Saved before investors' mood counted: measure it from here, so the company's value carries on unchanged.
            if (!root["finances"].Has("sentimentBase")) books.CalibrateSentiment();
            data.Company = company;

            foreach (var bp in ReadBlueprints(root["blueprints"])) data.Blueprints.Add(bp);
            if (!root["market"].IsNull) data.Market = ReadMarket(root["market"], company, marketSeed);
            foreach (var orbit in ReadOrbits(root["orbits"])) data.Orbits.Add(orbit);
            return data;
        }

        private static Json Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new FormatException("The save file is empty.");
            var root = Json.Parse(text);
            if (root.Kind != JsonKind.Object || root["game"].AsString() != "Space Company")
                throw new FormatException("This file isn't a Space Company save.");
            if (root["format"].AsInt() > FormatVersion)
                throw new FormatException("This save was made by a newer version of the game.");
            return root;
        }

        private static CompanyFinances ReadFinances(Json f, DateTime nowUtc)
        {
            var books = new CompanyFinances(f["start"].AsDate(Company.DefaultStartUtc), f["cash"].AsDouble(), f["seed"].AsInt(1));

            var entries = new List<LedgerEntry>();
            foreach (var e in f["entries"].Items)
            {
                entries.Add(new LedgerEntry(e["t"].AsDate(), e["cat"].AsEnum(LedgerCategory.StaffAndFacilities), e["amount"].AsDouble(),
                    e["note"].AsString()));
            }

            var assets = new List<CompanyAsset>();
            foreach (var a in f["assets"].Items)
            {
                double life = a["life"].AsDouble(1);
                var asset = new CompanyAsset(a["name"].AsString("Asset"), a["kind"].AsEnum(AssetKind.Equipment), a["acquired"].AsDate(),
                    System.Math.Max(0, a["cost"].AsDouble()), life > 0 ? life : 1, a["revenue"].AsDouble())
                {
                    AccumulatedDepreciation = a["depreciated"].AsDouble(),
                    IsRetired = a["retired"].AsBool(),
                };
                assets.Add(asset);
            }

            var loans = new List<Loan>();
            foreach (var l in f["loans"].Items)
            {
                double principal = l["principal"].AsDouble();
                int term = l["term"].AsInt(1);
                if (principal <= 0 || term <= 0) continue;
                loans.Add(new Loan(l["lender"].AsString("Lender"), principal, l["rate"].AsDouble(), term, l["taken"].AsDate())
                {
                    BalanceMillions = l["balance"].AsDouble(principal),
                    QuartersPaid = l["paid"].AsInt(),
                });
            }

            var owners = new List<Shareholder>();
            foreach (var s in f["owners"].Items)
            {
                owners.Add(new Shareholder(s["name"].AsString("Shareholder"), s["percent"].AsDouble(), s["player"].AsBool()));
            }

            var reports = new List<QuarterReport>();
            foreach (var q in f["reports"].Items)
            {
                var report = ReadReport(q);
                if (report != null) reports.Add(report);
            }

            var history = new List<MonthPoint>();
            foreach (var p in f["history"].Items)
            {
                history.Add(new MonthPoint(p["t"].AsDate(), p["cash"].AsDouble(), p["debt"].AsDouble(), p["netWorth"].AsDouble(),
                    p["valuation"].AsDouble(), p["estimate"].AsBool()));
            }

            DateTime booksNow = f["now"].AsDate(nowUtc);
            DateTime nextMonth = f["nextMonth"].AsDate(new DateTime(booksNow.Year, booksNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1));
            books.Restore(booksNow, f["cash"].AsDouble(), nextMonth, f["public"].AsBool(), f["premium"].AsDouble(),
                entries, assets, loans, owners, reports, ReadReport(f["current"]), history);
            books.RestoreSentiment(f["sentimentBase"].AsDouble(1), f["growth"].AsDouble());
            books.InventoryMillions = System.Math.Max(0, f["inventory"].AsDouble());
            return books;
        }

        private static IEnumerable<(string, LedgerCategory, double, DateTime)> ReadRecurring(Json list)
        {
            return list.Items.Select(item => (item["name"].AsString("Monthly item"), item["cat"].AsEnum(LedgerCategory.StaffAndFacilities),
                System.Math.Max(0, item["monthly"].AsDouble()), item["start"].AsDate(DateTime.MinValue)));
        }

        private static QuarterReport ReadReport(Json q)
        {
            if (q.Kind != JsonKind.Object) return null;
            int quarter = q["quarter"].AsInt(1);
            if (quarter < 1 || quarter > 4) return null;
            var report = new QuarterReport(new QuarterKey(q["year"].AsInt(2027), quarter), q["cashStart"].AsDouble())
            {
                IsOpen = q["open"].AsBool(),
                IsEstimate = q["estimate"].AsBool(),
                CashEnd = q["cashEnd"].AsDouble(),
                DebtEnd = q["debtEnd"].AsDouble(),
                AssetsEnd = q["assetsEnd"].AsDouble(),
                NetWorthEnd = q["netWorthEnd"].AsDouble(),
                ValuationEnd = q["valuationEnd"].AsDouble(),
            };
            var totals = q["totals"];
            foreach (var category in LedgerCategoryInfo.All)
            {
                if (totals.Has(category.ToString())) report.Add(category, totals[category.ToString()].AsDouble());
            }
            return report;
        }

        private static Company ReadCompany(Json c, Json recurring, CompanyFinances books,
            Dictionary<string, (double, double)> orbits = null)
        {
            var focus = c["focus"].AsEnum(CompanyFocus.LaunchProvider);
            var r = c["research"];
            var team = r["team"].AsEnum(ResearchTeam.Small);
            var startingTech = c["startingTech"].Items.Select(i => i.AsString()).Where(id => id != null && TechTree.Exists(id)).ToList();

            var company = new Company(c["name"].AsString("Space company"), books, focus, startingTech, team)
            {
                Profile = ReadProfile(c["profile"]),
                RealRocketsPricedIn = c["realRocketsPricedIn"].AsBool(),
            };

            // Research projects; games saved before side-by-side research have one "active" project.
            var projects = new List<(TechNode, DateTime, DateTime)>();
            foreach (var p in r["projects"].Items)
            {
                string id = p["id"].AsString();
                if (id != null && TechTree.Exists(id)) projects.Add((TechTree.Get(id), p["start"].AsDate(), p["end"].AsDate()));
            }
            string activeId = r["active"].AsString();
            if (activeId != null && TechTree.Exists(activeId)) projects.Add((TechTree.Get(activeId), r["activeStart"].AsDate(), r["activeEnd"].AsDate()));
            company.Research.Restore(r["known"].Items.Select(i => i.AsString()).Where(id => id != null), r["science"].AsDouble(), projects);
            company.Research.HomeBranch = r.Has("homeBranch") ? r["homeBranch"].AsEnum(TechBranch.Structures) : (TechBranch?)null;
            // Expertise; a game saved before expertise starts from scratch, except a real company's day-one know-how.
            if (r.Has("experience"))
            {
                foreach (var e in r["experience"].Items)
                {
                    string id = e["id"].AsString();
                    if (id != null) company.Research.SetExperience(new[] { id }, e["months"].AsDouble());
                }
            }
            else if (company.RealRocketsPricedIn)
            {
                company.Research.SetExperience(company.StartingTech, ResearchState.MonthsToMaster);
            }

            var facilities = c["facilities"];
            foreach (var b in facilities["buildings"].Items)
            {
                var kind = b["kind"].AsEnum(FacilityKind.ResearchLab);
                string site = b["site"].AsString();
                if (kind == FacilityKind.LaunchPad && site == null) continue;
                // Games saved before buildings had modules have only levels: the building gets the modules of its size.
                var modules = b.Has("modules") ? b["modules"].Items.Select(i => i.AsString()).Where(id => id != null).ToList() : null;
                company.Facilities.Restore(kind, kind == FacilityKind.LaunchPad ? site : null,
                    System.Math.Max(0, System.Math.Min(FacilityCatalog.MaxLevel, b["level"].AsInt())),
                    System.Math.Max(0, System.Math.Min(100, b["condition"].AsDouble(100))), b["maintenance"].AsBool(true),
                    b["upgradingTo"].AsInt(), b["upgradeDone"].AsDate(), b["lastLaunch"].AsNullableDate(), modules, b["adding"].AsString());
            }
            foreach (var s in facilities["startModules"].Items)
            {
                company.Facilities.RestoreStart(s["kind"].AsEnum(FacilityKind.ResearchLab),
                    s["modules"].Items.Select(i => i.AsString()).Where(id => id != null));
            }
            foreach (var s in facilities["startLevels"].Items)
            {
                var kind = s["kind"].AsEnum(FacilityKind.ResearchLab);
                company.Facilities.RestoreStart(kind, ModuleCatalog.StarterSet(kind, s["level"].AsInt()));
            }

            // Monthly items last: the company has added its research salaries and upkeep by now, so they're matched, not doubled.
            books.RestoreRecurring(ReadRecurring(recurring));

            foreach (var l in c["launches"].Items)
            {
                company.RestoreLaunch(new LaunchRecord(l["flight"].AsInt(), l["rocket"].AsString(""), l["site"].AsString(""),
                    l["payload"].AsString(""), l["time"].AsDate(), l["cost"].AsDouble(), l["success"].AsBool(true),
                    l["cause"].AsString(), l["own"].AsBool(true), l["booster"].AsInt(), l["boosterFlight"].AsInt(),
                    l.Has("booster") ? l["landed"].AsBool() : (bool?)null));
            }
            foreach (var b in c["boosters"].Items)
            {
                int serial = b["serial"].AsInt();
                if (serial <= 0) continue;
                company.RestoreBooster(new Booster(serial, b["rocket"].AsString(""), System.Math.Max(0, b["flights"].AsInt()), b["lost"].AsBool()));
            }
            foreach (var s in c["satellites"].Items)
            {
                string name = s["name"].AsString("Satellite");
                // Saved before orbits were recorded: take it from the satellite's orbit on the globe, if it's there.
                var known = orbits != null && orbits.TryGetValue(name, out var o) ? o
                    : (OwnedSatellite.DefaultAltitudeKm, OwnedSatellite.DefaultInclinationDeg);
                // Saved before satellite designs: a standard satellite.
                var standard = SatellitePerformance.Standard;
                var p = s["performance"];
                var performance = new SatellitePerformance(p["capacity"].AsDouble(standard.CapacityFactor), p["relief"].AsDouble(),
                    p["ping"].AsDouble(), p["life"].AsDouble(standard.LifeYears), p["income"].AsDouble(1), p["cost"].AsDouble(1));
                company.RestoreSatellite(new OwnedSatellite(name, s["kind"].AsEnum(PayloadKind.Communications),
                    s["kg"].AsDouble(), s["launched"].AsDate(), System.Math.Max(1, s["count"].AsInt(1)),
                    s["altitudeKm"].AsDouble(known.Item1), s["inclination"].AsDouble(known.Item2), s["longitude"].AsDouble(),
                    performance, s["design"].AsString()));
            }
            foreach (var d in c["satelliteDesigns"].Items)
            {
                var kind = d["kind"].AsEnum(PayloadKind.Communications);
                if (kind != PayloadKind.Communications && kind != PayloadKind.EarthImaging) continue;
                var design = new SatelliteDesign(d["name"].AsString("Satellite"), kind, d["kg"].AsDouble(300));
                foreach (var slot in SatellitePartCatalog.SlotsFor(kind))
                {
                    var part = SatellitePartCatalog.Get(d["parts"][slot.ToString()].AsString() ?? "");
                    if (part != null && part.Slot == slot && part.FitsOn(kind)) design.SetPart(slot, part.Id);
                }
                company.AddSatelliteDesign(design);
            }
            ReadProduction(c["production"], company);
            company.Era = Eras.Parse(c["era"].AsString("modern"));
            ReadStaff(c["staff"], company);
            foreach (var maker in c["engineMakers"].Items) company.AddEngineMaker(maker.AsString());
            foreach (var h in c["heritage"].Items) company.AddHeritage(h["rocket"].AsString(), h["flights"].AsInt());

            books.RefreshOffers();
            return company;
        }

        private static CompanyProfile ReadProfile(Json p)
        {
            if (p.Kind != JsonKind.Object) return null;
            var l = p["logo"];
            var logo = new LogoDesign(
                l["shape"].AsEnum(LogoShape.Circle),
                l["symbol"].AsEnum(LogoSymbol.Orbit),
                ReadColor(l["background"], LogoPalette.Colors[1]),
                ReadColor(l["foreground"], LogoPalette.Colors[5]),
                l["border"].AsBool(true),
                l["wordmark"].AsString(""),
                l["layout"].AsEnum(LogoLayout.BadgeBesideName),
                l["lettering"].AsEnum(LetterStyle.Geometric),
                l["spacing"].AsEnum(LetterSpacing.Normal),
                l["accent"].AsEnum(NameAccent.None),
                ReadColor(l["nameColor"], LogoDesign.DefaultNameColor));
            var hq = p["hq"];
            string name = p["name"].AsString();
            if (string.IsNullOrWhiteSpace(name)) name = "Space company";
            return new CompanyProfile(name, logo, new GeodeticPosition(hq["lat"].AsDouble(), hq["lon"].AsDouble(), hq["height"].AsDouble()),
                p["place"].AsString(""), p["country"].AsString(""), p["iso"].AsString(""), p["presetId"].AsString());
        }

        private static Rgb ReadColor(Json value, Rgb fallback)
        {
            string hex = value.AsString();
            if (hex == null || hex.Length != 7 || hex[0] != '#') return fallback;
            return int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)
                ? new Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
                : fallback;
        }

        private static IEnumerable<RocketBlueprint> ReadBlueprints(Json list)
        {
            foreach (var b in list.Items)
            {
                var stages = new List<StageBlueprint>();
                foreach (var s in b["stages"].Items)
                {
                    string engine = s["engine"].AsString();
                    if (engine == null || !EngineCatalog.All.Any(e => e.Id == engine)) continue; // an engine this version doesn't have
                    stages.Add(new StageBlueprint(engine, s["engines"].AsInt(1), s["tonnes"].AsDouble(10)));
                }
                if (stages.Count > 0)
                {
                    yield return new RocketBlueprint(b["name"].AsString("Rocket"), stages) { RecoverFirstStage = b["recover"].AsBool() };
                }
            }
        }

        private static ContractMarket ReadMarket(Json m, Company company, int seed)
        {
            var byId = new Dictionary<int, ClientContract>();
            var open = new List<ClientContract>();
            var closed = new List<ClientContract>();
            foreach (var c in m["open"].Items)
            {
                var contract = ReadContract(c);
                open.Add(contract);
                byId[contract.Id] = contract;
            }
            foreach (var c in m["closed"].Items)
            {
                var contract = ReadContract(c);
                closed.Add(contract);
                byId[contract.Id] = contract;
            }

            var acquisitions = new List<Acquisition>();
            foreach (var a in m["acquired"].Items)
            {
                string id = a["id"].AsString();
                if (id != null) acquisitions.Add(new Acquisition(id, a["name"].AsString(id), a["time"].AsDate(), a["price"].AsDouble()));
            }
            var era = Eras.Parse(m["era"].AsString("modern"));
            var rivals = RivalCatalog.Create(company.PresetId, era);
            rivals.RemoveAll(r => acquisitions.Any(a => a.CompanyId == r.Id));
            foreach (var saved in m["rivals"].Items)
            {
                var rival = rivals.FirstOrDefault(r => r.Id == saved["id"].AsString());
                if (rival == null) continue;
                var savedBooks = saved["books"];
                if (savedBooks.Kind == JsonKind.Object)
                {
                    var rivalBooks = ReadFinances(savedBooks, m["now"].AsDate());
                    rivalBooks.RestoreRecurring(ReadRecurring(savedBooks["recurring"]));
                    rival.AttachBooks(rivalBooks);
                }
                rival.Reputation = saved["reputation"].AsDouble(rival.Reputation);
                rival.LaunchesThisYear = saved["launchesThisYear"].AsInt();
                rival.LaunchesTotal = saved["launchesTotal"].AsInt();
                rival.Failures = saved["failures"].AsInt();
                rival.ContractsWon = saved["won"].AsInt();
                rival.ContractRevenueMillions = saved["revenue"].AsDouble();
                rival.OrdersPlaced = saved["orders"].AsInt();
                rival.SpentWithSuppliersMillions = saved["spentWithSuppliers"].AsDouble();
                rival.SalesToCompaniesMillions = saved["salesToCompanies"].AsDouble();
                if (saved.Has("fleet"))
                {
                    rival.Fleet.Clear();
                    foreach (var f in saved["fleet"].Items)
                    {
                        int count = f["count"].AsInt();
                        if (count > 0)
                            rival.Fleet.Add(new RivalSatellites(f["name"].AsString("Satellites"), f["kind"].AsEnum(PayloadKind.Communications), f["kg"].AsDouble(), count));
                    }
                }
                foreach (var id in saved["backlog"].Items)
                {
                    if (byId.TryGetValue(id.AsInt(), out var c) && c.Status == ContractStatus.Awarded) rival.Backlog.Add(c);
                }
                foreach (var id in saved["services"].Items)
                {
                    if (byId.TryGetValue(id.AsInt(), out var c) && c.Status == ContractStatus.Awarded) rival.Services.Add(c);
                }
            }

            var offers = new List<SeriesOffer>();
            foreach (var o in m["offers"].Items)
            {
                int launches = o["launches"].AsInt();
                if (launches <= 0) continue;
                offers.Add(new SeriesOffer(o["id"].AsInt(), o["client"].AsString("Client"), o["country"].AsString(""),
                    o["clientKind"].AsEnum(ClientKind.Company), o["program"].AsString("Programme"), o["payloadType"].AsString(""),
                    o["kg"].AsDouble(), o["orbit"].AsString(""), o["altitudeKm"].AsDouble(), o["inclination"].AsDouble(), launches,
                    System.Math.Max(1, o["intervalMonths"].AsInt(3)), o["pricePerLaunch"].AsDouble(), o["offered"].AsDate(), o["expires"].AsDate()));
            }

            DateTime now = m["now"].AsDate();
            var market = ContractMarket.Restore(company, seed, rivals, now, m["reputation"].AsDouble(RivalCatalog.StartingReputation(company.PresetId)),
                m["won"].AsInt(), m["nextId"].AsInt(1), m["nextPost"].AsDate(now.AddDays(4)),
                m["nextMonth"].AsDate(new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1)), open, closed, offers,
                acquisitions, m.Has("network") ? ReadNetwork(m["network"], company.Name) : null, era);
            market.PlayerEngineSalesMillions = m["engineSales"].AsDouble();
            market.PlayerEnginePurchasesMillions = m["enginePurchases"].AsDouble();
            ReadProgrammes(m, market);
            ReadCrew(m, market);
            ReadServicing(m, market);
            ReadGround(m, market);
            ReadEvents(m, market);
            return market;
        }

        private static ClientContract ReadContract(Json c)
        {
            var contract = ClientContract.Restore(
                c["id"].AsInt(),
                c["client"].AsString("Client"),
                c["country"].AsString(""),
                c["clientKind"].AsEnum(ClientKind.Company),
                c["payload"].AsString("Payload"),
                c["payloadType"].AsString(""),
                c["kg"].AsDouble(),
                c["orbit"].AsString(""),
                c["altitudeKm"].AsDouble(),
                c["inclination"].AsDouble(),
                c["budget"].AsDouble(),
                c["posted"].AsDate(),
                c["bidsClose"].AsDate(),
                c["windowMonths"].AsInt(6),
                c["type"].AsEnum(ContractType.Launch),
                c["satelliteKind"].AsEnum(PayloadKind.Customer),
                c["buildMonths"].AsInt());
            contract.Status = c["status"].AsEnum(ContractStatus.Expired);
            contract.WinnerId = c["winnerId"].AsString();
            contract.WinnerName = c["winnerName"].AsString();
            contract.PriceMillions = c["price"].AsDouble();
            contract.AwardedUtc = c["awarded"].AsDate();
            contract.LaunchByUtc = c["due"].AsDate();
            contract.LaunchedUtc = c["done"].AsNullableDate();
            contract.ScheduledLaunchUtc = c["scheduled"].AsDate();
            contract.BuildDoneUtc = c["buildDone"].AsDate();
            contract.NextPaymentUtc = c["nextPayment"].AsDate();
            contract.PlayerBidMillions = c["playerBid"].AsNullableDouble();
            contract.BidCount = c["bidCount"].AsInt();
            contract.SeriesId = c["seriesId"].AsInt();
            contract.SeriesIndex = c["seriesIndex"].AsInt();
            contract.SeriesCount = c["seriesCount"].AsInt();
            contract.ClientId = c["clientId"].AsString();
            contract.Count = System.Math.Max(1, c["count"].AsInt(1));
            contract.CargoValueMillions = c["cargo"].AsDouble();
            return contract;
        }

        private static IEnumerable<SatelliteInfo> ReadOrbits(Json list)
        {
            foreach (var o in list.Items)
            {
                double sma = o["semiMajorAxisM"].AsDouble();
                double ecc = o["eccentricity"].AsDouble();
                if (sma <= 0 || ecc < 0 || ecc >= 1) continue;
                var orbit = new KeplerOrbit(sma, ecc, o["inclination"].AsDouble(), o["raan"].AsDouble(), o["argPeriapsis"].AsDouble(),
                    o["meanAnomaly"].AsDouble(), o["epoch"].AsDate());
                yield return new SatelliteInfo(o["name"].AsString("Satellite"), o["owner"].AsString(""), orbit);
            }
        }
    }
}
