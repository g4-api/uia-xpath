using Uia.Xpath.Planning;

using UIAutomationClient;

namespace Uia.Xpath.Context
{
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
            var query = NewQuery(xpath);
            var match = Resolver.FindElement(query);

            if (match == null && required)
            {
                throw new NoSuchElementException("The XPath did not match any UI Automation element.");
            }

            // Associate only a successful selection. Empty results have no effect on the registry.
            if (match != null)
            {
                ResolverRegistry.Inherit(query.Origin!, match);
            }

            return match;
        }

        // Preserve XPath sequence order and duplicates without allocating a second result list.
        internal IReadOnlyList<IUIAutomationElement> FindAll(string xpath)
        {
            var query = NewQuery(xpath);
            var matches = Resolver.FindElements(query);

            foreach (var match in matches)
            {
                // Use the effective origin so desktop redirects establish fresh window boundaries.
                ResolverRegistry.Inherit(query.Origin!, match);
            }

            return matches;
        }

        // General expressions can also return live elements inside maps and arrays.
        internal IReadOnlyList<object> Evaluate(string xpath)
        {
            var query = NewQuery(xpath);
            var values = Resolver.Evaluate(query);

            // Associate native leaves without changing the shape of the XPath sequence.
            BindValues(query.Origin!, values);

            return values;
        }

        // An explicit override leaves the receiver's stored association unchanged.
        internal ElementContext WithResolver(XPathResolver resolver)
        {
            if (ReferenceEquals(Resolver, resolver))
            {
                return this;
            }

            // A different client may expose the same desktop through another COM proxy.
            return new ElementContext(resolver, NativeElement, document: null);
        }

        // Preserve the enclosing document for reverse axes without walking ancestors on each lookup.
        internal ElementContext Bind(IUIAutomationElement element)
        {
            if (ReferenceEquals(element, NativeElement))
            {
                return this;
            }

            // A desktop selection may contain several applications, each with its own boundary.
            var document = IsDesktop ? Resolver.GetDocument(element) : Document;

            return ReferenceEquals(document, Resolver.Desktop.NativeElement)
                ? Resolver.Desktop
                : new ElementContext(Resolver, element, document);
        }

        // Choose the origin before reading a receiver that may belong to a closed window.
        internal XPathQuery NewQuery(string xpath)
        {
            if (string.IsNullOrWhiteSpace(xpath))
            {
                const string Message = "An XPath expression is required.";
                throw new InvalidSelectorException(Message, innerException: null);
            }

            // A desktop directive changes this invocation only. The receiver keeps its original scope.
            var path = QueryPlanner.GetDesktopPath(xpath.Trim(), Resolver.IsCompatible);
            var origin = path == null ? this : Resolver.Desktop;
            var document = origin.Document;
            var atRoot = ReferenceEquals(origin.NativeElement, document) || origin.IsDesktop;

            return new XPathQuery
            {
                Origin = origin,
                Root = document,
                Context = atRoot ? null : origin.NativeElement,
                Expression = path ?? xpath
            };
        }

        private static void BindValues(ElementContext origin, IEnumerable<object> values)
        {
            foreach (var value in values)
            {
                // CLR arrays are covariant, so member sequences and nested arrays share one branch.
                switch (value)
                {
                    case IUIAutomationElement element:
                        ResolverRegistry.Inherit(origin, element);
                        break;

                    case Dictionary<object, object[]> map:
                        BindValues(origin, map.Values);
                        break;

                    case object[] members:
                        BindValues(origin, members);
                        break;
                }
            }
        }

        #endregion
    }
}
