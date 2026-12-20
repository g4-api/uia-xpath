using UIAutomationClient;

namespace Uia.Xpath.Properties
{
    /// <summary>
    /// Maps driver aliases and control names to the bundled interop constants without UIA calls.
    /// </summary>
    internal static class PropertyCatalog
    {
        #region *** Fields       ***

        // UIA metadata is fixed for the lifetime of this interop assembly.
        internal static readonly Dictionary<string, int> Controls = GetIdentifiers(
            typeof(UIA_ControlTypeIds),
            "ControlTypeId"
        );

        // The reverse index avoids repeated reflection during projection.
        internal static readonly Dictionary<int, string> Tags = Controls.ToDictionary(
            pair => pair.Value,
            pair => pair.Key
        );

        // Every native property remains addressable even when its provider omits its value.
        internal static readonly Dictionary<string, int> Properties = GetIdentifiers(
            typeof(UIA_PropertyIds),
            "PropertyId"
        );

        // These members come from pattern interfaces and have no standalone UIA property ID.
        internal static readonly HashSet<string> PatternMembers = new(StringComparer.Ordinal)
        {
            "TextDocumentRange", "TextSupportedTextSelection", "TextSelection", "TextVisibleRanges",
            "TextChildTextContainer", "TextChildTextRange", "Text2CaretRange", "Text2IsCaretActive",
            "TextEditActiveComposition", "TextEditConversionTarget", "StylesExtendedPropertiesAsArray"
        };

        // Keep one canonical attribute per property so wildcard selection never duplicates aliases.
        internal static readonly Dictionary<string, string> Aliases = NewAliases();

        #endregion

        #region *** Methods      ***

        private static Dictionary<string, int> GetIdentifiers(Type type, string suffix)
        {
            // Remove the UIA prefix and identifier suffix shared by the generated COM constants.
            return type.GetFields()
                .Where(field => field.Name.EndsWith(suffix, StringComparison.Ordinal))
                .ToDictionary(
                    field => field.Name[4..^suffix.Length],
                    field => (int)field.GetRawConstantValue()!,
                    StringComparer.OrdinalIgnoreCase
                );
        }

        private static Dictionary<string, string> NewAliases()
        {
            // Preserve canonical casing while accepting case-insensitive driver input.
            var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // Match longer stems first so GridItem.Row cannot become Grid.ItemRow.
            var patterns = GetIdentifiers(typeof(UIA_PatternIds), "Id").Keys
                .Select(name => (Name: name, Stem: name.Replace("Pattern", "")))
                .OrderByDescending(pattern => pattern.Stem.Length)
                .ToArray();

            // Every native property and every explicitly projected member has one strict spelling.
            foreach (var name in Properties.Keys.Concat(PatternMembers))
            {
                aliases.Add(name, name);

                // Avoid interpreting core attributes such as AnnotationTypes as pattern members.
                if (Properties.TryGetValue(name, out var id)
                    && (id < UIA_PropertyIds.UIA_ValueValuePropertyId || name is "AnnotationTypes" or "AnnotationObjects"))
                {
                    continue;
                }

                // Versioned COM names such as TransformPattern2 use Transform2 in property IDs.
                var (pattern, stem) = patterns.FirstOrDefault(
                    candidate => name.StartsWith(candidate.Stem, StringComparison.Ordinal)
                );

                if (stem != null)
                {
                    AddMember(aliases, pattern, stem, name[stem.Length..], name);
                }
            }

            // Availability is a core property named after the actual COM interface, including its version.
            foreach (var (pattern, stem) in patterns)
            {
                var available = $"Is{pattern}Available";

                if (Properties.ContainsKey(available))
                {
                    AddMember(aliases, pattern, stem, "IsAvailable", available);
                }
            }

            // A derived coordinate shares its canonical attribute with the short driver spelling.
            foreach (var name in new[] { "Left", "Top", "Right", "Bottom", "Width", "Height" })
            {
                aliases.Add(name, name);
                aliases.Add($"BoundingRectangle.{name}", name);
            }

            // The origin of a screen rectangle is its top-left corner. Clickable points are independent.
            aliases.Add("BoundingRectangle.X", "Left");
            aliases.Add("BoundingRectangle.Y", "Top");
            aliases.Add("ClickablePointX", "ClickablePointX");
            aliases.Add("ClickablePointY", "ClickablePointY");
            aliases.Add("ClickablePoint.X", "ClickablePointX");
            aliases.Add("ClickablePoint.Y", "ClickablePointY");
            aliases.Add("id", "id");

            return aliases;
        }

        // Keep inherited members on the original property ID. A derived pattern has its own availability flag.
        private static void AddMember(
            Dictionary<string, string> aliases,
            string pattern,
            string stem,
            string member,
            string canonical
        )
        {
            // Register both version placements and preserve the driver-friendly Legacy shorthand.
            aliases.Add($"{stem}.{member}", canonical);
            aliases.Add($"{pattern}.{member}", canonical);

            if (pattern != $"{stem}Pattern")
            {
                aliases.Add($"{stem}Pattern.{member}", canonical);
            }

            if (stem == "LegacyIAccessible")
            {
                aliases.Add($"Legacy.{member}", canonical);
                aliases.Add($"LegacyPattern.{member}", canonical);
            }

            // The capability of a base interface says nothing about its extensions.
            if (member == "IsAvailable")
            {
                return;
            }

            // Derived interfaces reuse the base properties without introducing duplicate XML attributes.
            if (stem is "Selection" or "Transform" or "Text")
            {
                AddMember(aliases, $"{stem}Pattern2", $"{stem}2", member, canonical);
            }

            if (stem == "Text")
            {
                AddMember(aliases, "TextEditPattern", "TextEdit", member, canonical);
            }
        }

        #endregion
    }
}
