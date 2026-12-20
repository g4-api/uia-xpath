using System.Text;
using System.Text.RegularExpressions;

using Uia.Xpath.Properties;

namespace Uia.Xpath.Planning
{
    /// <summary>
    /// Describes a normalized query and the exact projection required by its execution strategy.
    /// </summary>
    internal sealed record QueryPlan(
        string Expression,
        string Strategy,
        string Reason,
        Match Candidate,
        string[] Attributes,
        bool IncludeText,
        bool Scoped,
        bool ObjectModel,
        bool Desktop
    );

    /// <summary>
    /// Recognizes safe native filters and preserves XPath semantics for general expressions.
    /// </summary>
    internal static partial class QueryPlanner
    {
        #region *** Fields       ***

        // Only context-independent filters qualify for native narrowing. Never split a general XPath.
        private static readonly Regex s_candidate = new(
            """\A(?<axis>\.//|\./|//|child::|descendant::|)(?<tag>[A-Za-z]+)(?:\[(?:@(?<key>Name|AutomationId|ClassName)=(?<quote>['"])(?<value>[^'"]*)\k<quote>|(?<filter>(?:matches|contains|starts-with|ends-with)\(@(?<field>Name|AutomationId|ClassName),\s*(?:'[^']*'|"[^"]*")\)))\])?\z""",
            RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1)
        );

        // A scoped plan requires two independent named steps and cannot cross an anchor boundary.
        private static readonly Regex s_anchor = new(
            """\A(?<start>\.//?[A-Za-z]+(?:\[@(?:Name|AutomationId|ClassName)=(?:'[^']+'|"[^"]+")\])?)(?<tail>//?[A-Za-z].*)\z""",
            RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1)
        );

        // Mask strings and EQName URIs before interpreting names, delimiters or resource calls.
        private static readonly Regex s_tokens = new(
            """'(?:''|[^'])*'|"(?:""|[^"])*"|Q\{[^{}]*\}|[\p{L}_][\p{L}\p{M}\p{Nd}_.-]*|\(:|:\)|::|//|\s+|.""",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2)
        );

        // Deny both direct calls and named references to resource or dynamic lookup functions.
        private static readonly HashSet<string> s_external = new(StringComparer.Ordinal)
        {
            "doc", "doc-available", "collection", "uri-collection", "unparsed-text",
            "unparsed-text-lines", "unparsed-text-available", "json-doc", "environment-variable",
            "available-environment-variables", "function-lookup", "transform", "load-xquery-module",
            "parse-xml", "parse-xml-fragment", "put"
        };

        #endregion

        #region *** Methods      ***

        [GeneratedRegex(
            @"^/(root|desktop)(?=/|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
        )]
        private static partial Regex GetDesktopPattern();

        // Recognize a complete leading segment only. Prefixes in literals and predicates stay untouched.
        internal static string? GetDesktopPath(string path, bool compatible)
        {
            var marker = GetDesktopPattern().Match(path);

            var alias = marker.Value.Equals("/root", StringComparison.OrdinalIgnoreCase);

            if (!marker.Success || alias && !compatible)
            {
                return null;
            }

            // An explicit context step keeps the suffix relative even under strict XPath semantics.
            return "." + path[marker.Length..];
        }

        // Compile only syntax and property demand here. The plan never inspects a live provider.
        internal static QueryPlan NewPlan(string source, bool compatibility, bool optimize)
        {
            // Resolve only complete legacy root markers so /RootPane remains a normal name test.
            var path = source.Trim();
            var relative = GetDesktopPath(path, compatibility);
            var desktop = relative != null;
            path = relative ?? path;

            // Record original whitespace between tokens so operators and names cannot fuse.
            var tokens = GetTokens(path, out var spaces);
            var expression = new StringBuilder();
            var attributes = new HashSet<string>(StringComparer.Ordinal);
            var all = false;
            var objectModel = false;
            var predicateDepth = 0;

            for (var index = 0; index < tokens.Count; index++)
            {
                // Distinguish node tests from function names, variables and quoted XPath data.
                var token = tokens[index];
                var separated = spaces.Contains(index);
                var previous = index == 0 ? "" : tokens[index - 1];
                var next = tokens.ElementAtOrDefault(index + 1);

                // Reject indirect references as well as calls before the evaluator can load resources.
                if (s_external.Contains(token) && next is "(" or "#")
                {
                    throw new UnauthorizedAccessException($"Blocked XPath function '{token}'.");
                }

                // Wildcard and reflective operations need attributes absent from explicit name tests.
                var qualified = next?.StartsWith("Q{", StringComparison.Ordinal) == true;

                // A named attribute step requests the same property with either XPath axis spelling.
                var attributeAxis = token == "::" && previous == "attribute";
                var attributeStep = token == "@" || attributeAxis;
                var kindTest = attributeAxis && tokens.ElementAtOrDefault(index + 2) == "(";

                // A wildcard or node test may inspect any attribute, including one absent from the locator.
                var inspectAttributes = attributeStep && (next == "*" || qualified || kindTest)
                    || token == "attribute" && next != "::";

                if (inspectAttributes || next == "#"
                    || token is "attribute-node" or "path" or "serialize" or "deep-equal")
                {
                    all = true;
                }

                // Route legacy ObjectModel steps through the raw projection without adding a namespace.
                if (compatibility && next == ":"
                    && token.Equals("ObjectModel", StringComparison.OrdinalIgnoreCase))
                {
                    objectModel = true;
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
                    token = token == "/" && next == null ? "." : "." + token;
                }

                if (attributeStep && !kindTest && next != null)
                {
                    // Consume the name only when a known alias exists. Preserve wildcards and QNames.
                    var partial = compatibility && token == "@"
                        && next.StartsWith("Partial", StringComparison.OrdinalIgnoreCase);
                    var name = partial ? next[7..] : next;

                    // Request the canonical value only once even when the locator mixes aliases.
                    if (tokens.ElementAtOrDefault(index + 2) != ":"
                        && PropertyCatalog.Aliases.TryGetValue(name, out var canonical)
                        && (compatibility || name == canonical))
                    {
                        attributes.Add(canonical);

                        if (compatibility)
                        {
                            token += canonical;
                            index++;

                            // Consume the full equality atom so punctuation inside the literal stays data.
                            if (partial)
                            {
                                var literal = tokens.ElementAtOrDefault(index + 2);

                                if (tokens.ElementAtOrDefault(index + 1) != "=" || literal?[0] is not ('\'' or '"'))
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
                if (expression.Length > 0 && separated)
                {
                    expression.Append(' ');
                }

                expression.Append(token);
            }

            // Strict expressions retain original lexical spacing and comments.
            var normalized = compatibility ? expression.ToString() : path;
            var candidate = s_candidate.Match(normalized);
            var anchor = s_anchor.Match(normalized);
            var scoped = optimize && !objectModel && anchor.Success
                && s_candidate.IsMatch("." + anchor.Groups["tail"].Value);

            if (scoped)
            {
                // The complete original expression still runs over the union of all matching subtrees.
                candidate = s_candidate.Match(anchor.Groups["start"].Value);
            }

            // Restrict pushdown to canonical UIA names and nonempty native equality conditions.
            var tag = candidate.Groups["tag"].Value;
            var eligible = optimize && !objectModel && candidate.Success
                && candidate.Groups["axis"].Value != "//"
                && (!candidate.Groups["key"].Success || candidate.Groups["value"].Length > 0)
                && PropertyCatalog.Controls.TryGetValue(tag, out var id)
                && PropertyCatalog.Tags[id] == tag;

            // Use the complete evaluator whenever the native path lacks a proof of equivalence.
            scoped &= eligible;
            var hybrid = scoped || candidate.Groups["filter"].Success;
            var strategy = eligible ? hybrid ? "Hybrid" : "Native" : "Full";
            var reason = scoped ? "Native subtree anchors"
                : eligible ? "Independent control filter" : "Preserve full XPath context";

            // Wildcard queries expose one attribute per property, regardless of alias count.
            string[] properties = all
                ? [.. PropertyCatalog.Aliases.Values.Distinct()]
                : [.. attributes];

            return new QueryPlan(
                normalized,
                strategy,
                reason,
                candidate,
                properties,
                !candidate.Success && !TestStructureOnly(normalized),
                scoped,
                objectModel,
                desktop
            );
        }

        // Skip expensive text patterns only for paths that select named elements without atomization.
        [GeneratedRegex(@"\A[.\w/]+(?:\[(?:\d+|last\(\))\])?\z", RegexOptions.CultureInvariant)]
        private static partial Regex GetStructuralPattern();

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

        private static bool TestStructureOnly(string expression)
        {
            return GetStructuralPattern().IsMatch(expression)
                || GetAttributePattern().IsMatch(expression)
                || GetAttributeSequencePattern().IsMatch(expression);
        }

        private static List<string> GetTokens(string expression, out HashSet<int> spaces)
        {
            // XPath comments nest and can contain unmatched quotes. Skip them before lexical analysis.
            var tokens = new List<string>();
            spaces = [];

            for (var offset = 0; offset < expression.Length;)
            {
                // Each match consumes a complete literal, name or delimiter before comment processing.
                var match = s_tokens.Match(expression, offset);
                offset += match.Length;

                if (match.Value == "(:")
                {
                    // Treat a comment as whitespace so adjacent XPath keywords remain separate.
                    spaces.Add(tokens.Count);
                    var depth = 1;

                    while (depth > 0 && offset < expression.Length)
                    {
                        // Nested comments consume two delimiter characters or one ordinary character.
                        var pair = expression.AsSpan(offset);
                        var change = pair.StartsWith("(:") ? 1 : pair.StartsWith(":)") ? -1 : 0;
                        depth += change;
                        offset += change == 0 ? 1 : 2;
                    }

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

            return tokens;
        }

        #endregion
    }
}
