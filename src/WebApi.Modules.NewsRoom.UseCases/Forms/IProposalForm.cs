using System.Text.Json;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Forms;

/// <summary>One problem DynamicFields found with a proposal's values: a JSON Pointer (<c>/content/title</c>) and its message.</summary>
public sealed record ProposalProblem(string Path, string Message);

/// <summary>What checking a proposal's values against the form gave.</summary>
public abstract record FormCheck
{
    private FormCheck() { }

    /// <summary>The values match version <paramref name="Version"/> of the form.</summary>
    public sealed record Valid(int Version) : FormCheck;

    /// <summary>The values do not match; every problem DynamicFields found.</summary>
    public sealed record Invalid(IReadOnlyList<ProposalProblem> Problems) : FormCheck;

    /// <summary>The tenant has no published <c>proposal.default</c> field: nothing can be submitted until it is set up.</summary>
    public sealed record NotPublished : FormCheck;
}

/// <summary>
/// The proposal's form in DynamicFields: the tenant's newest published version of the field <c>proposal.default</c>
/// (implemented in Infrastructure over DynamicFields' API).
/// </summary>
public interface IProposalForm
{
    /// <summary>
    /// Checks the values against the newest published version. Only a <see cref="FormCheck.Valid"/> answer passes; when
    /// DynamicFields cannot answer, this throws <see cref="ProposalFormUnavailableException"/> and nothing passes.
    /// </summary>
    Task<FormCheck> CheckAsync(JsonElement values, CancellationToken ct);
}

/// <summary>DynamicFields could not be reached, refused the call or did not answer properly (the API answers 503).</summary>
public sealed class ProposalFormUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
