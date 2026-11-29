using soft.square.net.Module.NewsRoom.Model;

namespace soft.square.net.Module.NewsRoom.Tests;

/// <summary>What the pages offer around the post workflows.</summary>
public sealed class PostWorkflowLogicTests
{
    private static PostLine Line() => new() { Kind = "post.news", SectionId = Guid.NewGuid(), Categories = ["politics"] };

    [Fact]
    public void A_line_waits_for_a_choice_only_when_none_is_preselected()
    {
        var line = Line();
        line.Offer([], null);
        line.Complete.ShouldBeTrue(); // none listed: approved without

        line.Offer([1, 2], 2);
        line.Complete.ShouldBeTrue();
        line.WorkflowId.ShouldBeNull(); // the server preselects

        line.Offer([1, 3], null);
        line.Complete.ShouldBeFalse();
        line.Pick(3);
        line.Complete.ShouldBeTrue();

        // Another kind or press: what was picked is not offered any more.
        line.Offer([7], null);
        line.WorkflowId.ShouldBeNull();
        line.Complete.ShouldBeFalse();
    }

    [Fact]
    public void A_grant_on_a_press_opens_the_workflow_list_only()
    {
        var press = new Access("desk", [new Reach(Perms.Manage, false, [], ["daily"])]);

        press.ManagesWorkflows.ShouldBeTrue();
        press.Anywhere(Perms.Manage).ShouldBeFalse(); // no unit's bindings
        press.MayAskForWorkflow("daily", false).ShouldBeTrue();
        press.MayAskForWorkflow("daily", true).ShouldBeFalse();
        press.MayAskForWorkflow("weekly", false).ShouldBeFalse();
        press.MayAskForWorkflow(null, false).ShouldBeFalse();

        var unit = new Access("lead", [new Reach(Perms.Manage, false, [Guid.NewGuid()])]);
        unit.ManagesWorkflows.ShouldBeFalse();
        unit.MayAskForWorkflow(null, false).ShouldBeTrue();
        unit.MayAskForWorkflow("daily", false).ShouldBeFalse();

        var all = new Access("admin", [new Reach(Perms.Manage, true, [])]);
        all.ManagesWorkflows.ShouldBeTrue();
        all.MayAskForWorkflow("daily", true).ShouldBeTrue();
        Access.None.ManagesWorkflows.ShouldBeFalse();
    }
}
