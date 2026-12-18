using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Rockets;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>
    /// The market: clients post contracts (launches, satellite builds and satellite services), the player and
    /// rival companies bid, the client picks a winner on price and reputation, and the winner has a few months
    /// to fly or deliver it, or serves it month by month. Rivals also fly their own missions and build (or lose)
    /// a reputation as they go.
    /// </summary>
    public sealed class ContractMarket
    {
        public const string PlayerId = "player";

        /// <summary>New contracts a month across the whole market, on average (about 60% of them launches).</summary>
        public const double ContractsPerMonth = 7.5;

        /// <summary>How much a rideshare bid is worth to a client against a dedicated launch.</summary>
        public const double RideshareHandicap = 4;

        public const double ReputationForSuccess = 4;
        public const double ReputationForFailure = 12;

        private readonly Company _player;
        private readonly Random _random;
        private readonly List<RivalCompany> _rivals;
        private readonly List<ClientContract> _open = new List<ClientContract>();
        private readonly List<ClientContract> _closed = new List<ClientContract>();
        private int _nextId = 1;
        private DateTime _nextPostUtc;
        private DateTime _nextMonthUtc;

        public ContractMarket(Company player, DateTime startUtc, int seed, IEnumerable<RivalCompany> rivals, double playerReputation)
            : this(player, startUtc, seed, rivals, playerReputation, postStartingContracts: true)
        {
        }

        private ContractMarket(Company player, DateTime startUtc, int seed, IEnumerable<RivalCompany> rivals, double playerReputation,
            bool postStartingContracts)
        {
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _random = new Random(seed);
            _rivals = rivals.ToList();
            NowUtc = startUtc;
            PlayerReputation = playerReputation;
            _nextMonthUtc = new DateTime(startUtc.Year, startUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
            if (postStartingContracts)
            {
                // Start with a board that's already busy, closing at different times.
                for (int i = 0; i < 6; i++) Post(startUtc.AddDays(-_random.Next(0, 18)));
            }
            _nextPostUtc = startUtc.AddDays(NextGapDays());
            Version++;
        }

        /// <summary>A market put back from a saved game: the contracts and rivals as they were, and fresh luck from here on.</summary>
        internal static ContractMarket Restore(Company player, int seed, IEnumerable<RivalCompany> rivals, DateTime nowUtc,
            double playerReputation, int playerContractsWon, int nextId, DateTime nextPostUtc, DateTime nextMonthUtc,
            IEnumerable<ClientContract> open, IEnumerable<ClientContract> closed)
        {
            var market = new ContractMarket(player, nowUtc, seed, rivals, playerReputation, postStartingContracts: false)
            {
                PlayerContractsWon = playerContractsWon,
                _nextId = nextId,
                _nextPostUtc = nextPostUtc,
                _nextMonthUtc = nextMonthUtc,
            };
            market._open.AddRange(open);
            market._open.Sort((a, b) => a.BidsCloseUtc.CompareTo(b.BidsCloseUtc));
            market._closed.AddRange(closed);
            foreach (var c in market._open.Concat(market._closed))
            {
                if (c.Id >= market._nextId) market._nextId = c.Id + 1;
            }
            market.Changed(board: true);
            return market;
        }

        internal int NextId => _nextId;
        internal DateTime NextPostUtc => _nextPostUtc;
        internal DateTime NextMonthUtc => _nextMonthUtc;

        public DateTime NowUtc { get; private set; }
        public IReadOnlyList<RivalCompany> Rivals => _rivals;

        /// <summary>Contracts taking bids, soonest to close first.</summary>
        public IReadOnlyList<ClientContract> Open => _open;

        /// <summary>Every contract that has closed, newest first.</summary>
        public IReadOnlyList<ClientContract> Closed => _closed;

        /// <summary>Contracts the player has won and not finished: launches to fly, satellites in production, services running.</summary>
        public IEnumerable<ClientContract> PlayerActive => _closed.Where(c => c.WonByPlayer && c.Status == ContractStatus.Awarded);

        /// <summary>Launch contracts the player has won and still has to fly.</summary>
        public IEnumerable<ClientContract> PlayerLaunchesToFly => PlayerActive.Where(c => c.Type == ContractType.Launch);

        public double PlayerReputation { get; private set; }
        public int PlayerContractsWon { get; private set; }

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

        // ----- Player actions ---------------------------------------------------------------------

        /// <summary>Why the player can't bid this price, or null.</summary>
        public string BidProblem(ClientContract contract, double priceMillions)
        {
            if (contract.Status != ContractStatus.Open) return "Bidding has closed.";
            if (priceMillions <= 0) return "Bid a price above zero.";
            if (priceMillions > contract.BudgetMillions + 1e-9) return "The client won't pay more than its budget.";
            string capability = CapabilityProblem(contract);
            if (capability != null) return capability;
            if (contract.PlayerBidMillions == null && PlayerCommitments >= PlayerContractSlots)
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
                    int slots = FacilityCatalog.SatelliteBuildSlots(factory.WorkingLevel);
                    int used = PlayerActive.Count(c => c.Type == ContractType.SatelliteBuild) +
                               _open.Count(c => c != contract && c.Type == ContractType.SatelliteBuild && c.PlayerBidMillions != null);
                    if (used >= slots)
                        return $"Your satellite factory can work on {slots} client build{(slots == 1 ? "" : "s")} at a time, counting bids. Upgrade it in Facilities.";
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

        /// <summary>Services of a kind the player runs or has bid on.</summary>
        private int ServiceLoad(PayloadKind kind, ClientContract except = null) =>
            PlayerActive.Count(c => c.Type == ContractType.Service && c.SatelliteKind == kind) +
            _open.Count(c => c != except && c.Type == ContractType.Service && c.SatelliteKind == kind && c.PlayerBidMillions != null);

        /// <summary>Contracts the player has won and not finished, plus open bids.</summary>
        public int PlayerCommitments => PlayerActive.Count() + _open.Count(c => c.PlayerBidMillions != null);

        /// <summary>How many contracts mission control can handle at once.</summary>
        public int PlayerContractSlots =>
            Buildings.FacilityCatalog.ContractSlots(_player.Facilities.WorkingLevel(Buildings.FacilityKind.MissionControl));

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
            PlayerReputation = Math.Min(99, PlayerReputation + ReputationForSuccess);
            Changed(board: true);
        }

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
            double mean = 30.0 / ContractsPerMonth;
            return Math.Max(0.5, -Math.Log(1 - _random.NextDouble()) * mean);
        }

        private void StartMonth(DateTime monthUtc)
        {
            // Client builds stall while the satellite factory is out of service.
            if (_player.Facilities.WorkingLevel(FacilityKind.SatelliteFactory) <= 0)
            {
                foreach (var c in PlayerActive.Where(c => c.Type == ContractType.SatelliteBuild).ToList())
                {
                    c.BuildDoneUtc = c.BuildDoneUtc.AddMonths(1);
                }
            }

            // Satellites that reached the end of their life can't keep serving clients: drop the newest services first.
            foreach (var kind in new[] { PayloadKind.Communications, PayloadKind.EarthImaging })
            {
                int capacity = _player.ServiceCapacity(kind, monthUtc);
                var running = PlayerActive.Where(c => c.Type == ContractType.Service && c.SatelliteKind == kind)
                    .OrderByDescending(c => c.AwardedUtc).ToList();
                for (int i = 0; i < running.Count - capacity; i++) MissDeadline(running[i]);
            }

            if (monthUtc.Month == 1)
            {
                foreach (var r in _rivals) r.LaunchesThisYear = 0;
            }
            foreach (var r in _rivals)
            {
                int launches = Poisson(r.OwnLaunchesPerYear / 12);
                for (int i = 0; i < launches; i++)
                {
                    r.LaunchesThisYear++;
                    r.LaunchesTotal++;
                    if (_random.NextDouble() > r.Reliability)
                    {
                        r.Failures++;
                        r.Reputation = Math.Max(5, r.Reputation - 3);
                    }
                }
            }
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
            switch (contract.Type)
            {
                case ContractType.SatelliteBuild:
                {
                    if (!rival.BuildsSatellites || contract.PayloadKg > rival.SatelliteMaxKg || rival.BuildBacklog >= rival.BuildsAtOnce) return null;
                    double price = SatelliteEconomics.BuildCostMillions(contract.SatelliteKind, contract.PayloadKg) * 1.3 * rival.PriceFactor;
                    if (price * 0.92 > contract.BudgetMillions) return null;
                    return Math.Min(contract.BudgetMillions, price);
                }
                case ContractType.Service:
                    if (Array.IndexOf(rival.ServiceKinds, contract.SatelliteKind) < 0 || rival.Services.Count >= rival.ServiceCapacity) return null;
                    return Math.Min(contract.BudgetMillions, contract.BudgetMillions * 0.86 * rival.PriceFactor);
            }
            if (!rival.Launches || rival.LaunchBacklog >= rival.ContractLaunchesPerYear) return null;

            var (cheapest, _) = rival.CheapestFor(contract);
            if (cheapest != null && cheapest.PriceMillions * rival.PriceFactor * 0.92 <= contract.BudgetMillions)
            {
                vehicle = cheapest;
                return Math.Min(contract.BudgetMillions, cheapest.PriceMillions * rival.PriceFactor);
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
                bids.Add((PlayerId, _player.Name, mine, Score(mine, contract.BudgetMillions, PlayerReputation), null));
            }
            contract.BidCount = bids.Count;

            if (bids.Count == 0)
            {
                contract.Status = ContractStatus.Expired;
                Close(contract);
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

            if (winner.rival != null)
            {
                var r = winner.rival;
                r.ContractsWon++;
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
                        _player.Finances.Spend(LedgerCategory.SatelliteBuilds,
                            _player.SatelliteCostMillions(contract.SatelliteKind, contract.PayloadKg),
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
            rival.Backlog.Remove(contract);
            if (contract.Type == ContractType.Launch)
            {
                rival.LaunchesThisYear++;
                rival.LaunchesTotal++;
            }
            contract.LaunchedUtc = contract.ScheduledLaunchUtc;
            if (_random.NextDouble() <= rival.Reliability)
            {
                contract.Status = ContractStatus.Completed;
                rival.ContractRevenueMillions += contract.PriceMillions;
                rival.Reputation = Math.Min(99, rival.Reputation + 1);
            }
            else
            {
                contract.Status = ContractStatus.Failed;
                rival.Failures++;
                rival.ContractRevenueMillions += contract.AdvanceMillions;
                rival.Reputation = Math.Max(5, rival.Reputation - 8);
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
                    if (_closed[i].Status != ContractStatus.Awarded) _closed.RemoveAt(i);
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
