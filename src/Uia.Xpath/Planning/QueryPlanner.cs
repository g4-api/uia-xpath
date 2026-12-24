using System.Text;
using System.Text.RegularExpressions;

using Uia.Xpath.Properties;

namespace Uia.Xpath.Planning;

/// <summary>
/// Describes a normalized query and the exact projection required by its execution strategy.
/// </summary>
/// <param name="Expression">The normalized XPath passed to the compiler.</param>
/// <param name="Strategy">Native, Hybrid or Full.</param>
/// <param name="Reason">Why the planner chose the strategy, for diagnostics.</param>
/// <param name="Candidate">The parsed step that supplies the native condition.</param>
/// <param name="Attributes">Canonical names of the only properties the reader requests.</param>
/// <param name="IncludeText">Whether the expression can use an element's string value.</param>
/// <param name="Scoped">Whether the original path runs over matching subtrees instead of one tree.</param>
/// <param name="ObjectModel">Whether the locator requested the driver's raw projection.</param>
/// <param name="Desktop">Whether a leading directive moves the search to the automation root.</param>
/// <param name="Route">The levels to open one at a time, or null when another strategy applies.</param>
internal sealed record QueryPlan(
    string Expression,
    string Strategy,
    string Reason,
    Match Candidate,
    string[] Attributes,
    bool IncludeText,
    bool Scoped,
    bool ObjectModel,
    bool Desktop,
    PathRoute? Route
);

/// <summary>
/// Recognizes safe native filters and preserves XPath semantics for general expressions.
/// </summary>
internal static partial class QueryPlanner
{
    #region *** Constants    ***

    // Only context-independent filters qualify for native narrowing. Never split a general XPath.
    private static readonly Regex CandidatePattern = new(
        """\A(?<axis>\.//|\./|//|child::|descendant::|)(?<tag>[A-Za-z]+)(?:\[(?:@(?<key>Name|AutomationId|ClassName)=(?<quote>['"])(?<value>[^'"]*)\k<quote>|(?<filter>(?:matches|contains|starts-with|ends-with)\(@(?<field>Name|AutomationId|ClassName),\s*(?:'[^']*'|"[^"]*")\)))\])?\z""",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    // A scoped plan requires two independent named steps and cannot cross an anchor boundary.
    private static readonly Regex AnchorPattern = new(
        """\A(?<start>\.//?[A-Za-z]+(?:\[@(?:Name|AutomationId|ClassName)=(?:'[^']+'|"[^"]+")\])?)(?<tail>//?[A-Za-z].*)\z""",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    // Mask strings and EQName URIs before interpreting names, delimiters or resource calls.
    private static readonly Regex TokenPattern = new(
        """'(?:''|[^'])*'|"(?:""|[^"])*"|Q\{[^{}]*\}|[\p{L}_][\p{L}\p{M}\p{Nd}_.-]*|\(:|:\)|::|//|\s+|.""",
        RegexOptions.Singleline,
        TimeSpan.FromSeconds(2)
    );

    // Deny both direct calls and named references to resource or dynamic lookup functions.
    private static readonly HashSet<string> ExternalFunctions = new(StringComparer.Ordinal)
    {
        "doc",
        "doc-available",
        "collection",
        "uri-collection",
        "unparsed-text",
        "unparsed-text-lines",
        "unparsed-text-available",
        "json-doc",
        "environment-variable",
        "available-environment-variables",
        "function-lookup",
        "transform",
        "load-xquery-module",
        "parse-xml",
        "parse-xml-fragment",
        "put"
    };

    #endregion

    #region *** Methods      ***

    // Returns an empty match when the step needs the evaluator, so success alone allows a native search.
    internal static Match GetCandidate(string step)
    {
        var candidate = CandidatePattern.Match(step);

        // The pattern accepts any name. The catalog decides whether UIA knows it.
        return TestCandidate(candidate)
            ? candidate
            : Match.Empty;
    }

    // Recognize a complete leading segment only. Prefixes in literals and predicates stay untouched.
    internal static string? GetDesktopPath(string path, bool compatible)
    {
        // Read the marker once because its length also locates the rest of the path.
        var marker = GetDesktopPattern().Match(path);
        var name = marker.Groups["name"].Value;
        var isAlias = name.Equals("root", StringComparison.OrdinalIgnoreCase);

        // The older /root alias is a driver convention, so strict mode leaves it unchanged.
        if (!marker.Success || (isAlias && !compatible))
        {
            return null;
        }

        // An explicit context step keeps the suffix relative even under strict XPath semantics.
        // Opening parentheses stay in place because a position after the group still applies to it.
        return marker.Groups["open"].Value + "." + path[marker.Length..];
    }

    // Compile only syntax and property demand here. The plan never inspects a live provider.
    internal static QueryPlan NewPlan(string source, bool compatibility, bool optimize)
    {
        // Resolve only complete legacy root markers so /RootPane remains a normal name test.
        var path = source.Trim();
        var relative = GetDesktopPath(path, compatibility);
        var isDesktop = relative != null;
        path = relative ?? path;

        // Record original whitespace between tokens so operators and names cannot fuse.
        var tokens = GetTokens(path, out var spaces);
        var expression = new StringBuilder();
        var attributes = new HashSet<string>(StringComparer.Ordinal);
        var isEveryPropertyRequested = false;
        var isObjectModel = false;
        var predicateDepth = 0;

        // Rewrite driver syntax one token at a time and collect the properties the query reads.
        for (var index = 0; index < tokens.Count; index++)
        {
            // Distinguish node tests from function names, variables and quoted XPath data.
            var token = tokens[index];
            var isSeparated = spaces.Contains(index);
            var previous = index == 0
                ? ""
                : tokens[index - 1];
            var next = tokens.ElementAtOrDefault(index + 1);

            // Reject indirect references as well as calls before the evaluator can load resources.
            if (ExternalFunctions.Contains(token) && next is "(" or "#")
            {
                throw new UnauthorizedAccessException($"Blocked XPath function '{token}'.");
            }

            // Wildcard and reflective operations need attributes absent from explicit name tests.
            var isQualified = next?.StartsWith("Q{", StringComparison.Ordinal) == true;

            // A named attribute step requests the same property with either XPath axis spelling.
            var isAttributeAxis = token == "::" && previous == "attribute";
            var isAttributeStep = token == "@" || isAttributeAxis;
            var isKindTest = isAttributeAxis && tokens.ElementAtOrDefault(index + 2) == "(";

            // A wildcard or node test may inspect any attribute, including one absent from the locator.
            var isInspectingAttributes = (isAttributeStep && (next == "*" || isQualified || isKindTest))
                || (token == "attribute" && next != "::");

            // Request every property when the expression can observe attributes it does not name.
            if (isInspectingAttributes || next == "#"
                || token is "attribute-node" or "path" or "serialize" or "deep-equal")
            {
                isEveryPropertyRequested = true;
            }

            // Route legacy ObjectModel steps through the raw projection without adding a namespace.
            if (compatibility && next == ":"
                && token.Equals("ObjectModel", StringComparison.OrdinalIgnoreCase))
            {
                isObjectModel = true;
                index++;
                continue;
            }

            // Inside a predicate, an absolute path starts at the document, even when grouped.
            // Leave an explicit .// relative to the predicate's dynamic context.
            predicateDepth += token switch
            {
                "[" => 1,
                "]" => -1,
                _ => 0
            };

            // At the driver entry point, a leading slash searches below the supplied element.
            if (compatibility && predicateDepth == 0 && token is "/" or "//"
                && previous is "" or "(" or "|" or ",")
            {
                token = token == "/" && next == null
                    ? "."
                    : "." + token;
            }

            // Map a known alias to its canonical property before the expression is compiled.
            if (isAttributeStep && !isKindTest && next != null)
            {
                // Consume the name only when a known alias exists. Preserve wildcards and QNames.
                var isPartial = compatibility && token == "@"
                    && next.StartsWith("Partial", StringComparison.OrdinalIgnoreCase);
                var name = isPartial
                    ? next["Partial".Length..]
                    : next;

                // Request the canonical value only once even when the locator mixes aliases.
                if (tokens.ElementAtOrDefault(index + 2) != ":"
                    && PropertyCatalog.Aliases.TryGetValue(name, out var canonical)
                    && (compatibility || name == canonical))
                {
                    attributes.Add(canonical);

                    // Strict mode records the property but leaves the source text unchanged.
                    if (compatibility)
                    {
                        token += canonical;
                        index++;

                        // Consume the full equality atom so punctuation inside the literal stays data.
                        if (isPartial)
                        {
                            var literal = tokens.ElementAtOrDefault(index + 2);
                            var isEquality = tokens.ElementAtOrDefault(index + 1) == "=";

                            // Without a quoted value there is no text to match.
                            if (!isEquality || literal?[0] is not ('\'' or '"'))
                            {
                                throw new FormatException("Partial aliases require a quoted equality test.");
                            }

                            token = $"contains({token}, {literal})";
                            index += 2;
                        }
                    }
                }
            }
            else if (compatibility && previous is not ("$" or "@" or ":" or "?")
                && !previous.StartsWith("Q{", StringComparison.Ordinal)
                && next is not ("(" or ":" or "::")
                && PropertyCatalog.Controls.TryGetValue(token, out var control))
            {
                // Only normalize control tests. Variable names and function calls remain case sensitive.
                token = PropertyCatalog.Tags[control];
            }

            // Preserve required separators for keywords but leave paths and operators compact.
            if (expression.Length > 0 && isSeparated)
            {
                expression.Append(' ');
            }

            expression.Append(token);
        }

        // Strict expressions retain original lexical spacing and comments.
        var normalized = compatibility
            ? expression.ToString()
            : path;
        var candidate = CandidatePattern.Match(normalized);
        var anchor = AnchorPattern.Match(normalized);
        var isScoped = optimize && !isObjectModel && anchor.Success
            && CandidatePattern.IsMatch("." + anchor.Groups["tail"].Value);

        // A two-step path takes its native condition from the first step.
        if (isScoped)
        {
            // The complete original expression still runs over the union of all matching subtrees.
            candidate = CandidatePattern.Match(anchor.Groups["start"].Value);
        }

        // The native driver view is the only one whose searches match these conditions.
        var isNative = optimize && !isObjectModel;
        var isEligible = isNative && TestCandidate(candidate);
        isScoped &= isEligible;

        // One native search answers a single step. Longer downward paths open one level at a time.
        var route = !optimize || (isEligible && !isScoped)
            ? null
            : PathRoute.NewRoute(normalized, isNative);

        // The last descendant step can still use a native search below each matched element.
        if (route != null)
        {
            isScoped = false;
            candidate = isNative
                ? GetCandidate(route.Tail)
                : Match.Empty;
        }

        // Use the complete evaluator whenever the native path lacks a proof of equivalence.
        var isHybrid = isScoped || candidate.Groups["filter"].Success;
        var (strategy, reason) = (route != null, isEligible, isScoped, isHybrid) switch
        {
            (true, _, _, _) => ("Hybrid", "Level by level path"),
            (_, false, _, _) => ("Full", "Preserve full XPath context"),
            (_, _, true, _) => ("Hybrid", "Native subtree anchors"),
            (_, _, _, true) => ("Hybrid", "Independent control filter"),
            _ => ("Native", "Independent control filter")
        };

        // Wildcard queries expose one attribute per property, regardless of alias count.
        string[] properties = isEveryPropertyRequested
            ? [.. PropertyCatalog.Aliases.Values.Distinct()]
            : [.. attributes];

        // Skip element text when the native condition or the path structure proves it unnecessary.
        return new QueryPlan(
            Expression: normalized,
            Strategy: strategy,
            Reason: reason,
            Candidate: candidate,
            Attributes: properties,
            IncludeText: route == null && !candidate.Success && !TestStructureOnly(normalized),
            Scoped: isScoped,
            ObjectModel: isObjectModel,
            Desktop: isDesktop,
            Route: route
        );
    }

    // Direct property lookups and scalar predicates never need the element's implicit text.
    [GeneratedRegex(
        """\A(?:(?:[.\w/-]+/)?(?:@|attribute::)(?:[\w.-]+|\*)|[.\w/-]+\[\s*(?:@|attribute::)[\w.-]+\s*(?:[=!<>]{1,2}\s*(?:'[^']*'|"[^"]*"|-?\d+(?:\.\d+)?)\s*)?\])\z""",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking
    )]
    private static partial Regex GetAttributePattern();

    // Coordinate pairs and other sequences of attributes also require no implicit text child.
    [GeneratedRegex(
        @"\A\(\s*@[\w.-]+(?:\s*,\s*@[\w.-]+)*\s*\)\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking
    )]
    private static partial Regex GetAttributeSequencePattern();

    // Match a whole leading segment so /RootPane and /DesktopPane stay ordinary names.
    [GeneratedRegex(
        @"^(?<open>(?:\(\s*)*)/(?<name>root|desktop)(?=/|\s*\)|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex GetDesktopPattern();

    // Skip expensive text patterns only for paths that select named elements without atomization.
    [GeneratedRegex(@"\A[.\w/]+(?:\[(?:\d+|last\(\))\])?\z", RegexOptions.CultureInvariant)]
    private static partial Regex GetStructuralPattern();

    private static List<string> GetTokens(string expression, out HashSet<int> spaces)
    {
        // XPath comments nest and can contain unmatched quotes. Skip them before lexical analysis.
        var tokens = new List<string>();
        spaces = [];

        // Scan left to right so quotes and comments are recognized in source order.
        for (var offset = 0; offset < expression.Length;)
        {
            // Each match consumes a complete literal, name or delimiter before comment processing.
            var match = TokenPattern.Match(expression, offset);
            offset += match.Length;

            // A comment can contain anything, including quotes and brackets.
            if (match.Value == "(:")
            {
                // Treat a comment as whitespace so adjacent XPath keywords remain separate.
                spaces.Add(tokens.Count);
                var depth = 1;

                // Follow the nesting depth to the matching close delimiter.
                while (depth > 0 && offset < expression.Length)
                {
                    // Nested comments consume two delimiter characters or one ordinary character.
                    var pair = expression.AsSpan(offset);
                    var isOpening = pair.StartsWith("(:");
                    var isClosing = pair.StartsWith(":)");

                    // Move past the characters just read so a delimiter is never counted twice.
                    if (isOpening)
                    {
                        depth++;
                    }
                    else if (isClosing)
                    {
                        depth--;
                    }

                    offset += isOpening || isClosing
                        ? 2
                        : 1;
                }

                // Reject an open comment instead of silently dropping the rest of the locator.
                if (depth != 0)
                {
                    throw new FormatException("Unterminated XPath comment.");
                }
            }
            else if (string.IsNullOrWhiteSpace(match.Value))
            {
                spaces.Add(tokens.Count);
            }
            else
            {
                tokens.Add(match.Value);
            }
        }

        // List positions match the indexes recorded in spaces.
        return tokens;
    }

    private static bool TestCandidate(Match candidate)
    {
        // Restrict pushdown to canonical UIA names and nonempty native equality conditions.
        var tag = candidate.Groups["tag"].Value;

        // A document-wide axis or an unknown name needs the complete evaluator.
        return candidate.Success
            && candidate.Groups["axis"].Value != "//"
            && (!candidate.Groups["key"].Success || candidate.Groups["value"].Length > 0)
            && PropertyCatalog.Controls.TryGetValue(tag, out var id)
            && PropertyCatalog.Tags[id] == tag;
    }

    private static bool TestStructureOnly(string expression)
    {
        // Any one of these shapes proves that the query never reads an element's string value.
        return GetStructuralPattern().IsMatch(expression)
            || GetAttributePattern().IsMatch(expression)
            || GetAttributeSequencePattern().IsMatch(expression);
    }

    #endregion
}
