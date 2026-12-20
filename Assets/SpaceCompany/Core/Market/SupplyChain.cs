using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Network;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;
using SpaceCompany.Core.Spacecraft;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>
    /// Money moving between the companies in the market: operators order satellites from satellite makers and launches from
    /// launch companies, and pay for them from their own cash; launch companies buy engines from engine makers for every
    /// flight; and a launch the player hires pays the company that flies it.
    /// </summary>
    public sealed partial class ContractMarket
    {
        /// <summary>Satellites a company orders for itself serve this many years on its books.</summary>
        public const double OrderedSatelliteLifeYears = 7;

        /// <summary>Share of a satellite sale that a maker spends building it.</summary>
        public const double MakerBuildCostShare = 0.75;

        /// <summary>
        /// What each satellite maker would charge to build <paramref name="count"/> satellites of the player's design, and when
        /// they'd arrive, cheapest first. Makers charge the list price plus their margin; they need the know-how for the kind of
        /// satellite and room for its size.
        /// </summary>
        public IEnumerable<SatelliteQuote> SatelliteQuotes(SatelliteDesign design, int count)
        {
            if (design == null || count < 1) yield break;
            string kindTech = design.Kind == PayloadKind.Communications ? Tech.Comms : Tech.Imaging;
            var quotes = new List<SatelliteQuote>();
            foreach (var r in _rivals)
            {
                if (!r.BuildsSatellites || design.MassKg > r.SatelliteMaxKg || !r.KnownTech.Contains(kindTech)) continue;
                double price = Math.Round(_player.DesignListCostMillions(design, count) * Company.MakerMarkup * r.PriceFactor * CostFactor, 2);
                int lines = Math.Max(1, r.BuildsAtOnce - r.BuildBacklog);
                bool series = r.Buildings.TryGetValue(FacilityKind.SatelliteFactory, out var modules) &&
                              modules.Contains(ModuleCatalog.ProductionLine);
                double first = Company.FirstUnitMonths(design.MassKg) + 1; // a month to set up for someone else's design
                double months = first + (count - 1) * Company.FirstUnitMonths(design.MassKg) * (series ? 0.3 : 0.5) *
                    Company.SeriesLearning(count) / lines;
                quotes.Add(new SatelliteQuote(r, price, Math.Max(2, (int)Math.Ceiling(months))));
            }
            foreach (var q in quotes.OrderBy(q => q.PriceMillions)) yield return q;
        }

        /// <summary>Why the player can't buy these satellites from this maker now, or null.</summary>
        public string BuySatellitesProblem(SatelliteDesign design, int count, SatelliteQuote quote)
        {
            if (design == null || quote == null) return "Pick a design and a maker.";
            string problem = _player.DesignProblem(design, design.MassKg);
            if (problem != null) return problem;
            if (!_player.CanAfford(quote.PriceMillions)) return "Not enough cash for this order.";
            return null;
        }

        /// <summary>Buys satellites from a maker: the player pays now, the maker books the sale, and they arrive when quoted.</summary>
        public ProductionOrder BuySatellites(SatelliteDesign design, int count, SatelliteQuote quote, DateTime nowUtc)
        {
            string problem = BuySatellitesProblem(design, count, quote);
            if (problem != null) throw new InvalidOperationException(problem);
            var maker = quote.Maker;
            _player.Advance(nowUtc);
            var order = _player.AddBoughtOrder(design, count, quote.PriceMillions, maker.Id, maker.Name, nowUtc, nowUtc.AddMonths(quote.Months));
            maker.Books.Advance(nowUtc);
            maker.Books.Earn(LedgerCategory.ContractRevenue, quote.PriceMillions, $"{count} \u00d7 {design.Name} for {_player.Name}");
            maker.Books.Spend(LedgerCategory.SatelliteBuilds, quote.PriceMillions * MakerBuildCostShare, $"Building satellites for {_player.Name}");
            Changed(board: false);
            return order;
        }

        /// <summary>A launch nobody would fly is posted again with this much more money, up to <see cref="MaxRepostBudgetFactor"/> times the going rate.</summary>
        private const double RepostBudgetStep = 1.25, MaxRepostBudgetFactor = 3;

        /// <summary>Share of contract launches a launch company is expected to fly in a year (for engine makers' day-one books).</summary>
        private const double ExpectedLaunchShare = 0.4;

        private RivalCompany RivalById(string id) => id == null ? null : _rivals.FirstOrDefault(r => r.Id == id);

        /// <summary>True if the player bought the company with this id.</summary>
        public bool OwnsCompany(string id) => _acquisitions.Any(a => a.CompanyId == id);

        /// <summary>A company's name: a rival's, or the name it had if the player bought it.</summary>
        public string CompanyName(string id) =>
            id == PlayerId ? _player.Name : RivalById(id)?.Name ?? _acquisitions.FirstOrDefault(a => a.CompanyId == id)?.CompanyName ?? id;

        // ----- Companies ordering satellites ------------------------------------------------------------

        /// <summary>Whether a company has an order taking bids, being built or waiting for its launch.</summary>
        public bool HasOrderInProgress(string companyId) =>
            _open.Any(c => c.ClientId == companyId) || _closed.Any(c => c.ClientId == companyId && c.Status == ContractStatus.Awarded);

        /// <summary>The company's orders that are taking bids, being built or waiting to fly.</summary>
        public IEnumerable<ClientContract> OrdersInProgress(string companyId) =>
            _open.Where(c => c.ClientId == companyId).Concat(_closed.Where(c => c.ClientId == companyId && c.Status == ContractStatus.Awarded));

        /// <summary>How many of the satellites a company's order plan buys it already has in orbit.</summary>
        internal int PlannedSatellitesInOrbit(RivalCompany rival)
        {
            var plan = rival.OrderPlan;
            if (plan == null) return 0;
            if (plan.ForNetwork) return Network?.RivalNetwork(rival.Id)?.Shells.Where(s => !s.IsGeostationary).Sum(s => s.Count) ?? 0;
            return rival.Fleet.Where(f => f.Kind == plan.Kind).Sum(f => f.Count);
        }

        /// <summary>Each month, companies with their own satellites may order more: when they have the cash and nothing on order.</summary>
        private void PlaceOrders(DateTime monthUtc)
        {
            foreach (var rival in _rivals.ToList())
            {
                var plan = rival.OrderPlan;
                if (plan == null || rival.Books == null || HasOrderInProgress(rival.Id)) continue;
                if (PlannedSatellitesInOrbit(rival) >= plan.MaxSatellites) continue;
                if (_orderRandom.NextDouble() > plan.OrdersPerYear / 12) continue;
                PlaceOrder(rival, monthUtc);
            }
        }

        /// <summary>
        /// The company orders a batch of satellites from satellite makers (it books the launch once they're built). Returns
        /// the order, or null if it can't afford one now.
        /// </summary>
        internal ClientContract PlaceOrder(RivalCompany rival, DateTime nowUtc)
        {
            var plan = rival.OrderPlan;
            if (plan == null || rival.Books == null) return null;
            var random = _orderRandom;
            double kg = Math.Round((plan.MinKg + random.NextDouble() * (plan.MaxKg - plan.MinKg)) / 5) * 5;
            int count = random.Next(Math.Max(1, plan.MinCount), Math.Max(plan.MinCount, plan.MaxCount) + 1);
            double inclination = plan.InclinationDeg > 0
                ? plan.InclinationDeg
                : Math.Round(LaunchTarget.SunSynchronousInclinationDeg(plan.AltitudeKm * 1000), 1);
            double cost = SatelliteEconomics.BuildCostMillions(plan.Kind, kg) * count * SatelliteEconomics.BatchFactor(count);
            double budget = cost * (1.35 + 0.25 * random.NextDouble());
            budget = budget < 20 ? Math.Round(budget, 1) : Math.Round(budget);
            double launchEstimate = MarketPriceMillions(kg * count) * 1.2;
            if (rival.Books.Cash < (budget + launchEstimate) * 1.5) return null;

            int buildMonths = ContractGenerator.BuildMonthsFor(kg) + (count - 1) / 4;
            rival.OrdersPlaced++;
            var order = ClientContract.Restore(_nextId++, rival.Name, rival.Country, ClientKind.Company, $"{plan.Program} batch {rival.OrdersPlaced}",
                plan.PayloadType, kg, plan.OrbitName, plan.AltitudeKm, inclination, budget, nowUtc, nowUtc.AddDays(random.Next(21, 40)),
                buildMonths + random.Next(3, 7), ContractType.SatelliteBuild, plan.Kind, buildMonths);
            order.ClientId = rival.Id;
            order.Count = count;
            PostOrder(order);
            return order;
        }

        private void PostOrder(ClientContract order)
        {
            _open.Add(order);
            _open.Sort((a, b) => a.BidsCloseUtc.CompareTo(b.BidsCloseUtc));
            Changed(board: true);
            Posted?.Invoke(order);
        }

        /// <summary>A company's satellites are built: it pays the rest and asks for a launch to take them up.</summary>
        private void OrderBuilt(ClientContract build, DateTime when)
        {
            if (!build.FromCompany) return;
            ClientPays(build, build.PriceMillions - build.AdvanceMillions, when, "Satellites delivered");
            PostLaunchOrder(build, build.PayloadKg * build.Count, build.PriceMillions, when);
        }

        /// <summary>
        /// What a company would offer for a launch: the going rate, or what the cheapest launch company that can lift it charges
        /// if that's more (companies know the market).
        /// </summary>
        private double LaunchBasisMillions(string clientId, double totalKg, double altitudeKm, double inclinationDeg)
        {
            double going = MarketPriceMillions(totalKg) * (inclinationDeg >= 85 ? 1.1 : 1.0);
            double cheapest = double.PositiveInfinity;
            foreach (var r in _rivals)
            {
                if (r.Id == clientId || !r.Launches) continue;
                var (vehicle, _) = r.CheapestFor(totalKg, altitudeKm, inclinationDeg);
                if (vehicle != null) cheapest = Math.Min(cheapest, vehicle.PriceMillions * r.PriceFactor);
            }
            return double.IsInfinity(cheapest) ? going : Math.Max(going, cheapest * 1.02);
        }

        /// <summary>Posts a launch for a company's own satellites (after they're built, or again when a launch fell through).</summary>
        private ClientContract PostLaunchOrder(ClientContract from, double totalKg, double cargoValueMillions, DateTime when, double? budgetMillions = null)
        {
            var random = _orderRandom;
            double budget = budgetMillions ??
                            LaunchBasisMillions(from.ClientId, totalKg, from.AltitudeKm, from.InclinationDeg) * (1.05 + 0.15 * random.NextDouble());
            budget = budget < 20 ? Math.Round(budget, 1) : Math.Round(budget);
            int window = totalKg < 1_000 ? random.Next(5, 9) : random.Next(7, 12);
            var kind = from.SatelliteKind;
            var launch = ClientContract.Restore(_nextId++, from.ClientName, from.ClientCountry, ClientKind.Company, from.PayloadName,
                from.PayloadType, totalKg, from.OrbitName, from.AltitudeKm, from.InclinationDeg, budget, when, when.AddDays(random.Next(21, 36)),
                window, ContractType.Launch, kind, 0);
            launch.ClientId = from.ClientId;
            launch.Count = from.Count;
            launch.CargoValueMillions = cargoValueMillions;
            PostOrder(launch);
            return launch;
        }

        /// <summary>A company's launch is over: on success it pays the rest and gets its satellites; on failure it loses them.</summary>
        private void OrderLaunched(ClientContract launch, bool success, DateTime when)
        {
            if (!launch.FromCompany) return;
            if (success)
            {
                ClientPays(launch, launch.PriceMillions - launch.AdvanceMillions, when, "Launch");
                ClientReceives(launch, when);
            }
            else
            {
                ClientWritesOff(launch, launch.CargoValueMillions + launch.AdvanceMillions, when, $"{launch.PayloadName} lost at launch");
            }
        }

        /// <summary>Nobody would do a company's order. A launch is posted again with more money (the satellites are built); a build waits for later.</summary>
        private void OrderUnfilled(ClientContract order, DateTime when)
        {
            if (!order.FromCompany || order.Type != ContractType.Launch) return;
            double basis = LaunchBasisMillions(order.ClientId, order.PayloadKg, order.AltitudeKm, order.InclinationDeg);
            if (order.BudgetMillions * RepostBudgetStep <= basis * MaxRepostBudgetFactor)
            {
                PostLaunchOrder(order, order.PayloadKg, order.CargoValueMillions, when, order.BudgetMillions * RepostBudgetStep);
            }
            else
            {
                ClientWritesOff(order, order.CargoValueMillions, when, $"{order.PayloadName}: no launch found");
            }
        }

        /// <summary>
        /// The player missed a company's deadline: the company gets the penalty and loses its advance. A launch is posted again
        /// (the satellites are still on the ground); a build is lost.
        /// </summary>
        private void OrderMissed(ClientContract order, DateTime when)
        {
            if (!order.FromCompany) return;
            ClientEarns(order, order.PenaltyMillions, when, $"Penalty from {order.WinnerName}");
            ClientWritesOff(order, order.AdvanceMillions, when, $"Advance for {order.PayloadName}");
            if (order.Type == ContractType.Launch) PostLaunchOrder(order, order.PayloadKg, order.CargoValueMillions, when);
        }

        /// <summary>The company that placed an order pays part of its price (it buys equipment, so it goes on its balance sheet).</summary>
        private void ClientPays(ClientContract order, double amount, DateTime when, string what)
        {
            if (amount <= 1e-9 || !order.FromCompany) return;
            string note = $"{what}: {order.PayloadName} ({order.WinnerName})";
            var seller = RivalById(order.WinnerId);
            if (seller != null) seller.SalesToCompaniesMillions += amount;
            if (order.ClientId == PlayerId)
            {
                _player.Finances.Record(LedgerCategory.CapitalSpending, -amount, note);
                return;
            }
            var client = RivalById(order.ClientId);
            if (client?.Books == null) return;
            client.Books.Advance(when);
            client.Books.Record(LedgerCategory.CapitalSpending, -amount, note);
            client.SpentWithSuppliersMillions += amount;
        }

        private void ClientEarns(ClientContract order, double amount, DateTime when, string what)
        {
            if (amount <= 1e-9) return;
            var books = BooksOfClient(order, when);
            books?.Earn(LedgerCategory.ContractRevenue, amount, what);
        }

        /// <summary>The company loses what it paid for satellites that never reached orbit: a loss on paper (the cash is long gone).</summary>
        private void ClientWritesOff(ClientContract order, double amount, DateTime when, string what)
        {
            if (amount <= 1e-9) return;
            var books = BooksOfClient(order, when);
            books?.Record(LedgerCategory.Depreciation, -amount, what);
        }

        private CompanyFinances BooksOfClient(ClientContract order, DateTime when)
        {
            if (!order.FromCompany) return null;
            if (order.ClientId == PlayerId) return _player.Finances;
            var books = RivalById(order.ClientId)?.Books;
            books?.Advance(when);
            return books;
        }

        /// <summary>The company's satellites reach orbit: they join its fleet or its network, and go on its books.</summary>
        private void ClientReceives(ClientContract launch, DateTime when)
        {
            int count = Math.Max(1, launch.Count);
            double unitKg = launch.UnitKg;
            var kind = launch.SatelliteKind == PayloadKind.Customer ? PayloadKind.Communications : launch.SatelliteKind;
            double value = launch.CargoValueMillions + launch.PriceMillions;
            if (launch.ClientId == PlayerId)
            {
                // An order the player took over with a company it bought: the satellites are the player's now.
                _player.RestoreSatellite(new OwnedSatellite(launch.PayloadName, kind, unitKg, when, count, launch.AltitudeKm, launch.InclinationDeg));
                _player.Finances.AddExistingAsset(new CompanyAsset(launch.PayloadName, AssetKind.Satellite, when, value, SatelliteEconomics.LifeYears,
                    _player.SatelliteIncomeMillions(kind, unitKg) * count));
                if (kind == PayloadKind.Communications) RecomputeNetwork();
                return;
            }
            var client = RivalById(launch.ClientId);
            if (client == null) return;
            var plan = client.OrderPlan;
            double income = (plan?.MonthlyRevenuePerSatellite ?? 0) * count;
            client.Books?.AddExistingAsset(new CompanyAsset($"{launch.PayloadName} ({count} satellites)", AssetKind.Satellite, when, value,
                OrderedSatelliteLifeYears, income));
            if (plan != null && plan.ForNetwork && Network?.RivalNetwork(client.Id) != null)
                Network.AddRivalSatellites(client.Id, new Shell(launch.AltitudeKm, launch.InclinationDeg, count, unitKg));
            else
                client.Fleet.Add(new RivalSatellites(launch.PayloadName, kind, unitKg, count));
        }

        /// <summary>
        /// The player bought a company: orders still taking bids are withdrawn; orders being built or flown carry on, paid by
        /// the player, and their satellites come to the player.
        /// </summary>
        private void TakeOverOrders(RivalCompany rival)
        {
            foreach (var c in _open.Where(c => c.ClientId == rival.Id).ToList())
            {
                _open.Remove(c);
                c.Status = ContractStatus.Expired;
                Close(c);
            }
            foreach (var c in _closed.Where(c => c.ClientId == rival.Id && c.Status == ContractStatus.Awarded))
            {
                c.ClientId = PlayerId;
            }
        }

        // ----- Engines -----------------------------------------------------------------------------------

        /// <summary>What a rocket's engines cost at their list prices, in millions.</summary>
        public static double EngineBillMillions(RocketBlueprint rocket) =>
            rocket == null ? 0 : rocket.Stages.Sum(s => s.Engine.CostMillions * s.EngineCount);

        /// <summary>A launch company pays its engine maker for one flight's engines. Returns what it paid.</summary>
        private double PayEngineMaker(RivalCompany launcher, RivalVehicle vehicle, DateTime when)
        {
            string makerId = launcher?.EngineSupplier;
            if (makerId == null || vehicle == null || launcher.Books == null) return 0;
            double bill = EngineBillMillions(vehicle.Blueprint);
            if (bill <= 0 || !SellEngines(makerId, bill, launcher.Name, when)) return 0;
            launcher.Books.Advance(when);
            launcher.Books.Spend(LedgerCategory.LaunchCosts, bill, $"Engines from {CompanyName(makerId)}");
            launcher.SpentWithSuppliersMillions += bill;
            return bill;
        }

        /// <summary>
        /// An engine maker is paid for engines: into its own books while it's independent, into the player's once the player owns it.
        /// It keeps its margin; the rest pays for building them.
        /// </summary>
        private bool SellEngines(string makerId, double amount, string buyer, DateTime when)
        {
            var maker = RivalById(makerId);
            if (maker?.Books != null)
            {
                maker.Books.Advance(when);
                maker.Books.Earn(LedgerCategory.EngineSales, amount, $"Engines for {buyer}");
                maker.Books.Spend(LedgerCategory.ExistingBusinessCosts, amount * EngineCatalog.InHouseShare, "Engine production");
                maker.SalesToCompaniesMillions += amount;
                return true;
            }
            if (OwnsCompany(makerId) && buyer != _player.Name)
            {
                _player.Finances.Earn(LedgerCategory.EngineSales, amount, $"Engines for {buyer}");
                _player.Finances.Spend(LedgerCategory.ExistingBusinessCosts, amount * EngineCatalog.InHouseShare, $"Building engines for {buyer}");
                PlayerEngineSalesMillions += amount;
                return true;
            }
            return false;
        }

        /// <summary>Engines the player's companies have sold to other launch companies, in millions.</summary>
        public double PlayerEngineSalesMillions { get; internal set; }

        /// <summary>
        /// Engine makers' day-one books already count the engines they sell launch companies; that part moves out of their other
        /// business and is paid flight by flight from now on.
        /// </summary>
        private void MoveEngineSalesOutOfBusinessLines()
        {
            foreach (var maker in _rivals)
            {
                if (maker.Books == null) continue;
                double yearly = _rivals.Where(r => r.EngineSupplier == maker.Id)
                    .Sum(r => (r.ContractLaunchesPerYear * ExpectedLaunchShare + r.OwnLaunchesPerYear) * EngineBillMillions(r.Vehicles.FirstOrDefault()?.Blueprint));
                if (yearly <= 0) continue;
                Shrink(maker.Books, LedgerCategory.ExistingBusinessRevenue, yearly / 12);
                Shrink(maker.Books, LedgerCategory.ExistingBusinessCosts, yearly / 12 * EngineCatalog.InHouseShare);
            }
        }

        // ----- The player as a customer -------------------------------------------------------------------

        /// <summary>
        /// The player flew a rocket. A hired launch pays the company that flies it (which pays its engine maker); the player's own
        /// rocket pays the makers of any engines it bought.
        /// </summary>
        public void RecordPlayerFlight(RocketBlueprint rocket, bool succeeded, DateTime utc)
        {
            if (rocket == null) return;
            if (rocket.IsHired)
            {
                var provider = _rivals.FirstOrDefault(r => r.Name == rocket.Provider);
                if (provider?.Books == null) return;
                double price = rocket.HirePriceMillions ?? 0;
                var books = provider.Books;
                books.Advance(utc);
                books.Earn(LedgerCategory.LaunchServices, price, $"Launch for {_player.Name}");
                provider.SalesToCompaniesMillions += price;
                provider.LaunchesThisYear++;
                provider.LaunchesTotal++;
                double cost = price * RivalLaunchCostShare - PayEngineMaker(provider, provider.Vehicles.FirstOrDefault(), utc);
                if (cost > 0) books.Spend(LedgerCategory.LaunchCosts, cost, $"Launch for {_player.Name}");
                if (succeeded)
                {
                    provider.Reputation = Math.Min(99, provider.Reputation + 0.5);
                    books.MarketPremiumMillions += CompanyFinances.TrackRecordPerLaunchMillions * 0.2;
                }
                else
                {
                    provider.Failures++;
                    provider.Reputation = Math.Max(5, provider.Reputation - 8);
                    books.MarketPremiumMillions *= 0.97;
                    MaybeGround(provider.Id, provider.Name, null, utc);
                }
                Changed(board: false);
                return;
            }
            // Investigators may ground the player's rocket after a failure.
            if (!succeeded) MaybeGround(PlayerId, _player.Name, rocket.Name, utc);
            foreach (var group in rocket.Stages.Where(s => s.Engine.SoldToAll && !_player.MakesEnginesOf(s.Engine.Maker)).GroupBy(s => s.Engine.Maker))
            {
                double bill = group.Sum(s => s.Engine.CostMillions * s.EngineCount);
                if (bill > 0 && SellEngines(group.Key, bill, _player.Name, utc)) PlayerEnginePurchasesMillions += bill;
            }
            Changed(board: false);
        }

        /// <summary>What the player has paid engine makers for engines on its own rockets, in millions.</summary>
        public double PlayerEnginePurchasesMillions { get; internal set; }

        // ----- In words ------------------------------------------------------------------------------------

        /// <summary>Who a company buys from and sells to, in plain lines.</summary>
        public IEnumerable<string> TradeLines(RivalCompany rival)
        {
            if (rival == null) yield break;
            if (rival.EngineSupplier != null)
            {
                string maker = OwnsCompany(rival.EngineSupplier) ? $"{CompanyName(rival.EngineSupplier)} (yours)" : CompanyName(rival.EngineSupplier);
                double bill = EngineBillMillions(rival.Vehicles.FirstOrDefault()?.Blueprint);
                yield return $"Buys its engines from {maker}: about {Money(bill)} a flight.";
            }
            var customers = _rivals.Where(r => r.EngineSupplier == rival.Id).Select(r => r.Name).ToList();
            if (customers.Count > 0 || EngineCatalog.All.Any(e => e.SoldToAll && e.Maker == rival.Id))
            {
                string who = customers.Count == 0 ? "any company" : string.Join(" and ", customers) + ", and any company that buys them";
                yield return $"Sells engines to {who}. Own it and those payments come to you, and its engines cost you {EngineCatalog.InHouseShare:P0} of list price.";
            }
            if (rival.OrderPlan != null)
            {
                var plan = rival.OrderPlan;
                yield return $"Buys {plan.PayloadType.ToLowerInvariant()} from satellite makers and launches for them " +
                             $"({rival.OrdersPlaced} order{(rival.OrdersPlaced == 1 ? "" : "s")} so far).";
                foreach (var order in OrdersInProgress(rival.Id)) yield return "On order: " + OrderStatus(order);
            }
            if (rival.SpentWithSuppliersMillions > 0.05) yield return $"Has paid other companies {Money(rival.SpentWithSuppliersMillions)}.";
            if (rival.SalesToCompaniesMillions > 0.05) yield return $"Has been paid {Money(rival.SalesToCompaniesMillions)} by other companies, you included.";
        }

        /// <summary>Where a company's order stands, e.g. "Skyweave Low batch 2 (12 satellites): being built by Kettleby Spacecraft".</summary>
        public string OrderStatus(ClientContract order)
        {
            string what = order.Count > 1 ? $"{order.PayloadName} ({order.Count} satellites)" : order.PayloadName;
            if (order.Status == ContractStatus.Open)
                return $"{what}: {(order.Type == ContractType.Launch ? "launch" : "build")} taking bids until {order.BidsCloseUtc:d MMM yyyy}";
            string by = order.WonByPlayer ? "you" : order.WinnerName;
            return order.Type == ContractType.Launch ? $"{what}: launch booked with {by}" : $"{what}: being built by {by}";
        }
    }

    /// <summary>A satellite maker's offer to build the player's satellites: the price for the lot and the months until delivery.</summary>
    public sealed class SatelliteQuote
    {
        public SatelliteQuote(RivalCompany maker, double priceMillions, int months)
        {
            Maker = maker;
            PriceMillions = priceMillions;
            Months = months;
        }

        public RivalCompany Maker { get; }
        public double PriceMillions { get; }
        public int Months { get; }
    }
}
