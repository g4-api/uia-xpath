using System.Diagnostics;
using System.Xml;

using Uia.Xpath.Planning;
using Uia.Xpath.Projection;
using Uia.Xpath.Properties;

using UIAutomationClient;

namespace Uia.Xpath.Execution
{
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

        // Each walker defines parentage as well as child membership.
        private readonly IUIAutomationTreeWalker _walker;

        // Unset until the supplied context is found within the configured tree.
        private XmlElement? _context;

        #endregion

        #region *** Constructors ***

        internal QueryExecution(
            IUIAutomation automation,
            XPathQuery query,
            XPathResolverOptions options,
            QueryPlan plan,
            Stopwatch clock,
            XPathDiagnostics report
        )
        {
            // Keep cancellation, timing and the active plan local to this invocation.
            _automation = automation;
            _query = query;
            _options = options;
            _plan = plan;
            _clock = clock;
            _report = report;

            // Batch only the properties requested by the compiled expression.
            _reader = new ElementReader(plan.Attributes, plan.IncludeText, report);
            _cache = _reader.NewCache(_automation);

            // Preserve the legacy raw ObjectModel path unless the caller selected a specific view.
            var view = query.TreeView ?? options.TreeView;
            _walker = view switch
            {
                AutomationTreeViews.Content => _automation.ContentViewWalker,
                AutomationTreeViews.Raw => _automation.RawViewWalker,
                AutomationTreeViews.DriverDefault when plan.ObjectModel => _automation.RawViewWalker,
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
            var root = _plan.Desktop ? _automation.GetRootElement() : _query.Root;

            // Some providers report empty native searches for a closed window. Probe before searching.
            var origin = _query.Origin;

            if (origin != null && !origin.IsDesktop)
            {
                _ = origin.NativeElement.CurrentProcessId;
            }

            // A desktop or self lookup needs no descendant projection, even in strict mode.
            if ((origin != null || _plan.Desktop) && _plan.Expression == ".")
            {
                _report.Strategy = "Native";
                _report.Reason = "Current element";
                TestLimits();

                return [origin?.NativeElement ?? root];
            }

            // A document node has no live control above its top-level window or desktop.
            if (origin != null && _query.Context == null && _plan.Expression is ".." or "./..")
            {
                _report.Strategy = "Native";
                _report.Reason = "Document boundary";

                return [];
            }

            // The driver uses the raw parent even if the element has no control-view parent at this level.
            var driverView = (_query.TreeView ?? _options.TreeView) == AutomationTreeViews.DriverDefault;

            if (driverView && _options.Mode == XPathModes.Compatibility && !_plan.Desktop
                && _plan.Expression is ".." or "./.." && _query.Context != null)
            {
                return GetDriverParent(root, _query.Context);
            }

            if (_plan.Strategy != "Full")
            {
                return FindCandidates(origin?.NativeElement ?? root, evaluate, first);
            }

            // Retain both the document boundary and the context to support reverse axes.
            var start = _clock.Elapsed;
            var cached = root.BuildUpdatedCache(_cache);
            var top = AddSubtree(cached, _document, 0);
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

            return result;
        }

        private object[] GetDriverParent(IUIAutomationElement root, IUIAutomationElement current)
        {
            // Prove ancestry before returning the raw parent. Never traverse above the configured boundary.
            _report.Strategy = "Native";
            _report.Reason = "Driver raw parent";
            var walker = _automation.RawViewWalker;
            IUIAutomationElement? parent = null;

            while (current != null)
            {
                TestLimits();

                if (_automation.CompareElements(current, root) != 0)
                {
                    _report.NativeSearch = _clock.Elapsed - _report.Compilation;

                    return parent == null ? [] : [parent];
                }

                // Retain the nearest parent while climbing to prove membership in the configured root.
                _report.VisitedNodes++;
                current = walker.GetParentElement(current);
                parent ??= current;
            }

            throw new InvalidOperationException("Context is outside the selected UIA tree.");
        }

        private XmlElement AddSubtree(IUIAutomationElement current, XmlNode parent, int depth)
        {
            // Bound the recursion before following another potentially faulty provider edge.
            TestLimits();

            if (_report.VisitedNodes >= _options.MaximumNodes)
            {
                throw new InvalidOperationException("UIA traversal exceeded MaximumNodes.");
            }

            if (depth > _options.MaximumDepth)
            {
                throw new InvalidOperationException("UIA traversal exceeded MaximumDepth.");
            }

            // Register each XML node before traversing its children so reverse lookups stay unambiguous.
            _report.VisitedNodes++;
            var node = _reader.ReadElement(_document, current);
            parent.AppendChild(node);
            _elements.Add(node, current);

            // Nested matching anchors appear only once in the final document.
            if (_plan.Scoped)
            {
                _included.Add(GetIdentity(current));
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

            while (child != null)
            {
                AddSubtree(child, node, depth + 1);
                child = _walker.GetNextSiblingElementBuildCache(child, _cache);
            }

            return node;
        }

        private object[] FindCandidates(
            IUIAutomationElement root,
            Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> evaluate,
            bool first
        )
        {
            // Narrow only single steps whose predicates have no positional or ancestry dependencies.
            var groups = _plan.Candidate.Groups;
            var scope = groups["axis"].Value is ".//" or "//" or "descendant::"
                ? TreeScope.TreeScope_Descendants
                : TreeScope.TreeScope_Children;

            // Limit the native result to the control type proven by the planner.
            var start = _clock.Elapsed;
            var type = PropertyCatalog.Controls[groups["tag"].Value];
            var typeProperty = UIA_PropertyIds.UIA_ControlTypePropertyId;
            var condition = _automation.CreatePropertyCondition(typeProperty, type);

            // Add exact string equality only for native properties with equivalent comparison rules.
            if (groups["key"].Success)
            {
                var property = PropertyCatalog.Properties[groups["key"].Value];
                var test = _automation.CreatePropertyCondition(property, groups["value"].Value);
                condition = _automation.CreateAndCondition(condition, test);
            }

            // Split desktop descendant scans at top-level boundaries to avoid a single unbounded COM call.
            var desktop = _plan.Desktop || _query.Origin?.IsDesktop == true;
            var single = first && _plan.Strategy == "Native";
            var matches = GetCandidates(root, scope, condition, desktop, single);

            if (_plan.Scoped)
            {
                return GetScopedResults(matches, evaluate);
            }

            // Charge each returned candidate against the traversal budget before filtering.
            var result = new List<object>();

            foreach (var element in matches)
            {
                _report.VisitedNodes++;
                TestLimits();

                if (_plan.Strategy == "Hybrid")
                {
                    // Project only the candidate and run the original independent test on that element.
                    start = _clock.Elapsed;
                    var node = _reader.ReadElement(_document, element.BuildUpdatedCache(_cache));
                    _document.AppendChild(node);
                    _report.Projection += _clock.Elapsed - start;

                    // Measure the selector separately from the cost of reading candidate properties.
                    start = _clock.Elapsed;
                    var selected = evaluate(node, _query.Variables).Length != 0;
                    _report.Evaluation += _clock.Elapsed - start;

                    // Remove the old root before projecting the next independent candidate.
                    _document.RemoveChild(node);

                    if (!selected)
                    {
                        continue;
                    }
                }

                // The residual test has succeeded, so single-element lookup can now stop.
                result.Add(element);

                if (first)
                {
                    break;
                }
            }

            TestLimits();

            return [.. result];
        }

        private IEnumerable<IUIAutomationElement> GetCandidates(
            IUIAutomationElement root,
            TreeScope scope,
            IUIAutomationCondition condition,
            bool desktop,
            bool single
        )
        {
            // Ordinary searches go directly to the receiving window or control.
            if (!desktop || scope != TreeScope.TreeScope_Descendants)
            {
                return FindNative(root, scope, condition, single);
            }

            // Include each child itself before its descendants to preserve desktop document order.
            return FindBranches();

            IEnumerable<IUIAutomationElement> FindBranches()
            {
                var children = FindNative(
                    root,
                    TreeScope.TreeScope_Children,
                    _automation.CreateTrueCondition(),
                    single: false
                );

                foreach (var child in children)
                {
                    TestLimits();
                    var branch = FindNative(child, TreeScope.TreeScope_Subtree, condition, single);

                    foreach (var element in branch)
                    {
                        yield return element;
                    }
                }
            }
        }

        private IEnumerable<IUIAutomationElement> FindNative(
            IUIAutomationElement root,
            TreeScope scope,
            IUIAutomationCondition condition,
            bool single
        )
        {
            // Stop after one native match only when there is no residual predicate to reject it.
            var start = _clock.Elapsed;

            if (single)
            {
                var match = root.FindFirst(scope, condition);
                _report.NativeSearch += _clock.Elapsed - start;
                TestLimits();

                if (match != null)
                {
                    yield return match;
                }

                yield break;
            }

            // Accumulate provider time across branches without including downstream XPath evaluation.
            var matches = root.FindAll(scope, condition);
            _report.NativeSearch += _clock.Elapsed - start;
            TestLimits();
            var length = matches?.Length ?? 0;

            for (var index = 0; index < length; index++)
            {
                yield return matches!.GetElement(index);
            }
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

            foreach (var element in matches)
            {
                TestLimits();

                // Skip native anchors already traversed as descendants of a previous anchor.
                if (!_included.Contains(GetIdentity(element)))
                {
                    var cached = element.BuildUpdatedCache(_cache);
                    AddSubtree(cached, context, 0);
                }
            }

            // Reapply both original tests. Only downward, context-independent paths reach this stage.
            _report.Projection = _clock.Elapsed - start - _report.NativeSearch;
            start = _clock.Elapsed;
            var result = GetResults(context, evaluate);
            _report.Evaluation = _clock.Elapsed - start;
            TestLimits();

            return result;
        }

        private object[] GetResults(
            XmlElement context,
            Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> evaluate
        )
        {
            // Complete identity conversion before the projection and its node index leave scope.
            var sequence = evaluate(context, _query.Variables);

            return [.. sequence.Select(ConvertResult)];
        }

        private static string GetIdentity(IUIAutomationElement element)
        {
            return string.Join(".", element.GetRuntimeId().Cast<int>());
        }

        private object[] ConvertMember(object[] sequence)
        {
            // Preserve member boundaries as well as the live elements inside nested XPath arrays.
            return [.. sequence.Select(ConvertResult)];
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

        private object[][] ConvertMembers(object[][] array)
        {
            return [.. array.Select(ConvertMember)];
        }

        private void TestLimits()
        {
            // COM calls are synchronous. A deadline is checked again as soon as control returns.
            _query.CancellationToken.ThrowIfCancellationRequested();

            if (_clock.Elapsed > _options.Timeout)
            {
                throw new TimeoutException("XPath query exceeded the configured timeout.");
            }

            if (_report.VisitedNodes > _options.MaximumNodes)
            {
                throw new InvalidOperationException("UIA traversal exceeded MaximumNodes.");
            }
        }

        #endregion
    }
}
