using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Bindings;

/// <summary>PUT /bindings/{id}: changes the workflow a binding runs.</summary>
public sealed class Update : IEndpoint
{
    /// <summary>The request body; <c>Version</c> is the binding's as the caller read it.</summary>
    public sealed record BindingChange(int Version, string DefinitionId, int? DefinitionVersion = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPut("/{id:int}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_UpdateBinding")
            .WithSummary("Changes the workflow a binding runs.");

    private static async Task<Results<Ok<BindingDto>, ProblemHttpResult>> HandleAsync(int id, BindingChange body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateBindingCommand(id, body.Version, body.DefinitionId, body.DefinitionVersion), ct)).ToOkResult();
}
