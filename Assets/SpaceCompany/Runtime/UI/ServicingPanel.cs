using System.Linq;
using SpaceCompany.Core.Market;
using SpaceCompany.Core.Research;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// In-space services: the company's servicers (being built, waiting for a rocket, at work in orbit), the jobs agencies and
    /// operators post for them, and the kinds of servicer it can build.
    /// </summary>
    public sealed class ServicingPanel : HudPart
    {
        private readonly Label _status;
        private readonly ScrollView _content;
        private string _builtKey;

        public ServicingPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "servicing"))
        {
            Ui.Header(Root, "In-space services", () => Visible = false, Core.Graphics.UiIcon.Servicing);
            Root.Add(Ui.Label("Build servicers, launch them and send them after jobs: agencies pay to bring down debris, operators pay to tow " +
                              "away dead satellites, top up tanks and keep old geostationary satellites going. A low-orbit servicer can only " +
                              "reach targets within a few degrees of the plane it was launched into.", "subtitle", "wrap"));
            _status = Ui.Label("", "hint", "servicing-status");
            Root.Add(_status);
            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.AddToClassList("servicing-content");
            Root.Add(_content);
            Visible = false;
        }

        public override void Refresh()
        {
            if (!Visible || Game.Market == null || Game.Company == null) return;
            var market = Game.Market;
            var company = Game.Company;
            string key = $"{Game.Session}|{market.ServicingVersion}|{company.Research.Version}|{(int)company.FundsMillions}|{Game.Clock.NowUtc:yyyyMM}";
            if (key == _builtKey) return;
            _builtKey = key;
            Build(market);
        }

        private void Build(ContractMarket market)
        {
            _content.Clear();
            var servicers = market.PlayerServicers;
            int inOrbit = servicers.Count(s => s.InOrbit);
            int working = market.ServiceJobs.Count(j => j.IsActive);
            Ui.SetText(_status, $"{inOrbit} servicer{(inOrbit == 1 ? "" : "s")} in orbit, {working} job{(working == 1 ? "" : "s")} under way. " +
                                $"A capture or docking goes wrong {market.ServiceFailureChance * 100:0}% of the time" +
                                (Game.Company.Research.Knows(Tech.OrbitalServicing) ? " (halved by on-orbit servicing)." : "; research On-orbit servicing to halve it."));

            _content.Add(Ui.Label("YOUR SERVICERS", "section"));
            var active = servicers.Where(s => s.Status != ServicerStatus.Retired && s.Status != ServicerStatus.Lost).ToList();
            if (active.Count == 0) _content.Add(Ui.Label("None yet. Build one below.", "muted"));
            foreach (var s in active) _content.Add(ServicerCard(market, s));
            var gone = servicers.Where(s => s.Status == ServicerStatus.Retired || s.Status == ServicerStatus.Lost).Reverse().Take(4).ToList();
            foreach (var s in gone) _content.Add(Ui.Label($"{s.Name}: {s.RetiredWhy}.", "muted"));

            _content.Add(Ui.Label("JOBS ON OFFER", "section"));
            var open = market.OpenServiceJobs.OrderBy(j => j.ExpiresUtc).ToList();
            if (open.Count == 0)
            {
                _content.Add(Ui.Label(market.NowUtc.Year < ContractMarket.FirstServicingYear
                    ? $"Nobody pays for servicer work yet: the first jobs come around {ContractMarket.FirstServicingYear}."
                    : "No open jobs right now: new ones come in every month or two.", "muted", "wrap"));
            }
            foreach (var job in open) _content.Add(JobCard(market, job));

            var under = market.ServiceJobs.Where(j => j.IsActive).ToList();
            if (under.Count > 0)
            {
                _content.Add(Ui.Label("UNDER WAY", "section"));
                foreach (var job in under) _content.Add(ActiveCard(market, job));
            }

            _content.Add(Ui.Label("BUILD A SERVICER", "section"));
            _content.Add(Ui.Label(market.BuildsOwnServicers
                ? "Built in your satellite factory, paid for up front."
                : $"You have no working satellite factory: a maker builds them for {ContractMarket.MakerServicerMarkup * 100 - 100:0}% more and " +
                  $"{ContractMarket.MakerServicerExtraMonths} months longer.", "muted", "wrap"));
            foreach (var info in Servicers.All) _content.Add(BuildCard(market, info));

            var recent = market.ServiceJobs.Where(j => !j.IsOpen && !j.IsActive).OrderByDescending(j => j.ExpiresUtc).Take(6).ToList();
            if (recent.Count > 0)
            {
                _content.Add(Ui.Label("RECENTLY", "section"));
                foreach (var job in recent) _content.Add(Ui.Label(RecentText(job), "muted", "wrap"));
            }
        }

        private VisualElement ServicerCard(ContractMarket market, Servicer s)
        {
            var card = Ui.Element("stage-card", "servicing-card");
            var top = Ui.Row("servicing-card-top");
            top.Add(Ui.Label($"{s.Name}  \u00b7  {s.Info.Name}", "stage-title"));
            top.Add(Ui.Element("spacer"));
            if (s.Status == ServicerStatus.Ready)
            {
                top.Add(Ui.Button("Launch", () =>
                {
                    Hud.ShowLaunch(true);
                    Hud.Launch.SelectServicer(s, BestJobFor(market, s));
                }, "btn--primary", "btn--small"));
            }
            card.Add(top);
            string text;
            switch (s.Status)
            {
                case ServicerStatus.Building:
                    text = $"Being built: ready in {s.ReadyUtc:MMMM yyyy}.";
                    break;
                case ServicerStatus.Ready:
                    text = s.Info.Geostationary
                        ? "Built and waiting for a rocket to geostationary orbit. You pay only for the launch."
                        : "Built and waiting for a rocket. Launch it into the plane where the jobs are; you pay only for the launch.";
                    break;
                default:
                    var job = market.ServiceJobs.FirstOrDefault(j => j.Id == s.JobId && j.IsActive);
                    string doing = job == null ? "Free for a job." : job.Status == ServiceJobStatus.Docked
                        ? $"Docked with {job.ClientName}'s satellite."
                        : $"On its way to {job.ClientName}'s job, there in {job.ArrivalUtc:MMMM yyyy}.";
                    text = $"{s.OrbitText}. {s.UsesLeft} {s.Info.UseName}{(s.UsesLeft == 1 ? "" : "s")} left; works until {s.RetireUtc:yyyy}. {doing}";
                    break;
            }
            card.Add(Ui.Label(text, "muted", "wrap"));
            return card;
        }

        /// <summary>The open job a waiting servicer could do, worth most, to aim its launch at.</summary>
        private static ServiceJob BestJobFor(ContractMarket market, Servicer s) =>
            market.OpenServiceJobs.Where(j => j.NeededType == s.Type).OrderByDescending(j => j.TotalValueMillions).FirstOrDefault();

        private VisualElement JobCard(ContractMarket market, ServiceJob job)
        {
            var card = Ui.Element("stage-card", "servicing-card", "servicing-card--job");
            var top = Ui.Row("servicing-card-top");
            top.Add(Ui.Label($"{job.KindName}  \u00b7  {job.ClientName}", "stage-title"));
            top.Add(Ui.Element("spacer"));
            top.Add(Ui.Label(Value(job), "servicing-value"));
            card.Add(top);
            card.Add(Ui.Label($"{Capitalise(job.Target)}. {job.OrbitText}. Open until {job.ExpiresUtc:MMMM yyyy}; " +
                              $"about {ContractMarket.ServiceJobMonths(job.Kind)} months to get there and do it.", "muted", "wrap"));

            var able = market.ServicersFor(job).ToList();
            var row = Ui.Row("servicing-actions");
            if (able.Count > 0)
            {
                foreach (var s in able.Take(3))
                {
                    row.Add(Ui.Button($"Send {s.Name}", () =>
                    {
                        market.TakeServiceJob(job, s);
                        Hud.Status.Toast($"{s.Name} is on its way to {job.ClientName}'s job.", 5f);
                    }, "btn--primary", "btn--small"));
                }
            }
            else
            {
                // Say what's missing: the nearest servicer's reason, or what kind it needs.
                var mine = market.PlayerServicers.Where(s => s.Type == job.NeededType && s.InOrbit).ToList();
                string why = mine.Count > 0 ? market.ServiceJobProblem(job, mine.OrderBy(s => System.Math.Abs(s.InclinationDeg - job.InclinationDeg)).First())
                    : market.ServiceJobProblem(job, null);
                row.Add(Ui.Label(why, "warn", "wrap"));
                row.Add(Ui.Element("spacer"));
                var waiting = market.PlayerServicers.FirstOrDefault(s => s.Type == job.NeededType && s.Status == ServicerStatus.Ready);
                if (waiting != null)
                {
                    row.Add(Ui.Button($"Launch {waiting.Name} for it", () =>
                    {
                        Hud.ShowLaunch(true);
                        Hud.Launch.SelectServicer(waiting, job);
                    }, "btn--small"));
                }
            }
            card.Add(row);
            return card;
        }

        private VisualElement ActiveCard(ContractMarket market, ServiceJob job)
        {
            var card = Ui.Element("stage-card", "servicing-card");
            var servicer = market.ServicerById(job.ServicerId);
            card.Add(Ui.Label($"{job.KindName}  \u00b7  {job.ClientName}  \u00b7  {servicer?.Name}", "stage-title"));
            string text = job.Status == ServiceJobStatus.Docked
                ? $"Docked: {Format.Price(job.MonthlyMillions)} a month, {job.MonthsPaid} of {job.Months} months paid."
                : job.Kind == ServiceJobKind.LifeExtension
                    ? $"Drifting to the client's slot: docks in {job.ArrivalUtc:MMMM yyyy}, then {Format.Price(job.MonthlyMillions)} a month for {job.Months / 12} years."
                    : $"Rendezvous in {job.ArrivalUtc:MMMM yyyy}: {Format.Money(job.PaymentMillions)} when it's done.";
            card.Add(Ui.Label(text, "muted", "wrap"));
            return card;
        }

        private VisualElement BuildCard(ContractMarket market, ServicerInfo info)
        {
            var card = Ui.Element("stage-card", "servicing-card");
            var top = Ui.Row("servicing-card-top");
            top.Add(Ui.Label($"{info.Name}  \u00b7  {Format.Tonnes(info.MassKg)}", "stage-title"));
            top.Add(Ui.Element("spacer"));
            string problem = market.ServicerOrderProblem(info.Type);
            if (market.CanBuildServicer(info.Type))
            {
                var build = Ui.Button($"Build for {Format.Money(market.ServicerCostMillions(info.Type))}", () =>
                {
                    var s = market.OrderServicer(info.Type);
                    Hud.Status.Toast($"{s.Name} ordered: ready in {s.ReadyUtc:MMMM yyyy}.", 5f);
                }, "btn--primary", "btn--small");
                build.SetEnabled(problem == null);
                top.Add(build);
            }
            card.Add(top);
            card.Add(Ui.Label(info.Summary, "muted", "wrap"));
            string time = $"Takes {market.ServicerBuildMonths(info.Type)} months to build; lasts {info.LifeYears:0} years in orbit.";
            if (!market.CanBuildServicer(info.Type))
            {
                var row = Ui.Row("servicing-actions");
                row.Add(Ui.Label(problem, "warn", "wrap"));
                row.Add(Ui.Element("spacer"));
                string first = market.MissingServicerTech(info.Type).First();
                row.Add(Ui.Button("Open Research", () =>
                {
                    Hud.ShowResearch(true);
                    Hud.Research.Select(first);
                }, "btn--small"));
                card.Add(Ui.Label(time, "muted", "wrap"));
                card.Add(row);
                return card;
            }
            card.Add(Ui.Label(problem != null ? $"{time} {problem}" : time, problem != null ? "warn" : "muted", "wrap"));
            return card;
        }

        private static string Value(ServiceJob job) => job.Kind == ServiceJobKind.LifeExtension
            ? $"{Format.Price(job.MonthlyMillions)}/month for {job.Months / 12} yrs"
            : Format.Money(job.PaymentMillions);

        private static string RecentText(ServiceJob job)
        {
            switch (job.Status)
            {
                case ServiceJobStatus.Done: return $"Done: {job.KindName.ToLowerInvariant()} for {job.ClientName} ({Format.Money(job.TotalValueMillions)}).";
                case ServiceJobStatus.Failed: return $"Went wrong: {job.KindName.ToLowerInvariant()} for {job.ClientName}.";
                case ServiceJobStatus.TakenByRival: return $"{job.TakenBy} took the {job.KindName.ToLowerInvariant()} for {job.ClientName}.";
                default: return $"Nobody took the {job.KindName.ToLowerInvariant()} for {job.ClientName} in time.";
            }
        }

        private static string Capitalise(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
