using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Bindings;

/// <summary>POST /bindings: binds a post kind or a content kind to a workflow on a unit and the units below it.</summary>
public sealed class Create : IEndpoint
{
    /// <summary>The request body. Without a definition version the latest published one runs.</summary>
    public sealed record NewBinding(string KindType, string Kind, Guid UnitId, string DefinitionId, int? DefinitionVersion = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_CreateBinding")
            .WithSummary("Binds a kind to a workflow on a unit.");

    private static async Task<Results<Created<BindingDto>, ProblemHttpResult>> HandleAsync(NewBinding body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateBindingCommand(body.KindType, body.Kind, body.UnitId, body.DefinitionId, body.DefinitionVersion), ct))
        .ToCreatedResult(b => $"/api/newsroom/bindings/{b.Id}");
}
