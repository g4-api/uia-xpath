using System.Diagnostics.CodeAnalysis;

using Uia.Xpath.Context;

using UIAutomationClient;

namespace Uia.Xpath
{
    /// <summary>
    /// Runs XPath searches from the automation desktop and returns live UI Automation references.
    /// </summary>
    /// <remarks>
    /// The first implicit search installs the driver-compatible default for this client.
    /// Results inherit the effective resolver unless the managed reference already has an association.
    /// </remarks>
    public static class AutomationExtensions
    {
        #region *** Methods      ***

        /// <summary>
        /// Installs a fresh driver-compatible resolver for future searches on this client.
        /// </summary>
        /// <param name="automation">The client that owns the default search configuration.</param>
        /// <returns>The installed resolver, including its own compiled query cache.</returns>
        public static XPathResolver NewResolver(this IUIAutomation automation)
        {
            return automation.NewResolver(new XPathResolverOptions());
        }

        /// <summary>
        /// Replaces the client default while leaving previously returned elements unchanged.
        /// </summary>
        /// <param name="automation">The client that owns the default search configuration.</param>
        /// <param name="options">The search mode, tree view, limits and diagnostic settings.</param>
        /// <returns>The installed resolver for diagnostics or explicit use.</returns>
        public static XPathResolver NewResolver(
            this IUIAutomation automation,
            XPathResolverOptions options
        )
        {
            return ResolverRegistry.Register(automation, options);
        }

        /// <summary>
        /// Assigns the client's current resolver to a native reference, replacing any prior association.
        /// </summary>
        /// <param name="automation">The client whose resolver the control should inherit.</param>
        /// <param name="element">A control obtained through UIA, for example with ElementFromHandle.</param>
        /// <returns>The same native reference, ready for a chained search.</returns>
        public static IUIAutomationElement AttachResolver(
            this IUIAutomation automation,
            IUIAutomationElement element
        )
        {
            // Attaching changes only this reference. Existing descendants retain their own associations.
            ResolverRegistry.Attach(automation, element);

            return element;
        }

        /// <summary>
        /// Returns the first live match from the automation desktop.
        /// </summary>
        /// <param name="automation">The client whose default resolver is used for implicit searches.</param>
        /// <param name="xpath">The XPath expression.</param>
        /// <returns>The selected native element.</returns>
        /// <exception cref="NoSuchElementException">The expression selected no elements.</exception>
        public static IUIAutomationElement FindByXpath(this IUIAutomation automation, string xpath)
        {
            return automation.FindByXpath(xpath, resolver: null);
        }

        /// <summary>
        /// Returns the first live match from the automation desktop with a per-call override.
        /// </summary>
        /// <param name="automation">The client whose default resolver is used for implicit searches.</param>
        /// <param name="xpath">The XPath expression.</param>
        /// <param name="resolver">The override for this call and new results. Null uses the existing default.</param>
        /// <returns>The selected native element.</returns>
        /// <exception cref="NoSuchElementException">The expression selected no elements.</exception>
        public static IUIAutomationElement FindByXpath(
            this IUIAutomation automation,
            string xpath,
            XPathResolver? resolver
        )
        {
            var context = ResolverRegistry.GetContext(automation, resolver);

            return context.Find(xpath, required: true)!;
        }

        /// <summary>
        /// Selects all matching elements from the automation desktop.
        /// </summary>
        /// <param name="automation">The client whose default resolver is used for implicit searches.</param>
        /// <param name="xpath">The XPath expression.</param>
        /// <returns>An ordered sequence with duplicates preserved, or an empty list.</returns>
        public static IReadOnlyList<IUIAutomationElement> FindAllByXpath(
            this IUIAutomation automation,
            string xpath
        )
        {
            return automation.FindAllByXpath(xpath, resolver: null);
        }

        /// <summary>
        /// Selects all matching elements from the automation desktop with a per-call override.
        /// </summary>
        /// <param name="automation">The client whose default resolver is used for implicit searches.</param>
        /// <param name="xpath">The XPath expression.</param>
        /// <param name="resolver">The override for this call and new results. Null uses the existing default.</param>
        /// <returns>An ordered sequence with duplicates preserved, or an empty list.</returns>
        public static IReadOnlyList<IUIAutomationElement> FindAllByXpath(
            this IUIAutomation automation,
            string xpath,
            XPathResolver? resolver
        )
        {
            var context = ResolverRegistry.GetContext(automation, resolver);

            return context.FindAll(xpath);
        }

        /// <summary>
        /// Checks for a first match from the automation desktop.
        /// </summary>
        /// <param name="automation">The client whose default resolver is used for implicit searches.</param>
        /// <param name="xpath">The XPath expression.</param>
        /// <param name="match">The first selected native element, or null for an empty result.</param>
        /// <returns>True when a match exists. Invalid selectors and provider errors still propagate.</returns>
        public static bool TryFindByXpath(
            this IUIAutomation automation,
            string xpath,
            [NotNullWhen(true)] out IUIAutomationElement? match
        )
        {
            return automation.TryFindByXpath(xpath, resolver: null, out match);
        }

        /// <summary>
        /// Checks for a first match from the automation desktop with a per-call override.
        /// </summary>
        /// <param name="automation">The client whose default resolver is used for implicit searches.</param>
        /// <param name="xpath">The XPath expression.</param>
        /// <param name="resolver">The override for this call and new results. Null uses the existing default.</param>
        /// <param name="match">The first selected native element, or null for an empty result.</param>
        /// <returns>True when a match exists. Invalid selectors and provider errors still propagate.</returns>
        public static bool TryFindByXpath(
            this IUIAutomation automation,
            string xpath,
            XPathResolver? resolver,
            [NotNullWhen(true)] out IUIAutomationElement? match
        )
        {
            // Only absence maps to false. Syntax and provider failures reach the caller.
            var context = ResolverRegistry.GetContext(automation, resolver);
            match = context.Find(xpath, required: false);

            return match != null;
        }

        /// <summary>
        /// Evaluates a general expression from the automation desktop.
        /// </summary>
        /// <param name="automation">The client whose default resolver is used for implicit searches.</param>
        /// <param name="xpath">The XPath expression.</param>
        /// <returns>A sequence of native elements, atomic values, maps or arrays.</returns>
        public static IReadOnlyList<object> EvaluateXpath(
            this IUIAutomation automation,
            string xpath
        )
        {
            return automation.EvaluateXpath(xpath, resolver: null);
        }

        /// <summary>
        /// Evaluates a general expression from the automation desktop with a per-call override.
        /// </summary>
        /// <param name="automation">The client whose default resolver is used for implicit searches.</param>
        /// <param name="xpath">The XPath expression.</param>
        /// <param name="resolver">The override for this call and new results. Null uses the existing default.</param>
        /// <returns>A sequence of native elements, atomic values, maps or arrays.</returns>
        public static IReadOnlyList<object> EvaluateXpath(
            this IUIAutomation automation,
            string xpath,
            XPathResolver? resolver
        )
        {
            var context = ResolverRegistry.GetContext(automation, resolver);

            return context.Evaluate(xpath);
        }

        #endregion
    }
}
