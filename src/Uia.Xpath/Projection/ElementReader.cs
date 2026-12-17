using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml;

using Uia.Xpath.Properties;

using UIAutomationClient;

namespace Uia.Xpath.Projection
{
    /// <summary>
    /// Maps provider properties and optional patterns to the XML values requested by one plan.
    /// </summary>
    internal sealed class ElementReader
    {
        #region *** Fields       ***

        // Pattern preference matches the server's text endpoint.
        private static readonly int[] s_patterns =
        [
            UIA_PatternIds.UIA_ValuePatternId,
            UIA_PatternIds.UIA_TextPatternId,
            UIA_PatternIds.UIA_TextPattern2Id,
            UIA_PatternIds.UIA_TextEditPatternId,
            UIA_PatternIds.UIA_TextChildPatternId
        ];

        // These attributes share one rectangle read per element.
        private static readonly string[] s_geometry = ["Left", "Top", "Right", "Bottom", "Width", "Height"];

        // The requested attribute set belongs to the plan and never contains live state.
        private readonly string[] _names;

        // Password state must be available before requesting any potentially sensitive value.
        private readonly bool _text;

        // Counters belong to this traversal, even if another query uses the same compiled plan.
        private readonly XPathDiagnostics _diagnostics;

        #endregion

        #region *** Constructors ***

        internal ElementReader(string[] names, bool text, XPathDiagnostics diagnostics)
        {
            // Charge reads only to the current query, even when it reuses a compiled plan.
            _names = names;
            _text = text;
            _diagnostics = diagnostics;
        }

        #endregion

        #region *** Methods      ***

        internal IUIAutomationCacheRequest NewCache(CUIAutomation8 automation)
        {
            // Batch ordinary properties with navigation. Sensitive pattern values require a password check first.
            var cache = automation.CreateCacheRequest();
            cache.TreeScope = TreeScope.TreeScope_Element;
            cache.AddProperty(UIA_PropertyIds.UIA_ControlTypePropertyId);
            cache.AddProperty(UIA_PropertyIds.UIA_IsPasswordPropertyId);

            // Leave sensitive and derived values for the per-element checks in ReadElement.
            foreach (var name in _names)
            {
                if (TestBatch(name))
                {
                    cache.AddProperty(PropertyCatalog.Properties[name]);
                }
            }

            return cache;
        }

        internal XmlElement ReadElement(XmlDocument document, IUIAutomationElement element)
        {
            // Keep the UIA tag stable across localized Windows installations.
            var type = element.CachedControlType;
            var tag = PropertyCatalog.Tags.GetValueOrDefault(type, "Custom");
            var node = document.CreateElement(tag);

            // Check password state before accessing pattern values, including wildcard queries.
            var password = element.CachedIsPassword != 0;
            _diagnostics.PropertyReads += 2;

            // Read the provider rectangle at most once for all six coordinates.
            int[]? bounds = null;

            foreach (var name in _names)
            {
                // Do not read password values even through legacy aliases or wildcard attribute queries.
                if (password && name.Contains("Value", StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    // Count a requested value even when the provider reports it as unsupported.
                    _diagnostics.PropertyReads++;
                    var index = Array.IndexOf(s_geometry, name);

                    if (index >= 0)
                    {
                        bounds ??= GetBounds(element);
                        var coordinate = bounds[index].ToString(CultureInfo.InvariantCulture);
                        node.SetAttribute(name, coordinate);
                        continue;
                    }

                    // Use stable runtime IDs for references and canonical text for scalar values.
                    var value = name switch
                    {
                        "id" or "RuntimeId" => JsonSerializer.Serialize(element.GetRuntimeId().Cast<int>()),
                        "ControlType" => node.Name,
                        "IsPassword" => password ? "true" : "false",
                        _ => GetProperty(element, name)
                    };

                    // Omit absent properties to preserve XPath existence tests.
                    if (value != null)
                    {
                        node.SetAttribute(name, value);
                    }
                }
                catch (COMException e) when (e.HResult != unchecked((int)0x80040201))
                {
                    // Unsupported optional properties remain absent. Stale nodes invalidate the query.
                }
            }

            if (_text && !password)
            {
                // A direct text child supports text() while XPath computes descendant string values.
                var content = GetText(element);

                if (!string.IsNullOrEmpty(content))
                {
                    node.AppendChild(document.CreateTextNode(content));
                }
            }

            return node;
        }

        private static bool TestBatch(string name)
        {
            return name is not ("ControlType" or "RuntimeId" or "IsPassword")
                && !name.Contains("Value", StringComparison.Ordinal)
                && PropertyCatalog.Properties.ContainsKey(name);
        }

        private static int[] GetBounds(IUIAutomationElement element)
        {
            var box = element.CurrentBoundingRectangle;

            return [box.left, box.top, box.right, box.bottom, box.right - box.left, box.bottom - box.top];
        }

        private static string? GetProperty(IUIAutomationElement element, string name)
        {
            // Ignore provider defaults so an unavailable property differs from an empty string.
            var id = PropertyCatalog.Properties[name];
            var value = TestBatch(name)
                ? element.GetCachedPropertyValueEx(id, 1)
                : element.GetCurrentPropertyValueEx(id, 1);

            // Normalize COM references to IDs and numbers to locale-independent XPath strings.
            return value switch
            {
                bool flag => flag ? "true" : "false",
                string text => text,
                Array values => JsonSerializer.Serialize(values.Cast<object>().Select(ConvertReference)),
                IUIAutomationElement reference => JsonSerializer.Serialize(reference.GetRuntimeId().Cast<int>()),
                IUIAutomationElementArray elements => JsonSerializer.Serialize(
                    Enumerable.Range(0, elements.Length)
                        .Select(index => elements.GetElement(index).GetRuntimeId().Cast<int>())
                ),
                IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
                _ => null
            };
        }

        private static object ConvertReference(object item)
        {
            return item is IUIAutomationElement element ? element.GetRuntimeId().Cast<int>() : item;
        }

        private static string GetText(IUIAutomationElement element)
        {
            // Providers can advertise a pattern but fail to return text. Continue in driver order.
            foreach (var id in s_patterns)
            {
                try
                {
                    // Text children expose a range within their parent instead of a document range.
                    var pattern = element.GetCurrentPattern(id);
                    var text = pattern switch
                    {
                        IUIAutomationValuePattern value => value.CurrentValue,
                        IUIAutomationTextChildPattern child => child.TextRange.GetText(-1),
                        IUIAutomationTextPattern range => range.DocumentRange.GetText(-1),
                        _ => null
                    };

                    if (!string.IsNullOrEmpty(text))
                    {
                        return text;
                    }
                }
                catch (COMException e) when (e.HResult != unchecked((int)0x80040201))
                {
                    // A failed optional pattern leaves the next fallback available.
                }
            }

            // Controls without a text provider can still expose an accessible label.
            return element.CurrentName;
        }

        #endregion
    }
}
