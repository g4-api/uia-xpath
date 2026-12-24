using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

using Uia.Xpath.Context;
using Uia.Xpath.Evaluation;
using Uia.Xpath.Execution;
using Uia.Xpath.Planning;

using UIAutomationClient;

namespace Uia.Xpath;

/// <summary>
/// Resolves XPath against live Windows automation elements on the caller's thread.
/// </summary>
/// <remarks>
/// Reuse an instance for compiled queries. Keep automation work off the target application's UI thread.
/// Each call owns its projection and leaves the returned COM references with the caller.
/// </remarks>
public sealed class XPathResolver : IXPathSearchContext
{
    #region *** Fields       ***

    // Windows can crash the process when several threads make a client's first call at the same time.
    private static readonly Lock s_firstCall = new();

    // The host retains ownership of injected clients. Every operation uses this same UIA instance.
    private readonly IUIAutomation _automation;

    // Native overloads can operate on a supplied root without fetching the desktop.
    private readonly Lazy<ElementContext> _desktop;

    // The original API guarantees stable wrapper identity for repeated desktop lookups.
    private readonly Lazy<XPathElement> _root;

    // A resolver owns its static configuration and bounded compiled expression cache.
    private readonly XPathResolverOptions _options;

    // The plan cache has no dependency on the desktop or any attached window.
    private readonly QueryPlanCache _cache;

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
    /// <param name="options">Search mode, tree view, limits, cache and diagnostic settings.</param>
    public XPathResolver(XPathResolverOptions options) : this(new CUIAutomation8(), options)
    {
    }

    /// <summary>
    /// Reuses a host's automation client with the default driver settings.
    /// </summary>
    /// <param name="automation">The host-owned client, kept alive while search contexts reference it.</param>
    public XPathResolver(IUIAutomation automation)
        : this(automation, new XPathResolverOptions())
    {
    }

    /// <summary>
    /// Uses the supplied client for desktop access, tree navigation and native searches.
    /// </summary>
    /// <param name="automation">The host's UI Automation client.</param>
    /// <param name="options">Configuration shared by all elements returned by this resolver.</param>
    public XPathResolver(IUIAutomation automation, XPathResolverOptions options)
    {
        // Validate all budgets before accepting a reusable configuration.
        AssertArguments(automation, options);

        // Make the client's first call alone. Later calls are safe on any number of threads.
        lock (s_firstCall)
        {
            // Two resolvers can start on one client together, so the lock covers all of them.
            _ = automation.CreateCacheRequest();
        }

        // Bind the engine and its immutable defaults for the entire lifetime of the plan cache.
        _automation = automation;
        _cache = new QueryPlanCache(options, new SaxonEvaluator());
        _options = options;
        _desktop = new Lazy<ElementContext>(() =>
        {
            // Reuse the client desktop for explicit redirects from any native or wrapped control.
            var root = _automation.GetRootElement();

            // The desktop is its own document, so absolute paths and reverse axes start at the same node.
            return new ElementContext(this, root, root);
        });

        // Allocate a compatibility wrapper only when a caller uses the original API.
        _root = new Lazy<XPathElement>(() => new XPathElement(Desktop));

        return;

        // Rejects unusable settings before the constructor stores any state.
        // The checks read the options once and never change the caller's object.
        static void AssertArguments(IUIAutomation automation, XPathResolverOptions options)
        {
            // Both dependencies are required for the lifetime of the resolver.
            ArgumentNullException.ThrowIfNull(argument: automation);
            ArgumentNullException.ThrowIfNull(argument: options);

            // Separate the mode, traversal and pattern checks so each limit is easy to find.
            var isModeInvalid = options.Mode is not (XPathModes.Strict or XPathModes.Compatibility);
            var isTraversalInvalid = options.Timeout <= TimeSpan.Zero
                || options.MaximumNodes < 1
                || options.MaximumDepth is < 1 or > 1024;
            var isPatternInvalid = options.MaximumTextLength is < 1 or int.MaxValue
                || options.MaximumPatternItems < 1;

            // Report one configuration error before the options reach the compiler or the UIA client.
            if (isModeInvalid || isTraversalInvalid || isPatternInvalid || options.CacheCapacity < 0)
            {
                const string Message = "Invalid XPath mode, timeout, traversal limit, pattern limit or cache capacity.";
                throw new ArgumentOutOfRangeException(nameof(options), Message);
            }
        }
    }

    #endregion

    #region *** Properties   ***

    /// <summary>
    /// Returns the last execution report in this call context when diagnostics are enabled.
    /// </summary>
    public XPathDiagnostics? LastDiagnostics => _last.Value;

    /// <summary>
    /// Gets the desktop search context of this automation instance.
    /// </summary>
    public XPathElement RootElement => _root.Value;

    // Native extensions use the desktop directly without allocating public wrappers.
    internal ElementContext Desktop => _desktop.Value;

    // The compatibility alias /root is intentionally disabled in strict mode.
    internal bool IsCompatible => _options.Mode == XPathModes.Compatibility;

    #endregion

    #region *** Methods      ***

    /// <summary>
    /// Binds an existing native control to this resolver and discovers its top-level document.
    /// </summary>
    /// <param name="element">A live UIA element from the same desktop.</param>
    /// <returns>A chainable search context that retains the supplied native reference.</returns>
    public XPathElement Attach(IUIAutomationElement element)
    {
        // Report a missing control before asking UIA for the desktop.
        ArgumentNullException.ThrowIfNull(argument: element);

        // Preserve immediate validation for callers that explicitly attach a native control.
        var document = GetDocument(element);

        // Return the shared desktop wrapper so callers can compare references to it.
        return ReferenceEquals(document, Desktop.NativeElement)
            ? RootElement
            : new XPathElement(new ElementContext(this, element, document));
    }

    /// <inheritdoc />
    public IReadOnlyList<object> Evaluate(string xpath)
    {
        return RootElement.Evaluate(xpath);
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
        return Evaluate(new XPathQuery
        {
            Root = root,
            Expression = expression
        });
    }

    /// <inheritdoc />
    public XPathElement FindElement(string xpath)
    {
        return RootElement.FindElement(xpath);
    }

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
        return FindElement(new XPathQuery
        {
            Root = root,
            Expression = expression
        });
    }

    /// <inheritdoc />
    public IReadOnlyList<XPathElement> FindElements(string xpath)
    {
        return RootElement.FindElements(xpath);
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
        return FindElements(new XPathQuery
        {
            Root = root,
            Expression = expression
        });
    }

    /// <inheritdoc />
    public string GetExecutionPlan(string xpath)
    {
        return RootElement.GetExecutionPlan(xpath);
    }

    /// <summary>
    /// Validates a query and reports its planned strategy without reading the UI tree.
    /// </summary>
    /// <param name="query">Root, optional context, XPath bindings and cancellation for this call.</param>
    /// <returns>The selected strategy, rationale and normalized expression.</returns>
    public string GetExecutionPlan(XPathQuery query)
    {
        // Describe the same constant-time cases handled before tree projection.
        var plan = _cache.GetPlan(query, new XPathDiagnostics()).Plan;

        // A self lookup returns the receiver without a search, so name that shortcut.
        if (query.Origin != null && plan.Expression == ".")
        {
            return "Native | Current element | .";
        }

        // Moving above the document returns nothing, so report the boundary.
        if (query.Origin != null && query.Context == null && plan.Expression is ".." or "./..")
        {
            return $"Native | Document boundary | {plan.Expression}";
        }

        // Every other query runs the strategy chosen by the planner.
        return $"{plan.Strategy} | {plan.Reason} | {plan.Expression}";
    }

    /// <inheritdoc />
    public bool TryFindElement(string xpath, [NotNullWhen(true)] out XPathElement? element)
    {
        return RootElement.TryFindElement(xpath, out element);
    }

    // Determine the original window once for controls acquired outside the XPath extensions.
    internal IUIAutomationElement GetDocument(IUIAutomationElement element)
    {
        // Translate only UIA's stale element error. Scope failures keep their own exception type.
        try
        {
            // Walk raw parents once so a direct desktop lookup and a chained lookup agree on scope.
            var desktop = Desktop.NativeElement;
            var walker = _automation.RawViewWalker;
            var current = element;

            // Limit the climb so a provider that reports a cyclic ancestry cannot loop forever.
            for (var depth = 0; depth <= _options.MaximumDepth; depth++)
            {
                // The desktop has no enclosing window, so it bounds itself.
                if (_automation.CompareElements(current, desktop) != 0)
                {
                    return desktop;
                }

                // A top-level child bounds strict paths and reverse axes in subsequent calls.
                var parent = walker.GetParentElement(current);

                // A missing parent means a closed window or a control outside this desktop.
                if (parent == null)
                {
                    // Some providers report no parent when a window closes. Probe for UIA's stale error.
                    _ = current.CurrentProcessId;

                    const string Message = "The element is outside this automation desktop.";
                    throw new InvalidOperationException(Message);
                }

                // The child directly below the desktop is the window that encloses the control.
                if (_automation.CompareElements(parent, desktop) != 0)
                {
                    return current;
                }

                current = parent;
            }

            throw new InvalidOperationException("UIA ancestry exceeded MaximumDepth.");
        }
        catch (COMException e) when (e.HResult == unchecked((int)0x80040201))
        {
            const string Message = "The control disappeared during attachment.";
            throw new StaleElementReferenceException(Message, e);
        }
    }

    private IUIAutomationElement[] GetElements(XPathQuery query, bool first)
    {
        // Refuse mixed results instead of silently dropping values from a locator.
        var values = Invoke(query, first);

        // One non-element invalidates the whole locator result.
        if (values.Any(value => value is not IUIAutomationElement))
        {
            const string Message = "The locator selected non-elements. Use Evaluate for values.";

            // Bound searches report a selector error. Native overloads keep their published exception type.
            if (query.Origin != null)
            {
                throw new InvalidSelectorException(Message, innerException: null);
            }

            throw new InvalidOperationException(Message);
        }

        // Every item passed the check above, so the cast keeps the sequence unchanged.
        return [.. values.Cast<IUIAutomationElement>()];
    }

    private object[] Invoke(XPathQuery query, bool first)
    {
        // Start the deadline before planning so compilation time counts against the caller's budget.
        ArgumentNullException.ThrowIfNull(argument: query);

        var clock = Stopwatch.StartNew();
        var report = new XPathDiagnostics();

        // Record timings and translate stale elements for every outcome, including failures.
        try
        {
            // Compile before touching UIA so invalid inputs never trigger a desktop scan.
            query.CancellationToken.ThrowIfCancellationRequested();
            var compiled = _cache.GetPlan(query, report);
            report.Compilation = clock.Elapsed;
            report.Strategy = compiled.Plan.Strategy;
            report.Reason = compiled.Plan.Reason;

            // Evaluate on the calling thread so COM references stay in the caller's apartment.
            return compiled.Operands.Length == 0
                ? InvokePlan(compiled)
                : InvokeOperands(compiled.Operands);
        }
        catch (COMException e) when (e.HResult == unchecked((int)0x80040201))
        {
            // Preserve the COM error code so hosts can distinguish stale elements from bad XPath.
            const string Message = "The UIA element is no longer available.";

            // Chained searches report a stale reference. Native overloads keep their published type.
            if (query.Origin != null)
            {
                throw new StaleElementReferenceException(Message, e);
            }

            throw new InvalidOperationException(Message, e);
        }
        finally
        {
            // Store counters only. Never retain provider state in diagnostic history.
            report.Total = clock.Elapsed;
            _last.Value = _options.EnableDiagnostics
                ? report
                : null;
        }

        // Runs every side of a union and merges the elements as one XPath result.
        // The sides share one deadline and one set of counters.
        object[] InvokeOperands(QueryPlanCache.CompiledPlan[] operands)
        {
            // The first element of a union is the first of one of its sides.
            IUIAutomationElement[] elements =
            [
                .. operands.SelectMany(InvokePlan).Cast<IUIAutomationElement>()
            ];

            // Repeated elements count once, so one element needs no comparison.
            if (elements.Length < 2)
            {
                return elements;
            }

            var order = new DocumentOrder(_automation.ControlViewWalker, TestDeadline);

            // Each side is ordered, but their positions relative to each other are unknown.
            return order.GetOrdered(elements, isSiblingOrderKnown: false);
        }

        // Runs one complete plan with its own projection.
        // Never shares live references or projections between concurrent calls.
        object[] InvokePlan(QueryPlanCache.CompiledPlan plan)
        {
            var execution = new QueryExecution(new QueryExecution.ExecutionOptions
            {
                Automation = _automation,
                Clock = clock,
                Plan = plan.Plan,
                Query = query,
                Report = report,
                ResolverOptions = _options,
                Steps = plan.Steps
            });

            // Evaluate on the calling thread, which owns every reference of this call.
            return execution.Invoke(plan.Evaluate, first);
        }

        // Applies the caller's limits while the merged elements are put in order.
        // The provider can block, so the check runs between its calls.
        void TestDeadline()
        {
            query.CancellationToken.ThrowIfCancellationRequested();

            // The time of all sides counts against the one timeout.
            if (clock.Elapsed > _options.Timeout)
            {
                throw new TimeoutException("XPath query exceeded the configured timeout.");
            }
        }
    }

    #endregion
}
