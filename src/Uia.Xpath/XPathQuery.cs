using Uia.Xpath.Context;

using UIAutomationClient;

namespace Uia.Xpath
{
    /// <summary>
    /// Carries the live search boundary and per-call XPath bindings.
    /// </summary>
    public sealed class XPathQuery
    {
        #region *** Properties   ***

        // Only resolver-bound searches can use a distinct element as a trusted native starting point.
        internal ElementContext? Origin { get; init; }

        /// <summary>
        /// Bounds absolute paths and ancestor navigation unless a driver desktop marker overrides it.
        /// </summary>
        public required IUIAutomationElement Root { get; init; }

        /// <summary>
        /// Starts relative paths at an element in the selected tree. Null selects the root.
        /// </summary>
        public IUIAutomationElement? Context { get; init; } = null;

        /// <summary>
        /// Supplies the XPath expression without a strategy prefix.
        /// </summary>
        public required string Expression { get; init; }

        /// <summary>
        /// Overrides the resolver view for this invocation.
        /// </summary>
        public string? TreeView { get; init; } = null;

        /// <summary>
        /// Binds unprefixed variable names to CLR values. Keep values stable during execution.
        /// </summary>
        public IReadOnlyDictionary<string, object> Variables { get; init; } = new Dictionary<string, object>();

        /// <summary>
        /// Binds XPath prefixes to namespace URIs. Distinct bindings create separate compiled plans.
        /// </summary>
        public IReadOnlyDictionary<string, string> Namespaces { get; init; } = new Dictionary<string, string>();

        /// <summary>
        /// Requests cancellation between provider calls and evaluation stages.
        /// </summary>
        public CancellationToken CancellationToken { get; init; } = default;

        #endregion
    }
}
