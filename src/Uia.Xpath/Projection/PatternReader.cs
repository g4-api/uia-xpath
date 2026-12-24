using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

using UIAutomationClient;

namespace Uia.Xpath.Projection;

/// <summary>
/// Reads optional pattern members for one non-password element during one projection.
/// </summary>
internal sealed class PatternReader
{
    #region *** Constants    ***

    // Preserve the driver fallback order without allocating a new array for every element.
    private static readonly string[] TextSources =
    [
        "ValueValue",
        "TextDocumentRange",
        "TextChildTextRange"
    ];

    #endregion

    #region *** Fields       ***

    // The projection owns the native reference. Never share providers across live snapshots.
    private readonly IUIAutomationElement _element;

    // A missing pattern is cached too, so multiple requested members share one provider probe.
    private readonly Dictionary<int, object?> _patterns = [];

    // Enforce the resolver's configured budgets even inside a multi-range provider call sequence.
    private readonly XPathResolverOptions _options;

    // The executor owns the deadline and cancellation token.
    private readonly Action _checkLimits;

    // Explicit attributes and the element string value can refer to the same range.
    private string? _documentText;

    // A text child can expose only its own range within the parent document.
    private string? _childText;

    // UIA returns both caret properties in one call. Keep them from the same instant.
    private (IUIAutomationTextRange? Range, bool Active)? _caret;

    #endregion

    #region *** Constructors ***

    internal PatternReader(
        IUIAutomationElement element,
        XPathResolverOptions options,
        Action checkLimits
    )
    {
        // Hold no provider data yet. Every pattern is probed on first use.
        _element = element;
        _options = options;
        _checkLimits = checkLimits;
    }

    #endregion

    #region *** Methods      ***

    // Preserve driver text precedence. An unsupported optional pattern leaves the next fallback available.
    internal string GetText()
    {
        // Try the sources in driver order and stop at the first nonempty value.
        foreach (var name in TextSources)
        {
            // A failed source falls through to the next one instead of failing the element.
            try
            {
                var text = name == "ValueValue"
                    ? GetPattern<IUIAutomationValuePattern>(UIA_PatternIds.UIA_ValuePatternId)?.CurrentValue
                    : Read(name);

                // An empty string counts as missing so a later source can still supply text.
                if (!string.IsNullOrEmpty(text))
                {
                    return text;
                }
            }
            catch (COMException e) when (e.HResult != unchecked((int)0x80040201))
            {
                // An unsupported value does not make the control stale.
            }
        }

        // Every control exposes a name property, so it is the final fallback.
        return _element.CurrentName;
    }

    // Resolve only canonical names. The planner has already collapsed every equivalent spelling.
    internal string? Read(string name)
    {
        // Check the deadline before a member that can call the provider several times.
        _checkLimits();

        // Each member has one source. Document and child text are kept because other reads reuse them.
        return name switch
        {
            "TextDocumentRange" => _documentText ??= ReadRange(GetTextPattern()?.DocumentRange),
            "TextSupportedTextSelection" => GetSelectionMode(),
            "TextSelection" => ReadRanges(GetTextPattern()?.GetSelection()),
            "TextVisibleRanges" => ReadRanges(GetTextPattern()?.GetVisibleRanges()),
            "TextChildTextContainer" => GetContainerId(),
            "TextChildTextRange" => _childText ??= ReadRange(GetChildRange()),
            "Text2CaretRange" => ReadRange(GetCaret()?.Range),
            "Text2IsCaretActive" => GetCaret()?.Active switch
            {
                true => "true",
                false => "false",
                _ => null
            },
            "TextEditActiveComposition" => ReadRange(GetEditPattern()?.GetActiveComposition()),
            "TextEditConversionTarget" => ReadRange(GetEditPattern()?.GetConversionTarget()),
            "StylesExtendedPropertiesAsArray" => GetStyles(),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
    }

    private (IUIAutomationTextRange? Range, bool Active)? GetCaret()
    {
        // Only the second text pattern version reports a caret.
        var pattern = GetPattern<IUIAutomationTextPattern2>(UIA_PatternIds.UIA_TextPattern2Id);

        // Read the caret once so its range and activity describe the same moment.
        if (pattern != null && _caret == null)
        {
            // Keep a real zero-length caret distinct from an unsupported TextPattern2.
            var range = pattern.GetCaretRange(out var active);
            _caret = (range, active != 0);
        }

        // Null means the pattern is missing. A present caret can still have an empty range.
        return _caret;
    }

    private IUIAutomationTextRange? GetChildRange()
    {
        // A child can point into another element's protected document. Fail closed without a container.
        var child = GetPattern<IUIAutomationTextChildPattern>(UIA_PatternIds.UIA_TextChildPatternId);

        // Only a container that reports no password protection can expose its text.
        return child?.TextContainer?.CurrentIsPassword == 0
            ? child.TextRange
            : null;
    }

    private string? GetContainerId()
    {
        // The container is a live element, so expose only its identifier.
        var child = GetPattern<IUIAutomationTextChildPattern>(UIA_PatternIds.UIA_TextChildPatternId);
        var container = child?.TextContainer;

        // Keep the same runtime ID representation as other UIA element-valued attributes.
        return container == null
            ? null
            : JsonSerializer.Serialize(container.GetRuntimeId().Cast<int>());
    }

    private IUIAutomationTextEditPattern? GetEditPattern()
    {
        // Composition members exist only on this derived interface.
        return GetPattern<IUIAutomationTextEditPattern>(UIA_PatternIds.UIA_TextEditPatternId);
    }

    private T? GetPattern<T>(int id) where T : class
    {
        // Cache absence as well as success without swallowing the element-unavailable HRESULT.
        if (!_patterns.TryGetValue(id, out var pattern))
        {
            _checkLimits();

            // Probe the provider once. Only a stale element ends the query.
            try
            {
                pattern = _element.GetCurrentPattern(id);
            }
            catch (COMException e) when (e.HResult != unchecked((int)0x80040201))
            {
                // Optional interfaces are not implemented by every provider.
                pattern = null;
            }

            _patterns.Add(id, pattern);
        }

        // A provider that returns an unexpected interface counts as unsupported.
        return pattern as T;
    }

    private string? GetSelectionMode()
    {
        // An unsupported text pattern leaves the attribute absent.
        var pattern = GetTextPattern();

        // Match the numeric representation used for other UIA enum properties.
        return pattern == null
            ? null
            : ((int)pattern.SupportedTextSelection).ToString(CultureInfo.InvariantCulture);
    }

    private string? GetStyles()
    {
        // Preserve localized names and repeated entries instead of parsing the display string.
        var pattern = GetPattern<IUIAutomationStylesPattern>(UIA_PatternIds.UIA_StylesPatternId);

        // An unsupported pattern stays absent from the projection.
        return pattern == null
            ? null
            : ExtendedStyleReader.Read(pattern, _options, _checkLimits);
    }

    private IUIAutomationTextPattern? GetTextPattern()
    {
        // Some providers advertise only the derived interface for inherited text members.
        return GetPattern<IUIAutomationTextPattern>(UIA_PatternIds.UIA_TextPatternId)
            ?? GetPattern<IUIAutomationTextPattern>(UIA_PatternIds.UIA_TextPattern2Id)
            ?? GetEditPattern();
    }

    private string? ReadRange(IUIAutomationTextRange? range)
    {
        // A single range can use the whole text budget. A missing range stays absent.
        return range == null
            ? null
            : ReadText(range, remaining: _options.MaximumTextLength);
    }

    private string? ReadRanges(IUIAutomationTextRangeArray? ranges)
    {
        // Preserve the distinction between an unsupported pattern and an empty array.
        if (ranges == null)
        {
            return null;
        }

        var count = ranges.Length;

        // Reject an invalid or oversized count before allocating the result.
        if (count < 0 || count > _options.MaximumPatternItems)
        {
            throw new InvalidOperationException("UIA text ranges exceeded MaximumPatternItems.");
        }

        // Apply one character budget to the entire ordered collection, including empty ranges.
        var remaining = _options.MaximumTextLength;
        var values = new string[count];

        // Charge every range against one budget so many small ranges cannot exceed it.
        for (var index = 0; index < count; index++)
        {
            _checkLimits();
            values[index] = ReadText(ranges.GetElement(index), remaining);
            remaining -= values[index].Length;
        }

        // JSON keeps range boundaries that a joined string loses.
        return JsonSerializer.Serialize(values);
    }

    private string ReadText(IUIAutomationTextRange range, int remaining)
    {
        // One extra character distinguishes an exact fit from a truncated match.
        _checkLimits();
        var text = range.GetText(remaining + 1) ?? string.Empty;

        // Fail instead of matching against truncated text.
        if (text.Length > remaining)
        {
            throw new InvalidOperationException("UIA text exceeded MaximumTextLength.");
        }

        // The text is complete and within the budget.
        return text;
    }

    #endregion
}
