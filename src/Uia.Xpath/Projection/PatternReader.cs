using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

using UIAutomationClient;

namespace Uia.Xpath.Projection
{
    /// <summary>
    /// Reads optional pattern members for one non-password element during one projection.
    /// </summary>
    internal sealed class PatternReader
    {
        #region *** Fields       ***

        // Preserve the driver fallback order without allocating a new array for every element.
        private static readonly string[] s_textSources = ["ValueValue", "TextDocumentRange", "TextChildTextRange"];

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
            _element = element;
            _options = options;
            _checkLimits = checkLimits;
        }

        #endregion

        #region *** Methods      ***

        // Resolve only canonical names. The planner has already collapsed every equivalent spelling.
        internal string? Read(string name)
        {
            _checkLimits();

            return name switch
            {
                "TextDocumentRange" => _documentText ??= ReadRange(GetTextPattern()?.DocumentRange),
                "TextSupportedTextSelection" => GetSelectionMode(),
                "TextSelection" => ReadRanges(GetTextPattern()?.GetSelection()),
                "TextVisibleRanges" => ReadRanges(GetTextPattern()?.GetVisibleRanges()),
                "TextChildTextContainer" => GetContainerId(),
                "TextChildTextRange" => _childText ??= ReadRange(GetChildRange()),
                "Text2CaretRange" => ReadRange(GetCaret()?.Range),
                "Text2IsCaretActive" => GetCaret()?.Active switch { true => "true", false => "false", _ => null },
                "TextEditActiveComposition" => ReadRange(GetEditPattern()?.GetActiveComposition()),
                "TextEditConversionTarget" => ReadRange(GetEditPattern()?.GetConversionTarget()),
                "StylesExtendedPropertiesAsArray" => GetStyles(),
                _ => throw new ArgumentOutOfRangeException(nameof(name))
            };
        }

        // Preserve driver text precedence. An unsupported optional pattern leaves the next fallback available.
        internal string GetText()
        {
            foreach (var name in s_textSources)
            {
                try
                {
                    var text = name == "ValueValue"
                        ? GetPattern<IUIAutomationValuePattern>(UIA_PatternIds.UIA_ValuePatternId)?.CurrentValue
                        : Read(name);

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

            return _element.CurrentName;
        }

        private T? GetPattern<T>(int id) where T : class
        {
            // Cache absence as well as success without swallowing the element-unavailable HRESULT.
            if (!_patterns.TryGetValue(id, out var pattern))
            {
                _checkLimits();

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

            return pattern as T;
        }

        private IUIAutomationTextPattern? GetTextPattern()
        {
            // Some providers advertise only the derived interface for inherited text members.
            return GetPattern<IUIAutomationTextPattern>(UIA_PatternIds.UIA_TextPatternId)
                ?? GetPattern<IUIAutomationTextPattern>(UIA_PatternIds.UIA_TextPattern2Id)
                ?? GetEditPattern();
        }

        private IUIAutomationTextEditPattern? GetEditPattern()
        {
            return GetPattern<IUIAutomationTextEditPattern>(UIA_PatternIds.UIA_TextEditPatternId);
        }

        private string? GetSelectionMode()
        {
            var pattern = GetTextPattern();

            // Match the numeric representation used for other UIA enum properties.
            return pattern == null
                ? null
                : ((int)pattern.SupportedTextSelection).ToString(CultureInfo.InvariantCulture);
        }

        private string? GetContainerId()
        {
            var child = GetPattern<IUIAutomationTextChildPattern>(UIA_PatternIds.UIA_TextChildPatternId);
            var container = child?.TextContainer;

            // Keep the same runtime ID representation as other UIA element-valued attributes.
            return container == null ? null : JsonSerializer.Serialize(container.GetRuntimeId().Cast<int>());
        }

        private IUIAutomationTextRange? GetChildRange()
        {
            // A child can point into another element's protected document. Fail closed without a container.
            var child = GetPattern<IUIAutomationTextChildPattern>(UIA_PatternIds.UIA_TextChildPatternId);

            return child?.TextContainer?.CurrentIsPassword == 0 ? child.TextRange : null;
        }

        private (IUIAutomationTextRange? Range, bool Active)? GetCaret()
        {
            var pattern = GetPattern<IUIAutomationTextPattern2>(UIA_PatternIds.UIA_TextPattern2Id);

            if (pattern != null && _caret == null)
            {
                // Keep a real zero-length caret distinct from an unsupported TextPattern2.
                var range = pattern.GetCaretRange(out var active);
                _caret = (range, active != 0);
            }

            return _caret;
        }

        private string? ReadRange(IUIAutomationTextRange? range)
        {
            return range == null ? null : ReadText(range, _options.MaximumTextLength);
        }

        private string ReadText(IUIAutomationTextRange range, int remaining)
        {
            // One extra character distinguishes an exact fit from a truncated match.
            _checkLimits();
            var text = range.GetText(remaining + 1) ?? string.Empty;

            if (text.Length > remaining)
            {
                throw new InvalidOperationException("UIA text exceeded MaximumTextLength.");
            }

            return text;
        }

        private string? ReadRanges(IUIAutomationTextRangeArray? ranges)
        {
            // Preserve the distinction between an unsupported pattern and an empty array.
            if (ranges == null)
            {
                return null;
            }

            var count = ranges.Length;

            if (count < 0 || count > _options.MaximumPatternItems)
            {
                throw new InvalidOperationException("UIA text ranges exceeded MaximumPatternItems.");
            }

            // Apply one character budget to the entire ordered collection, including empty ranges.
            var remaining = _options.MaximumTextLength;
            var values = new string[count];

            for (var index = 0; index < count; index++)
            {
                _checkLimits();
                values[index] = ReadText(ranges.GetElement(index), remaining);
                remaining -= values[index].Length;
            }

            return JsonSerializer.Serialize(values);
        }

        private string? GetStyles()
        {
            // Preserve localized names and repeated entries instead of parsing the display string.
            var pattern = GetPattern<IUIAutomationStylesPattern>(UIA_PatternIds.UIA_StylesPatternId);

            return pattern == null
                ? null
                : ExtendedStyleReader.Read(pattern, _options, _checkLimits);
        }

        #endregion
    }
}
