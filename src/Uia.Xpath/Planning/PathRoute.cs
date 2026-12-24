using System.Text.RegularExpressions;

namespace Uia.Xpath.Planning;

/// <summary>
/// Describes a downward path that can open one level at a time instead of reading the whole tree.
/// </summary>
/// <param name="Steps">Leading child steps, each relative to an element matched by the previous one.</param>
/// <param name="Tail">The rest of the path from its first descendant step, or empty text.</param>
/// <param name="Position">A number or last() applied to a parenthesized path, or empty text.</param>
internal sealed partial record PathRoute(
    PathRoute.RouteStep[] Steps,
    string Tail,
    string Position
)
{
    #region *** Constants    ***

    // A test reads only the element's own attributes, so unread descendants cannot change its result.
    private const string TestPattern =
        """(?:@[\w.-]+(?:\s*[=!<>]{1,2}\s*(?:'(?:''|[^'])*'|"(?:""|[^"])*"|\d+(?:\.\d+)?))?|(?:contains|starts-with|ends-with|matches)\(\s*@[\w.-]+\s*,\s*(?:'(?:''|[^'])*'|"(?:""|[^"])*")\s*\))""";

    // A position counts siblings only, and every sibling of an opened level is present.
    private const string StepPattern =
        @"(?:[A-Za-z]+|\*)(?:\[\s*(?:\d+|last\(\)|" + TestPattern + @"(?:\s+(?:and|or)\s+" + TestPattern + @")*)\s*\])*";

    // Every step moves down, which keeps the matched branches separate and in document order.
    private const string RoutePattern =
        @"(?:\./)?(?<steps>" + StepPattern + "(?:/" + StepPattern + ")*)"
        + "(?<tail>//" + StepPattern + "(?://?" + StepPattern + ")*)?";

    #endregion

    #region *** Methods      ***

    // Returns null for any syntax outside the proven subset, so the planner keeps the full evaluator.
    internal static PathRoute? NewRoute(string expression, bool isNative)
    {
        // Prefer the plain path. Only a grouped path can carry a position over all its matches.
        var plain = GetPlainPattern().Match(expression);
        var match = plain.Success
            ? plain
            : GetGroupedPattern().Match(expression);

        // Axes, variables, unions and nested paths can observe nodes that a route never reads.
        if (!match.Success)
        {
            return null;
        }

        // Anchor each step to its parent so one compiled expression serves every matched parent.
        var steps = GetStepPattern()
            .Matches(match.Groups["steps"].Value)
            .Select(step => NewStep("./" + step.Value, isNative));
        var tail = match.Groups["tail"];

        // The tail stays whole because positions below a descendant step need complete sibling lists.
        return new PathRoute(
            Steps: [.. steps],
            Tail: tail.Success
                ? "." + tail.Value
                : "",
            Position: match.Groups["position"].Value
        );
    }

    // A linear engine keeps hostile locators from causing excessive backtracking.
    [GeneratedRegex(
        @"\A\(\s*" + RoutePattern + @"\s*\)\[\s*(?<position>\d+|last\(\))\s*\]\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking
    )]
    private static partial Regex GetGroupedPattern();

    // Match the entire expression so an unsupported suffix can never be dropped.
    [GeneratedRegex(
        @"\A" + RoutePattern + @"\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking
    )]
    private static partial Regex GetPlainPattern();

    // Separate a trailing position because UIA conditions cannot count siblings.
    [GeneratedRegex(
        @"\A(?<base>.*?)(?:\[\s*(?<position>\d+|last\(\))\s*\])?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Singleline
    )]
    private static partial Regex GetPositionPattern();

    // Split only text that already matched a route, so quoted slashes stay inside their step.
    [GeneratedRegex(StepPattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex GetStepPattern();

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
