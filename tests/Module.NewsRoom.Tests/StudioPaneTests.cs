using System.Reflection;
using Microsoft.AspNetCore.Components;
using soft.square.net.Module.NewsRoom.Model;
using soft.square.net.Module.NewsRoom.Panels;
using soft.square.net.ModularBlazor.Abstractions.Shell;

namespace soft.square.net.Module.NewsRoom.Tests;

/// <summary>The pane NewsRoom adds to the ContentDesigner studio, which only its declaration ties to that module.</summary>
public class StudioPaneTests
{
    [Fact]
    public void The_pane_is_declared_for_the_posts_of_the_content_designer()
    {
        var pane = typeof(NewsRoomPageBase).Assembly.GetCustomAttributes<DockPanelAttribute>().ShouldHaveSingleItem();

        pane.Id.ShouldBe("workflow-status");
        pane.ForStudio.ShouldBe("contentdesigner"); // ContentDesigner's StudioKeys.Studio
        pane.ForContext.ShouldBe(["content.post"]); // and StudioKeys.Post
        pane.Document.ShouldBeFalse();
        pane.Area.ShouldBe("right");
        // The platform drops a pane whose component is not in the declaring module's assembly.
        pane.Component.ShouldBe(typeof(WorkflowStatusPanel));
        pane.Component.Assembly.ShouldBe(typeof(NewsRoomPageBase).Assembly);
        pane.Permissions.ShouldBe(["newsroom.moderate", "newsroom.projects", "newsroom.workflow", "newsroom.propose"], ignoreOrder: true);
    }

    [Fact]
    public void The_host_can_give_the_pane_its_context()
    {
        var context = typeof(WorkflowStatusPanel).GetProperty("Context")!;

        context.PropertyType.ShouldBe(typeof(ContributionContext));
        context.GetCustomAttribute<ParameterAttribute>().ShouldNotBeNull();
    }

    [Theory]
    [InlineData("7", null, 7)]
    [InlineData(null, "8", 8)]
    [InlineData("7", "8", 7)]
    [InlineData(null, null, null)]
    [InlineData("", "8", null)]
    [InlineData("abc", null, null)]
    [InlineData("-3", null, null)]
    [InlineData("0", null, null)]
    public void The_open_post_comes_from_the_panes_context_then_the_pages(string? given, string? onPage, int? expected) =>
        StudioPane.PostId(given, onPage).ShouldBe(expected);
}
