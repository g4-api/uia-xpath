using System.Diagnostics.CodeAnalysis;

using Uia.Xpath.Planning;

using UIAutomationClient;

namespace Uia.Xpath
{
    /// <summary>
    /// Keeps a live control and its enclosing document together across chained XPath searches.
    /// </summary>
    /// <remarks>Each call reads fresh UIA state. Retaining this wrapper never retains an XML projection.</remarks>
    public sealed class XPathElement : IXPathSearchContext
    {
        #region *** Fields       ***

        // All descendants share one automation client, configuration and bounded plan cache.
        private readonly XPathResolver _resolver;

        // Reverse axes and strict absolute paths need the original document even after several lookups.
        private readonly IUIAutomationElement _document;

        #endregion

        #region *** Constructors ***

        internal XPathElement(
            XPathResolver resolver,
            IUIAutomationElement document,
            IUIAutomationElement element
        )
        {
            _resolver = resolver;
            _document = document;
            NativeElement = element;
        }

        #endregion

        #region *** Properties   ***

        /// <summary>
        /// Exposes the live COM element for host-specific patterns, properties and actions.
        /// </summary>
        public IUIAutomationElement NativeElement { get; }

        // Only the session's actual desktop wrapper can establish a new window boundary.
        internal bool IsDesktop => ReferenceEquals(this, _resolver.RootElement);

        #endregion

        #region *** Methods      ***

        /// <inheritdoc />
        public XPathElement FindElement(string xpath)
        {
            // A missing match is distinct from a provider or selector failure.
            if (!TryFindElement(xpath, out var element))
            {
                throw new NoSuchElementException("The XPath did not match any UI Automation element.");
            }

            return element;
        }

        /// <inheritdoc />
        public IReadOnlyList<XPathElement> FindElements(string xpath)
        {
            // Preserve sequence order and duplicates when binding live results for further searches.
            var query = NewQuery(xpath);
            var matches = _resolver.FindElements(query);

            return [.. matches.Select(element => query.Origin!.Bind(element))];
        }

        /// <inheritdoc />
        public bool TryFindElement(string xpath, [NotNullWhen(true)] out XPathElement? element)
        {
            // Keep native FindFirst available and propagate all failures except an empty result.
            var query = NewQuery(xpath);
            var match = _resolver.FindElement(query);
            element = match == null ? null : query.Origin!.Bind(match);

            return element != null;
        }

        /// <inheritdoc />
        public IReadOnlyList<object> Evaluate(string xpath)
        {
            return _resolver.Evaluate(NewQuery(xpath));
        }

        /// <inheritdoc />
        public string GetExecutionPlan(string xpath)
        {
            return _resolver.GetExecutionPlan(NewQuery(xpath));
        }

        private XPathElement Bind(IUIAutomationElement element)
        {
            // Desktop matches can belong to different applications. Local matches inherit their window.
            if (ReferenceEquals(element, NativeElement))
            {
                return this;
            }

            return IsDesktop
                ? _resolver.Attach(element)
                : new XPathElement(_resolver, _document, element);
        }

        private XPathQuery NewQuery(string xpath)
        {
            // Choose the origin before accessing a potentially stale control.
            if (string.IsNullOrWhiteSpace(xpath))
            {
                const string Message = "An XPath expression is required.";
                throw new InvalidSelectorException(Message, innerException: null);
            }

            // A desktop directive changes this invocation only. The receiver keeps its original scope.
            var path = QueryPlanner.GetDesktopPath(xpath.Trim(), _resolver.IsCompatible);
            var origin = path == null ? this : _resolver.RootElement;
            var atRoot = ReferenceEquals(origin.NativeElement, origin._document);

            return new XPathQuery
            {
                Origin = origin,
                Root = origin._document,
                Context = atRoot ? null : origin.NativeElement,
                Expression = path ?? xpath
            };
        }

        #endregion
    }
}
