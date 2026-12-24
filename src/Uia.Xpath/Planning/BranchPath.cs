using System.Text.RegularExpressions;

namespace Uia.Xpath.Planning;

/// <summary>
/// Proves that the rest of a path reads nothing outside the subtree of the elements it starts from.
/// </summary>
/// <param name="IsRising">Whether the path can select an element above its starting point.</param>
/// <param name="IsValue">Whether the path ends in an attribute instead of an element.</param>
internal sealed partial record BranchPath(bool IsRising, bool IsValue)
{
    #region *** Fields       ***

    // These functions read their arguments only. Any other call could reach an unread element.
    private static readonly HashSet<string> LocalFunctions = new(StringComparer.Ordinal)
    {
        "abs",
        "and",
        "boolean",
        "ceiling",
        "concat",
        "contains",
        "count",
        "empty",
        "ends-with",
        "exists",
        "false",
        "floor",
        "last",
        "lower-case",
        "matches",
        "node",
        "normalize-space",
        "not",
        "number",
        "or",
        "position",
        "replace",
        "round",
        "starts-with",
        "string",
        "string-length",
        "substring",
        "text",
        "tokenize",
        "translate",
        "true",
        "upper-case"
    };

    #endregion

    #region *** Methods      ***

    // Splits a path at its own separators. An empty list means that the text is not one plain path.
    internal static List<PathStep> GetSteps(string path)
    {
        // Track brackets so separators inside a predicate stay with their step.
        var steps = new List<PathStep>();
        var depth = 0;
        var start = 0;
        var separator = "";

        // Offsets keep the original text of every step, including its spacing.
        foreach (var token in QueryPlanner.GetRawTokens(path))
        {
            // A comment can hide any delimiter, so leave such a path to the full evaluator.
            if (token.Value == "(:")
            {
                return [];
            }

            depth += token.Value switch
            {
                "[" or "(" => 1,
                "]" or ")" => -1,
                _ => 0
            };

            // A closing bracket without its opening one belongs to a larger expression.
            if (depth < 0)
            {
                return [];
            }

            // Only a separator outside every bracket starts the next step.
            if (depth != 0 || token.Value is not ("/" or "//"))
            {
                continue;
            }

            // The text before the first separator is empty in every path that starts with one.
            if (token.Index > 0)
            {
                steps.Add(new PathStep(separator, path[start..token.Index]));
            }

            separator = token.Value;
            start = token.Index + token.Length;
        }

        // The last step has no separator after it.
        steps.Add(new PathStep(separator, path[start..]));

        // An unclosed bracket means that the steps were not separated reliably.
        return depth == 0
            ? steps
            : [];
    }

    // Returns null when any step could depend on an element outside the opened branches.
    internal static BranchPath? NewPath(PathStep[] steps, int height)
    {
        // Count levels below the starting element. A negative level lies above it.
        // The height is the number of known elements above the start, up to the receiver.
        var level = 0;
        var isRising = false;
        var isValue = false;

        // Follow the path in order because each step starts where the previous one ended.
        foreach (var step in steps)
        {
            // Read the axis first because it decides the level of the step.
            var match = GetAxisPattern().Match(step.Text);

            // Functions, values and operators have no fixed position in the tree.
            if (!match.Success || isValue)
            {
                return null;
            }

            // The abbreviated forms name the same axes as their full spelling.
            var axis = (match.Groups["parent"].Success, match.Groups["axis"].Value) switch
            {
                (true, _) => "parent",
                (_, "") => "child",
                (_, "@") => "attribute",
                (_, var name) => name
            };
            var isDescending = axis is "child" or "descendant" or "descendant-or-self";

            // Below an unread element nothing is known, so only an opened branch can be descended.
            // A descendant separator reads the whole subtree and is proven for a child step only.
            if ((isDescending && level < 0) || (step.Separator == "//" && (axis != "child" || level < 0)))
            {
                return null;
            }

            // Siblings of the starting element itself are outside the branch.
            if (axis.EndsWith("-sibling", StringComparison.Ordinal) && level < 1)
            {
                return null;
            }

            // An ancestor can lie at any level above, up to the desktop.
            level = axis switch
            {
                "child" or "descendant" => level + 1,
                "parent" => level - 1,
                "ancestor" or "ancestor-or-self" => -height,
                _ => level
            };

            // Above the receiver, a parent step would select the document instead of an element.
            if (level < -height)
            {
                return null;
            }

            isRising |= level < 0;
            isValue = axis == "attribute";

            // Above the branch only the element's own attributes are complete.
            var predicates = match.Groups["predicates"].Value;
            var isLocal = level < 0
                ? PathRoute.TestPlainStep("*" + predicates)
                : TestPredicates(predicates, hasSiblings: level > 0);

            // One unsafe predicate is enough to need the whole document.
            if (!isLocal)
            {
                return null;
            }
        }

        // Two branches can reach the same attribute above them, and plain values cannot be merged.
        if (isRising && isValue)
        {
            return null;
        }

        // Every step stays inside the branches or moves straight up from them.
        return new BranchPath(isRising, isValue);
    }

    // Separate the axis and name from the predicates. Parent steps have no name in the short form.
    [GeneratedRegex(
        @"\A\s*(?:(?<parent>\.\.)|(?:(?<axis>child|descendant|descendant-or-self|self|parent|ancestor|ancestor-or-self|following-sibling|preceding-sibling|attribute)::|(?<axis>@))?(?:[A-Za-z][\w.-]*|\*))\s*(?<predicates>\[.*\])?\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Singleline
    )]
    private static partial Regex GetAxisPattern();

    private static bool TestPredicates(string predicates, bool hasSiblings)
    {
        // Keep the previous tokens because their meaning depends on the text around them.
        var tokens = QueryPlanner.GetRawTokens(predicates);
        var depth = 0;
        var previous = "";
        var isSeparated = false;

        // Accept known local constructs only, so new syntax falls back to the full evaluator.
        for (var index = 0; index < tokens.Length; index++)
        {
            var token = tokens[index].Value;

            // Whitespace matters because a slash after it starts an absolute path.
            if (string.IsNullOrWhiteSpace(token))
            {
                isSeparated = true;
                continue;
            }

            // Text between two predicates would be an operator outside the path.
            if (depth == 0 && token != "[")
            {
                return false;
            }

            depth += token switch
            {
                "[" or "(" => 1,
                "]" or ")" => -1,
                _ => 0
            };

            // Look ahead past nothing: a call or an axis is written without a space.
            var next = tokens.ElementAtOrDefault(index + 1)?.Value ?? "";
            var isName = char.IsLetter(token[0]);

            // Decide by the kind of token. Everything not listed here is harmless punctuation.
            var isLocal = (token, next) switch
            {
                ("$" or "#" or "!" or "?" or "{" or "(:", _) => false,
                ("/" or "//", _) => !isSeparated && TestOperand(previous),
                (".", _) => previous != ".",
                ("*", _) => previous is "/" or "//" or "::" or "@" or "[" or "(",
                (_, "(") when isName => LocalFunctions.Contains(token),
                (_, "::") when isName => TestAxis(token, hasSiblings),
                _ => !token.StartsWith("Q{", StringComparison.Ordinal)
            };

            // Stop at the first construct that could leave the branch.
            if (!isLocal)
            {
                return false;
            }

            previous = token;
            isSeparated = false;
        }

        // Every token is known to stay inside the branch.
        return true;

        // Tells whether an axis stays inside the subtree that was read.
        // Sibling axes also need the siblings of the tested element itself.
        static bool TestAxis(string axis, bool hasSiblings)
        {
            // Parent and ancestor axes are left out because a path could descend from them again.
            return axis is "attribute" or "child" or "descendant" or "descendant-or-self" or "self"
                || (hasSiblings && axis is "following-sibling" or "preceding-sibling");
        }

        // Tells whether a slash continues a relative path instead of starting at the document.
        // Only the end of a step can come directly before such a slash.
        static bool TestOperand(string token)
        {
            return token is "*" or "]" or ")" or "."
                || (token.Length > 0 && char.IsLetter(token[0]));
        }
    }

    #endregion

    #region *** Nested Types ***

    // Holds one step together with the separator written before it.
    internal sealed record PathStep(string Separator, string Text);

    #endregion
}
