using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;
using SpaceCompany.Core.Rockets;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>
    /// The launch market: clients post contracts, the player and rival companies bid, the client picks a
    /// winner on price and reputation, and the winner has a few months to fly it. Rivals also fly their own
    /// missions and build (or lose) a reputation as they go.
    /// </summary>
    public sealed class ContractMarket
    {
        public const string PlayerId = "player";

        /// <summary>New contracts a month across the whole market, on average.</summary>
        public const double ContractsPerMonth = 4.5;

        /// <summary>How much a rideshare bid is worth to a client against a dedicated launch.</summary>
        public const double RideshareHandicap = 4;

        public const double ReputationForSuccess = 4;
        public const double ReputationForFailure = 12;

        private readonly Company _player;
        private readonly Random _random;
        private readonly List<RivalCompany> _rivals;
        private readonly List<LaunchContract> _open = new List<LaunchContract>();
        private readonly List<LaunchContract> _closed = new List<LaunchContract>();
        private int _nextId = 1;
        private DateTime _nextPostUtc;
        private DateTime _nextMonthUtc;

        public ContractMarket(Company player, DateTime startUtc, int seed, IEnumerable<RivalCompany> rivals, double playerReputation)
        {
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _random = new Random(seed);
            _rivals = rivals.ToList();
            NowUtc = startUtc;
            PlayerReputation = playerReputation;
            _nextMonthUtc = new DateTime(startUtc.Year, startUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);

            // Start with a board that's already busy, closing at different times.
            for (int i = 0; i < 6; i++) Post(startUtc.AddDays(-_random.Next(0, 18)));
            _nextPostUtc = startUtc.AddDays(NextGapDays());
            Version++;
        }

        public DateTime NowUtc { get; private set; }
        public IReadOnlyList<RivalCompany> Rivals => _rivals;

        /// <summary>Contracts taking bids, soonest to close first.</summary>
        public IReadOnlyList<LaunchContract> Open => _open;

        /// <summary>Every contract that has closed, newest first.</summary>
        public IReadOnlyList<LaunchContract> Closed => _closed;

        /// <summary>Contracts the player has won and still has to fly.</summary>
        public IEnumerable<LaunchContract> PlayerActive => _closed.Where(c => c.WonByPlayer && c.Status == ContractStatus.Awarded);

        public double PlayerReputation { get; private set; }
        public int PlayerContractsWon { get; private set; }

        /// <summary>Goes up whenever anything changes.</summary>
        public int Version { get; private set; }

        /// <summary>Goes up when the open contracts or the player's bids change (not on every rival launch).</summary>
        public int BoardVersion { get; private set; }

        public event Action<LaunchContract> PlayerWon;
        /// <summary>The player bid but someone else won.</summary>
        public event Action<LaunchContract> PlayerLost;
        public event Action<LaunchContract> PlayerMissedDeadline;
        public event Action<LaunchContract> Posted;

        // ----- Player actions ---------------------------------------------------------------------

        /// <summary>Why the player can't bid this price, or null.</summary>
        public string BidProblem(LaunchContract contract, double priceMillions)
        {
            if (contract.Status != ContractStatus.Open) return "Bidding has closed.";
            if (priceMillions <= 0) return "Bid a price above zero.";
            if (priceMillions > contract.BudgetMillions + 1e-9) return "The client won't pay more than its budget.";
            if (contract.PlayerBidMillions == null && PlayerCommitments >= PlayerContractSlots)
            {
                return $"Mission control can handle {PlayerContractSlots} contract{(PlayerContractSlots == 1 ? "" : "s")} at a time, " +
                       "counting bids. Upgrade it in Facilities, or withdraw a bid.";
            }
            return null;
        }

        /// <summary>Contracts the player has won and not finished, plus open bids.</summary>
        public int PlayerCommitments => PlayerActive.Count() + _open.Count(c => c.PlayerBidMillions != null);

        /// <summary>How many contracts mission control can handle at once.</summary>
        public int PlayerContractSlots =>
            Buildings.FacilityCatalog.ContractSlots(_player.Facilities.WorkingLevel(Buildings.FacilityKind.MissionControl));

        public void PlaceBid(LaunchContract contract, double priceMillions)
        {
            string problem = BidProblem(contract, priceMillions);
            if (problem != null) throw new InvalidOperationException(problem);
            contract.PlayerBidMillions = Math.Round(priceMillions, 2);
            Changed(board: true);
        }

        public void WithdrawBid(LaunchContract contract)
        {
            if (contract.Status != ContractStatus.Open || contract.PlayerBidMillions == null) return;
            contract.PlayerBidMillions = null;
            Changed(board: true);
        }

        /// <summary>The player flew a contract: the client pays the rest of the price.</summary>
        public void CompletePlayerContract(LaunchContract contract, DateTime launchUtc)
        {
            if (!contract.WonByPlayer || contract.Status != ContractStatus.Awarded)
                throw new InvalidOperationException("That contract isn't waiting for your launch.");
            contract.Status = ContractStatus.Completed;
            contract.LaunchedUtc = launchUtc;
            _player.Earn(contract.PriceMillions - contract.AdvanceMillions, LedgerCategory.LaunchServices,
                $"{contract.ClientName}: {contract.PayloadName}");
            PlayerReputation = Math.Min(99, PlayerReputation + ReputationForSuccess);
            Changed(board: true);
        }

        /// <summary>Rivals that could fly this contract and would bid on it.</summary>
        public IEnumerable<RivalCompany> InterestedRivals(LaunchContract contract) =>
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
                }
                foreach (var c in PlayerActive) if (c.LaunchByUtc < next) next = c.LaunchByUtc;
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
                    }
                    var late = PlayerActive.FirstOrDefault(c => c.LaunchByUtc == next);
                    if (late != null) MissDeadline(late);
                }
            }
            if (nowUtc > NowUtc) NowUtc = nowUtc;
        }

        private double NextGapDays()
        {
            double mean = 30.0 / ContractsPerMonth;
            return Math.Max(0.5, -Math.Log(1 - _random.NextDouble()) * mean);
        }

        private void StartMonth(DateTime monthUtc)
        {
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

        private void Post(DateTime postedUtc)
        {
            var contract = ContractGenerator.Create(_nextId++, postedUtc, _random);
            _open.Add(contract);
            _open.Sort((a, b) => a.BidsCloseUtc.CompareTo(b.BidsCloseUtc));
            Changed(board: true);
            Posted?.Invoke(contract);
        }

        /// <summary>What a rival would bid, or null if it can't or won't.</summary>
        private double? RivalBid(RivalCompany rival, LaunchContract contract, out bool rideshare, out RivalVehicle vehicle)
        {
            rideshare = false;
            vehicle = null;
            if (rival.Backlog.Count >= rival.ContractLaunchesPerYear) return null;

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

        private void Award(LaunchContract contract)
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
                contract.ScheduledLaunchUtc = contract.AwardedUtc.AddDays(Math.Min(30, windowDays / 3) + _random.NextDouble() * windowDays * 0.6);
                r.Backlog.Add(contract);
                if (contract.PlayerBidMillions != null) PlayerLost?.Invoke(contract);
            }
            else
            {
                PlayerContractsWon++;
                _player.Earn(contract.AdvanceMillions, LedgerCategory.LaunchServices, $"Advance from {contract.ClientName}");
                PlayerWon?.Invoke(contract);
            }
        }

        private void RivalFlies(RivalCompany rival, LaunchContract contract)
        {
            rival.Backlog.Remove(contract);
            rival.LaunchesThisYear++;
            rival.LaunchesTotal++;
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

        private void MissDeadline(LaunchContract contract)
        {
            contract.Status = ContractStatus.Failed;
            _player.Finances.Spend(LedgerCategory.LaunchCosts, contract.PenaltyMillions, $"Missed launch for {contract.ClientName}");
            PlayerReputation = Math.Max(5, PlayerReputation - ReputationForFailure);
            Changed(board: true);
            PlayerMissedDeadline?.Invoke(contract);
        }

        private void Close(LaunchContract contract)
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
