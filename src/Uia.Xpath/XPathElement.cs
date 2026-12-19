using System.Diagnostics.CodeAnalysis;

using Uia.Xpath.Context;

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

        // Both public entry points share the same document and query construction rules.
        private readonly ElementContext _context;

        #endregion

        #region *** Constructors ***

        internal XPathElement(ElementContext context)
        {
            // Preserve the published read-only property while sharing search behavior with native calls.
            _context = context;
            NativeElement = context.NativeElement;
        }

        #endregion

        #region *** Properties   ***

        /// <summary>
        /// Exposes the live COM element for host-specific patterns, properties and actions.
        /// </summary>
        public IUIAutomationElement NativeElement { get; }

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
            var query = _context.NewQuery(xpath);
            var matches = _context.Resolver.FindElements(query);

            return [.. matches.Select(element => Bind(query.Origin!, element))];
        }

        /// <inheritdoc />
        public bool TryFindElement(string xpath, [NotNullWhen(true)] out XPathElement? element)
        {
            // Keep native FindFirst available and propagate all failures except an empty result.
            var query = _context.NewQuery(xpath);
            var match = _context.Resolver.FindElement(query);
            element = match == null ? null : Bind(query.Origin!, match);

            return element != null;
        }

        /// <inheritdoc />
        public IReadOnlyList<object> Evaluate(string xpath)
        {
            return _context.Resolver.Evaluate(_context.NewQuery(xpath));
        }

        /// <inheritdoc />
        public string GetExecutionPlan(string xpath)
        {
            return _context.Resolver.GetExecutionPlan(_context.NewQuery(xpath));
        }

        private XPathElement Bind(ElementContext origin, IUIAutomationElement element)
        {
            // Keep the wrapper identity contract for self and desktop while sharing native scope logic.
            var context = origin.Bind(element);

            if (ReferenceEquals(context, _context))
            {
                return this;
            }

            return context.IsDesktop ? context.Resolver.RootElement : new XPathElement(context);
        }

        #endregion
    }
}
