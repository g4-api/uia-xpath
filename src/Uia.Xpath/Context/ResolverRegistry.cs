using System.Runtime.CompilerServices;

using UIAutomationClient;

namespace Uia.Xpath.Context
{
    /// <summary>
    /// Associates settings with managed UIA references without extending the lifetime of unused clients or controls.
    /// </summary>
    internal static class ResolverRegistry
    {
        #region *** Fields       ***

        // Reference identity separates clients even when they operate on the same Windows desktop.
        private static readonly ConditionalWeakTable<IUIAutomation, XPathResolver> s_clients = [];

        // A provider runtime ID can be reused. Bind only the actual managed reference given to the caller.
        private static readonly ConditionalWeakTable<IUIAutomationElement, ElementContext> s_elements = [];

        #endregion

        #region *** Methods      ***

        // A new default affects future searches on the client. Existing controls keep their resolver.
        internal static XPathResolver Register(
            IUIAutomation automation,
            XPathResolverOptions options
        )
        {
            ArgumentNullException.ThrowIfNull(argument: automation);

            // Validate configuration before replacing a working client default.
            var resolver = new XPathResolver(automation, options);
            s_clients.AddOrUpdate(automation, resolver);

            return resolver;
        }

        // Only an intentional attachment may replace a previously inherited association.
        internal static void Attach(IUIAutomation automation, IUIAutomationElement element)
        {
            ArgumentNullException.ThrowIfNull(argument: element);

            // Defer ancestry discovery so a desktop redirect still works from a stale native reference.
            var resolver = GetResolver(automation);
            s_elements.AddOrUpdate(element, new ElementContext(resolver, element, document: null));
        }

        // An explicit resolver bypasses the default without installing itself on the automation client.
        internal static ElementContext GetContext(IUIAutomation automation, XPathResolver? resolver)
        {
            ArgumentNullException.ThrowIfNull(argument: automation);

            return (resolver ?? GetResolver(automation)).Desktop;
        }

        // UIA exposes no client back-reference on controls returned by native operations.
        internal static ElementContext GetContext(
            IUIAutomationElement element,
            XPathResolver? resolver
        )
        {
            ArgumentNullException.ThrowIfNull(argument: element);

            // An override on an unassociated receiver must not change its next implicit lookup.
            if (resolver != null)
            {
                return s_elements.TryGetValue(element, out var existing)
                    ? existing.WithResolver(resolver)
                    : new ElementContext(resolver, element, document: null);
            }

            // A standalone native control gets one reusable default on first implicit use.
            return s_elements.GetValue(
                element,
                static key => new ElementContext(
                    new XPathResolver(),
                    key,
                    document: null
                )
            );
        }

        // Bind each returned proxy once, including repeated items and self selections.
        internal static void Inherit(ElementContext origin, IUIAutomationElement element)
        {
            // A temporary override must not bind its own receiver, even on the first self lookup.
            if (!ReferenceEquals(origin.NativeElement, element) || origin.IsDesktop)
            {
                _ = s_elements.GetValue(element, origin.Bind);
            }
        }

        private static XPathResolver GetResolver(IUIAutomation automation)
        {
            ArgumentNullException.ThrowIfNull(argument: automation);

            return s_clients.GetValue(automation, static client => new XPathResolver(client));
        }

        #endregion
    }
}
