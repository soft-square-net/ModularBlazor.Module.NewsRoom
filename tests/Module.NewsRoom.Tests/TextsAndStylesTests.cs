using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.Module.NewsRoom.Tests;

/// <summary>
/// Arabic and English: every text the module shows has an Arabic entry (the keys are the English texts, so English
/// needs no file), and the file ships inside the module. RTL and the theme: the stylesheet uses logical sides only and
/// theme tokens for colours.
/// </summary>
public partial class TextsAndStylesTests
{
    private static readonly string ModuleDir = Path.Combine(RepoRoot(), "src", "Module.NewsRoom");

    internal static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ModularBlazor.Module.NewsRoom.slnx"))) return dir.FullName;
        throw new InvalidOperationException("The repository root (ModularBlazor.Module.NewsRoom.slnx) was not found.");
    }

    private static IEnumerable<string> Sources(string pattern) =>
        Directory.EnumerateFiles(ModuleDir, pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static Dictionary<string, string> Arabic() =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(ModuleDir, "i18n", "ar.json")))!;

    /// <summary>L["..."] in the sources, plus the texts that are looked up by variable.</summary>
    private static IReadOnlyList<string> Keys()
    {
        var keys = new List<string>();
        foreach (var file in Sources("*.razor").Concat(Sources("*.cs")))
            keys.AddRange(LocalizedText().Matches(File.ReadAllText(file)).Select(m => Regex.Unescape(m.Groups[1].Value)));
        keys.AddRange(ProposalStateText.All);
        keys.AddRange(ProjectStateText.All.Select(ProjectStateText.Of));

        var assembly = typeof(NewsRoomPageBase).Assembly;
        keys.AddRange(assembly.GetCustomAttributes<MenuLinkAttribute>().Select(a => a.Title));
        keys.AddRange(assembly.GetCustomAttributes<MenuGroupAttribute>().Select(a => a.Title));
        keys.AddRange(assembly.GetCustomAttributes<DockPanelAttribute>().Select(a => a.Title));
        keys.Add(assembly.GetCustomAttribute<ClientModuleAttribute>()!.NavTitle!);
        return [.. keys.Where(k => !string.IsNullOrEmpty(k) && k != "English text").Distinct()];
    }

    [GeneratedRegex(@"\bL\[""((?:[^""\\]|\\.)*)""")]
    private static partial Regex LocalizedText();

    [Fact]
    public void Every_state_of_a_proposal_has_a_text() => ProposalStateText.All.ShouldBe(Enum.GetNames<ProposalState>(), ignoreOrder: true);

    [Fact]
    public void Every_state_of_a_project_has_a_text() => ProjectStateText.All.ShouldBe(Enum.GetNames<ProjectState>(), ignoreOrder: true);

    [Fact]
    public void Every_text_has_an_arabic_translation()
    {
        var arabic = Arabic();
        var keys = Keys();

        keys.Count.ShouldBeGreaterThan(15);
        keys.Where(k => !arabic.ContainsKey(k)).ShouldBeEmpty();
    }

    [Fact]
    public void No_translation_is_left_over()
    {
        var keys = Keys().ToHashSet(StringComparer.Ordinal);

        Arabic().Keys.Where(k => k != "$comment" && !keys.Contains(k)).ShouldBeEmpty();
    }

    [Fact]
    public void Translations_keep_their_placeholders()
    {
        foreach (var (key, text) in Arabic().Where(e => e.Key != "$comment"))
        {
            var expected = Placeholder().Matches(key).Select(m => m.Value).Order().ToList();
            Placeholder().Matches(text).Select(m => m.Value).Order().ToList().ShouldBe(expected, $"\"{key}\"");
            text.ShouldNotBeNullOrWhiteSpace(key);
        }
    }

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    [Fact]
    public void Pages_pass_their_error_and_not_the_word_Error()
    {
        // A string parameter written Error="Error" is the literal text: every page would show a red "Error".
        Sources("*.razor").Where(f => File.ReadAllText(f).Contains("Error=\"Error\"", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    [Fact]
    public void No_menu_link_is_marked_on_another_links_page()
    {
        // The platform's menu marks a link by prefix.
        var links = typeof(NewsRoomPageBase).Assembly.GetCustomAttributes<MenuLinkAttribute>().Select(a => a.Href).ToList();

        links.Where(a => links.Any(b => b.StartsWith(a + "/", StringComparison.Ordinal))).ShouldBeEmpty();
    }

    [Fact]
    public void My_proposals_is_in_the_menu_only_for_those_who_can_propose()
    {
        var link = typeof(NewsRoomPageBase).Assembly.GetCustomAttributes<MenuLinkAttribute>()
            .Single(a => a.Href == "newsroom/proposals");

        link.Permissions.ShouldBe(["newsroom.propose"]);
    }

    [Fact]
    public void The_arabic_file_ships_inside_the_module()
    {
        using var stream = typeof(NewsRoomPageBase).Assembly.GetManifestResourceStream("i18n/ar.json");

        stream.ShouldNotBeNull();
        using var reader = new StreamReader(stream);
        JsonSerializer.Deserialize<Dictionary<string, string>>(reader.ReadToEnd())!.ShouldContainKey("My proposals");
    }

    [Fact]
    public void The_stylesheet_mirrors_in_rtl_and_takes_its_colours_from_the_theme()
    {
        var css = File.ReadAllText(Path.Combine(ModuleDir, "wwwroot", "newsroom.css"));

        PhysicalSide().Matches(css).Select(m => m.Value).ShouldBeEmpty();
        HexColour().Matches(css).Select(m => m.Value).ShouldBeEmpty();
        RawColourFunction().Matches(css).Select(m => m.Value).ShouldBeEmpty();
        Regex.Matches(css, @"var\(--(?!mud-)[\w-]+").Select(m => m.Value).ShouldBeEmpty();
    }

    [GeneratedRegex(@"(?:(?:margin|padding|border)-(?:left|right)|(?<![-\w])(?:left|right)\s*:|text-align\s*:\s*(?:left|right)|float\s*:\s*(?:left|right))")]
    private static partial Regex PhysicalSide();

    [GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b")]
    private static partial Regex HexColour();

    [GeneratedRegex(@"\b(?:rgba?|hsla?)\((?!\s*var\()")]
    private static partial Regex RawColourFunction();

    [Fact]
    public void Every_page_is_on_the_module_route_prefix()
    {
        var routes = typeof(NewsRoomPageBase).Assembly.GetTypes()
            .SelectMany(t => t.GetCustomAttributes<Microsoft.AspNetCore.Components.RouteAttribute>())
            .Select(r => r.Template).ToList();

        routes.ShouldBe(
        [
            "/newsroom", "/newsroom/proposals", "/newsroom/proposals/new", "/newsroom/proposals/{Id:int}", "/newsroom/queue",
            "/newsroom/queue/{Id:int}", "/newsroom/projects",
            "/newsroom/projects/{Id:guid}", "/newsroom/moderation-board", "/newsroom/project-board", "/newsroom/admin/workflows", "/newsroom/admin/bindings", "/newsroom/admin/routing", "/newsroom/admin/workload",
        ], ignoreOrder: true);
    }
}
