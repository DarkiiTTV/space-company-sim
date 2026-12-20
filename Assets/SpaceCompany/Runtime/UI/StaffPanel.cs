using System.Linq;
using SpaceCompany.Core.Business;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>
    /// Key staff: the engineering leads, chiefs and astronauts the company employs, what each does for it, their pay, and the
    /// people looking for a job this quarter.
    /// </summary>
    public sealed class StaffPanel : HudPart
    {
        private readonly Label _status;
        private readonly ScrollView _content;
        private string _builtKey;

        public StaffPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "staff"))
        {
            Ui.Header(Root, "Key staff", () => Visible = false, Core.Graphics.UiIcon.Staff);
            Root.Add(Ui.Label("Named people in the jobs that matter. Engineering leads speed up their branch of research and bring a " +
                              "strength; chiefs run operations, money and sales; astronauts command orbital flights. Everyone gets better " +
                              "with time and expects to be paid for it: anyone paid well under their worth may leave for a rival.",
                "subtitle", "wrap"));
            _status = Ui.Label("", "hint", "staff-status");
            Root.Add(_status);
            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.AddToClassList("staff-content");
            Root.Add(_content);
            Visible = false;
        }

        public override void Refresh()
        {
            if (!Visible || Game.Company == null) return;
            var company = Game.Company;
            string key = $"{Game.Session}|{company.StaffVersion}|{(int)company.FundsMillions}|{Game.Clock.NowUtc:yyyyMM}";
            if (key == _builtKey) return;
            _builtKey = key;
            Build(company);
        }

        private static string Pay(double millions) => Format.Price(millions);

        private void Build(Company company)
        {
            _content.Clear();
            int filled = StaffPosts.Leads.Count(p => company.InPost(p) != null);
            int unhappy = company.Staff.Count(s => s.WantsRaise);
            string status = $"{filled} of {StaffPosts.Leads.Count} key posts filled, {company.Astronauts.Count()} of {StaffPosts.MaxAstronauts} astronauts. " +
                            $"Salaries {Pay(company.StaffSalariesMillions)} a month.";
            if (unhappy > 0) status += $" {unhappy} {(unhappy == 1 ? "person wants" : "people want")} a raise.";
            Ui.SetText(_status, status);

            _content.Add(Ui.Label("YOUR TEAM", "section"));
            foreach (var post in StaffPosts.Leads) _content.Add(PostCard(company, post));

            _content.Add(Ui.Label("ASTRONAUT CORPS", "section"));
            var astronauts = company.Astronauts.OrderByDescending(a => a.Skill).ToList();
            if (astronauts.Count == 0)
            {
                _content.Add(Ui.Label("No astronauts yet. Crewed orbital flights and station visits need one of your own in command; tourist " +
                                      "hops fly without.", "muted", "wrap"));
            }
            var commander = company.Commander;
            foreach (var a in astronauts) _content.Add(MemberCard(company, a, a == commander ? "Commander of the next flight" : null));

            var next = company.NextCandidatesUtc;
            _content.Add(Ui.Label("LOOKING FOR A JOB", "section"));
            _content.Add(Ui.Label(
                "People open to an offer this quarter. Hiring costs two months' salary up front." +
                (next.HasValue ? $" A new list in {next.Value:MMMM yyyy}." : ""), "muted", "wrap"));
            foreach (var c in company.Candidates.OrderBy(c => c.Post).ThenByDescending(c => c.Skill)) _content.Add(CandidateCard(company, c));
        }

        private VisualElement PostCard(Company company, StaffPost post)
        {
            var member = company.InPost(post);
            if (member != null) return MemberCard(company, member, null);
            var card = Ui.Element("stage-card", "staff-card", "staff-card--empty");
            var top = Ui.Row("staff-card-top");
            top.Add(Ui.Label(StaffPosts.Title(post), "stage-title"));
            top.Add(Ui.Element("spacer"));
            top.Add(Ui.Label("Empty", "muted"));
            card.Add(top);
            card.Add(Ui.Label($"A good hire (skill 7): {StaffPosts.Effect(post, 7)}.", "muted", "wrap"));
            return card;
        }

        private VisualElement MemberCard(Company company, StaffMember member, string note)
        {
            var card = Ui.Element("stage-card", "staff-card");
            var top = Ui.Row("staff-card-top");
            top.Add(Ui.Label(member.Post == StaffPost.Astronaut ? member.Name : $"{member.Title}: {member.Name}", "stage-title"));
            top.Add(Ui.Element("spacer"));
            top.Add(Ui.Label($"Skill {member.Skill:0.0}", "staff-skill"));
            card.Add(top);

            string detail = $"{member.Country}. Paid {Pay(member.SalaryMillions)} a month";
            if (member.Post == StaffPost.Astronaut) detail += $", {member.Flights} flight{(member.Flights == 1 ? "" : "s")} commanded";
            if (note != null) detail += $". {note}";
            card.Add(Ui.Label(detail + ".", "muted", "wrap"));
            card.Add(Ui.Label(member.Effect + ".", "wrap"));
            if (member.WantsRaise)
            {
                card.Add(Ui.Label($"Wants a raise: others would pay {Pay(member.MarketSalaryMillions)} a month. They may leave for a rival soon.",
                    "warn", "wrap"));
            }

            var actions = Ui.Row("actions");
            if (member.SalaryMillions < member.MarketSalaryMillions)
            {
                actions.Add(Ui.Button($"Raise to {Pay(member.MarketSalaryMillions)}", () =>
                {
                    company.GiveRaise(member);
                    _builtKey = null;
                }, "btn--small"));
            }
            double severance = member.SalaryMillions * Company.SeveranceMonths;
            var letGo = Ui.Button($"Let go ({Pay(severance)} severance)", () =>
            {
                company.LetGo(member, Game.Clock.NowUtc);
                _builtKey = null;
            }, "btn--small");
            letGo.SetEnabled(company.CanAfford(severance));
            actions.Add(letGo);
            card.Add(actions);
            return card;
        }

        private VisualElement CandidateCard(Company company, StaffMember candidate)
        {
            var card = Ui.Element("stage-card", "staff-card", "staff-card--candidate");
            var top = Ui.Row("staff-card-top");
            top.Add(Ui.Label($"{candidate.Name}, {candidate.Title.ToLowerInvariant()}", "stage-title"));
            top.Add(Ui.Element("spacer"));
            top.Add(Ui.Label($"Skill {candidate.Skill:0.0}", "staff-skill"));
            card.Add(top);
            var current = candidate.Post == StaffPost.Astronaut ? null : company.InPost(candidate.Post);
            string compare = current != null ? $" Your {candidate.Title.ToLowerInvariant()} now: {current.Name}, skill {current.Skill:0.0}." : "";
            card.Add(Ui.Label($"{candidate.Country}. Asks {Pay(candidate.SalaryMillions)} a month.{compare}", "muted", "wrap"));
            card.Add(Ui.Label(candidate.Effect + ".", "wrap"));
            var actions = Ui.Row("actions");
            string problem = company.HireProblem(candidate);
            var hire = Ui.Button($"Hire ({Pay(candidate.SalaryMillions * Company.SigningMonths)} signing bonus)", () =>
            {
                if (company.HireProblem(candidate) != null) return;
                company.Hire(candidate, Game.Clock.NowUtc);
                Hud.Status.Toast($"{candidate.Name} joins as {candidate.Title.ToLowerInvariant()}.", 5f);
                _builtKey = null;
            }, "btn--primary", "btn--small");
            hire.SetEnabled(problem == null);
            actions.Add(hire);
            if (problem != null) actions.Add(Ui.Label(problem, "muted", "wrap"));
            card.Add(actions);
            return card;
        }
    }
}
