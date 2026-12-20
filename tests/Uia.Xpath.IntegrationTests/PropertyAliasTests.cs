using System.Globalization;

using Uia.Xpath.TestApplication;

using UIAutomationClient;

namespace Uia.Xpath.IntegrationTests
{
    [TestClass]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("XPath")]
    [TestCategory("IntegrationTest")]
    public sealed class PropertyAliasTests
    {
        // Share the provider across pattern families. Each test opens its own native reference.
        private static Fixture s_fixture = null!;

        /// <summary>
        /// Starts a private window with text, password, legacy, toggle and range providers.
        /// </summary>
        [ClassInitialize]
        public static void InitializeFixture(TestContext context)
        {
            // A distinct title prevents the desktop tests from selecting another suite's form.
            var title = Guid.NewGuid().ToString("N");
            s_fixture = new Fixture(2, title, includePatterns: true);
            context.WriteLine($"Pattern fixture handle {s_fixture.Handle}");
        }

        /// <summary>
        /// Releases the provider after all property comparisons finish.
        /// </summary>
        [ClassCleanup]
        public static void CloseFixture()
        {
            s_fixture?.Dispose();
        }

        [TestMethod(DisplayName = "Verify all pattern spellings against canonical properties on live controls.")]
        #region *** Data Set ***
        [DataRow("Value ValuePattern", "Value IsReadOnly")]
        [DataRow(
            "RangeValue RangeValuePattern",
            "Value IsReadOnly Minimum Maximum LargeChange SmallChange"
        )]
        [DataRow(
            "Scroll ScrollPattern",
            "HorizontalScrollPercent HorizontalViewSize VerticalScrollPercent " +
                "VerticalViewSize HorizontallyScrollable VerticallyScrollable"
        )]
        [DataRow(
            "Selection SelectionPattern Selection2 SelectionPattern2 Selection2Pattern",
            "Selection CanSelectMultiple IsSelectionRequired"
        )]
        [DataRow("Grid GridPattern", "RowCount ColumnCount")]
        [DataRow("GridItem GridItemPattern", "Row Column RowSpan ColumnSpan ContainingGrid")]
        [DataRow("Dock DockPattern", "DockPosition")]
        [DataRow("ExpandCollapse ExpandCollapsePattern", "ExpandCollapseState")]
        [DataRow("MultipleView MultipleViewPattern", "CurrentView SupportedViews")]
        [DataRow(
            "Window WindowPattern",
            "CanMaximize CanMinimize WindowVisualState WindowInteractionState IsModal IsTopmost"
        )]
        [DataRow("SelectionItem SelectionItemPattern", "IsSelected SelectionContainer")]
        [DataRow("Table TablePattern", "RowHeaders ColumnHeaders RowOrColumnMajor")]
        [DataRow("TableItem TableItemPattern", "RowHeaderItems ColumnHeaderItems")]
        [DataRow("Toggle TogglePattern", "ToggleState")]
        [DataRow(
            "Transform TransformPattern Transform2 TransformPattern2 Transform2Pattern",
            "CanMove CanResize CanRotate"
        )]
        [DataRow(
            "LegacyIAccessible LegacyIAccessiblePattern Legacy LegacyPattern",
            "ChildId Name Value Description Role State Help KeyboardShortcut " +
                "Selection DefaultAction"
        )]
        [DataRow(
            "Annotation AnnotationPattern",
            "AnnotationTypeId AnnotationTypeName Author DateTime Target"
        )]
        [DataRow(
            "Styles StylesPattern",
            "StyleId StyleName FillColor FillPatternStyle Shape FillPatternColor " +
                "ExtendedProperties ExtendedPropertiesAsArray"
        )]
        [DataRow(
            "SpreadsheetItem SpreadsheetItemPattern",
            "Formula AnnotationObjects AnnotationTypes"
        )]
        [DataRow(
            "Transform2 Transform2Pattern TransformPattern2",
            "CanZoom ZoomLevel ZoomMinimum ZoomMaximum"
        )]
        [DataRow(
            "Text TextPattern Text2 TextPattern2 Text2Pattern TextEdit TextEditPattern",
            "DocumentRange SupportedTextSelection Selection VisibleRanges"
        )]
        [DataRow("TextChild TextChildPattern", "TextContainer TextRange")]
        [DataRow("Text2 Text2Pattern TextPattern2", "CaretRange IsCaretActive")]
        [DataRow("TextEdit TextEditPattern", "ActiveComposition ConversionTarget")]
        [DataRow("Drag DragPattern", "IsGrabbed DropEffect DropEffects GrabbedItems")]
        [DataRow("DropTarget DropTargetPattern", "DropTargetEffect DropTargetEffects")]
        [DataRow(
            "Selection2 Selection2Pattern SelectionPattern2",
            "FirstSelectedItem LastSelectedItem CurrentSelectedItem ItemCount"
        )]
        #endregion
        public void ComparePatternPropertiesTest(string patterns, string members)
        {
            // Arrange: the first spelling is the canonical stem. The test inventory is independent of the catalog.
            var prefixes = patterns.Split(' ');
            var names = members.Split(' ');
            var automation = new CUIAutomation8();
            var native = automation.ElementFromHandle(s_fixture.Handle);
            var resolver = automation.NewResolver();
            var window = resolver.Attach(automation.AttachResolver(native));

            foreach (var prefix in prefixes)
            {
                // Arrange: require the exact canonical projection even when the provider omits a property.
                var aliases = names.Select(member => $"@{prefix}.{member}");
                var expected = names.Select(member => $"@{prefixes[0]}{member}");
                var projection = string.Join(", ", aliases);
                var canonical = string.Join(", ", expected);
                var expression = $"descendant-or-self::* ! ({projection})";

                // Act: evaluate on the native receiver and inspect the planner independently of the results.
                var plan = window.GetExecutionPlan(expression);
                var baseline = $"descendant-or-self::* ! ({canonical})";

                // Act: compare both paths in one snapshot so focus changes cannot alter the second read.
                var comparison = $"map{{'aliases': {expression}, 'canonical': {baseline}}}";
                var values = (Dictionary<object, object[]>)native.EvaluateXpath(comparison).Single();

                // Assert: require the right plan even if both sequences are empty for this provider.
                Assert.EndsWith(baseline, plan);
                Assert.AreSequenceEqual(values["canonical"], values["aliases"], prefix);
            }
        }

        [TestMethod(DisplayName = "Verify property predicates match known live controls.")]
        #region *** Data Set ***
        [DataRow("//Button[@Legacy.Name='Save']", 2)]
        [DataRow("//Button[@LegacyPattern.Name='Save']", 2)]
        [DataRow("//Button[attribute::legacy.NAME='Save']", 2)]
        [DataRow("//Button[@PartialLegacy.Name='av']", 2)]
        [DataRow("//Button[@Legacy.Name='save']", 0)]
        [DataRow("//Button[@Legacy.SomePropertyName]", 0)]
        [DataRow("//Edit[@Legacy.Value='Value 1']", 1)]
        [DataRow("//Edit[@Value.Value='Value 0']", 1)]
        [DataRow("//CheckBox[@Toggle.ToggleState='1']", 1)]
        [DataRow("//Slider[@Value.Value='75' and @Legacy.Value='75']", 1)]
        [DataRow("//Slider[not(@IsRangeValuePatternAvailable='true') and @RangeValue.Value]", 0)]
        [DataRow("//ProgressBar[@RangeValue.Value > 50]", 1)]
        [DataRow(
            "//Button[@Invoke.IsAvailable='true' and @Legacy.IsAvailable='true'][@Name='Save']",
            2
        )]
        [DataRow("//Edit[@Invoke.IsAvailable='false' and @Text.IsAvailable='true']", 3)]
        [DataRow("//Edit[contains(@Text.DocumentRange, 'Value 1')]", 1)]
        [DataRow("//Edit[@Text.SupportedTextSelection='1']", 2)]
        [DataRow("//Edit[parse-json(@Text.VisibleRanges)?1='Value 1']", 1)]
        [DataRow("//Edit[@Text.Selection][exists(parse-json(@Text.Selection)?1)]", 2)]
        [DataRow("//Button[@BoundingRectangle.Width > 0 and @Name='Save']", 2)]
        #endregion
        public void FindByPatternTest(string xpath, int expected)
        {
            // Arrange: start with an ordinary native window and its implicit compatibility resolver.
            var root = new CUIAutomation8().ElementFromHandle(s_fixture.Handle);

            // Act: return live COM references through the public extension.
            var results = root.FindAllByXpath(xpath);

            // Assert: incorrect casing of a value and unknown members never broaden the result.
            Assert.HasCount(expected, results, xpath);
        }

        [TestMethod(DisplayName = "Verify strict spelling, attribute identity and password protection.")]
        public void PreserveCanonicalAttributesTest()
        {
            // Arrange: use the same window and native client for both resolver modes.
            var automation = new CUIAutomation8();
            var root = automation.ElementFromHandle(s_fixture.Handle);
            var options = new XPathResolverOptions { Mode = XPathModes.Strict };
            var strict = new XPathResolver(automation, options);

            // Act: require identity across alias spellings and inspect the wildcard projection.
            var save = root.FindByXpath("//Button[@Legacy.Name='Save']");
            var identity = save.EvaluateXpath("@Legacy.Name is @LegacyIAccessiblePattern.Name");
            var attributes = save.EvaluateXpath("@* ! name()").Cast<string>().ToArray();

            // Assert: the legacy name remains distinct from Name and appears only once.
            Assert.IsTrue((bool)identity.Single());
            Assert.Contains("Name", attributes);
            Assert.Contains("LegacyIAccessibleName", attributes);
            Assert.DoesNotContain(name => name.Contains('.'), attributes);
            Assert.HasCount(1, attributes.Where(name => name == "LegacyIAccessibleName"));

            // Assert: strict mode accepts only the case-sensitive canonical property.
            Assert.IsEmpty(root.FindAllByXpath(".//Button[@Legacy.Name]", strict));
            Assert.IsEmpty(root.FindAllByXpath(".//Button[@legacyiaccessiblename]", strict));
            var matches = root.FindAllByXpath(".//Button[@LegacyIAccessibleName='Save']", strict);

            Assert.HasCount(2, matches);

            // Assert: neither wildcard reads nor any legacy spelling reveals a password value.
            var secret = root.FindByXpath("//Edit[@IsPassword='true']");
            const string Values = "(@Legacy.Value, @LegacyPattern.Value, @LegacyIAccessible.Value, " +
                "@LegacyIAccessiblePattern.Value, @LegacyIAccessibleValue, @Value.Value)";

            const string Patterns = "(@Text.DocumentRange, @Text.Selection, @Text.VisibleRanges, " +
                "@TextChild.TextRange, @Text2.CaretRange, @TextEdit.ActiveComposition)";

            Assert.IsEmpty(secret.EvaluateXpath(Patterns));
            Assert.IsEmpty(secret.EvaluateXpath(Values));
            const string Sensitive = "@*[contains(name(), 'Value') and not(ends-with(name(), 'Available'))]";

            Assert.IsEmpty(secret.EvaluateXpath(Sensitive));
            Assert.HasCount(1, secret.EvaluateXpath("@Value.IsAvailable"));
        }

        [TestMethod(DisplayName = "Verify native availability flags and all their dotted aliases agree.")]
        public void CompareAvailabilityTest()
        {
            // Arrange: derive the expected UIA flags from the COM property list independently of the planner.
            var automation = new CUIAutomation8();
            var native = automation.ElementFromHandle(s_fixture.Handle);
            var window = automation.NewResolver().Attach(native);
            const string Suffix = "AvailablePropertyId";
            var flags = typeof(UIA_PropertyIds).GetFields()
                .Where(field => field.Name.EndsWith(Suffix, StringComparison.Ordinal))
                .Select(field => field.Name[4..^"PropertyId".Length])
                .ToArray();

            // Assert: use all native flags, including patterns without any other queryable properties.
            Assert.HasCount(35, flags);

            foreach (var flag in flags)
            {
                // Arrange: UIA inserts the version after Pattern. Compatibility accepts both positions.
                var pattern = flag[2..^"Available".Length];
                var stem = pattern.Replace("Pattern", "");
                var prefixes = new HashSet<string> { stem, pattern, $"{stem}Pattern" };

                if (stem == "LegacyIAccessible")
                {
                    prefixes.UnionWith(["Legacy", "LegacyPattern"]);
                }

                // Act: compare every alias on the same provider snapshot, even for unavailable patterns.
                var tests = prefixes.Select(prefix => $"@{prefix}.IsAvailable is @{flag}");
                var expression = string.Join(" and ", tests);
                var plan = window.GetExecutionPlan(expression);
                var result = native.EvaluateXpath($"descendant-or-self::* ! ({expression})");

                // Assert: missing flags can never compare equal by node identity.
                Assert.DoesNotContain(".IsAvailable", plan);
                Assert.IsNotEmpty(result);
                Assert.IsTrue(result.All(value => value is true), flag);
            }
        }

        [TestMethod(DisplayName = "Verify rectangle and clickable coordinates against native screen geometry.")]
        public void ResolveGeometryTest()
        {
            // Arrange: use a stable native button and measure physical screen coordinates via UIA.
            var root = new CUIAutomation8().ElementFromHandle(s_fixture.Handle);
            var button = root.FindByXpath("//Button[@AutomationId='save0']");
            var box = button.CurrentBoundingRectangle;
            var hasPoint = button.GetClickablePoint(out var point) != 0;

            // Act: ask for every derived coordinate through one snapshot.
            const string Bounds = "(@BoundingRectangle.Left, @BoundingRectangle.Top, " +
                "@BoundingRectangle.Right, @BoundingRectangle.Bottom, @BoundingRectangle.Width, " +
                "@BoundingRectangle.Height, @BoundingRectangle.X, @BoundingRectangle.Y)";

            var actual = button.EvaluateXpath(Bounds)
                .Select(value => int.Parse((string)value, CultureInfo.InvariantCulture));
            var coordinates = button.EvaluateXpath("(@ClickablePoint.X, @ClickablePoint.Y)");

            // Assert: coordinates preserve signs and width and height use the corresponding edges.
            int[] expected =
            [
                box.left, box.top, box.right, box.bottom,
                box.right - box.left, box.bottom - box.top, box.left, box.top
            ];

            Assert.AreSequenceEqual(expected, actual);

            // Assert: occluded controls can legitimately have no clickable point.
            if (hasPoint)
            {
                Assert.HasCount(2, coordinates);
                Assert.AreEqual(point.x.ToString(CultureInfo.InvariantCulture), coordinates[0]);
                Assert.AreEqual(point.y.ToString(CultureInfo.InvariantCulture), coordinates[1]);
            }
            else
            {
                Assert.IsEmpty(coordinates);
            }
        }

        [TestMethod(DisplayName = "Verify text limits, strict spelling and property-only searches.")]
        public void LimitPatternTextTest()
        {
            // Arrange: force a failure for any attempt to read the full edit text.
            var automation = new CUIAutomation8();
            var window = automation.ElementFromHandle(s_fixture.Handle);
            var options = new XPathResolverOptions { MaximumTextLength = 3 };
            var small = automation.NewResolver(options);
            var strictOptions = new XPathResolverOptions { Mode = XPathModes.Strict };
            var strict = new XPathResolver(automation, strictOptions);

            // Assert: simple attribute lookups do not retrieve an unrelated document range.
            Assert.HasCount(2, window.FindAllByXpath("//Button[@Name='Save']", small));
            Assert.ThrowsExactly<InvalidOperationException>(
                action: () => window.EvaluateXpath("//Edit/@Text.DocumentRange", small)
            );

            // Assert: strict mode preserves the literal attribute spelling and uses canonical names.
            Assert.IsEmpty(window.EvaluateXpath(".//Edit/@Text.DocumentRange", strict));
            var values = window.EvaluateXpath(".//Edit/@TextDocumentRange", strict);

            Assert.HasCount(2, values);
            Assert.AreEqual("Value 0", values[0]);
            Assert.AreEqual("Value 1", values[1]);
        }
    }
}
