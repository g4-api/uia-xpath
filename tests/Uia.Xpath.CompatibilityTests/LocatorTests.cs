using Uia.Xpath.Planning;

namespace Uia.Xpath.CompatibilityTests
{
    [TestClass]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("XPath")]
    [TestCategory("Compatibility")]
    public sealed class LocatorTests
    {
        [TestMethod(DisplayName = "Verify desktop directives require a complete leading path segment.")]
        #region *** Data Set ***
        [DataRow("/desktop/Window", "./Window", true)]
        [DataRow(" /Desktop//Button ", ".//Button", true)]
        [DataRow("/DESKTOP", ".", true)]
        [DataRow("/DesktopPane", "/DesktopPane", false)]
        [DataRow("//Desktop", "//Desktop", false)]
        [DataRow("/root", "/root", false)]
        [DataRow("Button[@Name='/Desktop']", "Button[@Name='/Desktop']", false)]
        [DataRow("Group[/Desktop/Window]", "Group[/Desktop/Window]", false)]
        #endregion
        public void ResolveDesktopPrefixTest(string source, string expected, bool redirects)
        {
            // Act: strict mode recognizes only the explicit desktop directive.
            var plan = QueryPlanner.NewPlan(source, compatibility: false, optimize: true);

            // Assert: standalone, quoted and nested uses retain the intended scope.
            Assert.AreEqual(redirects, plan.Desktop);
            Assert.AreEqual(expected, plan.Expression);
        }

        [TestMethod(DisplayName = "Verify driver aliases preserve the original quoted values.")]
        #region *** Data Set ***
        [DataRow("//button[@name='Save']", ".//Button[@Name='Save']")]
        [DataRow("//Edit[@Value.Value='x']", ".//Edit[@ValueValue='x']")]
        [DataRow("//Edit[@ValuePattern.Value='x']", ".//Edit[@ValueValue='x']")]
        [DataRow("//Button[@lEgAcY.nAmE='Save']", ".//Button[@LegacyIAccessibleName='Save']")]
        [DataRow("//Button/attribute::Legacy.Name", ".//Button/attribute::LegacyIAccessibleName")]
        [DataRow("//Button[@Legacy.Unknown]", ".//Button[@Legacy.Unknown]")]
        [DataRow("//Button[@Legacy.Name:x]", ".//Button[@Legacy.Name:x]")]
        [DataRow("//Button[@x:Legacy.Name]", ".//Button[@x:Legacy.Name]")]
        [DataRow("//Button[@Name='@Legacy.Name']", ".//Button[@Name='@Legacy.Name']")]
        [DataRow("$Legacy.Name", "$Legacy.Name")]
        [DataRow("attribute::node()", "attribute::node()")]
        [DataRow(
            "//Button[@PartialLegacy.Name='av']",
            ".//Button[contains(@LegacyIAccessibleName, 'av')]"
        )]
        [DataRow("//Edit[@Annotation.DateTime='x']", ".//Edit[@AnnotationDateTime='x']")]
        [DataRow("//Button[@PartialName='a/b=c']", ".//Button[contains(@Name, 'a/b=c')]")]
        [DataRow(
            "//button[@partialAutomationId=\"x\"]",
            ".//Button[contains(@AutomationId, \"x\")]"
        )]
        [DataRow("//Window/Pane/ObjectModel:Pane", ".//Window/Pane/Pane")]
        [DataRow("/root//Window", ".//Window")]
        [DataRow("./../Text", "./../Text")]
        [DataRow("//Text[@Name='@PartialName=//button']", ".//Text[@Name='@PartialName=//button']")]
        #endregion
        public void ConvertLocatorTest(string source, string expected)
        {
            // Arrange: use identical planner settings except for compatibility.
            var standard = QueryPlanner.NewPlan(source, false, false);

            // Act: normalize only driver syntax.
            var driver = QueryPlanner.NewPlan(source, true, false);

            // Assert: strict mode leaves the legacy aliases unchanged.
            Assert.AreEqual(source, standard.Expression);

            // Assert: the compatibility rewrite must preserve the complete quoted value.
            Assert.AreEqual(expected, driver.Expression);
        }
    }
}
