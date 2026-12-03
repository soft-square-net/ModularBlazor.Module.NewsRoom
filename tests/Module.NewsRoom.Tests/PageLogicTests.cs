using System.Text.Json;
using soft.square.net.Module.NewsRoom.Model;
using soft.square.net.NewsRoom.Contracts;

namespace soft.square.net.Module.NewsRoom.Tests;

/// <summary>What the pages work out for themselves: actions, access, the proposal form, problems and names.</summary>
public class PageLogicTests
{
    private static readonly Guid Newsroom = Guid.NewGuid();
    private static readonly Guid Politics = Guid.NewGuid();
    private static readonly Guid Sport = Guid.NewGuid();

    private static string PathOf(params Guid[] units) => "/" + string.Join('/', units.Select(u => u.ToString("N"))) + "/";

    private static Access Holding(params (string Permission, Guid? Unit)[] grants) => new("me",
        grants.GroupBy(g => g.Permission).Select(g => new Reach(g.Key, g.Any(x => x.Unit is null), [.. g.Select(x => x.Unit).OfType<Guid>()])));

    private static IReadOnlyList<UnitEntry> Tree() =>
    [
        new(Newsroom, null, "newsroom", PathOf(Newsroom), "Newsroom", "غرفة الأخبار"),
        new(Politics, Newsroom, "section", PathOf(Newsroom, Politics), "Politics", "السياسة"),
        new(Sport, Newsroom, "section", PathOf(Newsroom, Sport), "Sport", ""),
    ];

    [Fact]
    public void A_proposal_s_moderator_reads_it_under_the_queue_and_its_author_under_their_own()
    {
        var moderator = Holding((Perms.Moderate, Politics), (Perms.Propose, Politics));

        ProposalPaths.Of(7, "someone", PathOf(Newsroom, Politics), moderator).ShouldBe("newsroom/queue/7");
        // Their own proposal, and one of a unit they do not moderate, are not the queue's.
        ProposalPaths.Of(7, "me", PathOf(Newsroom, Politics), moderator).ShouldBe("newsroom/proposals/7");
        ProposalPaths.Of(7, "someone", PathOf(Newsroom, Sport), moderator).ShouldBe("newsroom/proposals/7");
    }

    [Fact]
    public void A_proposal_opened_from_the_queue_leads_back_to_the_queue_only()
    {
        var access = Holding((Perms.Moderate, Politics), (Perms.Propose, Politics));

        ProposalPaths.Back(true, access).Select(l => l.Href).ShouldBe(["newsroom/queue"]);
        ProposalPaths.Back(false, access).Select(l => l.Href).ShouldBe(["newsroom/proposals", "newsroom/queue"]);
    }

    [Fact]
    public void My_proposals_is_linked_only_for_those_who_can_propose()
    {
        ProposalPaths.Back(false, Holding((Perms.Propose, Sport))).Select(l => l.Href).ShouldBe(["newsroom/proposals"]);
        ProposalPaths.Back(false, Holding((Perms.Moderate, Sport))).Select(l => l.Href).ShouldBe(["newsroom/queue"]);
        // Someone who follows a project to its proposal goes back to the projects.
        ProposalPaths.Back(false, Holding((Perms.Projects, Sport))).Select(l => l.Href).ShouldBe(["newsroom/projects"]);
        ProposalPaths.Back(true, Holding((Perms.Projects, Sport))).Select(l => l.Href).ShouldBe(["newsroom/projects"]);
    }

    [Fact]
    public void A_live_board_topic_is_the_contract_s() => LiveBoards.Topic(Politics).ShouldBe(NewsRoomLive.BoardTopic(Politics));

    [Fact]
    public void A_grant_covers_its_unit_and_everything_below_it()
    {
        var access = Holding((Perms.Moderate, Politics));

        access.On(Perms.Moderate, PathOf(Newsroom, Politics)).ShouldBeTrue();
        access.On(Perms.Moderate, PathOf(Newsroom, Politics, Guid.NewGuid())).ShouldBeTrue();
        access.On(Perms.Moderate, PathOf(Newsroom, Sport)).ShouldBeFalse();
        access.On(Perms.Moderate, PathOf(Newsroom)).ShouldBeFalse();
        access.On(Perms.Manage, PathOf(Newsroom, Politics)).ShouldBeFalse();
        access.Units(Perms.Moderate, Tree()).Select(u => u.Id).ShouldBe([Politics]);
    }

    [Fact]
    public void The_boards_are_the_granted_units_or_the_top_units_with_a_tenant_wide_grant()
    {
        Holding((Perms.Moderate, Politics), (Perms.Projects, Sport), (Perms.Propose, Newsroom)).Boards(Tree())
            .ShouldBe([Politics, Sport], ignoreOrder: true);
        Holding((Perms.Moderate, null)).Boards(Tree()).ShouldBe([Newsroom]);
        Holding((Perms.Propose, null)).Boards(Tree()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Draft", true, true)]
    [InlineData("Returned", true, false)]
    [InlineData("Submitted", false, false)]
    [InlineData("Approved", false, false)]
    [InlineData("Cancelled", false, false)]
    public void An_author_edits_a_draft_or_a_returned_proposal_and_deletes_only_a_draft(string state, bool edit, bool delete)
    {
        var actions = ProposalActions.For(state, "me", PathOf(Newsroom), Holding((Perms.Propose, Newsroom)));

        (actions.CanEdit, actions.CanDelete).ShouldBe((edit, delete));
        ProposalActions.For(state, "someone else", PathOf(Newsroom), Holding((Perms.Propose, Newsroom))).CanEdit.ShouldBeFalse();
    }

    [Fact]
    public void Only_a_moderator_of_the_proposal_s_unit_decides_and_only_while_it_is_submitted()
    {
        var moderator = Holding((Perms.Moderate, Politics));

        ProposalActions.For("Submitted", "x", PathOf(Newsroom, Politics), moderator).CanDecide.ShouldBeTrue();
        ProposalActions.For("Submitted", "x", PathOf(Newsroom, Sport), moderator).CanDecide.ShouldBeFalse();
        ProposalActions.For("Returned", "x", PathOf(Newsroom, Politics), moderator).CanDecide.ShouldBeFalse();
    }

    [Theory]
    // state, has a post, pending: fix, kill, draft, give up
    [InlineData("Approved", false, false, true, true, true, false)]
    [InlineData("Approved", false, true, false, true, true, true)]
    [InlineData("Approved", true, false, false, true, false, false)]
    [InlineData("NeedsModeration", true, false, true, true, false, false)]
    [InlineData("InProduction", true, false, false, true, false, false)]
    [InlineData("Scheduled", true, false, false, true, false, false)]
    [InlineData("Published", true, false, false, false, false, false)]
    [InlineData("Killed", false, false, false, false, false, false)]
    public void A_project_offers_what_the_domain_rules_allow(string state, bool post, bool pending, bool fix, bool kill, bool draft, bool abandon)
    {
        var actions = ProjectActions.For(state, post, pending, PathOf(Newsroom), Holding((Perms.Moderate, Newsroom)));

        actions.ShouldBe(new ProjectActions(fix, kill, draft, abandon));
        ProjectActions.For(state, post, pending, PathOf(Newsroom), Holding((Perms.Projects, null)))
            .ShouldBe(new ProjectActions(false, false, false, false));
    }

    [Theory]
    [InlineData("Approved", true, null, true)]
    [InlineData("Approved", true, "No workflow is bound", false)] // the setup error says what to do
    [InlineData("Approved", false, null, false)] // the draft comes first
    [InlineData("InProduction", true, null, false)]
    [InlineData("ReadyForDesk", true, null, false)]
    public void A_project_waits_for_its_workflow_only_while_approved_with_a_post_and_a_binding(
        string state, bool post, string? setupError, bool waits) =>
        ProjectActions.AwaitsWorkflow(state, post, setupError).ShouldBe(waits);

    [Theory]
    [InlineData(403, true)]
    [InlineData(404, true)]
    [InlineData(401, false)]
    [InlineData(500, false)]
    [InlineData(503, false)]
    public void A_refused_project_says_where_the_work_is_and_a_failure_stays_an_error(int status, bool closed) =>
        ProjectActions.IsClosedToReader(status).ShouldBe(closed);

    [Fact]
    public void A_post_s_categories_are_of_one_press_with_the_primary_first()
    {
        CategoryChoice.MakePrimary(["a1", "a2"], "a2").ShouldBe(["a2", "a1"]);

        IReadOnlyList<string> Presses(string id) => id switch { "gone" => [], "7" => ["a", "b"], _ => [id[..1]] };
        CategoryChoice.FromSuggestions(["gone", "b1", "a1", "b2"], Presses, true).ShouldBe(new PressChoice("b", ["b1", "b2"]), new PressChoiceComparer());
        // The press of the first that has most of them: 7 is in a and b, b has b1 too.
        CategoryChoice.FromSuggestions(["7", "b1", "a1", "b2"], Presses, true).ShouldBe(new PressChoice("b", ["7", "b1", "b2"]), new PressChoiceComparer());
        CategoryChoice.FromSuggestions(["x"], _ => [], false).ShouldBe(new PressChoice(null, ["x"]), new PressChoiceComparer());
    }

    private sealed class PressChoiceComparer : IEqualityComparer<PressChoice>
    {
        public bool Equals(PressChoice? x, PressChoice? y) => x?.Press == y?.Press && (x?.Ids ?? []).SequenceEqual(y?.Ids ?? []);
        public int GetHashCode(PressChoice obj) => obj.Press?.GetHashCode() ?? 0;
    }

    [Fact]
    public void A_term_several_presses_have_is_named_as_a_category_of_its_press()
    {
        var names = new Names("en");
        names.SetCategories(
        [
            new CategoryEntry("7", "daily", null, "Sports", null), new CategoryEntry("7", "weekly", null, "Weekly sports", null),
            new CategoryEntry("2", "daily", null, "Politics", null)
        ], []);

        names.PressesOf("7").ShouldBe(["daily", "weekly"]);
        names.Category("7", "weekly").ShouldBe("Weekly sports");
        names.Category("7").ShouldBe("Sports"); // no press: the first that has it
        names.CategoryList(["7", "2"], "daily").ShouldBe("Sports, Politics");
        names.HasCategory("weekly", "2").ShouldBeFalse();
        names.KnowsCategory("9").ShouldBeFalse();
        names.CommonPress(["7"]).ShouldBeNull();
        names.CommonPress(["7", "2"]).ShouldBe("daily");
        names.CommonPress([]).ShouldBeNull();
    }

    [Fact]
    public void Sections_that_serve_the_categories_come_first_in_the_api_s_order()
    {
        var sections = Sections.Of(Tree());

        sections.Select(s => s.Id).ShouldBe([Politics, Sport], ignoreOrder: true);
        var (suggested, others) = Sections.Split(sections,
        [
            new SectionHint(Sport, ["c"], false, true),
            new SectionHint(Politics, [], false, false), // asked about, but serves none of them
        ]);
        suggested.Select(s => s.Id).ShouldBe([Sport]);
        others.Select(s => s.Id).ShouldBe([Politics]);
        Sections.Of([Tree()[0]]).Count.ShouldBe(1); // no unit is typed "section": offer them all
    }

    private static FormDefinition Repository()
    {
        // The definition the README tells a newsroom to publish.
        var path = Path.Combine(TextsAndStylesTests.RepoRoot(), "docs", "proposal.default.json");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var draft = json.RootElement.GetProperty("draft");
        return new FormDefinition(json.RootElement.GetProperty("key").GetString()!, 1, draft.GetProperty("title").GetString(), null,
            draft.GetProperty("properties").Deserialize<List<FormProperty>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!);
    }

    [Fact]
    public void The_recommended_form_reads_and_writes_the_proposal_s_values()
    {
        var form = Repository();
        form.Properties.Select(p => p.Key).ShouldBe(["title", "image", "body"]);
        var content = JsonSerializer.SerializeToElement(new { title = " A story ", body = "Line\n", gone = "dropped" });

        var values = new FormValues(form, content);
        values.Values.Single(v => v.Property.Key == "title").Text.ShouldBe(" A story ");

        // The title is trimmed, the body kept as typed, the empty image left out, and a value the form lost is dropped.
        values.ToElement().GetRawText().ShouldBe("""{"title":"A story","body":"Line\n"}""");
    }

    [Fact]
    public void Extra_tenant_fields_are_typed_and_an_unreadable_number_reaches_the_server_as_typed()
    {
        var form = new FormDefinition(FormDefinition.FormKey, 3, null, null,
        [
            new FormProperty("words", "Words", "Integer"),
            new FormProperty("urgent", "Urgent", "Boolean"),
            new FormProperty("angles", "Angles", "Choice", Multiple: true, Options: ["a", "b"]),
            new FormProperty("desk", "Desk", "Lookup", Lookup: new FormLookup("units")),
        ]);
        var values = new FormValues(form, null);
        values.ToElement().GetRawText().ShouldBe("{}"); // nothing touched, nothing sent

        values.Values[0].Text = "many";
        values.Values[1].Flag = false;
        values.Values[2].Items.Add("b");
        values.Values[3].Picks = [new("7", "Politics")];
        values.ToElement().GetRawText()
            .ShouldBe("""{"words":"many","urgent":false,"angles":["b"],"desk":{"key":"7","text":"Politics"}}""");

        var again = new FormValues(form, values.ToElement());
        again.ToElement().GetRawText().ShouldBe(values.ToElement().GetRawText());
    }

    [Fact]
    public void Without_the_form_the_values_it_does_not_draw_are_kept()
    {
        var content = JsonSerializer.SerializeToElement(new { title = "T", extra = new { key = "1" } });

        var values = new FormValues(FormDefinition.Fallback("Title", "Body"), content);

        values.ToElement().GetRawText().ShouldBe("""{"title":"T","extra":{"key":"1"}}""");
    }

    [Fact]
    public void Problems_are_read_from_a_problem_body_and_belong_to_their_value()
    {
        var problem = ApiProblem.Parse(
            """{"title":"Invalid","detail":"No title.","problems":[{"path":"/content/title","message":"Required."},{"path":"/content/topics/1","message":"Unknown."},{"path":"/content","message":"Too big."}]}""");

        problem.Detail.ShouldBe("No title.");
        problem.Problems.Select(ApiProblem.KeyOf).ShouldBe(["title", "topics", null]);
        ApiProblem.Parse("<html>").ShouldBe(ApiProblem.None);
        ApiProblem.Parse("{broken").ShouldBe(ApiProblem.None);
    }

    [Fact]
    public void Names_follow_the_language_and_fall_back_to_the_other_one_or_a_short_id()
    {
        var arabic = new Names("ar");
        arabic.SetUnits(Tree());
        arabic.SetCategories([new CategoryEntry("c1", "p", "plain", "Elections", "الانتخابات"), new CategoryEntry("c2", "p", "plain", null, null)], []);
        arabic.AddPeople([new MemberEntry("0123456789abcdef", "منى"), new MemberEntry("nameless", " ")]);

        arabic.UnitPathName(Politics).ShouldBe("غرفة الأخبار / السياسة");
        arabic.Unit(Sport).ShouldBe("Sport"); // no Arabic name
        arabic.CategoryList(["c1", "c2", "c3"]).ShouldBe("الانتخابات، plain، c3");
        arabic.Person("0123456789abcdef").ShouldBe("منى");
        arabic.Person("nameless").ShouldBe("nameless");
        arabic.Person("fedcba9876543210").ShouldBe("fedcba98");

        var english = new Names("en");
        english.SetUnits(Tree());
        english.UnitPathName(Politics).ShouldBe("Newsroom / Politics");
    }
}
