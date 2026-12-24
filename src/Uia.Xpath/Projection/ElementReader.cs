using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml;

using Uia.Xpath.Planning;
using Uia.Xpath.Properties;

using UIAutomationClient;

namespace Uia.Xpath.Projection;

/// <summary>
/// Maps provider properties and optional patterns to the XML values requested by one plan.
/// </summary>
internal sealed class ElementReader
{
    #region *** Constants    ***

    // These attributes share one rectangle read per element. GetBounds returns the same order.
    private static readonly string[] GeometryNames =
    [
        "Left",
        "Top",
        "Right",
        "Bottom",
        "Width",
        "Height"
    ];

    #endregion

    #region *** Fields       ***

    // The requested attribute set belongs to the plan and never contains live state.
    private readonly string[] _names;

    // Only expressions that can use an element's string value need a text child.
    private readonly bool _isTextRequired;

    // Counters belong to this traversal, even if another query uses the same compiled plan.
    private readonly XPathDiagnostics _diagnostics;

    // Enforce the same text and collection limits for all elements in this snapshot.
    private readonly XPathResolverOptions _options;

    // Check the outer deadline and cancellation token between optional provider calls.
    private readonly Action _checkLimits;

    #endregion

    #region *** Constructors ***

    internal ElementReader(ReaderOptions options)
    {
        // Charge reads only to the current query, even when it reuses a compiled plan.
        _names = options.Plan.Attributes;
        _isTextRequired = options.Plan.IncludeText;
        _options = options.ResolverOptions;
        _checkLimits = options.CheckLimits;
        _diagnostics = options.Diagnostics;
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
            // Fetch in bulk only properties that cannot expose protected values.
            if (TestBatch(name))
            {
                cache.AddProperty(PropertyCatalog.Properties[name]);
            }
        }

        // The same request serves navigation and every element update in this query.
        return cache;
    }

    internal XmlElement ReadElement(XmlDocument document, IUIAutomationElement element)
    {
        // Keep the UIA tag stable across localized Windows installations.
        var type = element.CachedControlType;
        var tag = PropertyCatalog.Tags.GetValueOrDefault(type, "Custom");
        var node = document.CreateElement(tag);

        // Check password state before accessing pattern values, including wildcard queries.
        var isPassword = element.CachedIsPassword != 0;
        _diagnostics.PropertyReads += 2;

        // Read the provider rectangle at most once for all six coordinates.
        int[]? bounds = null;
        PatternReader? patterns = null;
        (bool Available, tagPOINT Point)? clickable = null;

        // Read only the attributes the compiled expression can observe.
        foreach (var name in _names)
        {
            // Do not read password values even through legacy aliases or wildcard attribute queries.
            if (isPassword && TestSensitive(name))
            {
                continue;
            }

            // One unsupported property must not fail the whole element.
            try
            {
                // Count a requested value even when the provider reports it as unsupported.
                _diagnostics.PropertyReads++;
                var index = Array.IndexOf(GeometryNames, name);

                // Edges and sizes come from the shared rectangle instead of separate calls.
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

                    // Without a clickable point both coordinates stay absent.
                    if (clickable.Value.Available)
                    {
                        var point = clickable.Value.Point;
                        var coordinate = name == "ClickablePointX"
                            ? point.x
                            : point.y;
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
                    "IsPassword" => isPassword
                        ? "true"
                        : "false",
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

        // Implicit text is expensive and can be protected, so read it only when both checks allow it.
        if (_isTextRequired && !isPassword)
        {
            // A direct text child supports text() while XPath computes descendant string values.
            var content = GetPatterns().GetText();

            // An empty text node adds nothing to the XPath string value.
            if (!string.IsNullOrEmpty(content))
            {
                node.AppendChild(document.CreateTextNode(content));
            }
        }

        // The node is detached. The caller links it and maps it to its live element.
        return node;

        // Creates the per-element pattern cache only when the expression needs it.
        // The reader stays in the parent's local so every attribute shares its provider probes.
        PatternReader GetPatterns()
        {
            // Reuse the first reader so repeated attributes never probe a pattern twice.
            return patterns ??= new PatternReader(element, _options, _checkLimits);
        }
    }

    private object ConvertReference(object item)
    {
        // Check the deadline first because reading an identifier can call the provider.
        _checkLimits();

        // Runtime IDs identify elements without keeping COM references in the projection.
        return item is IUIAutomationElement element
            ? element.GetRuntimeId().Cast<int>()
            : item;
    }

    private static int[] GetBounds(IUIAutomationElement element)
    {
        // Read the live rectangle once so the edges cannot come from different layouts.
        var box = element.CurrentBoundingRectangle;

        // Derive the size from the edges so all six values describe the same instant.
        return
        [
            box.left,
            box.top,
            box.right,
            box.bottom,
            box.right - box.left,
            box.bottom - box.top
        ];
    }

    private (bool Available, tagPOINT Point) GetPoint(IUIAutomationElement element)
    {
        // Check the deadline first because this call waits for the target application.
        _checkLimits();
        var available = element.GetClickablePoint(out var point);

        // Keep the provider's answer separate so a point at zero stays valid.
        return (available != 0, point);
    }

    private string? GetProperty(IUIAutomationElement element, string name)
    {
        // The planner requests only cataloged names, so this lookup cannot miss.
        var id = PropertyCatalog.Properties[name];

        // UIA defines false as the default when the control lacks a pattern.
        if (TestAvailability(name))
        {
            var available = element.GetCachedPropertyValue(id);

            // Anything except true, including a missing value, means unavailable.
            return available is true
                ? "true"
                : "false";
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
            bool flag => flag
                ? "true"
                : "false",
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

        // Reject an invalid or oversized count before allocating the result.
        if (count < 0 || count > _options.MaximumPatternItems)
        {
            throw new InvalidOperationException("UIA references exceeded MaximumPatternItems.");
        }

        // The provider reported a valid size, so one allocation holds every identifier.
        var values = new object[count];

        // Check the deadline between references because each one is a provider call.
        for (var index = 0; index < count; index++)
        {
            _checkLimits();
            values[index] = ConvertReference(elements.GetElement(index));
        }

        // References use the same JSON shape as other collections.
        return JsonSerializer.Serialize(values);
    }

    private static bool TestAvailability(string name)
    {
        // Both affixes together identify the UIA pattern flags and nothing else.
        return name.StartsWith("Is", StringComparison.Ordinal)
            && name.EndsWith("Available", StringComparison.Ordinal);
    }

    private static bool TestBatch(string name)
    {
        // The first group is derived in ReadElement. Protected values need a password check first.
        return name is not ("ControlType" or "RuntimeId" or "IsPassword")
            && !TestSensitive(name)
            && PropertyCatalog.Properties.ContainsKey(name);
    }

    // Availability metadata contains no value, even when the pattern name includes Value.
    private static bool TestSensitive(string name)
    {
        // Pattern members can carry document text, so treat all of them as protected.
        return PropertyCatalog.PatternMembers.Contains(name)
            || (name.Contains("Value", StringComparison.Ordinal) && !TestAvailability(name));
    }

    #endregion

    #region *** Nested Types ***

    // Carries the settings and callbacks of one query, so the constructor has a single argument.
    internal sealed class ReaderOptions
    {
        // The executor owns the deadline and throws from this callback when it expires.
        internal required Action CheckLimits { get; init; }

        // Property reads are added to the report of the current query only.
        internal required XPathDiagnostics Diagnostics { get; init; }

        // The plan selects the properties and decides whether implicit text is needed.
        internal required QueryPlan Plan { get; init; }

        // Text and collection limits come from the resolver configuration.
        internal required XPathResolverOptions ResolverOptions { get; init; }
    }

    #endregion
}
