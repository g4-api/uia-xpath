using UIAutomationClient;

namespace Uia.Xpath.Properties
{
    /// <summary>
    /// Maps driver aliases and control names to the bundled interop constants without UIA calls.
    /// </summary>
    internal static class PropertyCatalog
    {
        #region *** Fields       ***

        // Longest names take precedence when two patterns share a prefix.
        private static readonly string[] s_patterns =
        [
            "SelectionItem", "Selection2", "Selection", "GridItem", "Grid", "TableItem", "Table",
            "Transform2", "Transform", "Annotation", "Dock", "Drag", "DropTarget", "ExpandCollapse",
            "LegacyIAccessible", "MultipleView", "RangeValue", "Scroll", "SpreadsheetItem", "Styles",
            "Toggle", "Value", "Window"
        ];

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

            foreach (var name in Properties.Keys)
            {
                // Pattern property identifiers occupy a separate range from core element properties.
                aliases[name] = name;

                if (Properties[name] < UIA_PropertyIds.UIA_ValueValuePropertyId || name == "AnnotationTypes"
                    || name == "AnnotationObjects")
                {
                    continue;
                }

                // Resolve the longest matching pattern before splitting off its member name.
                var pattern = s_patterns.FirstOrDefault(
                    prefix => name.StartsWith(prefix, StringComparison.Ordinal)
                );

                if (pattern != null)
                {
                    var member = name[pattern.Length..];
                    aliases[$"{pattern}.{member}"] = name;
                    aliases[$"{pattern}Pattern.{member}"] = name;
                }
            }

            // Geometry names mirror the driver source view and add two derived dimensions.
            foreach (var name in new[] { "Left", "Top", "Right", "Bottom", "Width", "Height", "id" })
            {
                aliases[name] = name;
            }

            return aliases;
        }

        #endregion
    }
}
