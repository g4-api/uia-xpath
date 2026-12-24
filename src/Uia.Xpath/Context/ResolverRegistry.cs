using System.Runtime.CompilerServices;

using UIAutomationClient;

namespace Uia.Xpath.Context;

/// <summary>
/// Associates settings with managed UIA references without extending the lifetime of unused clients or controls.
/// </summary>
internal static class ResolverRegistry
{
    #region *** Constants    ***

    // Reference identity separates clients even when they operate on the same Windows desktop.
    private static readonly ConditionalWeakTable<IUIAutomation, XPathResolver> Clients = [];

    // A provider runtime ID can be reused. Bind only the actual managed reference given to the caller.
    private static readonly ConditionalWeakTable<IUIAutomationElement, ElementContext> Elements = [];

    #endregion

    #region *** Methods      ***

    // An explicit resolver bypasses the default without installing itself on the automation client.
    internal static ElementContext GetContext(IUIAutomation automation, XPathResolver? resolver)
    {
        // An explicit resolver hides a missing client, so check the client first.
        ArgumentNullException.ThrowIfNull(argument: automation);

        // Searches from the client itself always start at the desktop.
        return (resolver ?? GetResolver(automation)).Desktop;
    }

    // UIA exposes no client back-reference on controls returned by native operations.
    internal static ElementContext GetContext(
        IUIAutomationElement element,
        XPathResolver? resolver
    )
    {
        // A missing control has no tree to search.
        ArgumentNullException.ThrowIfNull(argument: element);

        // An override on an unassociated receiver must not change its next implicit lookup.
        if (resolver != null)
        {
            return Elements.TryGetValue(element, out var existing)
                ? existing.SwitchResolver(resolver)
                : new ElementContext(resolver, element, document: null);
        }

        // A standalone native control gets one reusable default on first implicit use.
        return Elements.GetValue(
            element,
            static key => new ElementContext(
                new XPathResolver(),
                key,
                document: null
            )
        );
    }

    // A new default affects future searches on the client. Existing controls keep their resolver.
    internal static XPathResolver Register(
        IUIAutomation automation,
        XPathResolverOptions options
    )
    {
        // The table cannot hold a null key, so report the missing client by name.
        ArgumentNullException.ThrowIfNull(argument: automation);

        // Validate configuration before replacing a working client default.
        var resolver = new XPathResolver(automation, options);
        Clients.AddOrUpdate(automation, resolver);

        // The caller can pass this resolver to a single search or read its diagnostics.
        return resolver;
    }

    // Bind each returned proxy once, including repeated items and self selections.
    internal static void RegisterElement(ElementContext origin, IUIAutomationElement element)
    {
        // A temporary override must not bind its own receiver, even on the first self lookup.
        if (!ReferenceEquals(origin.NativeElement, element) || origin.IsDesktop)
        {
            _ = Elements.GetValue(element, origin.GetContext);
        }
    }

    // Only an intentional attachment may replace a previously inherited association.
    internal static void SetResolver(IUIAutomation automation, IUIAutomationElement element)
    {
        // Report a missing control before creating a default resolver for the client.
        ArgumentNullException.ThrowIfNull(argument: element);

        // Defer ancestry discovery so a desktop redirect still works from a stale native reference.
        var resolver = GetResolver(automation);
        Elements.AddOrUpdate(element, new ElementContext(resolver, element, document: null));
    }

    private static XPathResolver GetResolver(IUIAutomation automation)
    {
        // The table cannot hold a null key, so report the missing client by name.
        ArgumentNullException.ThrowIfNull(argument: automation);

        // Create the default only once, even when several threads search first.
        return Clients.GetValue(automation, static client => new XPathResolver(client));
    }

    #endregion
}
