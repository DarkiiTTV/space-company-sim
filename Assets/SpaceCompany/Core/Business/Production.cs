using System;
using System.Collections.Generic;
using System.Linq;
using SpaceCompany.Core.Buildings;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Research;
using SpaceCompany.Core.Spacecraft;

namespace SpaceCompany.Core.Business
{
    using Math = System.Math;

    /// <summary>
    /// An order for satellites of one design: built on the company's own production lines, or bought from a satellite maker.
    /// Paid in full when ordered; finished satellites go into storage, ready to launch.
    /// </summary>
    public sealed class ProductionOrder
    {
        public ProductionOrder(int id, SatelliteDesign design, int count, double costMillions, DateTime orderedUtc,
            string makerId = null, string makerName = null, DateTime? deliveryUtc = null)
        {
            Id = id;
            Design = design;
            Count = count;
            CostMillions = costMillions;
            OrderedUtc = orderedUtc;
            MakerId = makerId;
            MakerName = makerName;
            DeliveryUtc = deliveryUtc;
        }

        public int Id { get; }
        public SatelliteDesign Design { get; }
        public int Count { get; }

        /// <summary>What the whole order cost (paid when ordered).</summary>
        public double CostMillions { get; }

        public double UnitCostMillions => CostMillions / Math.Max(1, Count);
        public DateTime OrderedUtc { get; }

        /// <summary>The maker building it, or null for the company's own factory.</summary>
        public string MakerId { get; }
        public string MakerName { get; }
        public bool Bought => MakerId != null;

        /// <summary>A bought order arrives all at once on this date.</summary>
        public DateTime? DeliveryUtc { get; }

        /// <summary>Satellites finished and in storage.</summary>
        public int Built { get; internal set; }

        public int Remaining => Count - Built;
        public bool Done => Built >= Count;

        /// <summary>Production-line months put into the order so far (own factory).</summary>
        public double WorkDone { get; internal set; }
    }

    /// <summary>Finished satellites of one design, waiting for a rocket.</summary>
    public sealed class StoredSatellites
    {
        public StoredSatellites(SatelliteDesign design, int count, double valueMillions)
        {
            Design = design;
            Count = count;
            ValueMillions = valueMillions;
        }

        public SatelliteDesign Design { get; }
        public int Count { get; internal set; }

        /// <summary>What they cost to build, all together.</summary>
        public double ValueMillions { get; internal set; }
    }

    /// <summary>
    /// Satellite production: the company's satellites have to be built before they can fly. Its satellite factory has
    /// production lines (one, plus one per clean room), shared with client builds; each satellite takes months on a line,
    /// bigger ones longer, and repeat satellites of an order go quicker. Without a factory, or to get more at once, it buys
    /// them from satellite makers, who charge about 30% more and take their own time.
    /// </summary>
    public sealed partial class Company
    {
        /// <summary>A satellite maker's price over the list price: its margin and overheads.</summary>
        public const double MakerMarkup = 1.3;

        private readonly List<ProductionOrder> _orders = new List<ProductionOrder>();
        private readonly List<StoredSatellites> _stored = new List<StoredSatellites>();
        private DateTime? _productionUpdatedUtc;
        private int _nextOrderId = 1;

        /// <summary>Orders still being built, oldest first (own production works through them in that order).</summary>
        public IReadOnlyList<ProductionOrder> Orders => _orders;

        /// <summary>Finished satellites waiting for a rocket.</summary>
        public IReadOnlyList<StoredSatellites> Stored => _stored;

        /// <summary>Goes up when an order is placed, a satellite is finished, or stored satellites launch.</summary>
        public int ProductionVersion { get; private set; }

        /// <summary>Raised when satellites are finished (the design and how many).</summary>
        public event Action<SatelliteDesign, int> SatellitesBuilt;

        /// <summary>Production lines busy with client builds; the market tells the company. Own orders get the rest.</summary>
        public Func<int> ClientBuildLines { get; set; }

        /// <summary>The factory's production lines (0 without a working satellite factory).</summary>
        public int ProductionLines => Facilities.SatelliteBuildSlots;

        /// <summary>Lines free for the company's own satellites.</summary>
        public int FreeProductionLines => Math.Max(0, ProductionLines - (ClientBuildLines?.Invoke() ?? 0));

        public bool CanBuildSatellites => ProductionLines > 0;

        /// <summary>Months on one production line for the first satellite of a design: about 2 for 150 kg, 3.5 for a tonne, 6 for 4 tonnes.</summary>
        public static double FirstUnitMonths(double massKg) => 1 + 2.5 * Math.Sqrt(Math.Max(0, massKg) / 1000);

        /// <summary>Months on a line for each repeat satellite of an order.</summary>
        public double RepeatUnitMonths(double massKg) => FirstUnitMonths(massKg) * Facilities.SeriesBuildShare;

        /// <summary>
        /// Big orders get quicker per satellite as the team learns and tooling pays off: repeats of an order of
        /// <paramref name="orderSize"/> take this share of the usual repeat time (0.81 for 2, 0.5 for 10, 0.33 for 40).
        /// </summary>
        public static double SeriesLearning(int orderSize) => orderSize <= 1 ? 1 : Math.Max(0.25, Math.Pow(orderSize, -0.3));

        /// <summary>
        /// Line-months an order of <paramref name="orderSize"/> satellites (the same as <paramref name="units"/> when left out)
        /// needs to finish its first <paramref name="units"/>.
        /// </summary>
        public double WorkFor(SatelliteDesign design, int units, int orderSize = 0) =>
            units <= 0 ? 0 : FirstUnitMonths(design.MassKg) +
                             (units - 1) * RepeatUnitMonths(design.MassKg) * SeriesLearning(orderSize > 0 ? orderSize : units);

        /// <summary>
        /// Roughly how many months until an order of <paramref name="count"/> more satellites would be finished, with the lines free
        /// now and the orders already queued ahead of it. Infinity without a free line.
        /// </summary>
        public double MonthsToBuild(SatelliteDesign design, int count)
        {
            int lines = FreeProductionLines;
            if (lines <= 0) return double.PositiveInfinity;
            double queued = _orders.Where(o => !o.Bought).Sum(o => WorkFor(o.Design, o.Count) - o.WorkDone);
            return (queued + WorkFor(design, count)) / (lines * StaffProductionSpeed);
        }

        /// <summary>
        /// Roughly how many months until an order is finished: a bought order on its delivery date; an own order once the lines
        /// have worked through it and the orders ahead of it. Infinity while no line is free.
        /// </summary>
        public double MonthsLeft(ProductionOrder order, DateTime nowUtc)
        {
            if (order.Bought) return Math.Max(0, ((order.DeliveryUtc ?? nowUtc) - nowUtc).TotalDays / 30.44);
            int lines = FreeProductionLines;
            if (lines <= 0) return double.PositiveInfinity;
            double work = 0;
            foreach (var o in _orders.Where(o => !o.Bought))
            {
                work += WorkFor(o.Design, o.Count) - o.WorkDone;
                if (o == order) break;
            }
            return work / (lines * StaffProductionSpeed);
        }

        /// <summary>The list price of satellites of a design, before anyone's discounts.</summary>
        public double DesignListCostMillions(SatelliteDesign design, int count) =>
            SatelliteEconomics.BuildCostMillions(design.Kind, design.MassKg) * DesignPerformance(design, OwnedSatellite.DefaultAltitudeKm).CostFactor *
            Math.Max(1, count) * SatelliteEconomics.BatchFactor(count);

        /// <summary>
        /// Why the company's own satellites cost less than the list price: its company type, each factory module and research.
        /// Multiplied together with the list price they give <see cref="DesignCostMillions"/>.
        /// </summary>
        public IEnumerable<(string Name, double Factor)> SatelliteDiscounts()
        {
            if (FocusInfo.SatelliteCostMultiplier != 1) yield return (FocusInfo.Name, FocusInfo.SatelliteCostMultiplier);
            foreach (var module in Facilities.SatelliteCostModules()) yield return module;
            double research = Research.Effect(Tech.SatelliteProductionLine, 0.85);
            if (research != 1) yield return ($"{TechTree.Get(Tech.SatelliteProductionLine).Name} research", research);
            foreach (var staff in StaffSatelliteDiscounts()) yield return staff;
            if (WorldCostFactor != 1) yield return ("Parts shortage", WorldCostFactor);
        }

        /// <summary>Why the company can't order satellites of a design from its own factory, or null.</summary>
        public string BuildProblem(SatelliteDesign design, int count)
        {
            if (design == null) return "Pick a design.";
            if (count < 1) return "Order at least one.";
            string problem = DesignProblem(design, design.MassKg);
            if (problem != null) return problem;
            var factory = Facilities.Get(FacilityKind.SatelliteFactory);
            if (factory.WorkingLevel <= 0)
            {
                return factory.Level > 0
                    ? "Your satellite factory is out of service. Repair it in Facilities, or buy from a maker."
                    : "You have no satellite factory: build one in Facilities, or buy from a maker.";
            }
            if (!CanAfford(DesignCostMillions(design, count))) return "Not enough cash for this order.";
            return null;
        }

        /// <summary>Orders satellites from the company's own factory and pays for them now.</summary>
        public ProductionOrder OrderSatellites(SatelliteDesign design, int count, DateTime nowUtc)
        {
            string problem = BuildProblem(design, count);
            if (problem != null) throw new InvalidOperationException(problem);
            Advance(nowUtc);
            double cost = DesignCostMillions(design, count);
            Finances.AddToInventory(cost, $"Building {count} \u00d7 {design.Name}");
            var order = new ProductionOrder(_nextOrderId++, design, count, cost, nowUtc);
            _orders.Add(order);
            _productionUpdatedUtc ??= nowUtc;
            ProductionVersion++;
            return order;
        }

        /// <summary>
        /// Records satellites bought from a maker (the market prices them and pays the maker); they arrive on the delivery date.
        /// </summary>
        public ProductionOrder AddBoughtOrder(SatelliteDesign design, int count, double costMillions, string makerId, string makerName,
            DateTime nowUtc, DateTime deliveryUtc)
        {
            Finances.AddToInventory(costMillions, $"{count} \u00d7 {design.Name} from {makerName}");
            var order = new ProductionOrder(_nextOrderId++, design, count, costMillions, nowUtc, makerId, makerName, deliveryUtc);
            _orders.Add(order);
            ProductionVersion++;
            return order;
        }

        /// <summary>Stops an own order: the satellites already finished stay in storage, the rest are refunded.</summary>
        public void CancelOrder(ProductionOrder order)
        {
            if (order == null || order.Bought || !_orders.Contains(order)) return;
            _orders.Remove(order);
            Finances.RefundInventory(order.UnitCostMillions * order.Remaining, $"Cancelled {order.Remaining} \u00d7 {order.Design.Name}");
            ProductionVersion++;
        }

        /// <summary>Finished satellites of a design in storage.</summary>
        public int StoredCount(SatelliteDesign design) => _stored.FirstOrDefault(s => s.Design == design)?.Count ?? 0;

        /// <summary>Satellites of a design built, being built or on order: the design can't be changed until they've flown.</summary>
        public int SatellitesTiedTo(SatelliteDesign design) => StoredCount(design) + _orders.Where(o => o.Design == design).Sum(o => o.Remaining);

        /// <summary>Takes satellites out of storage for a launch and gives what they cost to build.</summary>
        internal double TakeFromStorage(SatelliteDesign design, int count)
        {
            var stored = _stored.FirstOrDefault(s => s.Design == design);
            if (stored == null || stored.Count < count) throw new InvalidOperationException($"Only {stored?.Count ?? 0} {design.Name} built.");
            double value = stored.ValueMillions * count / stored.Count;
            stored.Count -= count;
            stored.ValueMillions -= value;
            if (stored.Count == 0) _stored.Remove(stored);
            ProductionVersion++;
            return value;
        }

        private void Store(SatelliteDesign design, int count, double valueMillions)
        {
            var stored = _stored.FirstOrDefault(s => s.Design == design);
            if (stored == null) _stored.Add(new StoredSatellites(design, count, valueMillions));
            else
            {
                stored.Count += count;
                stored.ValueMillions += valueMillions;
            }
            ProductionVersion++;
            SatellitesBuilt?.Invoke(design, count);
        }

        /// <summary>Production lines work through the own orders, oldest first; bought orders arrive on their date.</summary>
        private void AdvanceProduction(DateTime nowUtc)
        {
            foreach (var order in _orders.Where(o => o.Bought && o.DeliveryUtc <= nowUtc).ToList())
            {
                _orders.Remove(order);
                order.Built = order.Count;
                Store(order.Design, order.Count, order.CostMillions);
            }

            var from = _productionUpdatedUtc ?? nowUtc;
            _productionUpdatedUtc = nowUtc;
            if (nowUtc <= from) return;
            double work = (nowUtc - from).TotalDays / 30.44 * FreeProductionLines * StaffProductionSpeed;
            while (work > 1e-12)
            {
                var order = _orders.FirstOrDefault(o => !o.Bought);
                if (order == null) break;
                double needed = WorkFor(order.Design, order.Count) - order.WorkDone;
                double used = Math.Min(work, needed);
                order.WorkDone += used;
                work -= used;
                int finished = 0;
                while (order.Built < order.Count && order.WorkDone >= WorkFor(order.Design, order.Built + 1, order.Count) - 1e-9)
                {
                    order.Built++;
                    finished++;
                }
                if (finished > 0) Store(order.Design, finished, order.UnitCostMillions * finished);
                if (order.Done) _orders.Remove(order);
            }
        }

        /// <summary>Puts production back as it was saved.</summary>
        internal void RestoreProduction(IEnumerable<ProductionOrder> orders, IEnumerable<StoredSatellites> stored, DateTime? updatedUtc)
        {
            _orders.Clear();
            _stored.Clear();
            _orders.AddRange(orders);
            _stored.AddRange(stored);
            _productionUpdatedUtc = updatedUtc;
            _nextOrderId = _orders.Count == 0 ? 1 : _orders.Max(o => o.Id) + 1;
            ProductionVersion++;
        }

        internal DateTime? ProductionUpdatedUtc => _productionUpdatedUtc;
    }
}
