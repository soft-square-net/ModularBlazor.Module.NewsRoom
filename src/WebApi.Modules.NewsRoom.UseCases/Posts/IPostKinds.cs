namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

/// <summary>A post kind: a published DynamicFields root post field and its newest published version.</summary>
public sealed record PostKindInfo(string Key, int Version);

/// <summary>
/// The tenant's post kinds in DynamicFields (implemented in Infrastructure, as the caller). Both methods throw
/// <see cref="PostKindsUnavailableException"/> when DynamicFields cannot answer.
/// </summary>
public interface IPostKinds
{
    Task<IReadOnlyList<PostKindInfo>> ListAsync(CancellationToken ct);

    /// <summary>The values a published version defines: each key with its property kind (<c>Text</c>, <c>RichText</c>, <c>Asset</c>...).</summary>
    Task<IReadOnlyDictionary<string, string>> ValuesAsync(string key, int version, CancellationToken ct);
}

/// <summary>DynamicFields could not be reached, refused the call or did not answer properly.</summary>
public sealed class PostKindsUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
