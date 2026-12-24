using System.Diagnostics.CodeAnalysis;

using Uia.Xpath.Context;

using UIAutomationClient;

namespace Uia.Xpath;

/// <summary>
/// Runs XPath searches from a native control and returns live UI Automation references.
/// </summary>
/// <remarks>
/// An unassociated native reference gets a driver-compatible default on first implicit use.
/// Results inherit the effective resolver unless the managed reference already has an association.
/// </remarks>
public static class AutomationElementExtensions
{
    #region *** Methods      ***

    /// <summary>
    /// Evaluates a general expression from a native control.
    /// </summary>
    /// <param name="element">The live control that supplies the relative starting point.</param>
    /// <param name="xpath">The XPath expression or a path beginning with /Desktop to change the origin.</param>
    /// <returns>A sequence of native elements, atomic values, maps or arrays.</returns>
    public static IReadOnlyList<object> EvaluateXpath(
        this IUIAutomationElement element,
        string xpath
    )
    {
        return element.EvaluateXpath(xpath, resolver: null);
    }

    /// <summary>
    /// Evaluates a general expression from a native control with a per-call override.
    /// </summary>
    /// <param name="element">The live control that supplies the relative starting point.</param>
    /// <param name="xpath">The XPath expression or a path beginning with /Desktop to change the origin.</param>
    /// <param name="resolver">The override for this call and new results. Null uses the existing default.</param>
    /// <returns>A sequence of native elements, atomic values, maps or arrays.</returns>
    public static IReadOnlyList<object> EvaluateXpath(
        this IUIAutomationElement element,
        string xpath,
        XPathResolver? resolver
    )
    {
        // Select the resolver for this call before the search reads the tree.
        var context = ResolverRegistry.GetContext(element, resolver);

        // Live elements inside the results inherit the resolver. Plain values pass through.
        return context.InvokeExpression(xpath);
    }

    /// <summary>
    /// Selects all matching elements from a native control.
    /// </summary>
    /// <param name="element">The live control that supplies the relative starting point.</param>
    /// <param name="xpath">The XPath expression or a path beginning with /Desktop to change the origin.</param>
    /// <returns>An ordered sequence with duplicates preserved, or an empty list.</returns>
    public static IReadOnlyList<IUIAutomationElement> FindAllByXpath(
        this IUIAutomationElement element,
        string xpath
    )
    {
        return element.FindAllByXpath(xpath, resolver: null);
    }

    /// <summary>
    /// Selects all matching elements from a native control with a per-call override.
    /// </summary>
    /// <param name="element">The live control that supplies the relative starting point.</param>
    /// <param name="xpath">The XPath expression or a path beginning with /Desktop to change the origin.</param>
    /// <param name="resolver">The override for this call and new results. Null uses the existing default.</param>
    /// <returns>An ordered sequence with duplicates preserved, or an empty list.</returns>
    public static IReadOnlyList<IUIAutomationElement> FindAllByXpath(
        this IUIAutomationElement element,
        string xpath,
        XPathResolver? resolver
    )
    {
        // Select the resolver for this call before the search reads the tree.
        var context = ResolverRegistry.GetContext(element, resolver);

        // Every match inherits the resolver used for this search.
        return context.FindAll(xpath);
    }

    /// <summary>
    /// Returns the first live match from a native control.
    /// </summary>
    /// <param name="element">The live control that supplies the relative starting point.</param>
    /// <param name="xpath">The XPath expression or a path beginning with /Desktop to change the origin.</param>
    /// <returns>The selected native element.</returns>
    /// <exception cref="NoSuchElementException">The expression selected no elements.</exception>
    public static IUIAutomationElement FindByXpath(
        this IUIAutomationElement element,
        string xpath
    )
    {
        return element.FindByXpath(xpath, resolver: null);
    }

    /// <summary>
    /// Returns the first live match from a native control with a per-call override.
    /// </summary>
    /// <param name="element">The live control that supplies the relative starting point.</param>
    /// <param name="xpath">The XPath expression or a path beginning with /Desktop to change the origin.</param>
    /// <param name="resolver">The override for this call and new results. Null uses the existing default.</param>
    /// <returns>The selected native element.</returns>
    /// <exception cref="NoSuchElementException">The expression selected no elements.</exception>
    public static IUIAutomationElement FindByXpath(
        this IUIAutomationElement element,
        string xpath,
        XPathResolver? resolver
    )
    {
        // Select the resolver for this call before the search reads the tree.
        var context = ResolverRegistry.GetContext(element, resolver);

        // A required lookup throws when nothing matches, so the result is never null.
        return context.Find(xpath, required: true)!;
    }

    /// <summary>
    /// Checks for a first match from a native control.
    /// </summary>
    /// <param name="element">The live control that supplies the relative starting point.</param>
    /// <param name="xpath">The XPath expression or a path beginning with /Desktop to change the origin.</param>
    /// <param name="match">The first selected native element, or null for an empty result.</param>
    /// <returns>True when a match exists. Invalid selectors and provider errors still propagate.</returns>
    public static bool TryFindByXpath(
        this IUIAutomationElement element,
        string xpath,
        [NotNullWhen(true)] out IUIAutomationElement? match
    )
    {
        return element.TryFindByXpath(xpath, resolver: null, out match);
    }

    /// <summary>
    /// Checks for a first match from a native control with a per-call override.
    /// </summary>
    /// <param name="element">The live control that supplies the relative starting point.</param>
    /// <param name="xpath">The XPath expression or a path beginning with /Desktop to change the origin.</param>
    /// <param name="resolver">The override for this call and new results. Null uses the existing default.</param>
    /// <param name="match">The first selected native element, or null for an empty result.</param>
    /// <returns>True when a match exists. Invalid selectors and provider errors still propagate.</returns>
    public static bool TryFindByXpath(
        this IUIAutomationElement element,
        string xpath,
        XPathResolver? resolver,
        [NotNullWhen(true)] out IUIAutomationElement? match
    )
    {
        // Only absence maps to false. Syntax and provider failures reach the caller.
        var context = ResolverRegistry.GetContext(element, resolver);
        match = context.Find(xpath, required: false);

        // The out value is null exactly when this returns false.
        return match != null;
    }

    #endregion
}
