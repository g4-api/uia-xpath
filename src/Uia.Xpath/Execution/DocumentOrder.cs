using UIAutomationClient;

namespace Uia.Xpath.Execution;

/// <summary>
/// Removes repeated elements and restores document order for results that came from separate searches.
/// </summary>
internal sealed class DocumentOrder
{
    #region *** Fields       ***

    // Climb in the same view as the search so both agree on parents.
    private readonly IUIAutomationTreeWalker _walker;

    // Every provider call can block, so the owner's limits apply between calls.
    private readonly Action _checkLimits;

    // Runtime identity joins the ancestry paths of all results into one small tree.
    private readonly Dictionary<string, OrderNode> _nodes = new(StringComparer.Ordinal);

    // Unrelated trees stay separate and keep the order in which they were found.
    private readonly List<OrderNode> _roots = [];

    #endregion

    #region *** Constructors ***

    internal DocumentOrder(IUIAutomationTreeWalker walker, Action checkLimits)
    {
        // Use one instance per result list because the tree is valid for that moment only.
        _walker = walker;
        _checkLimits = checkLimits;
    }

    #endregion

    #region *** Methods      ***

    internal static string GetIdentity(IUIAutomationElement element)
    {
        // Join the runtime ID parts because arrays compare by reference in a dictionary.
        return string.Join(".", element.GetRuntimeId().Cast<int>());
    }

    // Sibling order costs extra provider calls. Skip it when the input already has siblings in order.
    internal IUIAutomationElement[] GetOrdered(
        IEnumerable<IUIAutomationElement> elements,
        bool isSiblingOrderKnown
    )
    {
        // Add every ancestry path first because one shared ancestor can change the order.
        foreach (var element in elements)
        {
            AddPath(element);
        }

        // Walk the finished tree from the top so ancestors come before their descendants.
        var result = new List<IUIAutomationElement>();

        // Separate trees have no common order, so keep them as found.
        foreach (var root in _roots)
        {
            AddResults(root, result, isSiblingOrderKnown);
        }

        // Every element appears once, however many searches returned it.
        return [.. result];
    }

    private void AddPath(IUIAutomationElement element)
    {
        // Mark the element itself. The ancestors above it only define its place.
        var current = element;
        OrderNode? child = null;

        // Climb until the path joins a known ancestor or leaves the tree.
        while (current != null)
        {
            _checkLimits();
            var identity = GetIdentity(current);
            var isKnown = _nodes.TryGetValue(identity, out var node);

            // Register a new ancestor once and share it between all paths.
            if (!isKnown)
            {
                node = new OrderNode
                {
                    Element = current,
                    Identity = identity
                };
                _nodes.Add(identity, node);
            }

            // The first step has no child and is the result itself.
            if (child == null)
            {
                // Marking the shared node twice still returns the element only once.
                node!.IsResult = true;
            }
            else
            {
                node!.Children.Add(child);
            }

            // A known node already has its path to the top.
            if (isKnown)
            {
                return;
            }

            child = node;
            current = _walker.GetParentElement(current);
        }

        // The path ended without joining another one.
        if (child != null)
        {
            _roots.Add(child);
        }
    }

    private void AddResults(
        OrderNode node,
        List<IUIAutomationElement> result,
        bool isSiblingOrderKnown
    )
    {
        // An element comes before everything inside it.
        if (node.IsResult)
        {
            result.Add(node.Element);
        }

        // Two branches need their live order. One branch has nothing to compare.
        var children = isSiblingOrderKnown || node.Children.Count < 2
            ? node.Children
            : GetSiblings(node);

        // Finish one branch before the next, as document order requires.
        foreach (var child in children)
        {
            AddResults(child, result, isSiblingOrderKnown);
        }
    }

    private List<OrderNode> GetSiblings(OrderNode parent)
    {
        // Look up branches by identity because UIA returns a new reference for every sibling.
        var remaining = parent.Children.ToDictionary(child => child.Identity);
        var ordered = new List<OrderNode>();
        var current = _walker.GetFirstChildElement(parent.Element);

        // Stop at the last wanted sibling because reading past it can be slow on the desktop.
        while (current != null && remaining.Count > 0)
        {
            _checkLimits();

            // Collect wanted branches in the order in which UIA lists them.
            if (remaining.Remove(GetIdentity(current), out var child))
            {
                ordered.Add(child);
            }

            // The next call is needed only while a branch is still missing.
            if (remaining.Count > 0)
            {
                current = _walker.GetNextSiblingElement(current);
            }
        }

        // A branch that closed during the search moves to the end.
        ordered.AddRange(remaining.Values);

        // Every branch is present, so no result can be lost here.
        return ordered;
    }

    #endregion

    #region *** Nested Types ***

    // Represents one element on the way from a result to the top of its tree.
    private sealed class OrderNode
    {
        // Branches below this element, in the order in which they were first seen.
        internal List<OrderNode> Children { get; } = [];

        // Returned for a result and used to list siblings for an ancestor.
        internal required IUIAutomationElement Element { get; init; }

        // The key of this element among its siblings.
        internal required string Identity { get; init; }

        // True for a selected element. Other nodes only connect the results.
        internal bool IsResult { get; set; }
    }

    #endregion
}
