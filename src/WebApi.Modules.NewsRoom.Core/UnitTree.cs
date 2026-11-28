namespace soft.square.net.WebApi.Modules.NewsRoom.Core;

/// <summary>Organization's unit paths, <c>/{root}/.../{unit}</c> with 32-digit ids, as stored text.</summary>
public static class UnitTree
{
    /// <summary>The ids on the path, the unit itself first and the root last.</summary>
    public static IEnumerable<string> NearestFirst(string unitPath) =>
        unitPath.Split('/', StringSplitOptions.RemoveEmptyEntries).Reverse();

    /// <summary>The path after the unit at <paramref name="oldPath"/> moved to <paramref name="newPath"/>.</summary>
    public static string Rebased(string path, string oldPath, string newPath) =>
        path == oldPath || path.StartsWith(oldPath + "/", StringComparison.Ordinal) ? newPath + path[oldPath.Length..] : path;
}
