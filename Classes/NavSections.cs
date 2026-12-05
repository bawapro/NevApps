namespace NevApps.Classes;

/// <summary>
///     Top-level shell sections in app-bar order. Swipe +1 is next (left swipe); -1 is previous.
///     Both ends wrap. Detail routes (edit/view/announce/…) are not sections.
/// </summary>
public static class NavSections
{
    public const int Next = 1, Previous = -1;

    public const string Home = "/",
        Expense = "/expense-tracker/add",
        Mileage = "/mileage-tracker/add",
        Shenshai = "/shenshai/view",
        Steps = "/steps-tracker/add",
        Settings = "/view-settings",
        Support = "/view-support";

    public static readonly IReadOnlyList<string> Canonical =
    [
        Home,
        Expense,
        Mileage,
        Shenshai,
        Steps,
        Settings,
        Support
    ];

    /// <summary>Identifies record-list routes that participate in view-page swiping.</summary>
    public static bool IsViewRoute(string relativePath) => ViewSection(relativePath) is not null;

    /// <summary>
    ///     Finds the neighboring enabled menu and opens its view route, preserving app-bar order and wraparound.
    ///     Menus with a single page use their existing route.
    /// </summary>
    public static string? ViewNeighbor(string relativePath, int direction, Features features)
    {
        var section = ViewSection(relativePath) ?? CanonicalShell(relativePath);
        if (section is null)
            return null;
        var target = Neighbor(section, direction, features);
        return target switch
        {
            Expense => "/expense-tracker/view",
            Mileage => "/mileage-tracker/view",
            Shenshai => "/reminders?view=true",
            Steps => "/steps-tracker/view",
            _ => target
        };
    }

    private static string? ViewSection(string relativePath) => Normalize(relativePath).ToLowerInvariant() switch
    {
        "expense-tracker/view" => Expense,
        "mileage-tracker/view" => Mileage,
        "steps-tracker/view" => Steps,
        "reminders" => Shenshai,
        _ => null
    };

    public static bool IsShellRoute(string relativePath)
    {
        var path = "/" + Normalize(relativePath);
        if (path.Length > 1)
            path = path.TrimEnd('/');

        foreach (var known in Canonical)
            if (string.Equals(known, path, StringComparison.OrdinalIgnoreCase))
                return true;

        return false;
    }

    public static IReadOnlyList<string> VisiblePages(Features features, string? currentPath = null)
    {
        var pages = new List<string>(8);

        foreach (var path in Canonical)
            if (IsEnabled(path, features))
                pages.Add(path);

        var current = CanonicalShell(currentPath);
        if (current is not null && !pages.Exists(p => string.Equals(p, current, StringComparison.OrdinalIgnoreCase)))
        {
            var insertAt = CanonicalIndex(current);
            var i = 0;
            while (i < pages.Count && CanonicalIndex(pages[i]) < insertAt)
                i++;
            pages.Insert(i, current);
        }

        return pages;
    }

    public static string? Neighbor(string relativePath, int direction, Features features)
    {
        if (direction is not (Next or Previous))
            return null;

        var pages = VisiblePages(features, relativePath);
        if (pages.Count < 2)
            return null;

        var index = IndexOf(relativePath, pages);
        if (index < 0)
            return null;

        var count = pages.Count;
        var next = ((index + direction) % count + count) % count;
        return pages[next];
    }

    public static int IndexOf(string relativePath, IReadOnlyList<string> pages)
    {
        var path = CanonicalShell(relativePath);
        if (path is null)
            return -1;

        for (var i = 0; i < pages.Count; i++)
            if (string.Equals(pages[i], path, StringComparison.OrdinalIgnoreCase))
                return i;

        return -1;
    }

    /// <summary>
    ///     Circular offset of <paramref name="index" /> relative to <paramref name="selected" />.
    ///     Neighbors are -1 and +1 so the last page sits left of the first.
    ///     Two pages are ambiguous both ways; <paramref name="dragX" /> picks the incoming side.
    /// </summary>
    public static int Slot(int index, int selected, int count, double dragX = 0)
    {
        if (count <= 1)
            return 0;
        if (index == selected)
            return 0;

        var slot = ((index - selected) % count + count) % count;
        if (count == 2)
            return dragX > 0 ? -1 : 1;
        if (slot > count / 2)
            slot -= count;
        return slot;
    }

    public static string? CanonicalShell(string? relativePath)
    {
        var path = "/" + Normalize(relativePath);
        if (path.Length > 1)
            path = path.TrimEnd('/');

        foreach (var known in Canonical)
            if (string.Equals(known, path, StringComparison.OrdinalIgnoreCase))
                return known;

        return null;
    }

    private static bool IsEnabled(string path, Features features)
    {
        return path switch
        {
            Home => features.Expense || features.Mileage || features.Shenshai,
            Expense => features.Expense,
            Mileage => features.Mileage,
            Shenshai => features.Shenshai,
            Steps => features.Steps,
            Settings => true,
            Support => features.Admin,
            _ => false
        };
    }

    private static int CanonicalIndex(string path)
    {
        for (var i = 0; i < Canonical.Count; i++)
            if (string.Equals(Canonical[i], path, StringComparison.OrdinalIgnoreCase))
                return i;

        return Canonical.Count;
    }

    private static string Normalize(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return string.Empty;

        var path = relativePath.Trim();
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0)
            path = path[..cut];
        return path.Trim('/');
    }

    public readonly record struct Features(
        bool Expense,
        bool Mileage,
        bool Shenshai,
        bool Steps,
        bool Admin);
}
