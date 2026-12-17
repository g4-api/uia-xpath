using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml;

using Uia.Xpath.Evaluation;
using Uia.Xpath.Execution;
using Uia.Xpath.Planning;

using UIAutomationClient;

namespace Uia.Xpath
{
    /// <summary>
    /// Resolves XPath against live Windows automation elements on the caller's thread.
    /// </summary>
    /// <remarks>
    /// Reuse an instance for compiled queries. Keep automation work off the target application's UI thread.
    /// Each call owns its projection and leaves the returned COM references with the caller.
    /// </remarks>
    public sealed class XPathResolver
    {
        #region *** Fields       ***

        // A resolver owns its static configuration and bounded compiled expression cache.
        private readonly XPathResolverOptions _options;

        // Keep the external engine out of public contracts.
        private readonly IXPathEvaluator _evaluator;

        // Serialize cache updates only, leaving live provider operations outside the lock.
        private readonly Dictionary<string, CompiledPlan> _plans = [];

        // Insertion order bounds memory without retaining any query context.
        private readonly Queue<string> _keys = new();

        // Concurrent callers see only their own last operation.
        private readonly AsyncLocal<XPathDiagnostics?> _last = new();

        #endregion

        #region *** Constructors ***

        /// <summary>
        /// Starts in driver compatibility mode with bounded plan reuse.
        /// </summary>
        public XPathResolver() : this(new XPathResolverOptions())
        {
        }

        /// <summary>
        /// Selects the resolver defaults for all subsequent operations.
        /// </summary>
        public XPathResolver(XPathResolverOptions options) : this(options, new SaxonEvaluator())
        {
        }

        internal XPathResolver(XPathResolverOptions options, IXPathEvaluator evaluator)
        {
            // Validate all budgets before accepting a reusable configuration.
            ArgumentNullException.ThrowIfNull(argument: options);

            if (options.Mode is not (XPathModes.Strict or XPathModes.Compatibility)
                || options.Timeout <= TimeSpan.Zero || options.MaximumNodes < 1
                || options.MaximumDepth is < 1 or > 1024 || options.CacheCapacity < 0)
            {
                var message = "Invalid XPath mode, timeout, traversal limit or cache capacity.";
                throw new ArgumentOutOfRangeException(nameof(options), message);
            }

            // Bind the engine and its immutable defaults for the entire lifetime of the plan cache.
            _evaluator = evaluator;
            _options = options;
        }

        #endregion

        #region *** Properties   ***

        /// <summary>
        /// Returns the last execution report in this call context when diagnostics are enabled.
        /// </summary>
        public XPathDiagnostics? LastDiagnostics => _last.Value;

        #endregion

        #region *** Methods      ***

        /// <summary>
        /// Returns the first selected live element, or null for an empty sequence.
        /// </summary>
        /// <param name="query">Root, optional context, XPath bindings and cancellation for this call.</param>
        /// <returns>The first live match or null when no element matches.</returns>
        /// <exception cref="InvalidOperationException">A result is not an element or the provider is stale.</exception>
        public IUIAutomationElement? FindElement(XPathQuery query)
        {
            return GetElements(query, first: true).FirstOrDefault();
        }

        /// <summary>
        /// Searches from the supplied root with the resolver defaults.
        /// </summary>
        /// <param name="root">The live tree boundary and initial context element.</param>
        /// <param name="expression">An XPath expression in the configured mode.</param>
        /// <returns>The first live match or null when no element matches.</returns>
        /// <exception cref="InvalidOperationException">A result is not an element or the provider is stale.</exception>
        public IUIAutomationElement? FindElement(IUIAutomationElement root, string expression)
        {
            return FindElement(new XPathQuery { Root = root, Expression = expression });
        }

        /// <summary>
        /// Returns live elements in expression order and rejects non-element items.
        /// </summary>
        /// <param name="query">Root, optional context, XPath bindings and cancellation for this call.</param>
        /// <returns>An ordered collection, empty when the expression selects no elements.</returns>
        /// <exception cref="InvalidOperationException">A result is not an element or the provider is stale.</exception>
        public IReadOnlyList<IUIAutomationElement> FindElements(XPathQuery query)
        {
            return GetElements(query, first: false);
        }

        /// <summary>
        /// Returns all matching elements under the supplied root.
        /// </summary>
        /// <param name="root">The live tree boundary and initial context element.</param>
        /// <param name="expression">An XPath expression in the configured mode.</param>
        /// <returns>An ordered collection, empty when the expression selects no elements.</returns>
        /// <exception cref="InvalidOperationException">A result is not an element or the provider is stale.</exception>
        public IReadOnlyList<IUIAutomationElement> FindElements(
            IUIAutomationElement root,
            string expression
        )
        {
            return FindElements(new XPathQuery { Root = root, Expression = expression });
        }

        /// <summary>
        /// Returns a sequence of live elements, atomic values, maps or arrays.
        /// </summary>
        /// <param name="query">Root, optional context, XPath bindings and cancellation for this call.</param>
        /// <returns>A materialized sequence with live elements and CLR values.</returns>
        public IReadOnlyList<object> Evaluate(XPathQuery query)
        {
            return Invoke(query, first: false);
        }

        /// <summary>
        /// Evaluates a general expression with the supplied root as its dynamic context.
        /// </summary>
        /// <param name="root">The live tree boundary and initial context element.</param>
        /// <param name="expression">An XPath expression in the configured mode.</param>
        /// <returns>A materialized sequence with live elements and CLR values.</returns>
        public IReadOnlyList<object> Evaluate(IUIAutomationElement root, string expression)
        {
            return Evaluate(new XPathQuery { Root = root, Expression = expression });
        }

        /// <summary>
        /// Validates a query and reports its planned strategy without reading the UI tree.
        /// </summary>
        /// <param name="query">Root, optional context, XPath bindings and cancellation for this call.</param>
        /// <returns>The selected strategy, rationale and normalized expression.</returns>
        public string GetExecutionPlan(XPathQuery query)
        {
            var plan = GetPlan(query, new XPathDiagnostics()).Plan;

            return $"{plan.Strategy} | {plan.Reason} | {plan.Expression}";
        }

        private IUIAutomationElement[] GetElements(XPathQuery query, bool first)
        {
            // Refuse mixed results instead of silently dropping values from a locator.
            var values = Invoke(query, first);

            if (values.Any(value => value is not IUIAutomationElement))
            {
                throw new InvalidOperationException("The locator selected non-elements. Use Evaluate for values.");
            }

            return [.. values.Cast<IUIAutomationElement>()];
        }

        private object[] Invoke(XPathQuery query, bool first)
        {
            // Start the deadline before planning so compilation time counts against the caller's budget.
            ArgumentNullException.ThrowIfNull(argument: query);

            var clock = Stopwatch.StartNew();
            var report = new XPathDiagnostics();

            try
            {
                // Compile before touching UIA so invalid inputs never trigger a desktop scan.
                query.CancellationToken.ThrowIfCancellationRequested();
                var compiled = GetPlan(query, report);
                report.Compilation = clock.Elapsed;
                report.Strategy = compiled.Plan.Strategy;
                report.Reason = compiled.Plan.Reason;

                // Never share live COM references or projections between concurrent calls.
                var execution = new QueryExecution(query, _options, compiled.Plan, clock, report);

                return execution.Invoke(compiled.Evaluate, first);
            }
            catch (COMException e) when (e.HResult == unchecked((int)0x80040201))
            {
                // Preserve the COM error code so hosts can distinguish stale elements from bad XPath.
                var message = "The UIA element is no longer available.";
                var exception = new InvalidOperationException(message, e);
                throw exception;
            }
            finally
            {
                // Store counters only. Never retain provider state in diagnostic history.
                report.Total = clock.Elapsed;
                _last.Value = _options.EnableDiagnostics ? report : null;
            }
        }

        private CompiledPlan GetPlan(XPathQuery query, XPathDiagnostics report)
        {
            // Validate the static context before touching the cache or calling the XPath compiler.
            var view = GetValidatedView(query, _options.TreeView);

            // Native searches use the driver view. Explicit views and separate contexts require a walker.
            var optimize = _options.EnableOptimization && query.Context == null
                && view == AutomationTreeViews.DriverDefault;

            // A compiled expression depends on variable names and namespaces, never on live values.
            var key = JsonSerializer.Serialize(new
            {
                query.Expression,
                optimize,
                query.Namespaces,
                Names = query.Variables.Keys.Order(StringComparer.Ordinal)
            });

            lock (_plans)
            {
                // Keep exactly one compiled expression per static context.
                if (_plans.TryGetValue(key, out var existing))
                {
                    report.CacheHit = true;

                    return existing;
                }

                // Only a context-independent predicate can be evaluated against an isolated candidate.
                var compatible = _options.Mode == XPathModes.Compatibility;
                var plan = QueryPlanner.NewPlan(query.Expression, compatible, optimize);
                var expression = plan.Strategy == "Hybrid" && !plan.Scoped
                    ? $"self::*[{plan.Candidate.Groups["filter"].Value}]"
                    : plan.Expression;

                // Compile before inserting the key so failed plans never evict working entries.
                var compiled = new CompiledPlan(plan, _evaluator.NewExpression(expression, query));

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

                return compiled;
            }

            // Both plan inspection and execution use this validation before storing any state.
            // Attribute malformed nested values to their owning query so callers can locate the input.
            static string GetValidatedView(XPathQuery query, string defaultView)
            {
                // Reject incomplete requests before dereferencing bindings or constructing a cache key.
                ArgumentNullException.ThrowIfNull(argument: query);

                if (query.Root == null || string.IsNullOrWhiteSpace(query.Expression)
                    || query.Namespaces == null || query.Variables == null)
                {
                    var message = "A root, nonempty XPath and both binding collections are required.";
                    throw new ArgumentException(message, nameof(query));
                }

                // Reject unsupported view names instead of silently switching trees.
                var view = query.TreeView ?? defaultView;

                if (view is not (AutomationTreeViews.Raw or AutomationTreeViews.Content
                    or AutomationTreeViews.Control or AutomationTreeViews.DriverDefault))
                {
                    var message = "Unknown UI Automation tree view.";
                    throw new ArgumentException(message, nameof(query));
                }

                return view;
            }
        }

        #endregion

        #region *** Nested Types ***

        // Pair the immutable syntax plan with a factory for fresh per-call Saxon selectors.
        private sealed record CompiledPlan(
            QueryPlan Plan,
            Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> Evaluate
        );

        #endregion
    }
}
