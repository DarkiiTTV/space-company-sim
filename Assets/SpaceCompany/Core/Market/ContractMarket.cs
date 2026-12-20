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
using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>
    /// The market: clients post contracts (launches, satellite builds and satellite services), the player and
    /// rival companies bid, the client picks a winner on price and reputation, and the winner has a few months
    /// to fly or deliver it, or serves it month by month. Rivals also fly their own missions and build (or lose)
    /// a reputation as they go.
    /// </summary>
    public sealed partial class ContractMarket
    {
        public const string PlayerId = "player";

        /// <summary>New contracts a month across the whole market, on average (about 60% of them launches).</summary>
        public const double ContractsPerMonth = 7.5;

        /// <summary>How much a rideshare bid is worth to a client against a dedicated launch.</summary>
        public const double RideshareHandicap = 4;

        public const double ReputationForSuccess = 4;
        public const double ReputationForFailure = 12;

        /// <summary>A launch of the player's own payload that reaches orbit.</summary>
        public const double ReputationForOwnSuccess = 1;

        /// <summary>Reputation from which clients start offering long-term deals.</summary>
        public const double SeriesMinReputation = 60;

        /// <summary>Each satellite service the player runs adds this much reputation a month, up to <see cref="ServiceReputationCap"/>.</summary>
        public const double ReputationPerServiceMonth = 0.25, ServiceReputationCap = 1;

        /// <summary>Closing a region with customers in it costs this much reputation.</summary>
        public const double ReputationForAbandonedRegion = 3;

        /// <summary>Most long-term offers waiting for an answer at once.</summary>
        public const int MaxOffers = 2;

        /// <summary>A buyer pays this much over a company's market value to take it over (0.3 = 30%).</summary>
        public const double TakeoverPremium = 0.3;

        /// <summary>Clients get this long after a takeover to see their launches and satellites through.</summary>
        public const int TakeoverGraceMonths = 2;

        /// <summary>Share of a contract's price a rival spends doing the work.</summary>
        private const double RivalLaunchCostShare = 0.7, RivalBuildCostShare = 0.75, RivalServiceCostShare = 0.3;

        private readonly Company _player;
        private readonly int _seed;
        private readonly Random _random;
        /// <summary>Luck for companies' own orders, kept apart so they don't shift the rest of the market's luck.</summary>
        private readonly Random _orderRandom;
        private readonly List<RivalCompany> _rivals;
        private readonly List<ClientContract> _open = new List<ClientContract>();
        private readonly List<ClientContract> _closed = new List<ClientContract>();
        private readonly List<SeriesOffer> _offers = new List<SeriesOffer>();
        private readonly List<Acquisition> _acquisitions = new List<Acquisition>();
        private int _nextId = 1;
        private DateTime _nextPostUtc;

        /// <summary>When the game started: the modern day, or the space race with history still to come.</summary>
        public GameEra Era { get; }
        private DateTime _nextMonthUtc;

        public ContractMarket(Company player, DateTime startUtc, int seed, IEnumerable<RivalCompany> rivals, double playerReputation,
            GameEra era = GameEra.Modern)
            : this(player, startUtc, seed, rivals, playerReputation, postStartingContracts: true, era)
        {
        }

        private ContractMarket(Company player, DateTime startUtc, int seed, IEnumerable<RivalCompany> rivals, double playerReputation,
            bool postStartingContracts, GameEra era)
        {
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _seed = seed;
            Era = era;
            // Client builds take their production lines first; the company's own satellites get the rest.
            _player.ClientBuildLines = () => PlayerActive.Count(c => c.Type == ContractType.SatelliteBuild);
            _random = new Random(seed);
            _orderRandom = new Random(seed ^ 0x2F6E2B1);
            StartProgrammes(startUtc, seed);
            _rivals = rivals.ToList();
            NowUtc = startUtc;
            PlayerReputation = playerReputation;
            _nextMonthUtc = new DateTime(startUtc.Year, startUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
            // Every company keeps books: revenue, costs, R&D, and so a market value. (A loaded game brings its own.)
            foreach (var r in _rivals)
            {
                if (r.Books == null) r.OpenBooks(startUtc, seed ^ RivalCompany.StableSeed(r.Id));
            }
            if (postStartingContracts)
            {
                // Start with a board that's already busy, closing at different times.
                for (int i = 0; i < 6; i++) Post(startUtc.AddDays(-_random.Next(0, 18)));
                Network = CreateNetwork(startUtc);
                ApplyEraToNetwork(startUtc);
                MoveEngineSalesOutOfBusinessLines();
                AnnounceProgrammes(startUtc);
                OpenCrewSales();
                OpenServicing(startUtc);
                OpenGroundNetwork(startUtc);
            }
            _nextPostUtc = startUtc.AddDays(NextGapDays());
            Version++;
        }

        /// <summary>A market put back from a saved game: the contracts and rivals as they were, and fresh luck from here on.</summary>
        internal static ContractMarket Restore(Company player, int seed, IEnumerable<RivalCompany> rivals, DateTime nowUtc,
            double playerReputation, int playerContractsWon, int nextId, DateTime nextPostUtc, DateTime nextMonthUtc,
            IEnumerable<ClientContract> open, IEnumerable<ClientContract> closed, IEnumerable<SeriesOffer> offers = null,
            IEnumerable<Acquisition> acquisitions = null, ConnectivityMarket network = null, GameEra era = GameEra.Modern)
        {
            var market = new ContractMarket(player, nowUtc, seed, rivals, playerReputation, postStartingContracts: false, era)
            {
                PlayerContractsWon = playerContractsWon,
                _nextId = nextId,
                _nextPostUtc = nextPostUtc,
                _nextMonthUtc = nextMonthUtc,
            };
            market._open.AddRange(open);
            market._open.Sort((a, b) => a.BidsCloseUtc.CompareTo(b.BidsCloseUtc));
            market._closed.AddRange(closed);
            if (offers != null) market._offers.AddRange(offers);
            if (acquisitions != null) market._acquisitions.AddRange(acquisitions);
            foreach (var c in market._open.Concat(market._closed))
            {
                if (c.Id >= market._nextId) market._nextId = c.Id + 1;
                if (c.SeriesId >= market._nextId) market._nextId = c.SeriesId + 1;
            }
            foreach (var o in market._offers)
            {
                if (o.Id >= market._nextId) market._nextId = o.Id + 1;
            }
            // A game saved before networks existed starts them now.
            market.Network = network ?? market.CreateNetwork(nowUtc);
            market.ApplyEraToNetwork(nowUtc);
            market.Changed(board: true);
            return market;
        }

        internal int NextId => _nextId;
        internal DateTime NextPostUtc => _nextPostUtc;
        internal DateTime NextMonthUtc => _nextMonthUtc;

        public DateTime NowUtc { get; private set; }
        public IReadOnlyList<RivalCompany> Rivals => _rivals;

        /// <summary>Companies the player has bought, oldest first.</summary>
        public IReadOnlyList<Acquisition> Acquisitions => _acquisitions;

        /// <summary>True if the player bought the company with this name.</summary>
        public bool Owns(string companyName) => _acquisitions.Any(a => a.CompanyName == companyName);

        /// <summary>Contracts taking bids, soonest to close first.</summary>
        public IReadOnlyList<ClientContract> Open => _open;

        /// <summary>Every contract that has closed, newest first.</summary>
        public IReadOnlyList<ClientContract> Closed => _closed;

        /// <summary>Contracts the player has won and not finished: launches to fly, satellites in production, services running.</summary>
        public IEnumerable<ClientContract> PlayerActive => _closed.Where(c => c.WonByPlayer && c.Status == ContractStatus.Awarded);

        /// <summary>Launch contracts the player has won and still has to fly.</summary>
        public IEnumerable<ClientContract> PlayerLaunchesToFly => PlayerActive.Where(c => c.Type == ContractType.Launch);

        /// <summary>Launches to fly, with only the next one of each long-term deal.</summary>
        public IEnumerable<ClientContract> PlayerLaunchesDueNext =>
            PlayerLaunchesToFly.Where(c => !c.IsSeries || c == NextOfSeries(c.SeriesId));

        /// <summary>The next launch still to fly in a long-term deal, or null when it's finished.</summary>
        public ClientContract NextOfSeries(int seriesId) =>
            PlayerLaunchesToFly.Where(c => c.SeriesId == seriesId).OrderBy(c => c.SeriesIndex).FirstOrDefault();

        /// <summary>Long-term deals clients are offering the player.</summary>
        public IReadOnlyList<SeriesOffer> Offers => _offers;

        /// <summary>
        /// The most the player's rockets can lift to a circular orbit (altitude in km, inclination in degrees), used to size
        /// long-term offers. Set by the game; without it, offers are sized from contracts the player has flown.
        /// </summary>
        public Func<double, double, double> PlayerLiftKg { get; set; }

        public double PlayerReputation { get; private set; }

        /// <summary>The reputation clients weigh when they compare bids: the company's own, plus what a good head of sales adds.</summary>
        public double BidReputation => Math.Min(99, PlayerReputation + _player.SalesReputationBonus);
        public int PlayerContractsWon { get; private set; }

        /// <summary>Satellite connectivity, region by region: the player's own network and the rivals'.</summary>
        public ConnectivityMarket Network { get; private set; }

        /// <summary>Goes up whenever anything changes.</summary>
        public int Version { get; private set; }

        /// <summary>Goes up when the open contracts or the player's bids change (not on every rival launch).</summary>
        public int BoardVersion { get; private set; }

        public event Action<ClientContract> PlayerWon;
        /// <summary>The player bid but someone else won.</summary>
        public event Action<ClientContract> PlayerLost;
        public event Action<ClientContract> PlayerMissedDeadline;
        /// <summary>A satellite the player built was delivered, or a service ran its full term.</summary>
        public event Action<ClientContract> PlayerCompleted;
        public event Action<ClientContract> Posted;
        /// <summary>A client offered the player a long-term deal.</summary>
        public event Action<SeriesOffer> OfferReceived;

        /// <summary>The player bought a company.</summary>
        public event Action<Acquisition> Acquired;

        /// <summary>A month of the player's network has been booked.</summary>
        public event Action<NetworkMonth> NetworkMonthClosed;

        // ----- Player actions ---------------------------------------------------------------------

        /// <summary>Why the player can't bid this price, or null.</summary>
        public string BidProblem(ClientContract contract, double priceMillions)
        {
            if (contract.Status != ContractStatus.Open) return "Bidding has closed.";
            if (priceMillions <= 0) return "Bid a price above zero.";
            if (priceMillions > contract.BudgetMillions + 1e-9) return "The client won't pay more than its budget.";
            string capability = CapabilityProblem(contract);
            if (capability != null) return capability;
            if (contract.Type != ContractType.Service && contract.PlayerBidMillions == null && PlayerCommitments >= PlayerContractSlots)
            {
                return $"Mission control can handle {PlayerContractSlots} contract{(PlayerContractSlots == 1 ? "" : "s")} at a time, " +
                       "counting bids. Upgrade it in Facilities, or withdraw a bid.";
            }
            return null;
        }

        /// <summary>Why the player's company can't take on this work right now (other than price), or null.</summary>
        public string CapabilityProblem(ClientContract contract)
        {
            switch (contract.Type)
            {
                case ContractType.SatelliteBuild:
                {
                    var factory = _player.Facilities.Get(FacilityKind.SatelliteFactory);
                    if (factory.WorkingLevel <= 0)
                    {
                        return factory.Level > 0
                            ? "Your satellite factory is out of service. Repair it in Facilities."
                            : "You need a satellite factory to build satellites for clients. Build one in Facilities.";
                    }
                    string problem = _player.PayloadProblem(contract.SatelliteKind, contract.PayloadKg);
                    if (problem != null) return problem;
                    int slots = _player.Facilities.SatelliteBuildSlots;
                    int used = PlayerActive.Count(c => c.Type == ContractType.SatelliteBuild) +
                               _open.Count(c => c != contract && c.Type == ContractType.SatelliteBuild && c.PlayerBidMillions != null);
                    if (used >= slots)
                        return $"Your satellite factory has {slots} production line{(slots == 1 ? "" : "s")}, all taken by client builds and bids. " +
                               "Add a clean room in Facilities. (Client builds go before your own satellites.)";
                    return null;
                }
                case ContractType.Service:
                {
                    string what = contract.SatelliteKind == PayloadKind.EarthImaging ? "imaging" : "communications";
                    int capacity = _player.ServiceCapacity(contract.SatelliteKind, NowUtc);
                    if (capacity == 0) return $"You need a {what} satellite of your own in orbit to sell this service.";
                    if (ServiceLoad(contract.SatelliteKind, contract) >= capacity)
                        return $"Your {what} satellites already serve as many clients as they can ({capacity}). Launch another one.";
                    return null;
                }
                default:
                    return null;
            }
        }

        /// <summary>What the player's factory spends building a client's order (several satellites cost less each).</summary>
        public double PlayerBuildCostMillions(ClientContract contract) =>
            contract.Count > 1
                ? _player.SatelliteBatchCostMillions(contract.SatelliteKind, contract.PayloadKg, contract.Count)
                : _player.SatelliteCostMillions(contract.SatelliteKind, contract.PayloadKg);

        /// <summary>Services of a kind the player runs or has bid on.</summary>
        private int ServiceLoad(PayloadKind kind, ClientContract except = null) =>
            PlayerActive.Count(c => c.Type == ContractType.Service && c.SatelliteKind == kind) +
            _open.Count(c => c != except && c.Type == ContractType.Service && c.SatelliteKind == kind && c.PlayerBidMillions != null);

        /// <summary>
        /// Launches and builds the player has won and not finished (a long-term deal counts once), plus open bids on them.
        /// Satellite services don't count: the satellites' capacity limits those.
        /// </summary>
        public int PlayerCommitments =>
            PlayerActive.Count(c => !c.IsSeries && c.Type != ContractType.Service) +
            PlayerActive.Where(c => c.IsSeries).Select(c => c.SeriesId).Distinct().Count() +
            _open.Count(c => c.PlayerBidMillions != null && c.Type != ContractType.Service) +
            PlayerProgrammeCommitments;

        /// <summary>How many contracts mission control can handle at once.</summary>
        public int PlayerContractSlots => _player.Facilities.ContractSlots;

        public void PlaceBid(ClientContract contract, double priceMillions)
        {
            string problem = BidProblem(contract, priceMillions);
            if (problem != null) throw new InvalidOperationException(problem);
            contract.PlayerBidMillions = Math.Round(priceMillions, 2);
            Changed(board: true);
        }

        public void WithdrawBid(ClientContract contract)
        {
            if (contract.Status != ContractStatus.Open || contract.PlayerBidMillions == null) return;
            contract.PlayerBidMillions = null;
            Changed(board: true);
        }

        /// <summary>The player flew a contract: the client pays the rest of the price.</summary>
        public void CompletePlayerContract(ClientContract contract, DateTime launchUtc)
        {
            if (!contract.WonByPlayer || contract.Status != ContractStatus.Awarded || contract.Type != ContractType.Launch)
                throw new InvalidOperationException("That contract isn't waiting for your launch.");
            contract.Status = ContractStatus.Completed;
            contract.LaunchedUtc = launchUtc;
            _player.Earn(contract.PriceMillions - contract.AdvanceMillions, LedgerCategory.LaunchServices,
                $"{contract.ClientName}: {contract.PayloadName}");
            OrderLaunched(contract, true, launchUtc);
            PlayerReputation = Math.Min(99, PlayerReputation + ReputationForSuccess);
            // Finishing a whole long-term deal without a miss is worth a little extra.
            if (contract.IsSeries && NextOfSeries(contract.SeriesId) == null &&
                _closed.Where(c => c.SeriesId == contract.SeriesId).All(c => c.Status == ContractStatus.Completed))
            {
                PlayerReputation = Math.Min(99, PlayerReputation + ReputationForSuccess);
            }
            Changed(board: true);
        }

        /// <summary>
        /// The player's rocket was lost with a client's payload: the client pays nothing more (the advance is kept) and
        /// the company's reputation takes the hit of a failure.
        /// </summary>
        public void FailPlayerContract(ClientContract contract, DateTime launchUtc)
        {
            if (!contract.WonByPlayer || contract.Status != ContractStatus.Awarded || contract.Type != ContractType.Launch)
                throw new InvalidOperationException("That contract isn't waiting for your launch.");
            contract.Status = ContractStatus.Failed;
            contract.LaunchedUtc = launchUtc;
            OrderLaunched(contract, false, launchUtc);
            PlayerReputation = Math.Max(5, PlayerReputation - ReputationForFailure);
            Changed(board: true);
        }

        /// <summary>A launch with the player's own payload: clients notice successes a little, and failures a lot.</summary>
        public void RecordOwnLaunch(bool success)
        {
            PlayerReputation = success
                ? Math.Min(99, PlayerReputation + ReputationForOwnSuccess)
                : Math.Max(5, PlayerReputation - ReputationForFailure / 2);
            Changed(board: false);
        }

        // ----- Long-term deals ----------------------------------------------------------------------

        /// <summary>Why the player can't accept this offer, or null.</summary>
        public string AcceptProblem(SeriesOffer offer)
        {
            if (offer == null || !_offers.Contains(offer)) return "That offer is no longer open.";
            if (PlayerCommitments >= PlayerContractSlots)
            {
                return $"Mission control can handle {PlayerContractSlots} contract{(PlayerContractSlots == 1 ? "" : "s")} at a time " +
                       "(a long-term deal counts as one). Upgrade it in Facilities, or withdraw a bid.";
            }
            return null;
        }

        /// <summary>
        /// Signs a long-term deal: one launch contract per flight, each due a few months after the last. The client pays
        /// the usual advance on every launch now, and the rest of each launch's price when it flies.
        /// </summary>
        public IReadOnlyList<ClientContract> AcceptOffer(SeriesOffer offer)
        {
            string problem = AcceptProblem(offer);
            if (problem != null) throw new InvalidOperationException(problem);
            _offers.Remove(offer);
            var launches = new List<ClientContract>();
            for (int k = 1; k <= offer.Launches; k++)
            {
                var c = ClientContract.Restore(_nextId++, offer.ClientName, offer.ClientCountry, offer.ClientKind,
                    $"{offer.ProgramName} launch {k}", offer.PayloadType, offer.PayloadKg, offer.OrbitName, offer.AltitudeKm,
                    offer.InclinationDeg, offer.PricePerLaunchMillions, offer.OfferedUtc, NowUtc, k * offer.IntervalMonths,
                    ContractType.Launch, PayloadKind.Customer, 0);
                c.SeriesId = offer.Id;
                c.SeriesIndex = k;
                c.SeriesCount = offer.Launches;
                c.Status = ContractStatus.Awarded;
                c.WinnerId = PlayerId;
                c.WinnerName = _player.Name;
                c.PriceMillions = offer.PricePerLaunchMillions;
                c.AwardedUtc = NowUtc;
                c.LaunchByUtc = NowUtc.AddMonths(k * offer.IntervalMonths);
                c.BidCount = 1;
                launches.Add(c);
            }
            for (int i = launches.Count - 1; i >= 0; i--) _closed.Insert(0, launches[i]);
            PlayerContractsWon++;
            _player.Earn(offer.AdvanceMillions, LedgerCategory.LaunchServices, $"Advance from {offer.ClientName} for {offer.Launches} launches");
            Changed(board: true);
            return launches;
        }

        public void DeclineOffer(SeriesOffer offer)
        {
            if (_offers.Remove(offer)) Changed(board: true);
        }

        // ----- The player's network ---------------------------------------------------------------------

        /// <summary>Why the player can't start selling in a region now, or null.</summary>
        public string NetworkRegionProblem(string regionId)
        {
            var region = NetworkRegions.Get(regionId);
            if (region == null) return "There is no such region.";
            if (Network.Player.Offer(regionId).Open) return null;
            if (!_player.Research.Knows(Tech.Comms)) return "Research Communications payloads to sell connectivity.";
            if (_player.Facilities.WorkingLevel(FacilityKind.MissionControl) <= 0)
                return "A network needs a working mission control. Build or repair it in Facilities.";
            if (!_player.CanAfford(region.LicenceMillions))
                return $"The licence costs {Money(region.LicenceMillions)} and you have {Money(_player.FundsMillions)}.";
            return null;
        }

        /// <summary>Buys the licence for a region and starts selling there at its usual price.</summary>
        public void OpenNetworkRegion(string regionId)
        {
            string problem = NetworkRegionProblem(regionId);
            if (problem != null) throw new InvalidOperationException(problem);
            var region = NetworkRegions.Get(regionId);
            if (Network.Player.Offer(regionId).Open) return;
            _player.Spend(region.LicenceMillions, LedgerCategory.NetworkOperations, $"Network licence: {region.Name}");
            Network.OpenRegion(regionId, NowUtc);
            RecomputeNetwork();
            Changed(board: false);
        }

        /// <summary>Stops selling in a region. Its customers are lost, and walking out on them costs reputation.</summary>
        public void CloseNetworkRegion(string regionId)
        {
            double lost = Network.CloseRegion(regionId);
            if (lost >= 1) PlayerReputation = Math.Max(5, PlayerReputation - ReputationForAbandonedRegion);
            RecomputeNetwork();
            Changed(board: false);
        }

        public void SetNetworkPrice(string regionId, double priceUsd)
        {
            Network.SetPrice(regionId, priceUsd);
            RecomputeNetwork();
            Changed(board: false);
        }

        public void ChangeAllNetworkPrices(double share)
        {
            Network.ChangeAllPrices(share);
            RecomputeNetwork();
            Changed(board: false);
        }

        public void SetIotPrice(double priceUsd)
        {
            Network.SetIotPrice(priceUsd);
            RecomputeNetwork();
            Changed(board: false);
        }

        /// <summary>Works out the network's coverage, capacity and demand again (after a launch, a price change or a takeover).</summary>
        public void RecomputeNetwork() => Network.Recompute(_player.NetworkSetup(NowUtc), PlayerReputation, RivalReputation);

        private double RivalReputation(string id) => _rivals.FirstOrDefault(r => r.Id == id)?.Reputation ?? 60;

        private void BookNetworkMonth(NetworkMonth month)
        {
            var books = _player.Finances;
            var player = Network.Player;
            if (month.BroadbandRevenueMillions > 0)
                books.Earn(LedgerCategory.NetworkSubscriptions, month.BroadbandRevenueMillions, $"Broadband: {player.Subscribers:N0} subscribers");
            if (month.IotRevenueMillions > 0)
                books.Earn(LedgerCategory.NetworkSubscriptions, month.IotRevenueMillions, $"IoT: {player.IotDevices:N0} devices");
            if (month.WholesaleRevenueMillions > 0)
                books.Earn(LedgerCategory.SatelliteServices, month.WholesaleRevenueMillions, "Spare satellite capacity sold wholesale");
            if (month.SupportMillions > 0) books.Spend(LedgerCategory.NetworkOperations, month.SupportMillions, "Customer support and billing");
            if (month.TerminalsMillions > 0) books.Spend(LedgerCategory.NetworkOperations, month.TerminalsMillions, "User terminals for new customers");
            if (month.GatewaysMillions > 0) books.Spend(LedgerCategory.NetworkOperations, month.GatewaysMillions, "Gateways and local offices");
            PlayerReputation = Math.Max(5, Math.Min(99, PlayerReputation + month.ReputationChange));
            NetworkMonthClosed?.Invoke(month);
        }

        /// <summary>
        /// Starts the networks of the rivals in the game. Their books already count their networks as part of their business,
        /// so that part moves out of their other business lines and is booked by the network from now on.
        /// </summary>
        /// <summary>In a space-race game, the demand for satellite internet that exists in this year (none until the 1990s).</summary>
        private void ApplyEraToNetwork(DateTime nowUtc)
        {
            if (Era != GameEra.SpaceRace || Network == null) return;
            double broadband = Eras.BroadbandDemand(nowUtc.Year), iot = Eras.IotDemand(nowUtc.Year);
            Network.FreezeGrowth = nowUtc.Year < Eras.ModernYear;
            if (Network.DemandFactor == broadband && Network.IotDemandFactor == iot) return;
            Network.DemandFactor = broadband;
            Network.IotDemandFactor = iot;
            RecomputeNetwork();
        }

        private ConnectivityMarket CreateNetwork(DateTime startUtc)
        {
            var network = ConnectivityMarket.Create(_player.Name, _rivals.Select(r => (r.Id, r.Name)), startUtc);
            foreach (var op in network.Rivals)
            {
                var books = _rivals.FirstOrDefault(r => r.Id == op.Id)?.Books;
                if (books == null) continue;
                var (revenue, costs) = network.RivalRunRate(op.Id);
                Shrink(books, LedgerCategory.ExistingBusinessRevenue, revenue);
                Shrink(books, LedgerCategory.ExistingBusinessCosts, costs);
            }
            return network;
        }

        private static void Shrink(CompanyFinances books, LedgerCategory category, double amount)
        {
            var items = books.Recurring.Where(r => r.Category == category && r.MonthlyMillions > 0).ToList();
            double total = items.Sum(i => i.MonthlyMillions);
            if (total <= 0 || amount <= 0) return;
            double keep = Math.Max(0.1, 1 - amount / total);
            foreach (var item in items) item.MonthlyMillions *= keep;
        }

        // ----- Buying companies -----------------------------------------------------------------------

        /// <summary>What the player would pay for a company, in cash: its market value plus the takeover premium.</summary>
        public double AcquisitionPrice(RivalCompany rival) =>
            rival == null ? 0 : Math.Round(Math.Max(1, rival.MarketCapMillions) * (1 + TakeoverPremium), 1);

        /// <summary>Why the player can't buy this company now, or null.</summary>
        public string AcquireProblem(RivalCompany rival)
        {
            if (rival == null || !_rivals.Contains(rival)) return "That company is no longer for sale.";
            double price = AcquisitionPrice(rival);
            if (_player.FundsMillions < price)
                return $"You need {Money(price)} in cash and have {Money(_player.FundsMillions)}. Borrow or sell shares in Finances.";
            return null;
        }

        /// <summary>
        /// Buys a company for cash. Its cash, other assets, loans and business lines join the player's books and its R&D
        /// joins the player's budget; its launch pads and buildings become the player's; the player learns what it knew
        /// and gets its rockets, its satellites in orbit and its contracts in hand (clients allow a little extra time); and
        /// some of its good name rubs off. It leaves the market.
        /// </summary>
        /// <param name="takenRocketNames">The player's rocket names, so a bought rocket with the same name is renamed.</param>
        public Acquisition Acquire(RivalCompany rival, IEnumerable<string> takenRocketNames = null)
        {
            string problem = AcquireProblem(rival);
            if (problem != null) throw new InvalidOperationException(problem);
            var books = _player.Finances;
            var theirs = rival.Books;
            theirs.Advance(NowUtc);
            double price = AcquisitionPrice(rival);
            var deal = new Acquisition(rival.Id, rival.Name, NowUtc, price) { CashMillions = theirs.Cash };

            // Money: pay the price; the company's cash, other assets and loans come over.
            books.Spend(LedgerCategory.Acquisitions, price, $"Bought {rival.Name}");
            if (theirs.Cash > 0) books.Earn(LedgerCategory.Acquisitions, theirs.Cash, $"Cash held by {rival.Name}");
            else if (theirs.Cash < 0) books.Spend(LedgerCategory.Acquisitions, -theirs.Cash, $"Overdraft of {rival.Name}");
            foreach (var a in theirs.Assets)
            {
                if (a.IsRetired || a.BookValue <= 1e-6) continue;
                double years = Math.Max(0.5, a.UsefulLifeYears * a.BookValue / Math.Max(1e-9, a.CostMillions));
                books.AddExistingAsset(new CompanyAsset($"{a.Name} ({rival.Name})", a.Kind, NowUtc, a.BookValue, years));
            }
            foreach (var l in theirs.Loans)
            {
                if (l.BalanceMillions <= 1e-6) continue;
                books.AddExistingLoan(new Loan($"{l.Lender} ({rival.Name})", l.BalanceMillions, l.AnnualRatePercent,
                    Math.Max(1, l.TermQuarters - l.QuartersPaid), NowUtc));
                deal.DebtMillions += l.BalanceMillions;
            }

            // Its business lines keep running, now for the player, and its R&D joins the player's budget.
            foreach (var item in theirs.Recurring)
            {
                if (item.MonthlyMillions <= 0) continue;
                if (item.Category == LedgerCategory.ExistingBusinessRevenue || item.Category == LedgerCategory.ExistingBusinessCosts)
                {
                    books.AddRecurring(new RecurringItem($"{rival.Name}: {item.Name}", item.Category, item.MonthlyMillions));
                    if (item.Category == LedgerCategory.ExistingBusinessRevenue) deal.MonthlyRevenueMillions += item.MonthlyMillions;
                }
                else if (item.Category == LedgerCategory.Research)
                {
                    deal.ResearchMonthlyMillions += item.MonthlyMillions;
                }
            }
            if (deal.ResearchMonthlyMillions > 0) _player.SetResearchBudget(_player.ResearchBudgetMillions + deal.ResearchMonthlyMillions);
            // Investors keep paying for the brand and know-how it brings.
            books.MarketPremiumMillions += theirs.MarketPremiumMillions;

            // Buildings: its pads, and its headquarters buildings merged into the player's.
            var facilities = _player.Facilities;
            foreach (var (siteId, level) in rival.Pads)
            {
                if (facilities.TakeOverPad(siteId, level)) deal.Pads.Add(LaunchSiteCatalog.Get(siteId)?.Name ?? siteId);
            }
            foreach (var pair in rival.Buildings)
            {
                bool had = facilities.Get(pair.Key).IsBuilt;
                deal.Modules += facilities.TakeOver(pair.Key, pair.Value);
                if (!had && facilities.Get(pair.Key).IsBuilt) deal.NewBuildings.Add(FacilityCatalog.Name(pair.Key));
            }

            // Know-how, engines and rockets.
            foreach (var id in rival.KnownTech)
            {
                if (!TechTree.Exists(id) || _player.Research.Knows(id)) continue;
                _player.Research.Learn(id);
                deal.Tech.Add(TechTree.Get(id).Name);
            }
            _player.AddEngineMaker(rival.EngineMaker);
            var taken = new HashSet<string>(takenRocketNames ?? Enumerable.Empty<string>());
            int flownInGame = rival.Vehicles.Count > 0 ? rival.LaunchesTotal / rival.Vehicles.Count : 0;
            foreach (var vehicle in rival.Vehicles)
            {
                var rocket = vehicle.Blueprint.Clone();
                rocket.HirePriceMillions = null;
                rocket.Provider = null;
                if (taken.Contains(rocket.Name)) rocket.Name = $"{rocket.Name} ({rival.Name})";
                taken.Add(rocket.Name);
                _player.AddHeritage(rocket.Name, vehicle.HeritageFlights + flownInGame);
                deal.Rockets.Add(rocket);
            }

            // Satellites in orbit, of every age; the oldest retire first. A network's constellation comes with its customers.
            bool hasNetwork = Network.RivalNetwork(rival.Id) != null;
            foreach (var shell in Network.TakeOver(rival.Id, NowUtc))
            {
                for (int part = 0; part < 3; part++)
                {
                    int n = shell.Count / 3 + (part < shell.Count % 3 ? 1 : 0);
                    if (n <= 0) continue;
                    double ageYears = SatelliteEconomics.LifeYears * 0.7 * (part + 0.5) / 3;
                    var performance = new Spacecraft.SatellitePerformance(shell.CapacityFactor, shell.ElevationReliefDeg, shell.LatencyBonus,
                        SatelliteEconomics.LifeYears);
                    _player.RestoreSatellite(new OwnedSatellite($"{rival.Name} {shell.Describe()}", PayloadKind.Communications, shell.MassKg,
                        NowUtc.AddDays(-ageYears * 365.25), n, shell.AltitudeKm, shell.InclinationDeg, shell.LongitudeDeg, performance));
                    deal.Satellites += n;
                }
            }
            foreach (var group in rival.Fleet)
            {
                if (hasNetwork && group.Kind == PayloadKind.Communications) continue;
                for (int i = 0; i < group.Count; i++)
                {
                    double ageYears = SatelliteEconomics.LifeYears * 0.7 * (i + 0.5) / group.Count;
                    _player.RestoreSatellite(new OwnedSatellite(group.Count == 1 ? group.NamePrefix : $"{group.NamePrefix} {i + 1}",
                        group.Kind, group.MassKg, NowUtc.AddDays(-ageYears * 365.25)));
                    deal.Satellites++;
                }
            }

            // Its contracts in hand become the player's.
            DateTime grace = NowUtc.AddMonths(TakeoverGraceMonths);
            foreach (var c in rival.Backlog.Concat(rival.Services).ToList())
            {
                c.WinnerId = PlayerId;
                c.WinnerName = _player.Name;
                switch (c.Type)
                {
                    case ContractType.SatelliteBuild:
                        c.BuildDoneUtc = c.ScheduledLaunchUtc > NowUtc ? c.ScheduledLaunchUtc : NowUtc.AddDays(14);
                        if (c.LaunchByUtc < c.BuildDoneUtc) c.LaunchByUtc = c.BuildDoneUtc.AddMonths(1);
                        break;
                    case ContractType.Service:
                        var next = c.AwardedUtc.AddMonths(1);
                        while (next <= NowUtc) next = next.AddMonths(1);
                        c.NextPaymentUtc = next;
                        break;
                    default:
                        if (c.LaunchByUtc < grace) c.LaunchByUtc = grace;
                        break;
                }
                deal.Contracts++;
            }
            rival.Backlog.Clear();
            rival.Services.Clear();

            TakeOverOrders(rival);
            deal.Contracts += TakeOverProgrammeWork(rival);
            PlayerReputation = Math.Max(PlayerReputation, (PlayerReputation + rival.Reputation) / 2);
            _rivals.Remove(rival);
            rival.AttachBooks(null);
            _acquisitions.Add(deal);
            Changed(board: true);
            Acquired?.Invoke(deal);
            return deal;
        }

        private static string Money(double millions)
        {
            double m = Math.Abs(millions);
            string sign = millions < 0 ? "-" : "";
            if (m >= 1_000_000) return $"{sign}${m / 1_000_000:N2}T";
            if (m >= 1000) return $"{sign}${m / 1000:N2}B";
            return $"{sign}${m:N1}M";
        }

        private void MaybeOfferSeries(DateTime nowUtc)
        {
            if (PlayerReputation < SeriesMinReputation || _offers.Count >= MaxOffers || !_player.CanFlyOwnRockets) return;
            // About one offer a year at 60, one every four months at 85 and above.
            double chance = (0.08 + (Math.Min(PlayerReputation, 85) - SeriesMinReputation) / 25 * 0.17) * _player.Facilities.DealChanceMultiplier;
            if (_random.NextDouble() > chance) return;
            var offer = ContractGenerator.CreateSeries(_nextId++, nowUtc, _random, PlayerReputation, PlayerLiftKg ?? FlownLiftKg);
            if (offer == null) return;
            _offers.Add(offer);
            Changed(board: true);
            OfferReceived?.Invoke(offer);
        }

        /// <summary>Without the game's rocket figures: the heaviest client payload the player has flown.</summary>
        private double FlownLiftKg(double altitudeKm, double inclinationDeg) =>
            _closed.Where(c => c.WonByPlayer && c.Type == ContractType.Launch && c.Status == ContractStatus.Completed)
                .Select(c => c.PayloadKg).DefaultIfEmpty(0).Max();

        /// <summary>Rivals that could fly this contract and would bid on it.</summary>
        public IEnumerable<RivalCompany> InterestedRivals(ClientContract contract) =>
            _rivals.Where(r => RivalBid(r, contract, out _, out _) != null);

        // ----- Time -----------------------------------------------------------------------------

        public void Advance(DateTime nowUtc)
        {
            while (true)
            {
                DateTime next = _nextPostUtc;
                if (_nextMonthUtc < next) next = _nextMonthUtc;
                foreach (var c in _open) if (c.BidsCloseUtc < next) next = c.BidsCloseUtc;
                foreach (var r in _rivals)
                {
                    foreach (var c in r.Backlog) if (c.ScheduledLaunchUtc < next) next = c.ScheduledLaunchUtc;
                    foreach (var c in r.Services) if (c.LaunchByUtc < next) next = c.LaunchByUtc;
                }
                foreach (var c in PlayerActive)
                {
                    var due = PlayerEventUtc(c);
                    if (due < next) next = due;
                }
                if (next > nowUtc) break;

                NowUtc = next;
                if (next == _nextPostUtc)
                {
                    Post(next);
                    _nextPostUtc = next.AddDays(NextGapDays());
                }
                else if (next == _nextMonthUtc)
                {
                    StartMonth(next);
                    _nextMonthUtc = next.AddMonths(1);
                }
                else
                {
                    var closing = _open.FirstOrDefault(c => c.BidsCloseUtc == next);
                    if (closing != null) Award(closing);
                    foreach (var r in _rivals)
                    {
                        var due = r.Backlog.FirstOrDefault(c => c.ScheduledLaunchUtc == next);
                        if (due != null) RivalFlies(r, due);
                        var ended = r.Services.FirstOrDefault(c => c.LaunchByUtc == next);
                        if (ended != null) RivalServiceEnds(r, ended);
                    }
                    var mine = PlayerActive.FirstOrDefault(c => PlayerEventUtc(c) == next);
                    if (mine != null) PlayerEvent(mine, next);
                }
            }
            if (nowUtc > NowUtc) NowUtc = nowUtc;
            if (_offers.RemoveAll(o => o.ExpiresUtc <= NowUtc) > 0) Changed(board: true);
        }

        /// <summary>When something next happens to one of the player's contracts.</summary>
        private static DateTime PlayerEventUtc(ClientContract c)
        {
            switch (c.Type)
            {
                case ContractType.SatelliteBuild: return c.BuildDoneUtc < c.LaunchByUtc ? c.BuildDoneUtc : c.LaunchByUtc;
                case ContractType.Service: return c.NextPaymentUtc < c.LaunchByUtc ? c.NextPaymentUtc : c.LaunchByUtc;
                default: return c.LaunchByUtc;
            }
        }

        private void PlayerEvent(ClientContract c, DateTime now)
        {
            switch (c.Type)
            {
                case ContractType.SatelliteBuild:
                    if (c.BuildDoneUtc <= c.LaunchByUtc && c.BuildDoneUtc == now) DeliverBuild(c);
                    else MissDeadline(c);
                    break;
                case ContractType.Service:
                    if (c.NextPaymentUtc == now && now <= c.LaunchByUtc)
                    {
                        _player.Earn(c.PriceMillions, LedgerCategory.SatelliteServices, $"{c.PayloadName} for {c.ClientName}");
                        c.NextPaymentUtc = c.NextPaymentUtc.AddMonths(1);
                        Changed(board: false);
                    }
                    if (c.LaunchByUtc == now && c.NextPaymentUtc > now)
                    {
                        c.Status = ContractStatus.Completed;
                        c.LaunchedUtc = now;
                        PlayerReputation = Math.Min(99, PlayerReputation + ReputationForSuccess / 2);
                        Changed(board: true);
                        PlayerCompleted?.Invoke(c);
                    }
                    break;
                default:
                    MissDeadline(c);
                    break;
            }
        }

        private void DeliverBuild(ClientContract c)
        {
            c.Status = ContractStatus.Completed;
            c.LaunchedUtc = c.BuildDoneUtc;
            _player.Earn(c.PriceMillions - c.AdvanceMillions, LedgerCategory.ContractRevenue, $"{c.ClientName}: {c.PayloadName} delivered");
            OrderBuilt(c, c.BuildDoneUtc);
            PlayerReputation = Math.Min(99, PlayerReputation + ReputationForSuccess);
            Changed(board: true);
            PlayerCompleted?.Invoke(c);
        }

        private void RivalServiceEnds(RivalCompany rival, ClientContract c)
        {
            rival.Services.Remove(c);
            c.Status = ContractStatus.Completed;
            c.LaunchedUtc = c.LaunchByUtc;
            rival.ContractRevenueMillions += c.TotalValueMillions;
            Changed(board: false);
        }

        private double NextGapDays()
        {
            // Racing governments post more often.
            double race = ActiveEvents.Where(e => e.Kind == WorldEventKind.SpaceRace).Sum(e => e.Strength);
            double mean = 30.0 / ContractsPerMonth / (1 + 0.5 * race);
            return Math.Max(0.5, -Math.Log(1 - _random.NextDouble()) * mean);
        }

        private void StartMonth(DateTime monthUtc)
        {
            // News first: budgets, groundings and investors' mood for the month.
            StepEvents(monthUtc);
            ApplyEraToNetwork(monthUtc);

            // Client builds stall while the satellite factory is out of service.
            if (_player.Facilities.WorkingLevel(FacilityKind.SatelliteFactory) <= 0)
            {
                foreach (var c in PlayerActive.Where(c => c.Type == ContractType.SatelliteBuild).ToList())
                {
                    c.BuildDoneUtc = c.BuildDoneUtc.AddMonths(1);
                }
            }

            // Running client services builds the company's name.
            int services = PlayerActive.Count(c => c.Type == ContractType.Service);
            if (services > 0) PlayerReputation = Math.Min(99, PlayerReputation + Math.Min(ServiceReputationCap, services * ReputationPerServiceMonth));

            // Every network runs a month: rivals launch and set prices, customers sign up or leave.
            var networkMoney = new Dictionary<string, (double revenue, double costs)>();
            var networkMonth = Network.Step(monthUtc, _player.NetworkSetup(monthUtc), PlayerReputation, RivalReputation, networkMoney);
            BookNetworkMonth(networkMonth);

            // Satellites that reached the end of their life can't keep serving clients: drop the newest services first.
            foreach (var kind in new[] { PayloadKind.Communications, PayloadKind.EarthImaging })
            {
                int capacity = _player.ServiceCapacity(kind, monthUtc);
                var running = PlayerActive.Where(c => c.Type == ContractType.Service && c.SatelliteKind == kind)
                    .OrderByDescending(c => c.AwardedUtc).ToList();
                for (int i = 0; i < running.Count - capacity; i++) MissDeadline(running[i]);
            }

            MaybeOfferSeries(monthUtc);
            PlaceOrders(monthUtc);
            StepCrew(monthUtc);
            StepServicing(monthUtc);
            StepGround(monthUtc);

            if (monthUtc.Month == 1)
            {
                foreach (var r in _rivals) r.LaunchesThisYear = 0;
            }
            foreach (var r in _rivals)
            {
                // Close the month in its books, then bill this month's service clients and network subscribers.
                r.Books.Advance(monthUtc);
                if (networkMoney.TryGetValue(r.Id, out var network))
                {
                    if (network.revenue > 0) r.Books.Earn(LedgerCategory.NetworkSubscriptions, network.revenue, "Network subscribers");
                    if (network.costs > 0) r.Books.Spend(LedgerCategory.NetworkOperations, network.costs, "Network operations");
                }
                foreach (var c in r.Services)
                {
                    r.Books.Earn(LedgerCategory.SatelliteServices, c.PriceMillions, $"{c.PayloadName} for {c.ClientName}");
                    r.Books.Spend(LedgerCategory.ExistingBusinessCosts, c.PriceMillions * RivalServiceCostShare, "Service delivery");
                }

                int launches = IsGrounded(r) ? 0 : Poisson(r.OwnLaunchesPerYear / 12);
                for (int i = 0; i < launches; i++)
                {
                    r.LaunchesThisYear++;
                    r.LaunchesTotal++;
                    PayEngineMaker(r, r.Vehicles.FirstOrDefault(), monthUtc);
                    if (_random.NextDouble() > r.Reliability)
                    {
                        r.Failures++;
                        r.Reputation = Math.Max(5, r.Reputation - 3);
                        r.Books.MarketPremiumMillions *= 0.98;
                        MaybeGround(r.Id, r.Name, null, monthUtc);
                    }
                }
            }
            ProgrammeMonth(monthUtc);
            Changed(board: false);
        }

        private int Poisson(double mean)
        {
            if (mean <= 0) return 0;
            double l = Math.Exp(-mean), p = 1;
            int k = 0;
            do
            {
                k++;
                p *= _random.NextDouble();
            } while (p > l && k < 500);
            return k - 1;
        }

        // ----- Contracts -------------------------------------------------------------------------

        /// <summary>Puts a contract on the board (tests, and loading a saved game).</summary>
        internal void AddOpen(ClientContract contract)
        {
            _open.Add(contract);
            _open.Sort((a, b) => a.BidsCloseUtc.CompareTo(b.BidsCloseUtc));
            if (contract.Id >= _nextId) _nextId = contract.Id + 1;
            Changed(board: true);
        }

        private void Post(DateTime postedUtc)
        {
            var contract = ContractGenerator.Create(_nextId++, postedUtc, _random);
            if (contract.ClientKind != ClientKind.Company)
            {
                double factor = GovernmentBudgetFactor(contract.ClientCountry);
                // A government that cut its budget posts fewer contracts; the ones it posts have less money.
                if (factor < 1 && EventRandom.NextDouble() > factor) return;
                contract.BudgetMillions = Math.Round(contract.BudgetMillions * factor, 2);
            }
            _open.Add(contract);
            _open.Sort((a, b) => a.BidsCloseUtc.CompareTo(b.BidsCloseUtc));
            Changed(board: true);
            Posted?.Invoke(contract);
        }

        /// <summary>What a rival would bid, or null if it can't or won't.</summary>
        private double? RivalBid(RivalCompany rival, ClientContract contract, out bool rideshare, out RivalVehicle vehicle)
        {
            rideshare = false;
            vehicle = null;
            if (rival.Id == contract.ClientId) return null; // a company doesn't bid on its own order
            switch (contract.Type)
            {
                case ContractType.SatelliteBuild:
                {
                    if (!rival.BuildsSatellites || contract.PayloadKg > rival.SatelliteMaxKg || rival.BuildBacklog >= rival.BuildsAtOnce) return null;
                    double price = SatelliteEconomics.BuildCostMillions(contract.SatelliteKind, contract.PayloadKg) * contract.Count *
                                   SatelliteEconomics.BatchFactor(contract.Count) * 1.3 * rival.PriceFactor;
                    if (price * 0.92 > contract.BudgetMillions) return null;
                    return Math.Min(contract.BudgetMillions, price);
                }
                case ContractType.Service:
                    if (Array.IndexOf(rival.ServiceKinds, contract.SatelliteKind) < 0 || rival.Services.Count >= rival.ServiceCapacity) return null;
                    return Math.Min(contract.BudgetMillions, contract.BudgetMillions * 0.86 * rival.PriceFactor);
            }
            if (!rival.Launches || rival.LaunchBacklog >= rival.ContractLaunchesPerYear || IsGrounded(rival)) return null;

            var (cheapest, _) = rival.CheapestFor(contract);
            // Parts shortages make everyone's rockets dearer.
            double costs = CostFactor;
            if (cheapest != null && cheapest.PriceMillions * rival.PriceFactor * costs * 0.92 <= contract.BudgetMillions)
            {
                vehicle = cheapest;
                return Math.Min(contract.BudgetMillions, cheapest.PriceMillions * rival.PriceFactor * costs);
            }

            // Big launchers take small satellites to sun-synchronous orbit as shared rides.
            if (rival.OffersRideshare && contract.PayloadKg <= 800 && contract.InclinationDeg > 95 && rival.Vehicles.Count > 0)
            {
                rideshare = true;
                vehicle = rival.Vehicles[0];
                return Math.Min(contract.BudgetMillions, Math.Max(1.2, contract.PayloadKg * 0.0065));
            }
            return null;
        }

        /// <summary>Lower is better: price against budget, eased by reputation.</summary>
        public static double Score(double bidMillions, double budgetMillions, double reputation, bool rideshare = false) =>
            bidMillions / budgetMillions * (1.2 - reputation / 100 * 0.4) * (rideshare ? RideshareHandicap : 1);

        private void Award(ClientContract contract)
        {
            _open.Remove(contract);
            var bids = new List<(string id, string name, double price, double score, RivalCompany rival)>();
            foreach (var rival in _rivals)
            {
                // Each rival prices a little differently every time.
                double? bid = RivalBid(rival, contract, out bool rideshare, out _);
                if (bid == null) continue;
                double price = Math.Round(Math.Min(contract.BudgetMillions, bid.Value * (0.95 + 0.1 * _random.NextDouble())), 2);
                bids.Add((rival.Id, rival.Name, price, Score(price, contract.BudgetMillions, rival.Reputation, rideshare), rival));
            }
            if (contract.PlayerBidMillions is double mine)
            {
                bids.Add((PlayerId, _player.Name, mine, Score(mine, contract.BudgetMillions, BidReputation) * _player.Facilities.BidScoreMultiplier, null));
            }
            contract.BidCount = bids.Count;

            if (bids.Count == 0)
            {
                contract.Status = ContractStatus.Expired;
                Close(contract);
                OrderUnfilled(contract, contract.BidsCloseUtc);
                return;
            }

            var winner = bids.OrderBy(b => b.score).ThenBy(_ => _random.Next()).First();
            contract.Status = ContractStatus.Awarded;
            contract.WinnerId = winner.id;
            contract.WinnerName = winner.name;
            contract.PriceMillions = winner.price;
            contract.AwardedUtc = contract.BidsCloseUtc;
            contract.LaunchByUtc = contract.BidsCloseUtc.AddMonths(contract.LaunchWindowMonths);
            Close(contract);
            // A company that ordered it pays the advance from its own cash.
            if (contract.Type != ContractType.Service) ClientPays(contract, contract.AdvanceMillions, contract.AwardedUtc, "Advance");

            if (winner.rival != null)
            {
                var r = winner.rival;
                r.ContractsWon++;
                if (contract.Type != ContractType.Service)
                {
                    r.Books.Advance(contract.AwardedUtc);
                    r.Books.Earn(contract.Type == ContractType.Launch ? LedgerCategory.LaunchServices : LedgerCategory.ContractRevenue,
                        contract.AdvanceMillions, $"Advance from {contract.ClientName}");
                }
                double windowDays = (contract.LaunchByUtc - contract.AwardedUtc).TotalDays;
                switch (contract.Type)
                {
                    case ContractType.Service:
                        r.Services.Add(contract);
                        break;
                    case ContractType.SatelliteBuild:
                        contract.ScheduledLaunchUtc = contract.AwardedUtc.AddDays(contract.BuildMonths * 30.4 * (0.85 + 0.3 * _random.NextDouble()));
                        r.Backlog.Add(contract);
                        break;
                    default:
                        contract.ScheduledLaunchUtc = contract.AwardedUtc.AddDays(Math.Min(30, windowDays / 3) + _random.NextDouble() * windowDays * 0.6);
                        r.Backlog.Add(contract);
                        break;
                }
                if (contract.PlayerBidMillions != null) PlayerLost?.Invoke(contract);
            }
            else
            {
                PlayerContractsWon++;
                switch (contract.Type)
                {
                    case ContractType.SatelliteBuild:
                        _player.Earn(contract.AdvanceMillions, LedgerCategory.ContractRevenue, $"Advance from {contract.ClientName}");
                        _player.Finances.Spend(LedgerCategory.SatelliteBuilds, PlayerBuildCostMillions(contract),
                            $"Building {contract.PayloadName} for {contract.ClientName}");
                        contract.BuildDoneUtc = contract.AwardedUtc.AddMonths(contract.BuildMonths);
                        break;
                    case ContractType.Service:
                        contract.NextPaymentUtc = contract.AwardedUtc.AddMonths(1);
                        break;
                    default:
                        _player.Earn(contract.AdvanceMillions, LedgerCategory.LaunchServices, $"Advance from {contract.ClientName}");
                        break;
                }
                PlayerWon?.Invoke(contract);
            }
        }

        private void RivalFlies(RivalCompany rival, ClientContract contract)
        {
            var grounded = contract.Type == ContractType.Launch ? RivalGrounding(rival) : null;
            if (grounded != null)
            {
                // The launch waits until the rocket may fly again.
                contract.ScheduledLaunchUtc = grounded.EndUtc.AddDays(3 + _random.Next(10));
                Changed(board: false);
                return;
            }
            rival.Backlog.Remove(contract);
            if (contract.Type == ContractType.Launch)
            {
                rival.LaunchesThisYear++;
                rival.LaunchesTotal++;
            }
            contract.LaunchedUtc = contract.ScheduledLaunchUtc;
            var books = rival.Books;
            DateTime when = contract.ScheduledLaunchUtc;
            books.Advance(when);
            bool launch = contract.Type == ContractType.Launch;
            double cost = contract.PriceMillions * (launch ? RivalLaunchCostShare : RivalBuildCostShare);
            // Part of a launch's cost is the engines, paid to the company that makes them.
            if (launch) cost -= PayEngineMaker(rival, rival.CheapestFor(contract).vehicle ?? rival.Vehicles.FirstOrDefault(), when);
            if (cost > 0)
                books.Spend(launch ? LedgerCategory.LaunchCosts : LedgerCategory.SatelliteBuilds, cost, $"{contract.PayloadName} for {contract.ClientName}");
            if (_random.NextDouble() <= rival.Reliability)
            {
                contract.Status = ContractStatus.Completed;
                rival.ContractRevenueMillions += contract.PriceMillions;
                rival.Reputation = Math.Min(99, rival.Reputation + 1);
                // Early rocket firms learn with every flight (in the modern day their rockets are mature).
                if (Era == GameEra.SpaceRace) rival.Reliability = Math.Min(0.97, rival.Reliability + 0.002);
                books.Earn(launch ? LedgerCategory.LaunchServices : LedgerCategory.ContractRevenue, contract.PriceMillions - contract.AdvanceMillions,
                    $"{contract.ClientName}: {contract.PayloadName}");
                books.MarketPremiumMillions += CompanyFinances.TrackRecordPerLaunchMillions * 0.2;
                if (launch) OrderLaunched(contract, true, when);
                else OrderBuilt(contract, when);
            }
            else
            {
                contract.Status = ContractStatus.Failed;
                rival.Failures++;
                rival.ContractRevenueMillions += contract.AdvanceMillions;
                rival.Reputation = Math.Max(5, rival.Reputation - 8);
                books.MarketPremiumMillions *= 0.97;
                if (launch) MaybeGround(rival.Id, rival.Name, null, when);
                if (launch) OrderLaunched(contract, false, when);
                else ClientWritesOff(contract, contract.AdvanceMillions, when, $"{contract.PayloadName}: build failed at {rival.Name}");
            }
            Changed(board: false);
        }

        private void MissDeadline(ClientContract contract)
        {
            contract.Status = ContractStatus.Failed;
            switch (contract.Type)
            {
                case ContractType.SatelliteBuild:
                    _player.Finances.Spend(LedgerCategory.SatelliteBuilds, contract.PenaltyMillions, $"Late delivery for {contract.ClientName}");
                    break;
                case ContractType.Service:
                    _player.Finances.Record(LedgerCategory.SatelliteServices, -contract.PenaltyMillions, $"Service dropped for {contract.ClientName}");
                    break;
                default:
                    _player.Finances.Spend(LedgerCategory.LaunchCosts, contract.PenaltyMillions, $"Missed launch for {contract.ClientName}");
                    break;
            }
            if (contract.Type != ContractType.Service) OrderMissed(contract, NowUtc);
            PlayerReputation = Math.Max(5, PlayerReputation - ReputationForFailure);
            Changed(board: true);
            PlayerMissedDeadline?.Invoke(contract);
        }

        private void Close(ClientContract contract)
        {
            _closed.Insert(0, contract);
            if (_closed.Count > 400)
            {
                // Keep the history bounded, but never drop work still to be flown.
                for (int i = _closed.Count - 1; i >= 0 && _closed.Count > 400; i--)
                {
                    // Programme flights stay, so the programme can show how its launches went.
                    if (_closed[i].Status != ContractStatus.Awarded && !IsProgrammeFlight(_closed[i])) _closed.RemoveAt(i);
                }
            }
            Changed(board: true);
        }

        private void Changed(bool board)
        {
            Version++;
            if (board) BoardVersion++;
        }

        // Typical dedicated-launch prices (kg, $M): small launchers at the low end, then medium and heavy rockets.
        private static readonly (double kg, double price)[] PricePoints =
        {
            (20, 4.5), (200, 7.5), (1_000, 16), (2_500, 40), (5_000, 62), (15_000, 75), (40_000, 125),
        };

        /// <summary>A typical market price for a dedicated launch of this mass to low orbit, in millions (log-log interpolation).</summary>
        public static double MarketPriceMillions(double payloadKg)
        {
            double kg = Math.Max(PricePoints[0].kg, payloadKg);
            for (int i = 1; i < PricePoints.Length; i++)
            {
                var (k0, p0) = PricePoints[i - 1];
                var (k1, p1) = PricePoints[i];
                if (kg <= k1 || i == PricePoints.Length - 1)
                {
                    double t = Math.Log(kg / k0) / Math.Log(k1 / k0);
                    return Math.Exp(Math.Log(p0) + t * Math.Log(p1 / p0));
                }
            }
            return PricePoints[PricePoints.Length - 1].price;
        }
    }
}
