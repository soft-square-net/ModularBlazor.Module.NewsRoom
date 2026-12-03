using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>One post the proposal becomes.</summary>
/// <param name="Categories">The primary one first; none: the proposal's suggested categories.</param>
/// <param name="WorkflowId">A workflow listed for the post's kind and press; none: the default.</param>
/// <param name="PressId">The press the categories are of; needed only when they are all categories of several presses.</param>
public sealed record ApprovalLine(string? PostKind, Guid SectionId, IReadOnlyList<string>? Categories, int? WorkflowId = null,
    string? PressId = null);

/// <summary>
/// A moderator approves a submitted proposal into one or more posts. The approval, its projects and their events are one
/// save; each draft post is made in Content afterwards, as the moderator. A draft that cannot be made does not undo the
/// approval: its project says why, and <c>POST /projects/{id}/draft</c> tries again.
/// </summary>
public sealed record ApproveProposalCommand(int Id, int Version, string? Note, IReadOnlyList<ApprovalLine>? Projects)
    : ICommand<Result<ApprovalDto>>;

public sealed class ApproveProposalHandler(IRepository<Proposal> proposals, IRepository<PostProject> projects, ProposalAccess access,
    ProjectChoices choices, PostWorkflowChoices workflows, DraftPosts drafts, ProjectViews views, IOptions<NewsRoomOptions> options,
    TimeProvider clock)
    : ICommandHandler<ApproveProposalCommand, Result<ApprovalDto>>
{
    public async ValueTask<Result<ApprovalDto>> Handle(ApproveProposalCommand command, CancellationToken ct)
    {
        var loaded = await proposals.ModeratedAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(ApprovalDto)!);
        var proposal = loaded.Value;
        if (proposal.State != ProposalState.Submitted)
            return Result<ApprovalDto>.Conflict($"Only a submitted proposal can be decided; this one is {proposal.State}.");

        var lines = command.Projects ?? [];
        var most = options.Value.MaxProjectsPerApproval;
        if (lines.Count == 0 || lines.Count > most)
            return Result<ApprovalDto>.Invalid(new ValidationError("projects", $"An approval makes 1 to {most} posts."));

        var chosen = new List<(ProjectChoice Choice, Selection Workflow, TimeSpan Time)>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i] is not { } line)
                return Result<ApprovalDto>.Invalid(new ValidationError($"projects[{i}]", "The line is empty."));
            var categories = line.Categories is { Count: > 0 } own ? own : proposal.SuggestedCategories;
            var checkedLine = await choices.CheckAsync(line.PostKind, line.SectionId, categories, $"projects[{i}]", ct, line.PressId);
            if (!checkedLine.IsSuccess) return checkedLine.Map(_ => default(ApprovalDto)!);
            var workflow = await workflows.SelectAsync(checkedLine.Value.PostKind, checkedLine.Value.PressId, line.WorkflowId,
                $"projects[{i}]", ct);
            if (!workflow.IsSuccess) return workflow.Map(_ => default(ApprovalDto)!);
            var time = await choices.ProcessingTimeAsync(checkedLine.Value, ct);
            if (!time.IsSuccess) return time.As<ApprovalDto>();
            chosen.Add((checkedLine.Value, workflow.Value, time.Value));
        }

        var me = access.UserId!;
        var now = clock.GetUtcNow();
        proposal.Approve(me, command.Note, now);
        var made = chosen
            .Select(c => PostProject.Approve(proposal, c.Choice.PostKind, c.Choice.SectionId, c.Choice.SectionPath,
                c.Choice.Categories, me, command.Note, now,
                new ProjectPlan(c.Choice.PressId, c.Workflow.Workflow, now + c.Time)))
            .ToList();
        // One save: the repositories share the request's DbContext, so this writes the approved proposal (already tracked),
        // the projects and every event's outbox row together, or none of them.
        await projects.AddRangeAsync(made, ct);

        // From here the approval stands, whatever Content answers.
        var approved = ProposalDto.From(proposal);
        var results = new List<PostProject>();
        var contentDown = false;
        foreach (var id in made.Select(p => p.Id).ToList())
        {
            var project = await projects.FirstOrDefaultAsync(new ProjectByIdSpec(id), ct)
                          ?? throw new InvalidOperationException($"Project {id} is gone.");
            // Once one answer is lost, the others are left for a retry rather than each waiting for a time-out.
            if (!contentDown) contentDown = (await drafts.CreateAsync(project, me, abandonEarlier: false, ct)).Status == ResultStatus.Unavailable;
            results.Add(await projects.FirstOrDefaultAsync(new ProjectByIdSpec(id), ct) ?? project);
        }
        return new ApprovalDto(approved, await views.OfAsync(results, ct));
    }
}
