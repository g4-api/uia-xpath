using Uia.Xpath.Planning;

using UIAutomationClient;

namespace Uia.Xpath.Context;

/// <summary>
/// Holds the resolver and window boundary needed to interpret paths against a live control.
/// </summary>
internal sealed class ElementContext
{
    #region *** Fields       ***

    // Native controls may arrive without a known window. Resolve it only for a local query.
    private IUIAutomationElement? _document;

    #endregion

    #region *** Constructors ***

    internal ElementContext(
        XPathResolver resolver,
        IUIAutomationElement element,
        IUIAutomationElement? document
    )
    {
        // Keep an unknown document empty so a redirect from a closed window never reads it.
        Resolver = resolver;
        NativeElement = element;
        _document = document;
    }

    #endregion

    #region *** Properties   ***

    // Each resolver owns its client, immutable settings and compiled query cache.
    internal XPathResolver Resolver { get; }

    // Use the original reference for self lookups and native traversal.
    internal IUIAutomationElement NativeElement { get; }

    // Only a desktop lookup can return results across several top-level windows.
    internal bool IsDesktop => ReferenceEquals(Document, Resolver.Desktop.NativeElement);

    // Publish a single successful discovery without retaining transient provider exceptions.
    private IUIAutomationElement Document => _document ?? LazyInitializer.EnsureInitialized(
        ref _document,
        () => Resolver.GetDocument(NativeElement)
    );

    #endregion

    #region *** Methods      ***

    // Keep native first-match optimization while distinguishing optional and required lookups.
    internal IUIAutomationElement? Find(string xpath, bool required)
    {
        // Stop at the first match because this lookup returns a single control.
        var query = NewQuery(xpath);
        var match = Resolver.FindElement(query);

        // Only a required lookup treats an empty result as a failure.
        if (match == null && required)
        {
            throw new NoSuchElementException("The XPath did not match any UI Automation element.");
        }

        // Associate only a successful selection. Empty results have no effect on the registry.
        if (match != null)
        {
            ResolverRegistry.RegisterElement(query.Origin!, match);
        }

        // Null tells an optional caller that nothing matched.
        return match;
    }

    // Preserve XPath sequence order and duplicates without allocating a second result list.
    internal IReadOnlyList<IUIAutomationElement> FindAll(string xpath)
    {
        // Collect every match before changing any stored association.
        var query = NewQuery(xpath);
        var matches = Resolver.FindElements(query);

        // Give every match the settings of the search that found it.
        foreach (var match in matches)
        {
            // Use the effective origin so desktop redirects establish fresh window boundaries.
            ResolverRegistry.RegisterElement(query.Origin!, match);
        }

        // The registry changed only associations. Order and duplicates stay as XPath returned them.
        return matches;
    }

    // Preserve the enclosing document for reverse axes without walking ancestors on each lookup.
    internal ElementContext GetContext(IUIAutomationElement element)
    {
        // A self lookup keeps the context that callers already hold.
        if (ReferenceEquals(element, NativeElement))
        {
            return this;
        }

        // A desktop selection may contain several applications, each with its own boundary.
        var document = IsDesktop
            ? Resolver.GetDocument(element)
            : Document;

        // The desktop has one shared context per resolver, which callers compare by reference.
        return ReferenceEquals(document, Resolver.Desktop.NativeElement)
            ? Resolver.Desktop
            : new ElementContext(Resolver, element, document);
    }

    // General expressions can also return live elements inside maps and arrays.
    internal IReadOnlyList<object> InvokeExpression(string xpath)
    {
        // Evaluate first because the result shape is unknown until XPath finishes.
        var query = NewQuery(xpath);
        var values = Resolver.Evaluate(query);

        // Associate native leaves without changing the shape of the XPath sequence.
        RegisterValues(query.Origin!, values);

        // The caller receives the same sequence that XPath produced.
        return values;
    }

    // Choose the origin before reading a receiver that may belong to a closed window.
    internal XPathQuery NewQuery(string xpath)
    {
        // Report missing text as a locator error before planning or provider access.
        if (string.IsNullOrWhiteSpace(xpath))
        {
            const string Message = "An XPath expression is required.";
            throw new InvalidSelectorException(Message, innerException: null);
        }

        // A desktop directive changes this invocation only. The receiver keeps its original scope.
        var path = QueryPlanner.GetDesktopPath(xpath.Trim(), Resolver.IsCompatible);
        var origin = path == null
            ? this
            : Resolver.Desktop;
        var document = origin.Document;
        var isRoot = ReferenceEquals(origin.NativeElement, document) || origin.IsDesktop;

        // Leave the context empty at the document root so the planner can use native searches.
        return new XPathQuery
        {
            Origin = origin,
            Root = document,
            Context = isRoot
                ? null
                : origin.NativeElement,
            Expression = path ?? xpath
        };
    }

    // An explicit override leaves the receiver's stored association unchanged.
    internal ElementContext SwitchResolver(XPathResolver resolver)
    {
        // The requested resolver is already in use, so the known document stays valid.
        if (ReferenceEquals(Resolver, resolver))
        {
            return this;
        }

        // A different client may expose the same desktop through another COM proxy.
        return new ElementContext(resolver, NativeElement, document: null);
    }

    private static void RegisterValues(ElementContext origin, IEnumerable<object> values)
    {
        // Visit nested members because live elements can appear at any depth.
        foreach (var value in values)
        {
            // CLR arrays are covariant, so member sequences and nested arrays share one branch.
            switch (value)
            {
                case IUIAutomationElement element:
                    ResolverRegistry.RegisterElement(origin, element);
                    break;

                case Dictionary<object, object[]> map:
                    RegisterValues(origin, map.Values);
                    break;

                case object[] members:
                    RegisterValues(origin, members);
                    break;
            }
        }
    }

    #endregion
}
