using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml;

using Uia.Xpath.Planning;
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

        // These attributes share one rectangle read per element.
        private static readonly string[] s_geometry = ["Left", "Top", "Right", "Bottom", "Width", "Height"];

        // The requested attribute set belongs to the plan and never contains live state.
        private readonly string[] _names;

        // Only expressions that can use an element's string value need a text child.
        private readonly bool _text;

        // Counters belong to this traversal, even if another query uses the same compiled plan.
        private readonly XPathDiagnostics _diagnostics;

        // Enforce the same text and collection limits for all elements in this snapshot.
        private readonly XPathResolverOptions _options;

        // Check the outer deadline and cancellation token between optional provider calls.
        private readonly Action _checkLimits;

        #endregion

        #region *** Constructors ***

        internal ElementReader(
            QueryPlan plan,
            XPathDiagnostics diagnostics,
            XPathResolverOptions options,
            Action checkLimits
        )
        {
            // Charge reads only to the current query, even when it reuses a compiled plan.
            _names = plan.Attributes;
            _text = plan.IncludeText;
            _options = options;
            _checkLimits = checkLimits;
            _diagnostics = diagnostics;
        }

        #endregion

        #region *** Methods      ***

        internal IUIAutomationCacheRequest NewCache(IUIAutomation automation)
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
            PatternReader? patterns = null;
            (bool Available, tagPOINT Point)? clickable = null;

            foreach (var name in _names)
            {
                // Do not read password values even through legacy aliases or wildcard attribute queries.
                if (password && IsSensitive(name))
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

                    // Query the physical point at most once, including a provider's negative answer.
                    if (name is "ClickablePointX" or "ClickablePointY")
                    {
                        clickable ??= GetPoint(element);

                        if (clickable.Value.Available)
                        {
                            var point = clickable.Value.Point;
                            var coordinate = name == "ClickablePointX" ? point.x : point.y;
                            var valueText = coordinate.ToString(CultureInfo.InvariantCulture);
                            node.SetAttribute(name, valueText);
                        }

                        continue;
                    }

                    // Use stable runtime IDs for references and canonical text for scalar values.
                    var value = name switch
                    {
                        "id" or "RuntimeId" => JsonSerializer.Serialize(element.GetRuntimeId().Cast<int>()),
                        "ControlType" => node.Name,
                        "IsPassword" => password ? "true" : "false",
                        _ when PropertyCatalog.PatternMembers.Contains(name) => GetPatterns().Read(name),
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
                var content = GetPatterns().GetText();

                if (!string.IsNullOrEmpty(content))
                {
                    node.AppendChild(document.CreateTextNode(content));
                }
            }

            return node;

            // Allocate the per-element pattern cache only when the expression needs it.
            PatternReader GetPatterns()
            {
                return patterns ??= new PatternReader(element, _options, _checkLimits);
            }
        }

        private (bool Available, tagPOINT Point) GetPoint(IUIAutomationElement element)
        {
            _checkLimits();
            var available = element.GetClickablePoint(out var point);

            return (available != 0, point);
        }

        // Availability metadata contains no value, even when the pattern name includes Value.
        private static bool IsSensitive(string name)
        {
            return PropertyCatalog.PatternMembers.Contains(name)
                || name.Contains("Value", StringComparison.Ordinal) && !IsAvailability(name);
        }

        private static bool IsAvailability(string name)
        {
            return name.StartsWith("Is", StringComparison.Ordinal)
                && name.EndsWith("Available", StringComparison.Ordinal);
        }

        private static bool TestBatch(string name)
        {
            return name is not ("ControlType" or "RuntimeId" or "IsPassword")
                && !IsSensitive(name)
                && PropertyCatalog.Properties.ContainsKey(name);
        }

        private static int[] GetBounds(IUIAutomationElement element)
        {
            var box = element.CurrentBoundingRectangle;

            return [box.left, box.top, box.right, box.bottom, box.right - box.left, box.bottom - box.top];
        }

        private string? GetProperty(IUIAutomationElement element, string name)
        {
            var id = PropertyCatalog.Properties[name];

            // UIA defines false as the default when the control lacks a pattern.
            if (IsAvailability(name))
            {
                var available = element.GetCachedPropertyValue(id);

                return available is true ? "true" : "false";
            }

            // Ignore defaults for other properties so unsupported and empty values stay distinct.
            var value = TestBatch(name)
                ? element.GetCachedPropertyValueEx(id, 1)
                : element.GetCurrentPropertyValueEx(id, 1);

            // Bound collections before serializing. Geometry is a single value with a fixed shape.
            if (value is Array array && name is not ("BoundingRectangle" or "ClickablePoint")
                && array.Length > _options.MaximumPatternItems)
            {
                throw new InvalidOperationException("UIA property array exceeded MaximumPatternItems.");
            }

            // Normalize COM references to IDs and numbers to locale-independent XPath strings.
            return value switch
            {
                bool flag => flag ? "true" : "false",
                string text => text,
                Array values => JsonSerializer.Serialize(values.Cast<object>().Select(ConvertReference)),
                IUIAutomationElement reference => JsonSerializer.Serialize(reference.GetRuntimeId().Cast<int>()),
                IUIAutomationElementArray elements => GetReferences(elements),
                IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
                _ => null
            };
        }

        private string GetReferences(IUIAutomationElementArray elements)
        {
            // Resolve provider references one at a time without retaining live elements in the result.
            var count = elements.Length;

            if (count < 0 || count > _options.MaximumPatternItems)
            {
                throw new InvalidOperationException("UIA references exceeded MaximumPatternItems.");
            }

            var values = new object[count];

            for (var index = 0; index < count; index++)
            {
                _checkLimits();
                values[index] = ConvertReference(elements.GetElement(index));
            }

            return JsonSerializer.Serialize(values);
        }

        private object ConvertReference(object item)
        {
            _checkLimits();

            return item is IUIAutomationElement element ? element.GetRuntimeId().Cast<int>() : item;
        }

        #endregion
    }
}
