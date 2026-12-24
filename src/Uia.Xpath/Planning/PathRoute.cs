using System.Text.RegularExpressions;

namespace Uia.Xpath.Planning;

/// <summary>
/// Describes a path that can follow live elements instead of reading the whole tree.
/// </summary>
/// <param name="Steps">Leading child steps, each relative to an element matched by the previous one.</param>
/// <param name="Tail">The part that starts below the last leading step, or empty text.</param>
/// <param name="Candidate">The parsed tail when UIA can search for it, otherwise an empty match.</param>
/// <param name="TailPosition">A number or last() that counts tail matches below one parent, or empty text.</param>
/// <param name="Rise">The number of parent steps after the tail.</param>
/// <param name="After">Child steps that continue from those parents.</param>
/// <param name="Position">A number or last() applied to a parenthesized path, or empty text.</param>
/// <param name="Branch">What the tail can select when the evaluator runs it on whole branches.</param>
internal sealed partial record PathRoute(
    PathRoute.RouteStep[] Steps,
    string Tail,
    Match Candidate,
    string TailPosition,
    int Rise,
    PathRoute.RouteStep[] After,
    string Position,
    BranchPath? Branch
)
{
    #region *** Constants    ***

    // A test reads only the element's own attributes, so unread descendants cannot change its result.
    private const string TestPattern =
        """(?:@[\w.-]+(?:\s*[=!<>]{1,2}\s*(?:'(?:''|[^'])*'|"(?:""|[^"])*"|\d+(?:\.\d+)?))?|(?:contains|starts-with|ends-with|matches)\(\s*@[\w.-]+\s*,\s*(?:'(?:''|[^'])*'|"(?:""|[^"])*")\s*\))""";

    // A position counts siblings only, and every sibling of an opened level is present.
    private const string StepPattern =
        @"(?:[A-Za-z]+|\*)(?:\[\s*(?:\d+|last\(\)|" + TestPattern + @"(?:\s+(?:and|or)\s+" + TestPattern + @")*)\s*\])*";

    // Leading steps and the tail move down. Parent steps can follow, with more child steps after them.
    private const string RoutePattern =
        @"\A(?:(?:\./)?(?<steps>" + StepPattern + "(?:/" + StepPattern + @")*)|(?<self>\.))"
        + "(?:(?<tail>//" + StepPattern + "(?://?" + StepPattern + ")*))?"
        + @"(?:(?<rise>(?:/\.\.)+)(?:/(?<after>" + StepPattern + "(?:/" + StepPattern + @")*))?)?\z";

    #endregion

    #region *** Methods      ***

    // Returns null when the path could observe an element that a route never reads.
    internal static PathRoute? NewRoute(string expression, bool isNative, bool isDesktop)
    {
        // A position after a group counts all matches, so keep it apart from the path itself.
        var group = GetGroupPattern().Match(expression);
        var path = group.Success
            ? group.Groups["path"].Value
            : expression;
        var position = group.Groups["position"].Value;

        // Prefer live searches. Reading matching branches covers more syntax but costs more.
        return NewLiveRoute(path, position, isNative)
            ?? NewBranchRoute(path, position, isNative, isDesktop);
    }

    // Tells whether one step tests only the element's own attributes and its position.
    internal static bool TestPlainStep(string step)
    {
        return GetPlainPattern().IsMatch(step);
    }

    // The path must be the whole group, or the position would apply to its last step only.
    [GeneratedRegex(
        @"\A\(\s*(?<path>.*?)\s*\)\[\s*(?<position>\d+|last\(\))\s*\]\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Singleline
    )]
    private static partial Regex GetGroupPattern();

    // Match one complete step so an unsupported suffix can never be dropped.
    [GeneratedRegex(
        @"\A" + StepPattern + @"\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking
    )]
    private static partial Regex GetPlainPattern();

    // Separate a trailing position because UIA conditions cannot count siblings.
    [GeneratedRegex(
        @"\A(?<base>.*?)(?:\[\s*(?<position>\d+|last\(\))\s*\])?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Singleline
    )]
    private static partial Regex GetPositionPattern();

    // A linear engine keeps hostile locators from causing excessive backtracking.
    [GeneratedRegex(RoutePattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex GetRoutePattern();

    // Split only text that already matched a route, so quoted slashes stay inside their step.
    [GeneratedRegex(StepPattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex GetStepPattern();

    private static PathRoute? NewBranchRoute(
        string path,
        string position,
        bool isNative,
        bool isDesktop
    )
    {
        // An explicit context step names the same start as a path without it.
        var relative = path.StartsWith("./", StringComparison.Ordinal)
            ? path[1..]
            : "/" + path;
        var steps = BranchPath.GetSteps(relative);

        // Open as many levels as possible one at a time because each one narrows the search.
        var count = steps
            .TakeWhile(step => step.Separator == "/" && TestPlainStep(step.Text))
            .Count();
        BranchPath? branch = null;

        // A sibling step needs one more level read. Give up a leading step until the rest is proven.
        // Without any leading step the branch would be the whole tree.
        while (count > 0 && count < steps.Count)
        {
            branch = BranchPath.NewPath([.. steps.Skip(count)], height: count);

            // Only a desktop path has every ancestor of its branches in the projection.
            if (branch != null && (isDesktop || !branch.IsRising))
            {
                break;
            }

            branch = null;
            count--;
        }

        // The path can observe elements that no branch contains.
        if (branch == null)
        {
            return null;
        }

        // The evaluator runs the remaining text once below every opened element.
        return new PathRoute(
            Steps: [.. steps.Take(count).Select(step => NewStep("./" + step.Text, isNative))],
            Tail: "." + string.Concat(steps.Skip(count).Select(step => step.Separator + step.Text)),
            Candidate: Match.Empty,
            TailPosition: "",
            Rise: 0,
            After: [],
            Position: position,
            Branch: branch
        );
    }

    private static PathRoute? NewLiveRoute(string path, string position, bool isNative)
    {
        // Other axes, variables, unions and nested paths need the evaluator.
        var match = GetRoutePattern().Match(path);

        // A context step alone names no level. Without that step, a leading slash means the document.
        if (!match.Success || (match.Groups["self"].Success && !match.Groups["tail"].Success))
        {
            return null;
        }

        // Separate the position first. The rest of the tail decides which siblings are counted.
        var steps = NewSteps(match.Groups["steps"].Value, isNative);
        var after = NewSteps(match.Groups["after"].Value, isNative);
        var rise = match.Groups["rise"].Value.Count(character => character == '/');
        var tail = match.Groups["tail"].Success
            ? "." + match.Groups["tail"].Value
            : "";
        var parts = GetPositionPattern().Match(tail);
        var candidate = isNative && tail.Length > 0
            ? QueryPlanner.GetCandidate(parts.Groups["base"].Value)
            : Match.Empty;

        // Without a native search, a tail needs its branch read, and a parent step needs that proof too.
        var isBranchNeeded = tail.Length > 0 && !candidate.Success;

        // Leave these paths to the branch route or the full evaluator.
        if (isBranchNeeded && (steps.Length == 0 || rise > 0))
        {
            return null;
        }

        // Never climb above the element that receives the search.
        var depth = tail.Length == 0
            ? steps.Length
            : steps.Length + 1;

        // The full evaluator knows what lies above the receiver.
        if (rise > depth)
        {
            return null;
        }

        // A native tail keeps its position apart because UIA conditions cannot count siblings.
        return new PathRoute(
            Steps: steps,
            Tail: tail,
            Candidate: candidate,
            TailPosition: candidate.Success
                ? parts.Groups["position"].Value
                : "",
            Rise: rise,
            After: after,
            Position: position,
            Branch: null
        );
    }

    private static RouteStep NewStep(string expression, bool isNative)
    {
        // Test the part before the position. It alone decides which siblings are counted.
        var parts = GetPositionPattern().Match(expression);
        var candidate = isNative
            ? QueryPlanner.GetCandidate(parts.Groups["base"].Value)
            : Match.Empty;

        // Text filters such as contains() need the evaluator, so they read the whole level.
        return new RouteStep(
            Expression: expression,
            Candidate: candidate.Groups["filter"].Success
                ? Match.Empty
                : candidate,
            Position: parts.Groups["position"].Value
        );
    }

    private static RouteStep[] NewSteps(string path, bool isNative)
    {
        // Anchor each step to its parent so one compiled expression serves every matched parent.
        return
        [
            .. GetStepPattern()
                .Matches(path)
                .Select(step => NewStep("./" + step.Value, isNative))
        ];
    }

    #endregion

    #region *** Nested Types ***

    // Keeps the full step for the evaluator next to the native condition that can replace it.
    internal sealed record RouteStep(
        string Expression,
        Match Candidate,
        string Position
    );

    #endregion
}
