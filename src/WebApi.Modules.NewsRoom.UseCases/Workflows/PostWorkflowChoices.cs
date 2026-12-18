using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

/// <summary>What was chosen for one post; <see cref="Workflow"/> is null when none is listed for it.</summary>
public sealed record Selection(ChosenWorkflow? Workflow);

/// <summary>
/// The workflow of one post, taken from the list by its kind (or the entries for any type) and press only. An id that is not listed for them, whether it
/// is another press's, waits for its check, belongs to another tenant or does not exist, gets the same refusal.
/// </summary>
public sealed class PostWorkflowChoices(IReadRepository<PostWorkflow> workflows)
{
    /// <summary>The entries a post of this kind and press may run.</summary>
    public async Task<IReadOnlyList<PostWorkflow>> ForAsync(string postKind, string pressId, CancellationToken ct) =>
        [.. (await workflows.ListAsync(new PostWorkflowsForPostSpec(postKind), ct)).Where(w => w.Choosable && w.Serves(postKind, pressId))];

    /// <summary>
    /// The one asked for, else the default (see <see cref="PostWorkflow.DefaultFor"/>). 400 naming <c>{at}.workflowId</c> for one
    /// the post may not run, and when workflows are listed but none is the default and none was asked for.
    /// </summary>
    public async Task<Result<Selection>> SelectAsync(string postKind, string pressId, int? wanted, string at, CancellationToken ct)
    {
        var candidates = await ForAsync(postKind, pressId, ct);
        var chosen = wanted is { } id
            ? candidates.FirstOrDefault(w => w.Id == id)
            : PostWorkflow.DefaultFor(candidates, postKind, pressId);
        if (chosen is not null) return new Selection(Copy(chosen));
        if (wanted is not null)
            return Bad(at, $"Workflow {wanted} is not listed for the post kind '{postKind}' of press '{pressId}'.");
        return candidates.Count == 0
            ? new Selection(null)
            : Bad(at, "Choose the workflow: none is the default for this post.");
    }

    private static ChosenWorkflow Copy(PostWorkflow w) =>
        new(w.Id, w.DefinitionId, w.DefinitionVersion!.Value, w.Name, w.NameAr, w.IsSystem);

    private static Result<Selection> Bad(string at, string message) =>
        Result<Selection>.Invalid(new ValidationError($"{at}.workflowId", message));
}
