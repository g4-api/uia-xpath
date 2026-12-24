using Uia.Xpath.Planning;

namespace Uia.Xpath.CompatibilityTests;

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
    [DataRow("(/Desktop/Window//Button)[2]", "(./Window//Button)[2]", true)]
    [DataRow("( (/desktop) )", "( (.) )", true)]
    [DataRow("(/DesktopPane)[1]", "(/DesktopPane)[1]", false)]
    [DataRow("(/root/Window)[1]", "(/root/Window)[1]", false)]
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

    [TestMethod(DisplayName = "Verify only plain downward paths open one level at a time.")]
    #region *** Data Set ***
    [DataRow("/Desktop/Pane[1]", "./Pane[1]", "", "")]
    [DataRow("/Desktop/Window[@Name='a/b']/Group[2]", "./Window[@Name='a/b'] ./Group[2]", "", "")]
    [DataRow("/Desktop/Window//Button[@Name='x'][2]", "./Window", ".//Button[@Name='x'][2]", "")]
    [DataRow("(/Desktop/Window/Button)[last()]", "./Window ./Button", "", "last()")]
    [DataRow("/Desktop//Button[2]", "", ".//Button[2]", "")]
    [DataRow("(/Desktop//Button)[2]", "", ".//Button", "2")]
    [DataRow("/Desktop//Button[@Name='x' and @IsEnabled='true'][2]", null, "", "")]
    [DataRow("/Desktop/Window//Button/../Edit", "./Window", ".//Button", "")]
    [DataRow("/Desktop/Window/Button", "./Window ./Button", "", "")]
    [DataRow("/Desktop/Window/..", "./Window", "", "")]
    [DataRow("/Desktop/Window/../..", null, "", "")]
    [DataRow("/Desktop/Window[Button]/Edit", null, "", "")]
    [DataRow("/Desktop/Window[.='x']/Edit", null, "", "")]
    [DataRow("/Desktop/Window/following-sibling::Pane", null, "", "")]
    [DataRow("/Desktop/Window/Button | /Desktop/Pane/Button", null, "", "")]
    [DataRow("/Desktop/Window[@Name=$name]/Button", null, "", "")]
    #endregion
    public void NewRouteTest(string source, string? steps, string tail, string position)
    {
        // Act: plan the same source with and without permission to optimize.
        var plan = QueryPlanner.NewPlan(source, compatibility: true, optimize: true);
        var full = QueryPlanner.NewPlan(source, compatibility: true, optimize: false);

        // Assert: disabling optimization always keeps the complete evaluator.
        Assert.IsNull(full.Route);
        Assert.AreEqual("Full", full.Strategy);

        // Assert: a path that can observe unread nodes has no route.
        var expressions = plan.Route?.Steps.Select(step => step.Expression);
        var actual = expressions == null
            ? null
            : string.Join(' ', expressions);

        Assert.AreEqual(steps, actual);
        Assert.AreEqual(tail, plan.Route?.Tail ?? "");
        Assert.AreEqual(position, plan.Route?.Position ?? "");
    }

    [TestMethod(DisplayName = "Verify only paths that stay inside their branch skip the other windows.")]
    #region *** Data Set ***
    [DataRow("/Desktop/Window/Group[Button]/Edit", "./Group[Button]/Edit")]
    [DataRow("/Desktop/Window/Button/following-sibling::Edit", "./Button/following-sibling::Edit")]
    [DataRow("/Desktop/Window//Button/ancestor::Pane[1]", ".//Button/ancestor::Pane[1]")]
    [DataRow("/Desktop/Window//Edit[.='x']/..", ".//Edit[.='x']/..")]
    [DataRow("/Desktop/Window//Edit[count(../Button)=1]", null)]
    [DataRow("/Desktop/Window//Edit[/Window]", null)]
    [DataRow("/Desktop/Window//Edit[1 = //Button]", null)]
    [DataRow("/Desktop/Window//Edit[$name]", null)]
    [DataRow("/Desktop/Window//Edit[root()]", null)]
    [DataRow("/Desktop/Window//Edit[following::Button]", null)]
    [DataRow("/Desktop/Window//Button/ancestor::Pane/Window", null)]
    [DataRow("/Desktop/Window/Button[text()] = 'x'", null)]
    [DataRow("/Desktop/Window/count(Button)", null)]
    [DataRow("//Window/Group[Button]/Edit", null)]
    #endregion
    public void NewBranchTest(string source, string? tail)
    {
        // Act: the planner never needs a live element for this decision.
        var plan = QueryPlanner.NewPlan(source, compatibility: true, optimize: true);

        // Assert: an unproven path keeps the complete evaluator.
        Assert.AreEqual(tail, plan.Route?.Tail);
        Assert.AreEqual(tail == null, plan.Strategy == "Full");
    }

    [TestMethod(DisplayName = "Verify each side of a union keeps its own desktop prefix.")]
    #region *** Data Set ***
    [DataRow("/Desktop/Window/Button | /Desktop/Pane/Button", 2, "./Window/Button | ./Pane/Button")]
    [DataRow("//Button | /Desktop/Pane", 2, ".//Button | ./Desktop/Pane")]
    [DataRow("(/Desktop/Window | /Desktop/Pane)[1]", 0, "(./Window | ./Pane)[1]")]
    [DataRow("/Desktop/Window | //Button/@Name", 0, "./Window | .//Button/@Name")]
    [DataRow("/Desktop/Window[@Name='a|b']/Button", 0, "./Window[@Name='a|b']/Button")]
    #endregion
    public void NewUnionTest(string source, int operands, string expression)
    {
        // Act: plan the union without touching a live element.
        var plan = QueryPlanner.NewPlan(source, compatibility: true, optimize: true);

        // Assert: only element paths run separately, and every prefix is resolved.
        Assert.HasCount(operands, plan.Operands);
        Assert.AreEqual(expression, plan.Expression);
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
        var standard = QueryPlanner.NewPlan(source, compatibility: false, optimize: false);

        // Act: normalize only driver syntax.
        var driver = QueryPlanner.NewPlan(source, compatibility: true, optimize: false);

        // Assert: strict mode leaves the legacy aliases unchanged.
        Assert.AreEqual(source, standard.Expression);

        // Assert: the compatibility rewrite must preserve the complete quoted value.
        Assert.AreEqual(expected, driver.Expression);
    }
}
