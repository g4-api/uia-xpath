using System.Text.Json;
using System.Xml;

using Uia.Xpath.Evaluation;

namespace Uia.Xpath.Planning;

/// <summary>
/// Shares compiled XPath across one resolver's contexts without retaining live elements or bound values.
/// </summary>
internal sealed class QueryPlanCache
{
    #region *** Fields       ***

    // Static mode and capacity are fixed for the lifetime of this cache.
    private readonly XPathResolverOptions _options;

    // Share the evaluator's processor while each invocation loads a separate selector.
    private readonly IXPathEvaluator _evaluator;

    // Only compilation and eviction run under this dictionary's lock.
    private readonly Dictionary<string, CompiledPlan> _plans = [];

    // Insertion order gives bounded, deterministic eviction.
    private readonly Queue<string> _keys = new();

    #endregion

    #region *** Constructors ***

    internal QueryPlanCache(XPathResolverOptions options, IXPathEvaluator evaluator)
    {
        // Keep both dependencies for the cache lifetime because every key assumes the same settings.
        _options = options;
        _evaluator = evaluator;
    }

    #endregion

    #region *** Methods      ***

    internal CompiledPlan GetPlan(XPathQuery query, XPathDiagnostics report)
    {
        // Only the new bound API translates compiler failures into locator exceptions.
        try
        {
            return GetCompiledPlan(query, report);
        }
        catch (Exception e) when (query?.Origin != null && e is FormatException or Saxon.Api.SaxonApiException)
        {
            // Preserve the compiler's diagnostic while keeping the engine out of the public contract.
            throw new InvalidSelectorException(e.Message, e);
        }
    }

    private CompiledPlan GetCompiledPlan(XPathQuery query, XPathDiagnostics report)
    {
        // Validate the static context before touching the cache or calling the XPath compiler.
        var view = GetValidatedView(query, _options.TreeView);

        // Only bound contexts have a proven document. Arbitrary caller contexts still require validation.
        var isOptimized = _options.EnableOptimization && (query.Context == null || query.Origin != null)
            && view == AutomationTreeViews.DriverDefault;

        // A compiled expression depends on variable names and namespaces, never on live values.
        var key = JsonSerializer.Serialize(new
        {
            query.Expression,
            isOptimized,
            query.Namespaces,
            Names = query.Variables.Keys.Order(StringComparer.Ordinal)
        });

        lock (_plans)
        {
            // Keep exactly one compiled expression per static context.
            if (_plans.TryGetValue(key, out var existing))
            {
                report.CacheHit = true;

                // A hit reuses the compiled selector and skips the planner.
                return existing;
            }

            // Only a context-independent predicate can be evaluated against an isolated candidate.
            var isCompatible = _options.Mode == XPathModes.Compatibility;
            var plan = QueryPlanner.NewPlan(query.Expression, isCompatible, isOptimized);
            var expression = plan.Strategy == "Hybrid" && !plan.Scoped
                ? $"self::*[{plan.Candidate.Groups["filter"].Value}]"
                : plan.Expression;

            // Compile before inserting the key so failed plans never evict working entries.
            var evaluate = _evaluator.NewExpression(expression, query);
            var compiled = new CompiledPlan(plan, evaluate);

            // Cache only successful compilations. Eviction never holds on to root or variable values.
            if (_options.CacheCapacity > 0)
            {
                // Evict in insertion order under the same lock used by lookups.
                if (_plans.Count >= _options.CacheCapacity)
                {
                    _plans.Remove(_keys.Dequeue());
                }

                _keys.Enqueue(key);
                _plans.Add(key, compiled);
            }

            // The plan works for this call even when caching is disabled.
            return compiled;
        }

        // Both plan inspection and execution use this validation before storing any state.
        // Attribute malformed nested values to their owning query so callers can locate the input.
        static string GetValidatedView(XPathQuery query, string defaultView)
        {
            // Reject incomplete requests before dereferencing bindings or constructing a cache key.
            ArgumentNullException.ThrowIfNull(argument: query);

            // Report any missing input against the query that owns it.
            if (query.Root == null || string.IsNullOrWhiteSpace(query.Expression)
                || query.Namespaces == null || query.Variables == null)
            {
                const string Message = "A root, nonempty XPath and both binding collections are required.";
                throw new ArgumentException(Message, nameof(query));
            }

            // Reject unsupported view names instead of silently switching trees.
            var view = query.TreeView ?? defaultView;

            // An unknown name is a configuration error, not a request for the default view.
            if (view is not (AutomationTreeViews.Raw or AutomationTreeViews.Content
                or AutomationTreeViews.Control or AutomationTreeViews.DriverDefault))
            {
                const string Message = "Unknown UI Automation tree view.";
                throw new ArgumentException(Message, nameof(query));
            }

            // The resolved view decides whether native shortcuts are allowed.
            return view;
        }
    }

    #endregion

    #region *** Nested Types ***

    // Pair the immutable syntax plan with a factory for fresh per-call Saxon selectors.
    internal sealed record CompiledPlan(
        QueryPlan Plan,
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> Evaluate
    );

    #endregion
}
