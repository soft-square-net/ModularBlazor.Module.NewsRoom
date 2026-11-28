using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Forms;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>The messages and checks the proposal use cases share.</summary>
public static class ProposalResults
{
    public static string NotFoundMessage(int id) => $"Proposal {id} was not found.";

    public static string StaleMessage(int id, int current, int read) =>
        $"Proposal {id} is at version {current}, not {read}; reload it and try again.";

    /// <summary>Checks a requested page against the module's settings.</summary>
    public static Result CheckPage(int page, int pageSize, int maxPageSize) =>
        page < 1 ? Result.Invalid(new ValidationError(nameof(page), "The page starts at 1."))
        : pageSize < 1 || pageSize > maxPageSize ? Result.Invalid(new ValidationError(nameof(pageSize), $"The page size is 1 to {maxPageSize}."))
        : Result.Success();
}

/// <summary>
/// DynamicFields' problems as an Ardalis result: <c>Invalid</c>, each error marked <see cref="Code"/> with its JSON
/// Pointer as identifier. The endpoints answer 422 with them in <c>problems</c>.
/// </summary>
public static class ProblemErrors
{
    public const string Code = "proposal.invalid";

    public static Result<T> Invalid<T>(IReadOnlyList<ProposalProblem> problems) =>
        Result<T>.Invalid([.. problems.Select(p => new ValidationError(p.Path, p.Message, Code, ValidationSeverity.Error))]);

    /// <summary>The problems of a failed result; empty when it is not one of these.</summary>
    public static IReadOnlyList<ProposalProblem> Of(Ardalis.Result.IResult result) =>
        [.. result.ValidationErrors.Where(e => e.ErrorCode == Code).Select(e => new ProposalProblem(e.Identifier, e.ErrorMessage))];
}
