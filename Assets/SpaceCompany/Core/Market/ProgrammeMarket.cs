using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Research;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>
    /// The big programmes: agencies announce them on a schedule, companies bid on their lots for a few months, and the
    /// agency picks one or more winners per lot on price and reputation. Development work pays every month for years;
    /// launch lots become a run of launch contracts.
    /// </summary>
    public sealed partial class ContractMarket
    {
        /// <summary>Share of a development lot's yearly budget that its work costs the player (less with expertise).</summary>
        public const double ProgrammeWorkCostShare = 0.6;

        /// <summary>Expertise rivals bring to a lot's technologies when judged (the player's own is measured).</summary>
        public const double RivalLotExpertise = 0.5;

        /// <summary>Rivals' cost of their own programme work, as a share of their price.</summary>
        public const double RivalProgrammeCostShare = 0.72;

        /// <summary>Mastering a lot's technologies makes its work up to this much cheaper.</summary>
        public const double ProgrammeExpertiseSaving = 0.1;

        /// <summary>The lowest bid an agency takes seriously, as a share of its budget.</summary>
        public const double MinLotBidShare = 0.5;

        /// <summary>Reputation for winning a lot and for finishing development work.</summary>
        public const double ReputationForLot = 2, ReputationForFinishedLot = 5;

        /// <summary>Science each month of development work brings.</summary>
        public const double SciencePerProgrammeMonth = 3;

        /// <summary>A rival works on at most this many development lots, and flies at most this many launch lots, at once.</summary>
        public const int MaxRivalProgrammeLots = 4, MaxRivalLaunchLots = 3;

        private readonly List<Programme> _programmes = new List<Programme>();
        private readonly HashSet<int> _programmeSeries = new HashSet<int>();
        private Random _programmeRandom;

        /// <summary>Programmes announced so far, newest first.</summary>
        public IReadOnlyList<Programme> Programmes => _programmes;

        /// <summary>The month the programme schedule counts from (the game's first month).</summary>
        public DateTime ProgrammeEpochUtc { get; private set; }

        public event Action<Programme> ProgrammeAnnounced;
        public event Action<ProgrammeLot> PlayerWonLot;
        public event Action<ProgrammeLot> PlayerLostLot;
        public event Action<ProgrammeLot> PlayerFinishedLot;

        /// <summary>
        /// Programmes still to be announced; the earliest they can be; and, while it holds them back, the name of the
        /// programme whose bidding must be over first (otherwise null).
        /// </summary>
        public IEnumerable<(Programme programme, DateTime announceUtc, string waitsFor)> UpcomingProgrammes
        {
            get
            {
                foreach (var (id, _, after) in ProgrammeCatalog.ScheduleFor(Era))
                {
                    if (_programmes.Any(p => p.Id == id)) continue;
                    var when = EarliestAnnouncement(id, 0);
                    string waitsFor = null;
                    if (after != null)
                    {
                        var before = _programmes.FirstOrDefault(p => p.Id == after);
                        if (before == null || before.HasOpenLots) waitsFor = before?.Name ?? ProgrammeCatalog.Create(after, when)?.Name;
                    }
                    yield return (ProgrammeCatalog.Create(id, when), when, waitsFor);
                }
            }
        }

        /// <summary>
        /// The first month a programme could be announced: its date in the schedule, and no sooner than the month after
        /// bidding closes on the programme it waits for.
        /// </summary>
        private DateTime EarliestAnnouncement(string id, int depth)
        {
            var entry = ProgrammeCatalog.ScheduleFor(Era).FirstOrDefault(s => s.id == id);
            var when = ProgrammeEpochUtc.AddMonths(entry.months);
            if (when < NowUtc) when = _nextMonthUtc;
            if (entry.after == null || depth > 8) return when;
            var before = _programmes.FirstOrDefault(p => p.Id == entry.after);
            DateTime ready;
            if (before == null) ready = EarliestAnnouncement(entry.after, depth + 1).AddMonths(ProgrammeCatalog.BidMonths);
            else if (before.HasOpenLots) ready = before.Lots.Where(l => l.IsOpen).Max(l => l.BidsCloseUtc);
            else return when;
            // Bids are settled at the start of a month.
            var month = new DateTime(ready.Year, ready.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            if (month < ready) month = month.AddMonths(1);
            return month > when ? month : when;
        }

        private void StartProgrammes(DateTime startUtc, int seed)
        {
            _programmeRandom = new Random(seed ^ 0x5EED7A);
            ProgrammeEpochUtc = new DateTime(startUtc.Year, startUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        // ----- The player's bids ------------------------------------------------------------------------

        /// <summary>Why the player's company can't do this lot's work, or null.</summary>
        public string LotCapabilityProblem(ProgrammeLot lot)
        {
            var missing = lot.RequiredTech.Where(t => !_player.Research.Knows(t)).Select(t => TechTree.Get(t).Name).ToList();
            if (missing.Count > 0) return "Research " + string.Join(" and ", missing) + " to bid.";
            if (lot.Kind == LotKind.Development)
            {
                if (_player.Facilities.WorkingLevel(FacilityKind.SatelliteFactory) <= 0 && _player.Facilities.WorkingLevel(FacilityKind.RocketFactory) <= 0)
                    return "You need a working satellite or rocket factory to do this work.";
                return null;
            }
            if (!_player.CanFlyOwnRockets) return "Research Telemetry and range safety to fly launches for programmes.";
            double lift = (PlayerLiftKg ?? FlownLiftKg)(lot.AltitudeKm, lot.InclinationDeg);
            if (lift + 1e-6 < lot.PayloadKg)
            {
                return $"Needs a rocket that lifts {lot.PayloadKg:N0} kg to {lot.OrbitDescription}; your best lifts {lift:N0} kg. " +
                       "Design a bigger one in the Hangar.";
            }
            return null;
        }

        /// <summary>Why the player can't bid this price on a lot, or null.</summary>
        public string LotBidProblem(ProgrammeLot lot, double priceMillions)
        {
            if (lot?.Programme == null || !_programmes.Contains(lot.Programme) || !lot.IsOpen) return "Bidding has closed.";
            if (priceMillions > lot.GuideMillions + 1e-9) return "The agency won't pay more than its budget.";
            if (priceMillions < lot.GuideMillions * MinLotBidShare - 1e-9)
                return $"The agency won't believe a bid under {MinLotBidShare * 100:0}% of its budget.";
            string capability = LotCapabilityProblem(lot);
            if (capability != null) return capability;
            if (lot.PlayerBidMillions == null && PlayerCommitments >= PlayerContractSlots)
            {
                return $"Mission control can handle {PlayerContractSlots} contract{(PlayerContractSlots == 1 ? "" : "s")} at a time " +
                       "(a programme lot counts as one). Upgrade it in Facilities, or withdraw a bid.";
            }
            return null;
        }

        public void PlaceLotBid(ProgrammeLot lot, double priceMillions)
        {
            string problem = LotBidProblem(lot, priceMillions);
            if (problem != null) throw new InvalidOperationException(problem);
            lot.PlayerBidMillions = Math.Round(priceMillions, 1);
            Changed(board: true);
        }

        public void WithdrawLotBid(ProgrammeLot lot)
        {
            if (lot == null || !lot.IsOpen || lot.PlayerBidMillions == null) return;
            lot.PlayerBidMillions = null;
            Changed(board: true);
        }

        /// <summary>Open lots the player has bid on, and development work it is doing: each takes a contract slot.</summary>
        private int PlayerProgrammeCommitments =>
            _programmes.SelectMany(p => p.Lots).Count(l =>
                (l.IsOpen && l.PlayerBidMillions != null) ||
                (l.Kind == LotKind.Development && l.Awards.Any(a => a.IsPlayer && !a.Finished)));

        /// <summary>
        /// What a month of the player's development work on a lot costs: a share of the agency's budget, a little less the
        /// better the company knows the lot's technologies.
        /// </summary>
        public double PlayerLotMonthlyCostMillions(ProgrammeLot lot)
        {
            if (lot.Kind != LotKind.Development) return 0;
            double expertise = lot.RequiredTech.Count == 0 ? 0 : lot.RequiredTech.Average(t => _player.Research.ExpertiseOf(t));
            return lot.GuideMillions / 12 * ProgrammeWorkCostShare * (1 - ProgrammeExpertiseSaving * expertise);
        }

        /// <summary>True for one launch of a programme's run of flights.</summary>
        public bool IsProgrammeFlight(ClientContract c) => c.SeriesId != 0 && _programmeSeries.Contains(c.SeriesId);

        /// <summary>The programme lot a flight belongs to, or null.</summary>
        public ProgrammeLot LotOfFlight(ClientContract c) =>
            IsProgrammeFlight(c) ? _programmes.SelectMany(p => p.Lots).FirstOrDefault(l => l.Awards.Any(a => a.SeriesId == c.SeriesId)) : null;

        /// <summary>Flights of a launch lot's run: flown, lost, and still to fly.</summary>
        public (int flown, int failed, int toFly) FlightsOf(LotAward award)
        {
            if (award == null || award.SeriesId == 0) return (0, 0, 0);
            var flights = _closed.Where(c => c.SeriesId == award.SeriesId).ToList();
            return (flights.Count(c => c.Status == ContractStatus.Completed), flights.Count(c => c.Status == ContractStatus.Failed),
                flights.Count(c => c.Status == ContractStatus.Awarded));
        }

        // ----- Time ------------------------------------------------------------------------------------

        /// <summary>
        /// Rivals learn what the years bring them, bidding closes on lots that are due, programmes waiting for that are
        /// announced, and a month of development work is paid.
        /// </summary>
        private void ProgrammeMonth(DateTime monthUtc)
        {
            LearnRivalTech(monthUtc);

            foreach (var lot in _programmes.SelectMany(p => p.Lots).ToList())
            {
                if (lot.IsOpen && lot.BidsCloseUtc <= monthUtc) AwardLot(lot, monthUtc);
            }

            AnnounceProgrammes(monthUtc);

            foreach (var programme in _programmes)
            {
                foreach (var lot in programme.Lots)
                {
                    foreach (var award in lot.Awards)
                    {
                        if (award.Finished || award.StartUtc >= monthUtc) continue;
                        if (lot.Kind == LotKind.Development) WorkMonth(lot, award, monthUtc);
                        else if (FlightsOf(award).toFly == 0) award.Finished = true;
                    }
                }
            }
        }

        private void AnnounceProgrammes(DateTime nowUtc)
        {
            foreach (var (id, months, after) in ProgrammeCatalog.ScheduleFor(Era))
            {
                if (ProgrammeEpochUtc.AddMonths(months) > nowUtc || _programmes.Any(p => p.Id == id)) continue;
                if (after != null)
                {
                    // Waits until bidding on the programme before it is over.
                    var before = _programmes.FirstOrDefault(p => p.Id == after);
                    if (before == null || before.HasOpenLots) continue;
                }
                var programme = ProgrammeCatalog.Create(id, nowUtc);
                if (programme == null) continue;
                _programmes.Insert(0, programme);
                Changed(board: true);
                ProgrammeAnnounced?.Invoke(programme);
            }
        }

        /// <summary>What rivals have learnt by now from <see cref="RivalCatalog.LaterTech"/> (safe to call again).</summary>
        private void LearnRivalTech(DateTime nowUtc)
        {
            foreach (var (rivalId, months, tech) in RivalCatalog.LaterTechFor(Era))
            {
                if (ProgrammeEpochUtc.AddMonths(months) > nowUtc) continue;
                var rival = _rivals.FirstOrDefault(r => r.Id == rivalId);
                if (rival == null) continue;
                foreach (var t in tech)
                {
                    if (!rival.KnownTech.Contains(t)) rival.KnownTech.Add(t);
                }
            }
        }

        /// <summary>Rivals that could do a lot's work and have room for it (they will bid when bids close).</summary>
        public IEnumerable<RivalCompany> RivalsAbleToBid(ProgrammeLot lot) => _rivals.Where(r => RivalCanDo(r, lot, out _));

        /// <summary>
        /// Whether a rival knows the lot's technologies, has the factory or rocket for it and room for more programme work.
        /// <paramref name="floorMillions"/> is the least it would take for a launch (0 for development work).
        /// </summary>
        private bool RivalCanDo(RivalCompany rival, ProgrammeLot lot, out double floorMillions)
        {
            floorMillions = 0;
            if (lot.RequiredTech.Any(t => !rival.KnownTech.Contains(t))) return false;
            int running = _programmes.SelectMany(p => p.Lots).Where(l => l.Kind == lot.Kind).SelectMany(l => l.Awards)
                .Count(a => a.CompanyId == rival.Id && !a.Finished);
            if (running >= (lot.Kind == LotKind.Development ? MaxRivalProgrammeLots : MaxRivalLaunchLots)) return false;
            if (lot.Kind == LotKind.Development)
                return rival.Buildings.ContainsKey(FacilityKind.SatelliteFactory) || rival.Buildings.ContainsKey(FacilityKind.RocketFactory);
            if (!rival.Launches) return false;
            var (vehicle, _) = rival.CheapestFor(lot.PayloadKg, lot.AltitudeKm, lot.InclinationDeg);
            if (vehicle == null) return false;
            // Programme flights get extra care: never much under the rocket's usual price.
            floorMillions = vehicle.PriceMillions * rival.PriceFactor * 1.1;
            return floorMillions <= lot.GuideMillions;
        }

        /// <summary>What a rival bids on a lot, or null if it can't do the work.</summary>
        private double? RivalLotBid(RivalCompany rival, ProgrammeLot lot)
        {
            if (!RivalCanDo(rival, lot, out double floor)) return null;
            double price = Math.Max(floor, lot.GuideMillions * (0.8 + 0.15 * _programmeRandom.NextDouble()) * rival.PriceFactor);
            return Math.Round(Math.Min(lot.GuideMillions, price), 1);
        }

        private void AwardLot(ProgrammeLot lot, DateTime nowUtc)
        {
            var bids = new List<(string id, string name, double price, double score, RivalCompany rival)>();
            foreach (var rival in _rivals)
            {
                double? price = RivalLotBid(rival, lot);
                if (price != null)
                    bids.Add((rival.Id, rival.Name, price.Value, LotScore(price.Value, lot, rival.Reputation, RivalLotExpertise), rival));
            }
            if (lot.PlayerBidMillions is double mine)
            {
                bids.Add((PlayerId, _player.Name, mine,
                    LotScore(mine, lot, BidReputation, PlayerLotExpertise(lot)) * _player.Facilities.BidScoreMultiplier, null));
            }
            lot.BidCount = bids.Count;
            if (bids.Count == 0)
            {
                // Nobody can do it yet: the agency asks again in a year, then gives up.
                if (lot.Retries < ProgrammeCatalog.MaxRetries)
                {
                    lot.Retries++;
                    lot.BidsCloseUtc = nowUtc.AddMonths(ProgrammeCatalog.RetryMonths);
                }
                else
                {
                    lot.Abandoned = true;
                }
                Changed(board: true);
                return;
            }

            var winners = bids.OrderBy(b => b.score).ThenBy(_ => _programmeRandom.Next()).Take(lot.Winners).ToList();
            foreach (var w in winners)
            {
                var award = new LotAward(w.id, w.name, w.price, nowUtc, nowUtc.AddYears(lot.Years));
                lot.Awards.Add(award);
                if (lot.Kind == LotKind.Launches) CreateFlights(lot, award, w.rival, nowUtc);
                if (w.rival != null)
                {
                    w.rival.ContractsWon++;
                }
                else
                {
                    PlayerContractsWon++;
                    PlayerReputation = Math.Min(99, PlayerReputation + ReputationForLot);
                }
            }
            Changed(board: true);
            if (lot.PlayerBidMillions != null)
            {
                if (lot.PlayerAward != null) PlayerWonLot?.Invoke(lot);
                else PlayerLostLot?.Invoke(lot);
            }
        }

        /// <summary>
        /// How an agency ranks a bid on a lot (lower wins): price against its budget, then track record, then how well the
        /// company knows the lot's technologies. Agencies want more than one supplier, so reputation counts for less here than
        /// on ordinary contracts: a newcomer at reputation 25 beats a reputation-95 giant by bidding about a sixth less.
        /// </summary>
        public static double LotScore(double bidMillions, ProgrammeLot lot, double reputation, double expertise) =>
            bidMillions / lot.GuideMillions * (1.1 - 0.2 * reputation / 100) * (1 - 0.08 * Math.Max(0, Math.Min(1, expertise)));

        /// <summary>How well the player knows a lot's technologies, 0 to 1 (0 for launch lots).</summary>
        public double PlayerLotExpertise(ProgrammeLot lot) =>
            lot.RequiredTech.Count == 0 ? 0 : lot.RequiredTech.Average(t => _player.Research.ExpertiseOf(t));

        /// <summary>
        /// The highest bid that would rank ahead of the rivals' likely bids, or null when no rival can bid (or the lot is
        /// shut). A guide for the player, from what rivals usually ask; their real bids vary a little.
        /// </summary>
        public double? LotWinningBidEstimate(ProgrammeLot lot)
        {
            if (lot == null || !lot.IsOpen) return null;
            var scores = new List<double>();
            foreach (var rival in _rivals)
            {
                if (!RivalCanDo(rival, lot, out double floor)) continue;
                double typical = Math.Max(floor, lot.GuideMillions * 0.875 * rival.PriceFactor);
                scores.Add(LotScore(Math.Min(lot.GuideMillions, typical), lot, rival.Reputation, RivalLotExpertise));
            }
            if (scores.Count < lot.Winners) return null;
            scores.Sort();
            double toBeat = scores[lot.Winners - 1];
            double perBudget = LotScore(lot.GuideMillions, lot, BidReputation, PlayerLotExpertise(lot)) * _player.Facilities.BidScoreMultiplier;
            return Math.Round(lot.GuideMillions * toBeat / perBudget * 0.99, 1);
        }

        /// <summary>A won launch lot becomes one launch contract per flight, a few months apart, with the advances paid now.</summary>
        private void CreateFlights(ProgrammeLot lot, LotAward award, RivalCompany rival, DateTime nowUtc)
        {
            var programme = lot.Programme;
            award.SeriesId = _nextId++;
            _programmeSeries.Add(award.SeriesId);
            int n = lot.Flights, interval = lot.FlightIntervalMonths;
            var flights = new List<ClientContract>();
            for (int k = 1; k <= n; k++)
            {
                var c = ClientContract.Restore(_nextId++, programme.Agency, programme.Country, ClientKind.Government,
                    $"{lot.PayloadType} {k}", lot.PayloadType, lot.PayloadKg, lot.OrbitName, lot.AltitudeKm, lot.InclinationDeg,
                    lot.GuideMillions, programme.AnnouncedUtc, nowUtc, k * interval, ContractType.Launch, PayloadKind.Customer, 0);
                c.SeriesId = award.SeriesId;
                c.SeriesIndex = k;
                c.SeriesCount = n;
                c.Status = ContractStatus.Awarded;
                c.WinnerId = award.CompanyId;
                c.WinnerName = award.CompanyName;
                c.PriceMillions = award.PriceMillions;
                c.AwardedUtc = nowUtc;
                c.LaunchByUtc = nowUtc.AddMonths(k * interval);
                c.BidCount = lot.BidCount;
                if (rival != null)
                {
                    c.ScheduledLaunchUtc = c.LaunchByUtc.AddDays(-5 - _programmeRandom.NextDouble() * interval * 30.4 * 0.6);
                    rival.Backlog.Add(c);
                }
                flights.Add(c);
            }
            for (int i = flights.Count - 1; i >= 0; i--) _closed.Insert(0, flights[i]);
            double advance = flights.Sum(c => c.AdvanceMillions);
            if (rival != null)
            {
                rival.Books.Advance(nowUtc);
                rival.Books.Earn(LedgerCategory.LaunchServices, advance, $"Advance from {programme.Agency}");
            }
            else
            {
                _player.Earn(advance, LedgerCategory.LaunchServices, $"Advance from {programme.Agency} for {n} {lot.Name.ToLowerInvariant()}");
            }
        }

        /// <summary>A month of development work: the agency pays, the work costs, and the team learns.</summary>
        private void WorkMonth(ProgrammeLot lot, LotAward award, DateTime monthUtc)
        {
            var programme = lot.Programme;
            double pay = award.PriceMillions / 12;
            if (award.IsPlayer)
            {
                if (_player.Facilities.WorkingLevel(FacilityKind.SatelliteFactory) <= 0 && _player.Facilities.WorkingLevel(FacilityKind.RocketFactory) <= 0)
                {
                    // No working factory: the work stops, and so does the money. The end date slips a month.
                    award.MonthsPaused++;
                    award.EndUtc = award.EndUtc.AddMonths(1);
                    return;
                }
                _player.Earn(pay, LedgerCategory.ProgrammeRevenue, $"{lot.Name} for {programme.Name}");
                _player.Finances.Spend(LedgerCategory.ProgrammeWork, PlayerLotMonthlyCostMillions(lot), $"{lot.Name} for {programme.Name}");
                foreach (var tech in lot.RequiredTech) _player.Research.Practise(tech, 1);
                _player.Research.AddScience(SciencePerProgrammeMonth);
            }
            else
            {
                var rival = RivalById(award.CompanyId);
                if (rival?.Books != null)
                {
                    rival.Books.Earn(LedgerCategory.ProgrammeRevenue, pay, $"{lot.Name} for {programme.Name}");
                    rival.Books.Spend(LedgerCategory.ProgrammeWork, pay * RivalProgrammeCostShare, $"{lot.Name} for {programme.Name}");
                    rival.ContractRevenueMillions += pay;
                }
            }
            award.MonthsPaid++;
            if (award.MonthsPaid >= lot.Years * 12)
            {
                award.Finished = true;
                award.EndUtc = monthUtc;
                if (award.IsPlayer)
                {
                    PlayerReputation = Math.Min(99, PlayerReputation + ReputationForFinishedLot);
                    PlayerFinishedLot?.Invoke(lot);
                }
            }
            Changed(board: false);
        }

        /// <summary>A company the player bought: its programme work becomes the player's.</summary>
        private int TakeOverProgrammeWork(RivalCompany rival)
        {
            int taken = 0;
            foreach (var award in _programmes.SelectMany(p => p.Lots).SelectMany(l => l.Awards))
            {
                if (award.CompanyId != rival.Id) continue;
                award.CompanyId = PlayerId;
                award.CompanyName = _player.Name;
                if (!award.Finished && award.SeriesId == 0) taken++;
            }
            return taken;
        }

        // ----- Saved games ---------------------------------------------------------------------------------

        /// <summary>Puts back the programme schedule and the programmes announced so far (oldest first).</summary>
        internal void RestoreProgrammes(DateTime epochUtc, IEnumerable<Programme> programmes)
        {
            ProgrammeEpochUtc = epochUtc;
            LearnRivalTech(NowUtc);
            _programmes.Clear();
            foreach (var p in programmes) _programmes.Insert(0, p);
            _programmeSeries.Clear();
            foreach (var award in _programmes.SelectMany(p => p.Lots).SelectMany(l => l.Awards))
            {
                if (award.SeriesId == 0) continue;
                _programmeSeries.Add(award.SeriesId);
                if (award.SeriesId >= _nextId) _nextId = award.SeriesId + 1;
            }
            Changed(board: true);
        }
    }
}
