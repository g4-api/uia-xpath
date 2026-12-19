using System.Diagnostics.CodeAnalysis;

namespace Uia.Xpath
{
    /// <summary>
    /// Searches the resolver's desktop or a previously located control using the same XPath configuration.
    /// </summary>
    public interface IXPathSearchContext
    {
        #region *** Methods      ***

        /// <summary>
        /// Returns the first live match in expression order, ready for another search.
        /// </summary>
        /// <param name="xpath">A locator relative to this context or prefixed with /Desktop.</param>
        /// <returns>The selected element with its original document boundary.</returns>
        /// <exception cref="NoSuchElementException">The expression selected no elements.</exception>
        /// <exception cref="StaleElementReferenceException">The provider lost the current control.</exception>
        /// <exception cref="InvalidSelectorException">The locator is invalid or selected values.</exception>
        XPathElement FindElement(string xpath);

        /// <summary>
        /// Returns every live match in expression order, preserving repeated items.
        /// </summary>
        /// <param name="xpath">An expression selecting only elements.</param>
        /// <returns>An empty collection when there are no matches.</returns>
        IReadOnlyList<XPathElement> FindElements(string xpath);

        /// <summary>
        /// Checks for a first match without suppressing selector errors or provider failures.
        /// </summary>
        /// <param name="xpath">An expression selecting only elements.</param>
        /// <param name="element">The selected element, or null for an empty sequence.</param>
        /// <returns>True if a match was found.</returns>
        bool TryFindElement(string xpath, [NotNullWhen(true)] out XPathElement? element);

        /// <summary>
        /// Evaluates a general XPath expression using the resolver's native result contract.
        /// </summary>
        /// <param name="xpath">An expression that can return values, native elements, maps or arrays.</param>
        /// <returns>The materialized XPath sequence.</returns>
        IReadOnlyList<object> Evaluate(string xpath);

        /// <summary>
        /// Compiles a locator and describes its execution strategy without walking the tree.
        /// </summary>
        /// <param name="xpath">The XPath to validate and explain.</param>
        /// <returns>The strategy, reason and normalized expression.</returns>
        string GetExecutionPlan(string xpath);

        #endregion
    }
}
