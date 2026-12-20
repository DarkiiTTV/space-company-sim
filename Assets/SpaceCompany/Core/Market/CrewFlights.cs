using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Business;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Rockets;

using SpaceCompany.Core.World;

namespace SpaceCompany.Core.Market
{
    using Math = System.Math;

    /// <summary>The kinds of crewed flight the company can sell seats on.</summary>
    public enum CrewMission
    {
        /// <summary>Up past 100 km and straight back down: a few minutes of weightlessness.</summary>
        Suborbital,
        /// <summary>A few days circling the Earth in the company's capsule.</summary>
        Orbital,
        /// <summary>Dock with a space station and stay two weeks.</summary>
        StationVisit,
    }

    /// <summary>One kind of crewed flight: its capsule, where it goes and what a seat is worth.</summary>
    public sealed class CrewMissionInfo
    {
        public CrewMissionInfo(CrewMission mission, string name, string summary, int seats, double capsuleKg, double altitudeKm,
            double? inclinationDeg, double referenceTicketMillions, double marketSeatsPerMonth, double operationsMillions, double missionDays,
            params string[] techs)
        {
            Mission = mission;
            Name = name;
            Summary = summary;
            Seats = seats;
            CapsuleKg = capsuleKg;
            AltitudeKm = altitudeKm;
            InclinationDeg = inclinationDeg;
            ReferenceTicketMillions = referenceTicketMillions;
            MarketSeatsPerMonth = marketSeatsPerMonth;
            OperationsMillions = operationsMillions;
            MissionDays = missionDays;
            Techs = techs;
        }

        public CrewMission Mission { get; }
        public string Name { get; }
        public string Summary { get; }

        /// <summary>Passengers the capsule carries.</summary>
        public int Seats { get; }

        /// <summary>The capsule with its passengers (or ballast, on a test flight): the rocket's payload.</summary>
        public double CapsuleKg { get; }

        /// <summary>The orbit's altitude, or for a hop, its highest point.</summary>
        public double AltitudeKm { get; }

        /// <summary>A fixed inclination (a station's), or null for the lowest the site can launch into.</summary>
        public double? InclinationDeg { get; }

        /// <summary>What a seat usually sells for in the real world, in millions of dollars.</summary>
        public double ReferenceTicketMillions { get; }

        /// <summary>Seats the whole market buys in a month at the reference price, in the game's first year.</summary>
        public double MarketSeatsPerMonth { get; }

        /// <summary>
        /// Everything but the rocket, per flight: refurbishing the capsule, training the passengers, mission control and the
        /// recovery ship (and for a station visit, the station's fee).
        /// </summary>
        public double OperationsMillions { get; }

        /// <summary>Days from launch to landing (0 for a hop of a few minutes).</summary>
        public double MissionDays { get; }

        /// <summary>Know-how needed to sell this flight.</summary>
        public IReadOnlyList<string> Techs { get; }

        public bool IsSuborbital => Mission == CrewMission.Suborbital;
    }

    /// <summary>
    /// The crewed flights on offer. Ticket prices follow what people pay today (2026): about $750,000 for a suborbital seat
    /// (Virgin Galactic's price), about $55M for a few days in orbit and about $70M for two weeks on a station (Axiom).
    /// </summary>
    public static class CrewMissions
    {
        public static readonly CrewMissionInfo Suborbital = new CrewMissionInfo(CrewMission.Suborbital, "Suborbital hop",
            "Six passengers ride a capsule up past 100 km for a few minutes of weightlessness and the view, then float down under parachutes.",
            6, 4_500, 107, null, 0.75, 5, 0.5, 0, Tech.SuborbitalCapsule);

        public static readonly CrewMissionInfo Orbital = new CrewMissionInfo(CrewMission.Orbital, "Orbital trip",
            "Four passengers spend three days circling the Earth in your capsule, then splash down.",
            4, 11_000, 550, null, 55, 0.4, 25, 3, Tech.CrewCapsule);

        public static readonly CrewMissionInfo StationVisit = new CrewMissionInfo(CrewMission.StationVisit, "Station visit",
            "Four passengers dock with a space station and live aboard for two weeks (the station's fee is in the flight's costs).",
            4, 12_000, 420, 51.6, 70, 0.4, 40, 14, Tech.CrewCapsule, Tech.AutonomousDocking);

        public static readonly IReadOnlyList<CrewMissionInfo> All = new[] { Suborbital, Orbital, StationVisit };

        public static CrewMissionInfo Get(CrewMission mission) => All.First(m => m.Mission == mission);
    }

    /// <summary>Seats on sale for one kind of crewed flight: the price the player set and the people waiting to fly.</summary>
    public sealed class CrewSales
    {
        public CrewSales(CrewMissionInfo info)
        {
            Info = info;
            TicketMillions = info.ReferenceTicketMillions;
        }

        public CrewMissionInfo Info { get; }
        public CrewMission Mission => Info.Mission;

        /// <summary>What the company charges for a seat, in millions of dollars.</summary>
        public double TicketMillions { get; internal set; }

        /// <summary>People who have signed up and are waiting for a seat (fractions are people still making up their minds).</summary>
        public double WaitingList { get; internal set; }

        /// <summary>Crewed flights of this kind so far (test flights not counted).</summary>
        public int Flights { get; internal set; }

        /// <summary>Passengers flown so far.</summary>
        public int Passengers { get; internal set; }

        /// <summary>Whole people ready to fly now.</summary>
        public int Ready => (int)Math.Floor(WaitingList + 1e-9);

        /// <summary>
        /// Deposits the people on the waiting list have paid (a space tourism company takes them at sign-up). They are
        /// already in the books; a passenger who flies pays the rest, one who gives up gets theirs back.
        /// </summary>
        public double DepositsMillions { get; internal set; }

        /// <summary>The deposit each person on the list has paid, on average.</summary>
        public double DepositPerPerson => WaitingList > 1e-9 ? DepositsMillions / WaitingList : 0;
    }

    /// <summary>How a crewed flight went, decided at launch and told when the capsule comes home (or doesn't).</summary>
    public sealed class CrewFlightResult
    {
        public CrewFlightResult(CrewMissionInfo info, int passengers, double ticketMillions, bool test, bool reachedSpace, bool crewSafe)
        {
            Info = info;
            Passengers = passengers;
            TicketMillions = ticketMillions;
            Test = test;
            ReachedSpace = reachedSpace;
            CrewSafe = crewSafe;
        }

        public CrewMissionInfo Info { get; }
        public int Passengers { get; }
        public double TicketMillions { get; }

        /// <summary>An uncrewed test flight of the capsule.</summary>
        public bool Test { get; }

        /// <summary>The rocket did its job.</summary>
        public bool ReachedSpace { get; }

        /// <summary>Everyone aboard came home (true for a test flight, which has no one aboard).</summary>
        public bool CrewSafe { get; }

        /// <summary>The rocket failed and the launch escape system pulled the capsule clear.</summary>
        public bool Aborted => !ReachedSpace && CrewSafe && !Test;

        /// <summary>Tickets paid: only for a flight that got there.</summary>
        public double RevenueMillions => ReachedSpace && !Test ? Passengers * TicketMillions : 0;
    }

    /// <summary>
    /// Crewed flights: the player sells seats on tourist hops, trips to orbit and station visits. People sign up each month,
    /// more of them when the ticket is cheap, the company well known and its record clean; rivals flying the same trips take
    /// part of the market. Crews fly only on the company's own human-rated rockets. A rocket failure with people aboard sets
    /// off the launch escape system; if that fails too, the crew is lost, the company is grounded and its name suffers badly.
    /// </summary>
    public sealed partial class ContractMarket
    {
        /// <summary>How strongly buyers react to price: twice the price means about a third of the buyers.</summary>
        public const double CrewPriceElasticity = 1.6;

        /// <summary>Share of the waiting list that gives up each month.</summary>
        public const double CrewDropOutPerMonth = 0.03;

        /// <summary>The market for crewed flights grows this much a year as prices come down and word gets around.</summary>
        public const double CrewMarketGrowthPerYear = 0.06;

        /// <summary>Each rival selling the same trip takes this much weight in the market against the player's 1.</summary>
        public const double CrewRivalWeight = 0.6;

        /// <summary>Ticket prices the player may set, as multiples of the going price.</summary>
        public const double MinTicketShare = 0.3, MaxTicketShare = 3;

        /// <summary>A rocket is human-rated after this many flights of its design, with a failure chance no higher than this.</summary>
        public const int HumanRatingFlights = 3;
        public const double HumanRatingMaxFailure = 0.04;

        /// <summary>Chance the launch escape system saves the crew when the rocket fails, before research.</summary>
        public const double AbortSurvival = 0.9;

        /// <summary>Reputation for a crewed flight that comes home, one where the crew had to escape, and a crew lost.</summary>
        public const double ReputationForCrewFlight = 2, ReputationForCrewAbort = 6, ReputationForCrewLoss = 25;

        /// <summary>Months the company may not fly people after losing a crew.</summary>
        public const int CrewGroundingMonths = 12;

        /// <summary>Public confidence after an abort and after a crew is lost; it comes back by this much a month.</summary>
        public const double ConfidenceAfterAbort = 0.8, ConfidenceAfterLoss = 0.25, ConfidenceRecoveryPerMonth = 0.04;

        private readonly Dictionary<CrewMission, CrewSales> _crew = CrewMissions.All.ToDictionary(m => m.Mission, m => new CrewSales(m));

        /// <summary>The seats on sale for each kind of crewed flight.</summary>
        public IEnumerable<CrewSales> CrewSales => CrewMissions.All.Select(m => _crew[m.Mission]);

        public CrewSales CrewSalesFor(CrewMission mission) => _crew[mission];

        /// <summary>How much the public trusts the company's crewed flights, 0 to 1 (1 until something goes wrong).</summary>
        public double CrewConfidence { get; internal set; } = 1;

        /// <summary>After a crew is lost: no crewed flights until then.</summary>
        public DateTime? CrewGroundedUntilUtc { get; internal set; }

        /// <summary>People the company has lost on its flights.</summary>
        public int CrewLost { get; internal set; }

        public bool CrewGrounded => CrewGroundedUntilUtc.HasValue && NowUtc < CrewGroundedUntilUtc.Value;

        /// <summary>Raised when the waiting lists change a lot (each month, after a flight).</summary>
        public int CrewVersion { get; private set; }

        /// <summary>The company knows how to build the capsule (and dock it, for station visits).</summary>
        public bool CanSellCrew(CrewMission mission) => !BeforeSpaceTourism && CrewMissions.Get(mission).Techs.All(_player.Research.Knows);

        /// <summary>In a space-race game, nobody buys a ticket to space before the first paying tourist flies.</summary>
        public bool BeforeSpaceTourism => Era == GameEra.SpaceRace && NowUtc.Year < Eras.SpaceTourismYear;

        /// <summary>Know-how still missing for a kind of crewed flight.</summary>
        public IEnumerable<string> MissingCrewTech(CrewMission mission) => CrewMissions.Get(mission).Techs.Where(t => !_player.Research.Knows(t));

        /// <summary>Rivals flying paying passengers on the same kind of trip.</summary>
        public IEnumerable<RivalCompany> CrewRivals(CrewMission mission) =>
            _rivals.Where(r => CrewMissions.Get(mission).Techs.All(r.KnownTech.Contains));

        /// <summary>Sets a ticket price, kept within reason of the going price.</summary>
        public void SetTicketPrice(CrewMission mission, double millions)
        {
            var sales = _crew[mission];
            double reference = sales.Info.ReferenceTicketMillions;
            double clamped = Math.Max(reference * MinTicketShare, Math.Min(reference * MaxTicketShare, millions));
            if (Math.Abs(clamped - sales.TicketMillions) < 1e-9) return;
            sales.TicketMillions = clamped;
            CrewVersion++;
            Changed(board: false);
        }

        /// <summary>The player's share of buyers against rivals flying the same trip.</summary>
        public double CrewMarketShare(CrewMission mission) => 1 / (1 + CrewRivalWeight * CrewRivals(mission).Count());

        /// <summary>People expected to sign up in a month at the current price (0 while the company can't sell the trip).</summary>
        public double CrewSignUpsPerMonth(CrewMission mission)
        {
            if (!CanSellCrew(mission)) return 0;
            var sales = _crew[mission];
            // Counted from 2027 (the modern start); in a space-race game the market is smaller before then.
            double years = (NowUtc - Company.DefaultStartUtc).TotalDays / 365.25;
            if (Era == GameEra.Modern) years = Math.Max(0, years);
            double market = sales.Info.MarketSeatsPerMonth * Math.Pow(1 + CrewMarketGrowthPerYear, years);
            double price = Math.Pow(sales.Info.ReferenceTicketMillions / sales.TicketMillions, CrewPriceElasticity);
            double reputation = 0.5 + PlayerReputation / 100;
            return market * price * reputation * CrewConfidence * CrewMarketShare(mission) * _player.StaffCrewDemandFactor *
                   _player.FocusInfo.CrewDemandMultiplier;
        }

        /// <summary>Months of sign-ups already waiting when a new game starts, for a company that flies people from day one.</summary>
        public const double StartingWaitMonths = 3;

        /// <summary>A company that can already fly people (a real company's start) has people waiting on day one.</summary>
        private void OpenCrewSales()
        {
            foreach (var sales in _crew.Values) sales.WaitingList = StartingWaitMonths * CrewSignUpsPerMonth(sales.Mission);
        }

        /// <summary>Share of the ticket people pay when they sign up (only a space tourism company asks for one).</summary>
        public double CrewDepositShare => _player.FocusInfo.CrewDepositShare;

        /// <summary>The month's sign-ups and drop-outs; public confidence slowly comes back.</summary>
        private void StepCrew(DateTime monthUtc)
        {
            double deposits = 0, refunds = 0;
            foreach (var sales in _crew.Values)
            {
                double signUps = CrewSignUpsPerMonth(sales.Mission);
                if (signUps <= 0 && sales.WaitingList <= 0) continue;
                // Those who give up get their deposit back; new names on the list pay theirs.
                double refund = sales.DepositsMillions * CrewDropOutPerMonth;
                double deposit = signUps * sales.TicketMillions * CrewDepositShare;
                sales.WaitingList = sales.WaitingList * (1 - CrewDropOutPerMonth) + signUps;
                sales.DepositsMillions = Math.Max(0, sales.DepositsMillions - refund + deposit);
                deposits += deposit;
                refunds += refund;
            }
            if (deposits > 1e-6) _player.Earn(deposits, LedgerCategory.CrewFlights, "Ticket deposits from new sign-ups");
            if (refunds > 1e-6) _player.Spend(refunds, LedgerCategory.CrewFlights, "Deposits refunded to people who gave up");
            CrewConfidence = Math.Min(1, CrewConfidence + ConfidenceRecoveryPerMonth);
            CrewVersion++;
        }

        /// <summary>Whether a rocket may fly people: the company's own, flown enough and safe enough.</summary>
        public string HumanRatingProblem(RocketBlueprint rocket)
        {
            if (rocket == null) return "Pick a rocket.";
            if (rocket.IsHired) return "Crews fly on your own rockets: pick one of your designs.";
            int flights = _player.FlightsOf(rocket);
            if (flights < HumanRatingFlights)
            {
                int more = HumanRatingFlights - flights;
                return $"{rocket.Name} isn't human-rated yet: fly it {more} more time{(more == 1 ? "" : "s")} without people " +
                       "(a test flight of the capsule counts).";
            }
            double failure = _player.FailureChance(rocket);
            if (failure > HumanRatingMaxFailure)
            {
                return $"{rocket.Name} fails {failure * 100:0.0}% of the time; people may fly only below {HumanRatingMaxFailure * 100:0}%. " +
                       "Fly it more, or improve quality in Facilities and Research.";
            }
            return null;
        }

        public bool IsHumanRated(RocketBlueprint rocket) => HumanRatingProblem(rocket) == null;

        /// <summary>Why a crewed flight (or a test flight of the capsule) can't go on this rocket now, or null.</summary>
        public string CrewFlightProblem(CrewMission mission, RocketBlueprint rocket, bool test)
        {
            if (BeforeSpaceTourism && !test)
                return $"Nobody sells seats to space yet: the first paying passengers fly around {Eras.SpaceTourismYear}. Test flights of your capsule are fine.";
            if (!CrewMissions.Get(mission).Techs.All(_player.Research.Knows))
            {
                var missing = MissingCrewTech(mission).Select(t => TechTree.Get(t)?.Name ?? t);
                return $"Research {string.Join(" and ", missing)} first.";
            }
            if (rocket != null && rocket.IsHired) return "Crews and capsules fly on your own rockets: pick one of your designs.";
            string grounded = GroundingProblem(rocket);
            if (grounded != null) return grounded;
            if (test) return null;
            if (CrewGrounded) return $"Grounded after losing a crew: no one may fly until {CrewGroundedUntilUtc.Value:MMMM yyyy}.";
            string rating = HumanRatingProblem(rocket);
            if (rating != null) return rating;
            if (mission != CrewMission.Suborbital && _player.Commander == null)
                return "Orbital flights need one of your own astronauts in command: hire one in Staff.";
            if (_crew[mission].Ready < 1) return "No one is waiting for a seat yet: people sign up at the start of each month.";
            return null;
        }

        /// <summary>Passengers the next flight would take: as many as are waiting, up to the seats.</summary>
        public int PassengersForNextFlight(CrewMission mission) => Math.Min(CrewMissions.Get(mission).Seats, _crew[mission].Ready);

        /// <summary>Chance the launch escape system saves the crew of a failing rocket (better with fault-tolerant avionics).</summary>
        public double CrewAbortSurvival =>
            1 - (1 - AbortSurvival) * _player.Research.Effect(Tech.FaultTolerantAvionics, 0.5) * _player.StaffCrewSafetyFactor;

        /// <summary>
        /// Books a crewed flight that has just launched (the rocket's own costs are booked with the launch): the passengers pay
        /// if it gets there, and its reputation and the waiting lists move with how it went.
        /// </summary>
        /// <param name="outcome">How the rocket did.</param>
        /// <param name="escapeRoll">A number from 0 to 1 that decides whether the launch escape works if the rocket fails.</param>
        public CrewFlightResult FlyCrew(CrewMission mission, LaunchOutcome outcome, bool test, DateTime launchUtc, double escapeRoll)
        {
            var sales = _crew[mission];
            int passengers = test ? 0 : PassengersForNextFlight(mission);
            bool reached = outcome == null || outcome.Succeeded;
            bool safe = reached || test || escapeRoll < CrewAbortSurvival;
            var result = new CrewFlightResult(sales.Info, passengers, sales.TicketMillions, test, reached, safe);
            var commander = mission != CrewMission.Suborbital && !test ? _player.Commander : null;

            if (test)
            {
                RecordOwnLaunch(reached);
            }
            else
            {
                // The passengers' deposits are already in the books: the flight brings in the rest of their tickets.
                double deposits = Math.Min(sales.DepositsMillions, passengers * sales.DepositPerPerson);
                sales.WaitingList = Math.Max(0, sales.WaitingList - passengers);
                if (reached)
                {
                    sales.Flights++;
                    sales.Passengers += passengers;
                    sales.DepositsMillions -= deposits;
                    double due = result.RevenueMillions - deposits;
                    if (due > 1e-9)
                    {
                        _player.Earn(due, LedgerCategory.CrewFlights,
                            $"{sales.Info.Name}: {passengers} passenger{(passengers == 1 ? "" : "s")}" + (deposits > 1e-6 ? " (less deposits)" : ""));
                    }
                    PlayerReputation = Math.Min(99, PlayerReputation + ReputationForCrewFlight);
                    if (commander != null) _player.CommanderFlew(commander);
                }
                else if (safe)
                {
                    // Everyone got home, but nobody forgets watching the rocket go: some people on the lists change their minds.
                    PlayerReputation = Math.Max(5, PlayerReputation - ReputationForCrewAbort);
                    CrewConfidence *= ConfidenceAfterAbort;
                    foreach (var s in _crew.Values) s.WaitingList *= 0.7;
                    sales.WaitingList += passengers; // they still want to fly, and keep their deposits in
                    sales.DepositsMillions -= deposits;
                    RefundCrewDeposits(0.3, "Deposits refunded to people who gave up after the abort");
                    sales.DepositsMillions += deposits;
                }
                else
                {
                    CrewLost += passengers;
                    if (commander != null)
                    {
                        CrewLost++;
                        _player.LoseStaff(commander, "was lost with the crew");
                    }
                    PlayerReputation = Math.Max(5, PlayerReputation - ReputationForCrewLoss);
                    CrewConfidence = ConfidenceAfterLoss;
                    CrewGroundedUntilUtc = launchUtc.AddMonths(CrewGroundingMonths);
                    RefundCrewDeposits(1, "Every deposit refunded after the accident");
                    foreach (var s in _crew.Values) s.WaitingList = 0;
                }
            }
            CrewVersion++;
            Changed(board: false);
            return result;
        }

        /// <summary>Gives back a share of every deposit on the waiting lists (people leaving after an accident).</summary>
        private void RefundCrewDeposits(double share, string note)
        {
            double refund = 0;
            foreach (var s in _crew.Values)
            {
                double back = s.DepositsMillions * share;
                s.DepositsMillions -= back;
                refund += back;
            }
            if (refund > 1e-6) _player.Spend(refund, LedgerCategory.CrewFlights, note);
        }

        /// <summary>Puts the crewed flight business back as it was saved.</summary>
        internal void RestoreCrew(double confidence, DateTime? groundedUntil, int lost,
            IEnumerable<(CrewMission mission, double ticket, double waiting, int flights, int passengers, double deposits)> sales)
        {
            CrewConfidence = Math.Max(0, Math.Min(1, confidence));
            CrewGroundedUntilUtc = groundedUntil;
            CrewLost = Math.Max(0, lost);
            foreach (var (mission, ticket, waiting, flights, passengers, deposits) in sales)
            {
                if (!_crew.TryGetValue(mission, out var s)) continue;
                double reference = s.Info.ReferenceTicketMillions;
                s.TicketMillions = ticket > 0 ? Math.Max(reference * MinTicketShare, Math.Min(reference * MaxTicketShare, ticket)) : reference;
                s.WaitingList = Math.Max(0, waiting);
                s.Flights = Math.Max(0, flights);
                s.Passengers = Math.Max(0, passengers);
                s.DepositsMillions = Math.Max(0, deposits);
            }
            CrewVersion++;
        }
    }
}
