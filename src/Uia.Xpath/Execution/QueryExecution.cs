using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;

using Uia.Xpath.Planning;
using Uia.Xpath.Projection;
using Uia.Xpath.Properties;

using UIAutomationClient;

namespace Uia.Xpath.Execution;

/// <summary>
/// Executes one plan on the caller's COM apartment and owns all live-to-XML identity mappings.
/// </summary>
internal sealed class QueryExecution
{
    #region *** Fields       ***

    // Keep provider objects on the calling apartment and release the entire index after evaluation.
    private readonly IUIAutomation _automation;

    // Identity is independent of names and runtime ID formatting.
    private readonly Dictionary<XmlElement, IUIAutomationElement> _elements = [];

    // Nested native anchors can overlap. Index only scoped projections by runtime identity.
    private readonly HashSet<string> _included = new(StringComparer.Ordinal);

    // The document exists only for this invocation.
    private readonly XmlDocument _document = new() { XmlResolver = null };

    // Execution state is isolated from shared plans and other callers.
    private readonly XPathQuery _query;

    // Limits apply to all strategies including native candidate enumeration.
    private readonly XPathResolverOptions _options;

    // The plan contains no references to this invocation's elements.
    private readonly QueryPlan _plan;

    // The timer includes the cost of planning and compilation.
    private readonly Stopwatch _clock;

    // Report partial counters even when a provider becomes unavailable.
    private readonly XPathDiagnostics _report;

    // Batch requested properties while navigating the selected view.
    private readonly IUIAutomationCacheRequest _cache;

    // Use the same reader for full and candidate projection.
    private readonly ElementReader _reader;

    // Each function matches one level of a route below a single parent.
    private readonly Func<XmlNode, IReadOnlyDictionary<string, object>, object[]>[] _steps;

    // Each walker defines parentage as well as child membership.
    private readonly IUIAutomationTreeWalker _walker;

    // Unset until the supplied context is found within the configured tree.
    private XmlElement? _context;

    #endregion

    #region *** Properties   ***

    // A search from the desktop is split by window. A search below a window needs no split.
    private bool IsDesktopSearch => _plan.Desktop || _query.Origin?.IsDesktop == true;

    #endregion

    #region *** Constructors ***

    internal QueryExecution(ExecutionOptions options)
    {
        // Keep cancellation, timing and the active plan local to this invocation.
        _automation = options.Automation;
        _query = options.Query;
        _options = options.ResolverOptions;
        _plan = options.Plan;
        _clock = options.Clock;
        _report = options.Report;
        _steps = options.Steps;

        // Batch only the properties requested by the compiled expression.
        _reader = new ElementReader(new ElementReader.ReaderOptions
        {
            CheckLimits = TestLimits,
            Diagnostics = _report,
            Plan = _plan,
            ResolverOptions = _options
        });
        _cache = _reader.NewCache(_automation);

        // Preserve the legacy raw ObjectModel path unless the caller selected a specific view.
        var view = _query.TreeView ?? _options.TreeView;
        _walker = view switch
        {
            AutomationTreeViews.Content => _automation.ContentViewWalker,
            AutomationTreeViews.Raw => _automation.RawViewWalker,
            AutomationTreeViews.DriverDefault when _plan.ObjectModel => _automation.RawViewWalker,
            _ => _automation.ControlViewWalker
        };
    }

    #endregion

    #region *** Methods      ***

    internal object[] Invoke(
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> evaluate,
        bool first
    )
    {
        // Desktop markers explicitly override the caller's root. Other queries stay within it.
        TestLimits();
        var root = _plan.Desktop
            ? _automation.GetRootElement()
            : _query.Root;

        // Some providers report empty native searches for a closed window. Probe before searching.
        var origin = _query.Origin;

        // The desktop cannot close, so only a window or control needs the probe.
        if (origin?.IsDesktop == false)
        {
            _ = origin.NativeElement.CurrentProcessId;
        }

        // A desktop or self lookup needs no descendant projection, even in strict mode.
        if ((origin != null || _plan.Desktop) && _plan.Expression == ".")
        {
            _report.Strategy = "Native";
            _report.Reason = "Current element";
            TestLimits();

            // Hand back the caller's own reference so identity comparisons keep working.
            return [origin?.NativeElement ?? root];
        }

        // A document node has no live control above its top-level window or desktop.
        if (origin != null && _query.Context == null && _plan.Expression is ".." or "./..")
        {
            _report.Strategy = "Native";
            _report.Reason = "Document boundary";

            // Return nothing because no live element exists above the boundary.
            return [];
        }

        // The driver uses the raw parent even if the element has no control-view parent at this level.
        var isDriverView = (_query.TreeView ?? _options.TreeView) == AutomationTreeViews.DriverDefault;
        var isParentLookup = _plan.Expression is ".." or "./..";
        var isDriverParent = isDriverView
            && _options.Mode == XPathModes.Compatibility
            && !_plan.Desktop
            && isParentLookup;

        // Only the driver view reads the raw parent. An explicit view keeps its own parents.
        if (isDriverParent && _query.Context != null)
        {
            return GetDriverParent(root, _query.Context);
        }

        // A route opens only the branches that match, so other windows are never read in depth.
        if (_plan.Route != null)
        {
            return FindRoute(origin?.NativeElement ?? root, _plan.Route, evaluate, first);
        }

        // Native and hybrid plans read candidates only and never project the whole tree.
        if (_plan.Strategy != "Full")
        {
            return FindCandidates(origin?.NativeElement ?? root, evaluate, first);
        }

        // Retain both the document boundary and the context to support reverse axes.
        var start = _clock.Elapsed;
        var cached = root.BuildUpdatedCache(_cache);
        var top = AddSubtree(cached, parent: _document, depth: 0);
        _elements[top] = root;
        _report.Projection = _clock.Elapsed - start;

        // A context outside the projected scope cannot safely participate in reverse axes.
        var context = _query.Context == null || _plan.Desktop
            ? top
            : _context ?? throw new InvalidOperationException("Context is outside the selected UIA tree.");

        // Convert results before discarding the node index, including elements nested in maps.
        TestLimits();
        start = _clock.Elapsed;
        var result = GetResults(context, evaluate);
        _report.Evaluation = _clock.Elapsed - start;
        TestLimits();

        // Only live references and plain values leave this invocation.
        return result;
    }

    private void AddChildren(XmlElement parent, int depth)
    {
        // Read one level only. Siblings are complete, so positions stay correct.
        var child = _walker.GetFirstChildElementBuildCache(_elements[parent], _cache);

        // UIA sibling order becomes XPath document order.
        while (child != null)
        {
            AddNode(child, parent, depth);
            child = _walker.GetNextSiblingElementBuildCache(child, _cache);
        }
    }

    private XmlElement AddLiveNode(IUIAutomationElement element, XmlNode parent, int depth)
    {
        // Keep the original reference because callers can receive it as the result.
        var cached = element.BuildUpdatedCache(_cache);
        var node = AddNode(cached, parent, depth);
        _elements[node] = element;

        // The children stay unread until a step needs them.
        return node;
    }

    private XmlElement AddNode(IUIAutomationElement current, XmlNode parent, int depth)
    {
        // Check the budget before reading another potentially faulty provider.
        TestLimits();

        // Stop before projecting a node that exceeds the budget.
        if (_report.VisitedNodes >= _options.MaximumNodes)
        {
            throw new InvalidOperationException("UIA traversal exceeded MaximumNodes.");
        }

        // Stop a provider that nests or repeats elements without end.
        if (depth > _options.MaximumDepth)
        {
            throw new InvalidOperationException("UIA traversal exceeded MaximumDepth.");
        }

        // Register each XML node before traversing its children so reverse lookups stay unambiguous.
        _report.VisitedNodes++;
        var node = _reader.ReadElement(_document, current);
        parent.AppendChild(node);
        _elements.Add(node, current);

        // The node has no children yet. The caller decides whether to read them.
        return node;
    }

    private XmlElement AddSubtree(IUIAutomationElement current, XmlNode parent, int depth)
    {
        // The limits in AddNode also bound this recursion.
        var node = AddNode(current, parent, depth);

        // Nested matching anchors appear only once in the final document.
        if (_plan.Scoped)
        {
            _included.Add(DocumentOrder.GetIdentity(current));
        }

        // Keep the caller's exact reference when a different COM wrapper identifies the same node.
        if (!_plan.Desktop && _query.Context != null
            && _automation.CompareElements(current, _query.Context) != 0)
        {
            _context = node;
            _elements[node] = _query.Context;
        }

        // UIA sibling order becomes XPath document order.
        var child = _walker.GetFirstChildElementBuildCache(current, _cache);

        // Finish each child's subtree before its next sibling to keep document order.
        while (child != null)
        {
            AddSubtree(child, parent: node, depth: depth + 1);
            child = _walker.GetNextSiblingElementBuildCache(child, _cache);
        }

        // The first call returns the top of the projection. Nested calls ignore this value.
        return node;
    }

    private object[] ConvertMember(object[] sequence)
    {
        // Preserve member boundaries as well as the live elements inside nested XPath arrays.
        return [.. sequence.Select(ConvertResult)];
    }

    private object[][] ConvertMembers(object[][] array)
    {
        // Convert each member on its own so empty members keep their position.
        return [.. array.Select(ConvertMember)];
    }

    private object ConvertResult(object value)
    {
        // Arrays of sequences need a separate case because CLR arrays are covariant.
        return value switch
        {
            XmlElement element => _elements[element],
            object[][] array => ConvertMembers(array),
            Dictionary<object, object[]> map => map.ToDictionary(
                pair => pair.Key,
                pair => ConvertMember(pair.Value)
            ),
            _ => value
        };
    }

    private object[] FindCandidates(
        IUIAutomationElement root,
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> evaluate,
        bool first
    )
    {
        // Two-step paths still need their second step evaluated inside each anchor.
        if (_plan.Scoped)
        {
            var search = NewSearch(root, isSingle: false);

            // Every anchor matters because the second step can match below any of them.
            return GetScopedResults(GetCandidates(search, IsDesktopSearch), evaluate);
        }

        // A single-element lookup needs no provider calls after the first match.
        var matches = FindMatches(root, evaluate, first, IsDesktopSearch);
        object[] result = first
            ? [.. matches.Take(1)]
            : [.. matches];

        TestLimits();

        // The list is complete and keeps document order.
        return result;
    }

    private IEnumerable<XmlElement> FindChildren(
        XmlElement parent,
        PathRoute.RouteStep step,
        int depth,
        bool isDirect
    )
    {
        // The first position needs one match only. Any other position counts all of them.
        const string FirstPosition = "1";
        var isFirst = step.Position == FirstPosition
            || (isDirect && step.Position.Length == 0);
        var search = new NativeSearch
        {
            Condition = NewCondition(step.Candidate),
            IsSingle = isFirst,
            Root = _elements[parent],
            Scope = TreeScope.TreeScope_Children
        };
        object[] matches = [.. FindNative(search)];

        // Count the matches of this parent only, as XPath does for a child step.
        var selected = step.Position.Length == 0 || isFirst
            ? matches
            : GetPosition(matches, step.Position);

        // Register the selected controls so the next step can continue below them.
        foreach (var element in selected.Cast<IUIAutomationElement>())
        {
            yield return AddLiveNode(element, parent, depth);
        }
    }

    private IEnumerable<IUIAutomationElement> FindMatches(
        IUIAutomationElement root,
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> evaluate,
        bool first,
        bool isDesktop
    )
    {
        // Narrow only single steps whose predicates have no positional or ancestry dependencies.
        var isFiltered = _plan.Candidate.Groups["filter"].Success;
        var search = NewSearch(root, isSingle: first && !isFiltered);

        // A document allows one top element, so a route holds its candidates below the existing one.
        var host = (XmlNode?)_document.DocumentElement ?? _document;

        // Read matches lazily so a first-match lookup skips the remaining candidates.
        foreach (var element in GetCandidates(search, isDesktop))
        {
            // Count the candidate first so an exhausted budget stops before any property read.
            _report.VisitedNodes++;
            TestLimits();

            // Native conditions decide an unfiltered search completely.
            if (isFiltered)
            {
                // Project only the candidate and run the original independent test on that element.
                var start = _clock.Elapsed;
                var node = _reader.ReadElement(_document, element.BuildUpdatedCache(_cache));
                host.AppendChild(node);
                _report.Projection += _clock.Elapsed - start;

                // Measure the selector separately from the cost of reading candidate properties.
                start = _clock.Elapsed;
                var isSelected = evaluate(node, _query.Variables).Length != 0;
                _report.Evaluation += _clock.Elapsed - start;

                // Remove the old root before projecting the next independent candidate.
                host.RemoveChild(node);

                // A rejected candidate contributes nothing to the result.
                if (!isSelected)
                {
                    continue;
                }
            }

            yield return element;
        }
    }

    private IEnumerable<IUIAutomationElement> FindNative(NativeSearch search)
    {
        // Stop after one native match only when there is no residual predicate to reject it.
        var start = _clock.Elapsed;

        // A first-match lookup uses FindFirst so the provider can stop early.
        if (search.IsSingle)
        {
            var match = search.Root.FindFirst(search.Scope, search.Condition);
            _report.NativeSearch += _clock.Elapsed - start;
            TestLimits();

            // No match is an empty sequence, not an error.
            if (match != null)
            {
                yield return match;
            }

            yield break;
        }

        // Accumulate provider time across branches without including downstream XPath evaluation.
        var matches = search.Root.FindAll(search.Scope, search.Condition);
        _report.NativeSearch += _clock.Elapsed - start;
        TestLimits();
        var length = matches?.Length ?? 0;

        // Fetch each element on demand so an abandoned enumeration does no extra work.
        for (var index = 0; index < length; index++)
        {
            yield return matches!.GetElement(index);
        }
    }

    private IUIAutomationElement[] FindParents(IUIAutomationElement[] elements, int rise)
    {
        // Several elements often share a parent, so keep each parent once in the order found.
        var parents = elements;

        // Climb one level at a time to avoid repeating calls above a shared parent.
        for (var level = 0; level < rise; level++)
        {
            var known = new HashSet<string>(StringComparer.Ordinal);
            var found = new List<IUIAutomationElement>();

            // The planner proved that this level is not above the receiver.
            foreach (var element in parents)
            {
                // Check the limits before each climb because every one is a provider call.
                TestLimits();
                var parent = _walker.GetParentElement(element);

                // A closed window has no parent and cannot contribute a result.
                if (parent != null && known.Add(DocumentOrder.GetIdentity(parent)))
                {
                    found.Add(parent);
                }
            }

            parents = [.. found];
        }

        // Nested parents can still be out of order. The caller sorts them when that is possible.
        return parents;
    }

    // Follows the steps after a parent step and returns the results in document order.
    private IUIAutomationElement[] FindRelatives(
        IUIAutomationElement[] parents,
        PathRoute route,
        bool isSingle,
        ref bool isComplete
    )
    {
        // Parents of one level are already in order. A descendant search can return nested ones.
        var isNested = route.Tail.Length > 0 && parents.Length > 1;

        // Without further steps the parents are the result.
        if (route.After.Length == 0)
        {
            return isNested
                ? NewOrder().GetOrdered(parents, isSiblingOrderKnown: true)
                : parents;
        }

        // One parent can be followed like any other branch. Several can hold earlier matches.
        // Continue from fresh nodes because these elements are not part of the opened levels.
        var top = _document.DocumentElement!;
        var depth = route.Steps.Length + 1;
        var nodes = parents.Select(parent => AddLiveNode(parent, top, depth)).ToArray();
        var level = new RouteLevel(
            Offset: route.Steps.Length,
            Depth: depth + 1
        );
        var isFollowed = isSingle && parents.Length == 1;
        var children = OpenSteps(nodes, route.After, level, isFollowed, ref isComplete)
            .Select(node => _elements[node]);

        // Children of nested parents interleave, so their live sibling order matters.
        return isNested
            ? NewOrder().GetOrdered(children, isSiblingOrderKnown: false)
            : [.. children];
    }

    private object[] FindRoute(
        IUIAutomationElement root,
        PathRoute route,
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> evaluate,
        bool first
    )
    {
        // A higher ancestor can come from any branch, so such a path cannot stop at the first one.
        var isAncestor = route.Branch?.IsRising == true || (route.Rise > 1 && route.Tail.Length > 0);

        // A position needs earlier matches too, so only an ungrouped lookup can follow one branch.
        var isSingle = first && route.Position.Length == 0 && !isAncestor;
        var (result, isComplete) = InvokeRoute(root, route, evaluate, isSingle);

        // The first branch at each level usually holds the match. Search the others only without one.
        if (result.Length == 0 && !isComplete)
        {
            // Discard the partial levels because a position must count every sibling exactly once.
            _document.RemoveAll();
            _elements.Clear();
            (result, _) = InvokeRoute(root, route, evaluate, isSingle: false);
        }

        TestLimits();

        // Apply the position of a parenthesized path to all matches together.
        return route.Position.Length == 0
            ? result
            : GetPosition(result, route.Position);
    }

    private IEnumerable<object> FindTail(XmlElement[] parents, int depth)
    {
        // Read the matched branches completely because the tail can depend on any node in them.
        var start = _clock.Elapsed;

        // Each branch is separate, so reading them in turn never visits a node twice.
        foreach (var parent in parents)
        {
            // Add the children through the shared reader so limits apply to every node.
            var child = _walker.GetFirstChildElementBuildCache(_elements[parent], _cache);

            // Finish each child's subtree before its next sibling to keep document order.
            while (child != null)
            {
                AddSubtree(child, parent, depth);
                child = _walker.GetNextSiblingElementBuildCache(child, _cache);
            }
        }

        _report.Projection += _clock.Elapsed - start;

        // The tail is the last compiled step when no native search replaces it.
        start = _clock.Elapsed;
        object[] values = [.. parents.SelectMany(parent => _steps[^1](parent, _query.Variables))];
        _report.Evaluation += _clock.Elapsed - start;

        // Different branches can select the same ancestor, so merge them as one XPath result.
        if (_plan.Route!.Branch?.IsRising == true && values.All(value => value is XmlElement))
        {
            values = [.. values.Distinct().Cast<XmlElement>().Order(NewNodeComparer())];
        }

        // Replace XML nodes with the live elements they stand for.
        return values.Select(ConvertResult);

        // Compares nodes by their place in the projection, which follows the live order.
        // Both nodes always belong to the one document of this invocation.
        static Comparer<XmlElement> NewNodeComparer()
        {
            return Comparer<XmlElement>.Create((left, right) =>
            {
                // The navigator reports the position of the first node relative to the second.
                var position = left.CreateNavigator()!.ComparePosition(right.CreateNavigator());

                // Translate the relation into the sign that sorting expects.
                return position switch
                {
                    XmlNodeOrder.Before => -1,
                    XmlNodeOrder.After => 1,
                    _ => 0
                };
            });
        }
    }

    // Finds every parent that can hold the first result, without listing all matches of the branch.
    private IUIAutomationElement[] FindFirstParents(
        IUIAutomationElement anchor,
        IUIAutomationElement match,
        bool isTopOnly
    )
    {
        // Only an ancestor of the match's parent can come earlier, so collect that chain.
        var chain = new Stack<IUIAutomationElement>();
        var current = _walker.GetParentElement(match);

        // The search started at the anchor, so the climb always reaches it.
        while (current != null)
        {
            TestLimits();
            chain.Push(current);

            // Elements above the anchor are outside this path.
            if (_automation.CompareElements(current, anchor) != 0)
            {
                break;
            }

            current = _walker.GetParentElement(current);
        }

        // Keep document order by adding the highest parents first.
        var parents = new List<IUIAutomationElement>();

        // Leave the direct parent of the match because it needs no test.
        while (chain.Count > 1)
        {
            var parent = chain.Pop();
            var search = new NativeSearch
            {
                Condition = NewCondition(_plan.Candidate),
                IsSingle = true,
                Root = parent,
                Scope = TreeScope.TreeScope_Children
            };

            // An ancestor counts only when it has a matching child of its own.
            if (!FindNative(search).Any())
            {
                continue;
            }

            parents.Add(parent);

            // The highest parent is the whole answer unless more steps follow.
            if (isTopOnly)
            {
                return [parent];
            }
        }

        // A closed window can end the climb before its first parent.
        if (chain.Count == 0)
        {
            return [];
        }

        // The remaining element is the direct parent of the first match.
        var nearest = chain.Pop();

        // Without further steps, no other parent can come earlier.
        if (isTopOnly)
        {
            return [nearest];
        }

        // Further steps can find an earlier element below a nested match, so include those parents.
        // Matches after this subtree cannot lead to an earlier result.
        IUIAutomationElement[] nested = [.. FindNative(NewSearch(nearest, isSingle: false))];
        parents.AddRange(FindParents(nested, rise: 1));

        // The caller sorts the final results, so nested parents need no order here.
        return [.. parents];
    }

    private IEnumerable<IUIAutomationElement> GetCandidates(NativeSearch search, bool isDesktop)
    {
        // Ordinary searches go directly to the receiving window or control.
        if (!isDesktop || search.Scope != TreeScope.TreeScope_Descendants)
        {
            return FindNative(search);
        }

        // Include each child itself before its descendants to preserve desktop document order.
        return FindBranches();

        // Streams matches from one top-level window at a time without holding earlier windows.
        // Provider and budget failures reach the caller from the window that caused them.
        IEnumerable<IUIAutomationElement> FindBranches()
        {
            // List all top-level windows because any of them can contain a match.
            var children = FindNative(new NativeSearch
            {
                Condition = _automation.CreateTrueCondition(),
                IsSingle = false,
                Root = search.Root,
                Scope = TreeScope.TreeScope_Children
            });

            // Scan one top-level window per call so the deadline is checked between windows.
            foreach (var child in children)
            {
                // Check the budget before another blocking COM call.
                TestLimits();
                var branch = FindNative(new NativeSearch
                {
                    Condition = search.Condition,
                    IsSingle = search.IsSingle,
                    Root = child,
                    Scope = TreeScope.TreeScope_Subtree
                });

                // Stream matches so a first-match lookup can stop before the next window.
                foreach (var element in branch)
                {
                    yield return element;
                }
            }
        }
    }

    private object[] GetDriverParent(IUIAutomationElement root, IUIAutomationElement current)
    {
        // Prove ancestry before returning the raw parent. Never traverse above the configured boundary.
        _report.Strategy = "Native";
        _report.Reason = "Driver raw parent";
        var walker = _automation.RawViewWalker;
        IUIAutomationElement? parent = null;

        // Climb one parent at a time until the configured root proves that the context is inside it.
        while (current != null)
        {
            TestLimits();

            // Reaching the root completes the proof, so the nearest parent is safe to return.
            if (_automation.CompareElements(current, root) != 0)
            {
                _report.NativeSearch = _clock.Elapsed - _report.Compilation;

                // The root itself has no parent inside the boundary.
                return parent == null
                    ? []
                    : [parent];
            }

            // Retain the nearest parent while climbing to prove membership in the configured root.
            _report.VisitedNodes++;
            current = walker.GetParentElement(current);
            parent ??= current;
        }

        throw new InvalidOperationException("Context is outside the selected UIA tree.");
    }

    private static object[] GetPosition(object[] matches, string position)
    {
        // XPath positions start at one. A number beyond the integer range cannot match anything.
        var isLast = position == "last()";
        var isNumber = int.TryParse(position, CultureInfo.InvariantCulture, out var number);
        var index = isLast
            ? matches.Length
            : number;

        // A position outside the sequence selects nothing, as in standard XPath.
        return (isLast || isNumber) && index >= 1 && index <= matches.Length
            ? [matches[index - 1]]
            : [];
    }

    private IEnumerable<IUIAutomationElement> GetPositioned(
        IEnumerable<IUIAutomationElement> matches,
        string position
    )
    {
        // Count below each parent separately, as XPath does for every step.
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var isNumber = int.TryParse(position, CultureInfo.InvariantCulture, out var number);

        // A numbered match is known as soon as it is reached, so the search can stop early.
        if (isNumber)
        {
            // Stop reading as soon as the caller has enough matches.
            foreach (var match in matches)
            {
                // Matches arrive in document order, so siblings are counted in order too.
                var parent = GetParentIdentity(match);
                var count = counts.GetValueOrDefault(parent) + 1;
                counts[parent] = count;

                // Only one child of each parent has the requested number.
                if (count == number)
                {
                    yield return match;
                }
            }

            yield break;
        }

        // Any other number is out of range. Only last() needs the complete list.
        if (position != "last()")
        {
            yield break;
        }

        IUIAutomationElement[] elements = [.. matches];

        // A later sibling replaces an earlier one.
        for (var index = 0; index < elements.Length; index++)
        {
            counts[GetParentIdentity(elements[index])] = index;
        }

        // The indexes restore document order across parents.
        foreach (var index in counts.Values.Order())
        {
            yield return elements[index];
        }
    }

    private string GetParentIdentity(IUIAutomationElement element)
    {
        // Each lookup is a provider call, so the limits apply here as well.
        TestLimits();
        var parent = _walker.GetParentElement(element);

        // A match that closed during the search has no parent and forms its own group.
        return parent == null
            ? ""
            : DocumentOrder.GetIdentity(parent);
    }

    private object[] GetResults(
        XmlElement context,
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> evaluate
    )
    {
        // Complete identity conversion before the projection and its node index leave scope.
        var sequence = evaluate(context, _query.Variables);

        // Replace XML nodes with the live elements they stand for.
        return [.. sequence.Select(ConvertResult)];
    }

    private object[] GetScopedResults(
        IEnumerable<IUIAutomationElement> matches,
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> evaluate
    )
    {
        // A synthetic context holds disjoint topmost matches in native document order.
        var start = _clock.Elapsed;
        var context = _document.CreateElement("Scope");
        _document.AppendChild(context);

        // Project every anchor below one parent so the original path runs only once.
        foreach (var element in matches)
        {
            // Check the budget before reading another subtree.
            TestLimits();

            // Skip native anchors already traversed as descendants of a previous anchor.
            if (!_included.Contains(DocumentOrder.GetIdentity(element)))
            {
                var cached = element.BuildUpdatedCache(_cache);
                AddSubtree(cached, parent: context, depth: 0);
            }
        }

        // Reapply both original tests. Only downward, context-independent paths reach this stage.
        _report.Projection = _clock.Elapsed - start - _report.NativeSearch;
        start = _clock.Elapsed;
        var result = GetResults(context, evaluate);
        _report.Evaluation = _clock.Elapsed - start;
        TestLimits();

        // The results hold live references, so the temporary scope is no longer needed.
        return result;
    }

    private (object[] Result, bool IsComplete) InvokeRoute(
        IUIAutomationElement root,
        PathRoute route,
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> evaluate,
        bool isSingle
    )
    {
        // Start with the receiver alone. Its children are read by the first step.
        var top = AddLiveNode(root, parent: _document, depth: 0);
        var level = new RouteLevel(Offset: 0, Depth: 1);
        var isComplete = true;
        var parents = OpenSteps([top], route.Steps, level, isSingle, ref isComplete);

        // Search natively below the matched elements when the tail allows it.
        var matches = (route.Tail.Length == 0, _plan.Candidate.Success) switch
        {
            (true, _) => parents.Select(node => (object)_elements[node]),
            (_, true) => FindNativeTail(),
            _ => FindTail(parents, depth: route.Steps.Length + 1)
        };

        // Parent steps continue from the matches found so far.
        if (route.Rise > 0)
        {
            matches = [.. FindRiseResults()];
        }

        // Stop at the last match that can matter without searching the remaining branches.
        var isLimited = int.TryParse(route.Position, CultureInfo.InvariantCulture, out var limit);
        object[] result = (isSingle, isLimited) switch
        {
            (true, _) => [.. matches.Take(1)],
            (_, true) => [.. matches.Take(limit)],
            _ => [.. matches]
        };

        // An empty result is final only when every matching branch was searched.
        return (result, isComplete);

        // Runs the native search of the tail below every opened element.
        // The caller reads the matches lazily, so a single lookup can skip the remaining ones.
        IEnumerable<IUIAutomationElement> FindNativeTail()
        {
            // The first match overall is also the first below its parent. Other positions need a count.
            const string FirstPosition = "1";
            var isFirst = isSingle && route.Rise == 0
                && (route.TailPosition.Length == 0 || route.TailPosition == FirstPosition);
            var isDesktop = route.Steps.Length == 0 && IsDesktopSearch;

            // Search from the live control because the projection holds no descendants of it.
            var found = parents.SelectMany(
                node => FindMatches(_elements[node], evaluate, isFirst, isDesktop)
            );

            // Count siblings only when the position can change the result.
            return isFirst || route.TailPosition.Length == 0
                ? found
                : GetPositioned(found, route.TailPosition);
        }

        // Climbs from the matches to the parents that the path names.
        // Also records whether some parents were left out.
        IEnumerable<IUIAutomationElement> FindRise()
        {
            // An exact native tail has a shortcut that avoids listing every match in the branch.
            var isShortcut = isSingle
                && parents.Length == 1
                && route.Tail.Length > 0
                && route.TailPosition.Length == 0
                && !_plan.Candidate.Groups["filter"].Success;

            // Otherwise the first parent is known only after all matches of the branch.
            if (!isShortcut)
            {
                var elements = matches.Cast<IUIAutomationElement>().ToArray();

                // Every parent is known, so nothing is left out.
                return GetReceiver(FindParents(elements, route.Rise));
            }

            // The shortcut needs the one branch that was opened.
            var anchor = _elements[parents[0]];
            var isDesktop = route.Steps.Length == 0 && IsDesktopSearch;
            var match = FindMatches(anchor, evaluate, first: true, isDesktop).FirstOrDefault();

            // Without a match there is no parent to follow.
            if (match == null)
            {
                return [];
            }

            // Parents left out here matter only when the remaining steps find nothing.
            var isTopOnly = route.After.Length == 0;
            isComplete &= isTopOnly;

            // Follow only the parents that can hold the first result.
            return GetReceiver(FindFirstParents(anchor, match, isTopOnly));
        }

        // Continues from the parents and restores the receiver among the results.
        // The caller keeps only the first one for a single lookup.
        IEnumerable<object> FindRiseResults()
        {
            var found = FindRelatives([.. FindRise()], route, isSingle, ref isComplete);

            // A path can lead back to the element that received the search.
            return GetReceiver(found);
        }

        // Replaces the receiver by the caller's own reference so identity comparisons keep working.
        // All other elements are returned unchanged.
        IEnumerable<IUIAutomationElement> GetReceiver(IUIAutomationElement[] elements)
        {
            return elements.Select(
                element => _automation.CompareElements(element, root) != 0
                    ? root
                    : element
            );
        }
    }

    private IUIAutomationCondition NewCondition(Match candidate)
    {
        // Limit the native result to the control type proven by the planner.
        var groups = candidate.Groups;
        var type = PropertyCatalog.Controls[groups["tag"].Value];
        const int TypeProperty = UIA_PropertyIds.UIA_ControlTypePropertyId;
        var condition = _automation.CreatePropertyCondition(TypeProperty, type);

        // The type alone describes a step without an attribute test.
        if (!groups["key"].Success)
        {
            return condition;
        }

        // Add exact string equality only for native properties with equivalent comparison rules.
        var property = PropertyCatalog.Properties[groups["key"].Value];
        var test = _automation.CreatePropertyCondition(property, groups["value"].Value);

        // Both tests must hold for the same control.
        return _automation.CreateAndCondition(condition, test);
    }

    private DocumentOrder NewOrder()
    {
        // The order helper climbs through the same view and shares the limits of this call.
        return new DocumentOrder(_walker, TestLimits);
    }

    private NativeSearch NewSearch(IUIAutomationElement root, bool isSingle)
    {
        // The axis of the parsed step decides how deep UIA searches.
        var axis = _plan.Candidate.Groups["axis"].Value;
        var scope = axis is ".//" or "//" or "descendant::"
            ? TreeScope.TreeScope_Descendants
            : TreeScope.TreeScope_Children;

        // One condition serves every branch of this search.
        return new NativeSearch
        {
            Condition = NewCondition(_plan.Candidate),
            IsSingle = isSingle,
            Root = root,
            Scope = scope
        };
    }

    private XmlElement[] OpenSteps(
        XmlElement[] parents,
        PathRoute.RouteStep[] steps,
        RouteLevel level,
        bool isSingle,
        ref bool isComplete
    )
    {
        // Open the matched elements of one level before testing the next step.
        for (var index = 0; index < steps.Length; index++)
        {
            // Each step reads one level below the previous one.
            var step = steps[index];
            var depth = level.Depth + index;

            // Ask UIA for the matching children when it can test the whole step itself.
            if (step.Candidate.Success)
            {
                parents =
                [
                    .. parents.SelectMany(parent => FindChildren(parent, step, depth, isSingle))
                ];

                // One followed branch proves nothing about its siblings, unless a position chose it.
                isComplete &= !isSingle || step.Position.Length != 0 || parents.Length == 0;
                continue;
            }

            // Read all siblings first because a position depends on every one of them.
            var start = _clock.Elapsed;

            // An empty list ends the search because no further element can match.
            foreach (var parent in parents)
            {
                AddChildren(parent, depth);
            }

            _report.Projection += _clock.Elapsed - start;

            // Child steps keep the branches separate, so joining them preserves document order.
            parents = SelectNodes(parents, _steps[level.Offset + index]);
        }

        // Only elements that passed every step remain.
        return parents;
    }

    private XmlElement[] SelectNodes(
        XmlElement[] parents,
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> step
    )
    {
        // Evaluate below each parent because XPath counts positions among its own children.
        var start = _clock.Elapsed;
        XmlElement[] nodes =
        [
            .. parents.SelectMany(parent => step(parent, _query.Variables)).Cast<XmlElement>()
        ];
        _report.Evaluation += _clock.Elapsed - start;

        // The nodes are still part of the projection, so the next step can extend them.
        return nodes;
    }

    private void TestLimits()
    {
        // COM calls are synchronous. A deadline is checked again as soon as control returns.
        _query.CancellationToken.ThrowIfCancellationRequested();

        // Report a timeout separately from an exhausted traversal budget.
        if (_clock.Elapsed > _options.Timeout)
        {
            throw new TimeoutException("XPath query exceeded the configured timeout.");
        }

        // Native candidates and projected nodes share one budget.
        if (_report.VisitedNodes > _options.MaximumNodes)
        {
            throw new InvalidOperationException("UIA traversal exceeded MaximumNodes.");
        }
    }

    #endregion

    #region *** Nested Types ***

    // Carries everything one invocation needs, so the constructor has a single argument.
    internal sealed class ExecutionOptions
    {
        // The host's client creates every condition, walker and cache request.
        internal required IUIAutomation Automation { get; init; }

        // The clock already runs when it arrives, so planning counts against the timeout.
        internal required Stopwatch Clock { get; init; }

        // The plan can come from the shared cache and is never changed here.
        internal required QueryPlan Plan { get; init; }

        // The query supplies the search boundary, variables and cancellation.
        internal required XPathQuery Query { get; init; }

        // The caller reads these counters even when the query fails.
        internal required XPathDiagnostics Report { get; init; }

        // The resolver's limits apply to every strategy.
        internal required XPathResolverOptions ResolverOptions { get; init; }

        // Compiled path steps, empty for every plan without a route.
        internal required Func<XmlNode, IReadOnlyDictionary<string, object>, object[]>[] Steps { get; init; }
    }

    // Locates a group of steps: its first compiled function and the depth of its first level.
    private sealed record RouteLevel(int Offset, int Depth);

    // Describes one native lookup so branch scans can reuse the condition with another root.
    private sealed class NativeSearch
    {
        // The provider tests this condition without creating an XML projection.
        internal required IUIAutomationCondition Condition { get; init; }

        // True only when the first match needs no further filter.
        internal required bool IsSingle { get; init; }

        // The search never leaves the subtree of this element.
        internal required IUIAutomationElement Root { get; init; }

        // The scope decides whether the root itself can match.
        internal required TreeScope Scope { get; init; }
    }

    #endregion
}
