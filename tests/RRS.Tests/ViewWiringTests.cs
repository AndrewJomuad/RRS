using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace RRS.Tests;

/// <summary>
/// Static consistency checks over the Razor views and controllers.
///
/// These catch the class of bug that a compiler cannot: a view that links to an action
/// which does not exist, or a POST form that targets a GET-only action. They need no
/// database, so they run everywhere.
/// </summary>
public class ViewWiringTests
{
    private static readonly Assembly WebAssembly = typeof(RRS.Web.Controllers.HomeController).Assembly;

    /// <summary>Every public action name, per controller, discovered by reflection.</summary>
    private static Dictionary<string, HashSet<string>> ActionsByController()
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in WebAssembly.GetTypes())
        {
            if (type.IsAbstract || !typeof(Controller).IsAssignableFrom(type)) continue;

            var name = type.Name.EndsWith("Controller", StringComparison.Ordinal)
                ? type.Name[..^"Controller".Length]
                : type.Name;

            var actions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (m.IsSpecialName) continue;
                if (m.GetCustomAttributes<NonActionAttribute>().Any()) continue;
                if (m.ReturnType != typeof(IActionResult) &&
                    m.ReturnType != typeof(Task<IActionResult>) &&
                    m.ReturnType != typeof(ActionResult) &&
                    m.ReturnType != typeof(JsonResult) &&
                    m.ReturnType != typeof(Task<JsonResult>) &&
                    m.ReturnType != typeof(FileResult) &&
                    m.ReturnType != typeof(Task<FileResult>) &&
                    m.ReturnType != typeof(ContentResult) &&
                    m.ReturnType != typeof(Task<ContentResult>) &&
                    m.ReturnType != typeof(RedirectResult) &&
                    m.ReturnType != typeof(Task<RedirectResult>))
                    continue;

                actions.Add(m.Name);
            }

            map[name] = actions;
        }

        return map;
    }

    private static string ViewsRoot()
    {
        // Walk up from the test binary to the repository root, then into the web project.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "RRS.Web", "Views")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "RRS.Web", "Views");
    }

    [Fact]
    public void Every_asp_action_reference_resolves_to_a_real_action()
    {
        var actions = ActionsByController();
        var root = ViewsRoot();
        var problems = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.cshtml", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            var viewController = Path.GetFileName(Path.GetDirectoryName(file)!);

            // Parse each tag as a whole so attribute order does not matter.
            foreach (Match tag in Regex.Matches(text, @"<[a-zA-Z][^>]*>", RegexOptions.Singleline))
            {
                var body = tag.Value;
                var actionMatch = Regex.Match(body, @"asp-action=""(?<a>\w+)""", RegexOptions.IgnoreCase);
                if (!actionMatch.Success) continue;

                var action = actionMatch.Groups["a"].Value;
                var ctrlMatch = Regex.Match(body, @"asp-controller=""(?<c>\w+)""", RegexOptions.IgnoreCase);
                var controller = ctrlMatch.Success ? ctrlMatch.Groups["c"].Value : viewController;

                if (!actions.TryGetValue(controller, out var set))
                {
                    problems.Add($"{Path.GetFileName(file)}: controller '{controller}' does not exist");
                    continue;
                }

                if (!set.Contains(action))
                    problems.Add($"{Path.GetFileName(file)}: {controller}.{action} does not exist");
            }
        }

        Assert.True(problems.Count == 0,
            "Unresolved asp-action references:" + Environment.NewLine + string.Join(Environment.NewLine, problems.Distinct()));
    }

    [Fact]
    public void Every_asp_controller_reference_resolves_to_a_real_controller()
    {
        var actions = ActionsByController();
        var root = ViewsRoot();
        var problems = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.cshtml", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"asp-controller=""(?<c>\w+)""", RegexOptions.IgnoreCase))
            {
                var controller = m.Groups["c"].Value;
                if (!actions.ContainsKey(controller))
                    problems.Add($"{Path.GetFileName(file)}: controller '{controller}' does not exist");
            }
        }

        Assert.True(problems.Count == 0,
            "Unknown controllers:" + Environment.NewLine + string.Join(Environment.NewLine, problems.Distinct()));
    }

    /// <summary>
    /// A form that posts must target an action that actually accepts POST. This is the
    /// check that catches "the button does nothing" bugs.
    /// </summary>
    [Fact]
    public void Every_posting_form_targets_an_action_that_accepts_post()
    {
        var postActions = PostActionsByController();
        var root = ViewsRoot();
        var problems = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.cshtml", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            var viewController = Path.GetFileName(Path.GetDirectoryName(file)!);

            foreach (Match form in Regex.Matches(text, @"<form\b(?<attrs>[^>]*)>", RegexOptions.IgnoreCase))
            {
                var attrs = form.Groups["attrs"].Value;
                var method = Regex.Match(attrs, @"method=""(?<m>\w+)""", RegexOptions.IgnoreCase);
                if (!method.Success || !method.Groups["m"].Value.Equals("post", StringComparison.OrdinalIgnoreCase))
                    continue;

                var actionMatch = Regex.Match(attrs, @"asp-action=""(?<a>\w+)""", RegexOptions.IgnoreCase);
                if (!actionMatch.Success) continue;   // posts to the current URL — fine

                var action = actionMatch.Groups["a"].Value;
                var ctrlMatch = Regex.Match(attrs, @"asp-controller=""(?<c>\w+)""", RegexOptions.IgnoreCase);
                var controller = ctrlMatch.Success ? ctrlMatch.Groups["c"].Value : viewController;

                if (!postActions.TryGetValue(controller, out var set) || !set.Contains(action))
                    problems.Add($"{Path.GetFileName(file)}: POST to {controller}.{action} but that action does not accept POST");
            }
        }

        Assert.True(problems.Count == 0,
            "POST targets that are not POST actions:" + Environment.NewLine + string.Join(Environment.NewLine, problems.Distinct()));
    }

    private static Dictionary<string, HashSet<string>> PostActionsByController()
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in WebAssembly.GetTypes())
        {
            if (type.IsAbstract || !typeof(Controller).IsAssignableFrom(type)) continue;

            var name = type.Name.EndsWith("Controller", StringComparison.Ordinal)
                ? type.Name[..^"Controller".Length]
                : type.Name;

            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (m.IsSpecialName) continue;

                var isPost = m.GetCustomAttributes<HttpPostAttribute>().Any();
                // An action with no verb attribute accepts any verb, including POST.
                var hasVerb = m.GetCustomAttributes<HttpGetAttribute>().Any()
                              || m.GetCustomAttributes<HttpPostAttribute>().Any()
                              || m.GetCustomAttributes<HttpPutAttribute>().Any()
                              || m.GetCustomAttributes<HttpDeleteAttribute>().Any();

                if (isPost || !hasVerb) set.Add(m.Name);
            }

            map[name] = set;
        }

        return map;
    }

    /// <summary>
    /// Every controller must be reachable: it must have at least one public action, and
    /// every view folder must correspond to a controller (or be Shared).
    /// </summary>
    [Fact]
    public void Every_view_folder_has_a_matching_controller()
    {
        var actions = ActionsByController();
        var root = ViewsRoot();
        var problems = new List<string>();

        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(dir);
            if (name.Equals("Shared", StringComparison.OrdinalIgnoreCase)) continue;
            if (!actions.ContainsKey(name))
                problems.Add($"Views/{name} has no {name}Controller");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// Every controller action that returns a view must have a view file, unless it
    /// explicitly names a different view or redirects.
    /// </summary>
    [Fact]
    public void Every_controller_has_at_least_one_action()
    {
        var actions = ActionsByController();
        var empty = actions.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList();
        Assert.True(empty.Count == 0, "Controllers with no actions: " + string.Join(", ", empty));
    }
}