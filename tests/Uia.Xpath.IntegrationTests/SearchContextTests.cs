using Uia.Xpath.TestApplication;

using UIAutomationClient;

namespace Uia.Xpath.IntegrationTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("XPath")]
[TestCategory("IntegrationTest")]
public sealed class SearchContextTests
{
    [TestMethod(DisplayName = "Verify chained searches isolate identical controls across windows.")]
    public void FindAcrossWindowsTest()
    {
        // Arrange: identical descendants make accidental desktop or window leakage visible.
        var id = Guid.NewGuid().ToString("N");
        using var first = new Fixture(2, $"First {id}");
        using var second = new Fixture(2, $"Second {id}");
        var automation = new CUIAutomation8();
        var driver = new XPathResolver(automation);

        // Act: traverse different levels using just the receiving context and XPath.
        var window = driver.FindElement($"/Window[@Name='First {id}']");
        var group = window.FindElement("//Group[@Name='Row 1']");
        var save = group.FindElement("//Button[@Name='Save']");
        var parent = save.FindElement("..");

        // Assert: prove native identity, including reverse navigation to the original row.
        var original = automation.ElementFromHandle(first.Handle);
        Assert.AreNotEqual(0, automation.CompareElements(original, window.NativeElement));
        var sameGroup = automation.CompareElements(group.NativeElement, parent.NativeElement);

        Assert.AreNotEqual(0, sameGroup);
        Assert.AreEqual("save1", save.NativeElement.CurrentAutomationId);
        Assert.HasCount(2, group.FindElements("//Button"));
        Assert.HasCount(4, window.FindElements("//Button"));

        // Act: switch applications for one call and then continue using the original element.
        var other = save.FindElement($"/Desktop/Window[@Name='Second {id}']");
        var otherSave = other.FindElement("//Group").FindElement("//Button");
        var expected = automation.ElementFromHandle(second.Handle);
        var ancestor = otherSave.FindElement("ancestor::Window");

        // Assert: each window keeps its document boundary and the driver keeps its desktop.
        Assert.AreNotEqual(0, automation.CompareElements(expected, ancestor.NativeElement));
        var previous = group.FindElement("preceding-sibling::Group");

        Assert.AreEqual("Row 0", previous.NativeElement.CurrentName);
        Assert.AreSame(driver.RootElement, save.FindElement("/desktop"));
        Assert.AreSame(driver.RootElement, driver.FindElement("."));
        Assert.AreSame(save, save.FindElement("."));
        Assert.IsEmpty(window.FindElements(".."));
    }

    [TestMethod(DisplayName = "Verify desktop redirects use the session root in both XPath modes.")]
    #region *** Data Set ***
    [DataRow(XPathModes.Compatibility, "/desktop", 2)]
    [DataRow(XPathModes.Compatibility, "/root", 2)]
    [DataRow(XPathModes.Strict, "/Desktop", 4)]
    [DataRow(XPathModes.Strict, "/DESKTOP", 4)]
    #endregion
    public void ResolveDesktopTest(string mode, string prefix, int count)
    {
        // Arrange: bind the same query through the driver, a window and its child control.
        var title = Guid.NewGuid().ToString("N");
        using var fixture = new Fixture(2, title);
        var driver = new XPathResolver(new XPathResolverOptions
        {
            Mode = mode,
            EnableDiagnostics = true
        });
        var path = $"{prefix}/Window[@Name='{title}']";
        var window = driver.FindElement(path);
        var group = window.FindElement(".//Group");

        // Assert: only absolute XPath depends on mode. Explicit relative paths always stay local.
        Assert.HasCount(count, group.FindElements("//Button"));
        Assert.HasCount(2, group.FindElements(".//Button"));
        Assert.HasCount(2, group.Evaluate(".//Button/@Name"));
        Assert.AreSame(driver.RootElement, group.FindElement(prefix));

        // Act: a narrow desktop anchor must cover both rows without projecting unrelated windows.
        var matches = group.FindElements($"{path}//Button");

        // Assert: matched elements retain window scope even after an explicit desktop redirect.
        Assert.HasCount(4, matches);
        Assert.AreEqual("Hybrid", driver.LastDiagnostics!.Strategy);
        var ancestor = matches[0].FindElement("ancestor::Window");

        Assert.AreEqual(title, ancestor.NativeElement.CurrentName);
        Assert.IsEmpty(group.FindElements("//Button[@Name='/Desktop']"));
        Assert.IsEmpty(group.FindElements("/DesktopPane"));
    }

    [TestMethod(DisplayName = "Verify an attached control preserves its window and shared cache.")]
    public void AttachControlTest()
    {
        // Arrange: bind a native child directly, bypassing the chain that located its window.
        using var fixture = new Fixture(2);
        var automation = new CUIAutomation8();
        var options = new XPathResolverOptions { EnableDiagnostics = true };
        var driver = new XPathResolver(automation, options);
        var root = automation.ElementFromHandle(fixture.Handle);
        var window = driver.Attach(root);
        var groups = window.FindElements("//Group");

        // Act: the same expression runs against different native contexts using a single plan.
        var row = driver.Attach(groups[0].NativeElement);
        var first = row.FindElement("//Button");
        var second = groups[1].FindElement("//Button");

        // Assert: the cache stores syntax only. Foreign row results never leak across lookups.
        Assert.IsTrue(driver.LastDiagnostics!.CacheHit);
        Assert.AreEqual("Native", driver.LastDiagnostics.Strategy);
        Assert.AreEqual("save0", first.NativeElement.CurrentAutomationId);
        Assert.AreEqual("save1", second.NativeElement.CurrentAutomationId);
        Assert.AreSame(root, window.NativeElement);
        var sibling = row.FindElement("following-sibling::Group");

        Assert.AreEqual("Row 1", sibling.NativeElement.CurrentName);
        Assert.StartsWith("Native", row.GetExecutionPlan("//Button"));
        Assert.StartsWith("Hybrid", driver.GetExecutionPlan("/Window//Button"));
    }

    [TestMethod(DisplayName = "Verify native, hybrid and full plans agree inside a single row.")]
    #region *** Data Set ***
    [DataRow("//Button", "Native", 2)]
    [DataRow("//Button[contains(@Name,'ave')]", "Hybrid", 1)]
    [DataRow("(//Button)[last()]", "Hybrid", 1)]
    [DataRow("ancestor::Window", "Full", 1)]
    [DataRow("../Group/Button", "Full", 4)]
    [DataRow("//Button[//Button[@Name='Other 1']]", "Full", 2)]
    [DataRow("//Button[@Name='Other 1']", "Native", 0)]
    #endregion
    public void CompareBoundPlansTest(string xpath, string strategy, int expected)
    {
        // Arrange: establish the same document boundary for optimized and reference searches.
        using var fixture = new Fixture(2);
        var automation = new CUIAutomation8();
        var root = automation.ElementFromHandle(fixture.Handle);
        var fast = new XPathResolver(new XPathResolverOptions { EnableDiagnostics = true });
        var full = new XPathResolver(new XPathResolverOptions { EnableOptimization = false });
        var row = fast.Attach(root).FindElement("//Group");
        var baseline = full.Attach(root).FindElement("//Group");

        // Act: exercise the same expression with and without native candidate selection.
        var actual = row.FindElements(xpath);
        var reference = baseline.FindElements(xpath);

        // Assert: compare actual controls in order and reject accidental empty results.
        Assert.HasCount(expected, actual);
        Assert.HasCount(expected, reference);
        Assert.AreEqual(strategy, fast.LastDiagnostics!.Strategy);

        // Assert: compare native identity at each position because labels repeat.
        for (var index = 0; index < expected; index++)
        {
            var left = actual[index].NativeElement;
            var right = reference[index].NativeElement;

            Assert.AreNotEqual(0, automation.CompareElements(left, right));
        }
    }

    [TestMethod(DisplayName = "Verify desktop paths agree with full evaluation and skip other windows.")]
    #region *** Data Set ***
    [DataRow("{0}/Group[2]/Button[1]", 1)]
    [DataRow("{0}/Group/Button", 4)]
    [DataRow("{0}/Group/Button[2]", 2)]
    [DataRow("{0}/Group[last()]/Button[@Name='Save'][1]", 1)]
    [DataRow("{0}/Group/Button[3]", 0)]
    [DataRow("{0}/Group[contains(@Name,'1')]/Button", 2)]
    [DataRow("{0}/Group/Button[@Name='Save'][1]", 2)]
    [DataRow("{0}/Group[@Name='Row 1']/*[last()]", 1)]
    [DataRow("{0}/Group[@Name=\"Row 0\" or @Name='Row 1']/Edit", 2)]
    [DataRow("{0}/Group[starts-with(@Name,'Row')]//Button[@Name='Save']", 2)]
    [DataRow("{0}//Button[@Name='Save'][1]", 2)]
    [DataRow("{0}//Button[@Name='Save'][2]", 0)]
    [DataRow("{0}//Button[@Name='Other 1']", 1)]
    [DataRow("{0}//Button[contains(@Name,'Oth')]", 2)]
    [DataRow("{0}//Group[2]/Button", 2)]
    [DataRow("({0}//Button)[2]", 1)]
    [DataRow("({0}//Button)[last()]", 1)]
    [DataRow("({0}/Group/Button)[3]", 1)]
    [DataRow("({0}//Button)[9]", 0)]
    [DataRow("{0}/Pane/Button", 0)]
    [DataRow("{0}//Button[@Name='Save']/..", 2)]
    [DataRow("{0}//Edit/..", 3)]
    [DataRow("{0}//Edit/ancestor::Group[1]", 2)]
    [DataRow("{0}//Button[text()='Other 1']/ancestor::*[1]", 1)]
    [DataRow("{0}//Button/../..", 1)]
    [DataRow("{0}//Button[@Name='Save'][1]/..", 2)]
    [DataRow("{0}//Button[contains(@Name,'1')]/..", 1)]
    [DataRow("{0}//Button[last()]", 2)]
    [DataRow("({0}//Edit/..)[last()]", 1)]
    [DataRow("{0}//Edit/../Button[1]", 2)]
    [DataRow("{0}//Edit/../Edit", 3)]
    [DataRow("{0}/Group[1]/../Group[2]/Edit", 1)]
    [DataRow("{0}//Button[@Name='Other 1'] | {0}/Group[1]/Button[1]", 2)]
    [DataRow("{0}//Button | {0}/Group | {0}//Button[1]", 6)]
    [DataRow("{0}/Group[Button[@Name='Other 1']]/Edit", 1)]
    [DataRow("{0}//Button[@Name='Save']/following-sibling::Edit", 2)]
    [DataRow("{0}//Edit[preceding-sibling::Button[@Name='Other 1']]", 1)]
    [DataRow("{0}/Group/Button[text()='Save']", 2)]
    #endregion
    public void FindDesktopPathTest(string pattern, int expected)
    {
        // Arrange: the large second window exposes any search that reads unrelated applications.
        var title = Guid.NewGuid().ToString("N");
        using var fixture = new Fixture(2, title);
        using var other = new Fixture(60, $"Other {title}");
        var automation = new CUIAutomation8();
        var options = new XPathResolverOptions { EnableDiagnostics = true };
        var driver = new XPathResolver(automation, options);
        var reference = new XPathResolverOptions { EnableOptimization = false };
        var full = new XPathResolver(automation, reference);
        var window = full.Attach(automation.ElementFromHandle(fixture.Handle));

        // Act: compare the desktop path with a full evaluation inside the target window.
        var path = pattern.Replace("{0}", $"/Desktop/Window[@Name='{title}']");
        var actual = driver.FindElements(path);
        var visited = driver.LastDiagnostics!.VisitedNodes;
        var baseline = window.FindElements(pattern.Replace("{0}", "."));

        // Assert: compare actual controls in order and reject accidental empty results.
        Assert.HasCount(expected, actual);
        Assert.HasCount(expected, baseline);

        // Assert: compare native identity at each position because labels repeat.
        for (var index = 0; index < expected; index++)
        {
            var left = actual[index].NativeElement;
            var right = baseline[index].NativeElement;

            Assert.AreNotEqual(0, automation.CompareElements(left, right));
        }

        // Assert: only the top-level windows and the target's few controls were read.
        var windows = automation
            .GetRootElement()
            .FindAll(TreeScope.TreeScope_Children, automation.CreateTrueCondition())
            .Length;
        Assert.IsLessThan(windows + 60, visited);
    }

    [TestMethod(DisplayName = "Verify a first match equals the first of all matches on desktop paths.")]
    #region *** Data Set ***
    [DataRow("/Group/Button[2]")]
    [DataRow("/Group/Button[@Name='Other 1']")]
    [DataRow("/Group/Edit[contains(@Name,'')]")]
    [DataRow("/Group//Button[@Name='Other 1']")]
    [DataRow("/Group//Button[@Name='Other 1'][1]")]
    [DataRow("//Button[@Name='Other 1']")]
    [DataRow("//Button[contains(@Name,'1')]")]
    [DataRow("//Group[2]/Button")]
    [DataRow("//Button[2]")]
    [DataRow("//Edit/..")]
    [DataRow("//Button/..")]
    [DataRow("//Button[@Name='Other 1']/..")]
    [DataRow("//Button[@Name='Other 1']/../Edit")]
    [DataRow("//Edit/../Group/Button[@Name='Other 1']")]
    [DataRow("//Button/../..")]
    [DataRow("/Group/../Group[2]")]
    [DataRow("/Group[Button[@Name='Other 1']]/Edit")]
    #endregion
    public void FindFirstDesktopPathTest(string suffix)
    {
        // Arrange: a unique title keeps the lookup independent of other open windows.
        var title = Guid.NewGuid().ToString("N");
        using var fixture = new Fixture(2, title);
        var automation = new CUIAutomation8();
        var driver = new XPathResolver(automation);
        var path = $"/Desktop/Window[@Name='{title}']{suffix}";

        // Act: the single lookup can stop early, unlike the complete one.
        var first = driver.FindElement(path).NativeElement;
        var all = driver.FindElements(path);

        // Assert: stopping early must never change which control is returned.
        Assert.AreNotEqual(0, automation.CompareElements(first, all[0].NativeElement));
        Assert.IsFalse(driver.TryFindElement($"{path}/Missing", out _));
    }

    [TestMethod(DisplayName = "Verify a union across windows keeps desktop order without duplicates.")]
    public void FindUnionTest()
    {
        // Arrange: two owned windows have a known place among the desktop's children.
        var title = Guid.NewGuid().ToString("N");
        using var first = new Fixture(2, $"A{title}");
        using var second = new Fixture(2, $"B{title}");
        var automation = new CUIAutomation8();
        var driver = new XPathResolver(automation);
        var left = $"/Desktop/Window[@Name='A{title}']";
        var right = $"/Desktop/Window[@Name='B{title}']";

        // Arrange: a search by common text lists both windows in their real order.
        var windows = driver.FindElements($"/Desktop/Window[contains(@Name,'{title}')]");
        var expected = windows
            .SelectMany(window => window.FindElements("/Group/Button[1]"))
            .Select(button => button.NativeElement)
            .ToArray();

        // Act: write the union in both directions and repeat one side.
        var forward = driver.FindElements($"{left}/Group/Button[1] | {right}/Group/Button[1]");
        var reverse = driver.FindElements(
            $"{right}/Group/Button[1] | {left}/Group/Button[1] | {right}/Group/Button[1]"
        );
        var single = driver.FindElement($"{right}/Group/Button[1] | {left}/Group/Button[1]");

        // Assert: the order of the operands never changes the result.
        Assert.HasCount(4, expected);
        Assert.HasCount(4, forward);
        Assert.HasCount(4, reverse);
        Assert.AreNotEqual(0, automation.CompareElements(expected[0], single.NativeElement));

        // Assert: compare native identity because labels repeat in both windows.
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.AreNotEqual(
                0,
                automation.CompareElements(expected[index], forward[index].NativeElement)
            );
            Assert.AreNotEqual(
                0,
                automation.CompareElements(expected[index], reverse[index].NativeElement)
            );
        }
    }

    [TestMethod(DisplayName = "Verify desktop lookups and raw overloads share the same automation root.")]
    public void ResolveNativeRootTest()
    {
        // Arrange: a strict resolver still recognizes the explicit desktop directive.
        var automation = new CUIAutomation8();
        var options = new XPathResolverOptions { Mode = XPathModes.Strict };
        var driver = new XPathResolver(automation, options);
        var native = automation.GetRootElement();
        var root = driver.FindElement("/Desktop");

        // Act: exercise single, multiple, optional, raw and general evaluation entry points.
        var raw = driver.FindElement(native, "/desktop");
        var item = driver.FindElements("/DESKTOP").Single();
        var value = (IUIAutomationElement)driver.Evaluate("/Desktop").Single();

        // Assert: the same desktop remains available without scanning its descendants.
        Assert.IsTrue(driver.TryFindElement("/Desktop", out var found));
        Assert.AreSame(found, root);
        Assert.AreSame(item, root);
        Assert.AreNotEqual(0, automation.CompareElements(native, raw));
        Assert.AreNotEqual(0, automation.CompareElements(native, value));
        Assert.StartsWith("Native", driver.GetExecutionPlan("/Desktop"));
    }

    [TestMethod(DisplayName = "Verify missing controls and invalid locators have distinct failures.")]
    public void RejectInvalidSearchTest()
    {
        // Arrange: preserve the published native overload's empty result alongside the bound API.
        using var fixture = new Fixture(2);
        var root = new CUIAutomation8().ElementFromHandle(fixture.Handle);
        var resolver = new XPathResolver();
        var window = resolver.Attach(root);
        const string Missing = "//Button[@Name='Missing']";

        // Assert: the optional form handles absence only.
        Assert.IsNull(resolver.FindElement(root, Missing));
        Assert.IsEmpty(window.FindElements(Missing));
        Assert.IsFalse(window.TryFindElement(Missing, out var missing));
        Assert.IsNull(missing);
        Assert.ThrowsExactly<NoSuchElementException>(() => window.FindElement(Missing));

        // Assert: native overloads also hide the compiler's own exception type.
        Assert.ThrowsExactly<InvalidSelectorException>(
            action: () => resolver.FindElement(root, "//Button[")
        );
        Assert.ThrowsExactly<InvalidSelectorException>(
            action: () => resolver.FindElement(root, "hello world")
        );

        // Assert: invalid input, mixed sequences and policy failures remain observable.
        Assert.ThrowsExactly<InvalidSelectorException>(() => window.FindElement(" "));
        Assert.ThrowsExactly<InvalidSelectorException>(() => window.FindElement("//Button["));
        Assert.ThrowsExactly<InvalidSelectorException>(() => window.GetExecutionPlan("(: open"));
        Assert.ThrowsExactly<InvalidSelectorException>(() => window.FindElements("count(//Button)"));
        Assert.ThrowsExactly<InvalidSelectorException>(
            action: () => window.TryFindElement("(., 42)", out _)
        );
        Assert.ThrowsExactly<UnauthorizedAccessException>(() => window.FindElement("doc('file:///x')"));
    }

    [TestMethod(DisplayName = "Verify a stale control can redirect to a live desktop window.")]
    public void ResolveFromStaleControlTest()
    {
        // Arrange: retain a control after the owning application has exited.
        var title = Guid.NewGuid().ToString("N");
        using var survivor = new Fixture(2, title);
        var driver = new XPathResolver();
        XPathElement stale;

        // Arrange: close the owner window so its control becomes stale.
        using (var fixture = new Fixture(2))
        {
            var root = new CUIAutomation8().ElementFromHandle(fixture.Handle);
            stale = driver.Attach(root).FindElement("//Group");
        }

        // Assert: no local lookup treats a closed provider as an empty result.
        Assert.ThrowsExactly<StaleElementReferenceException>(() => stale.FindElement("//Button"));
        Assert.ThrowsExactly<StaleElementReferenceException>(
            action: () => stale.TryFindElement(".", out _)
        );

        // Act: a desktop directive bypasses the stale reference before any provider access.
        var recovered = stale.FindElement($"/Desktop/Window[@Name='{title}']");

        // Assert: the surviving window is a fresh search context.
        Assert.AreEqual(title, recovered.NativeElement.CurrentName);
        Assert.AreSame(driver.RootElement, stale.FindElement("/Desktop"));
    }
}
