using Uia.Xpath.Planning;

namespace Uia.Xpath.CompatibilityTests
{
    [TestClass]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("XPath")]
    [TestCategory("Compatibility")]
    public sealed class LocatorTests
    {
        [TestMethod(DisplayName = "Verify driver aliases preserve the original quoted values.")]
        #region *** Data Set ***
        [DataRow("//button[@name='Save']", ".//Button[@Name='Save']")]
        [DataRow("//Edit[@Value.Value='x']", ".//Edit[@ValueValue='x']")]
        [DataRow("//Edit[@ValuePattern.Value='x']", ".//Edit[@ValueValue='x']")]
        [DataRow("//Edit[@Annotation.DateTime='x']", ".//Edit[@AnnotationDateTime='x']")]
        [DataRow("//Button[@PartialName='a/b=c']", ".//Button[contains(@Name, 'a/b=c')]")]
        [DataRow(
            "//button[@partialAutomationId=\"x\"]",
            ".//Button[contains(@AutomationId, \"x\")]"
        )]
        [DataRow("//Window/Pane/ObjectModel:Pane", ".//Window/Pane/Pane")]
        [DataRow("/root//Window", ".//Window")]
        [DataRow("/desktop/Window", "./Window")]
        [DataRow("./../Text", "./../Text")]
        [DataRow("//Text[@Name='@PartialName=//button']", ".//Text[@Name='@PartialName=//button']")]
        #endregion
        public void ConvertLocatorTest(string source, string expected)
        {
            // Arrange: use identical planner settings except for compatibility.
            var standard = QueryPlanner.NewPlan(source, false, false);

            // Act: normalize only driver syntax.
            var driver = QueryPlanner.NewPlan(source, true, false);

            // Assert: strict mode never interprets aliases or root markers.
            Assert.AreEqual(source, standard.Expression);

            // Assert: the compatibility rewrite must preserve the complete quoted value.
            Assert.AreEqual(expected, driver.Expression);
        }
    }
}
