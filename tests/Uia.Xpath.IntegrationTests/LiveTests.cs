using Uia.Xpath.TestApplication;

using UIAutomationClient;

namespace Uia.Xpath.IntegrationTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("XPath")]
[TestCategory("IntegrationTest")]
public sealed class LiveTests
{
    [TestMethod(DisplayName = "Verify optimized and full queries return identical ordered runtime IDs.")]
    public void CompareStrategiesTest()
    {
        // Arrange: keep both branches live for all paired measurements.
        using var fixture = new Fixture(2);
        var root = new CUIAutomation8().ElementFromHandle(fixture.Handle);
        var fast = new XPathResolver(new XPathResolverOptions { EnableDiagnostics = true });
        var full = new XPathResolver(new XPathResolverOptions { EnableOptimization = false });

        // Arrange: each expectation specifies cardinality and the required planner decision.
        var cases = new (string Expression, int Count, string Strategy)[]
        {
            ("//Button", 4, "Native"),
            ("//Button[@Name='Save']", 2, "Native"),
            ("//Button[@Name='Missing']", 0, "Native"),
            ("//Button[matches(@Name,'^S')]", 2, "Hybrid"),
            ("//Button[contains(@Name,'ave')]", 2, "Hybrid"),
            ("//Group/Button[@Name='Save']", 2, "Hybrid"),
            ("//Group[@Name='Row 1']//Button[matches(@Name,'^S')]", 1, "Hybrid"),
            ("//Button[1]", 2, "Hybrid"),
            ("(//Button)[1]", 1, "Hybrid"),
            ("//Button[text()='Save']", 2, "Full"),
            ("//Group[Button[@Name='Save']]/Edit", 2, "Full"),
            ("//Button[@IsEnabled='true']", 4, "Full"),
            ("//Button[@PartialName='ave']", 2, "Hybrid"),
            ("//Edit[@Value.Value='Value 0']", 1, "Full")
        };

        // Act: run every expression through both resolvers on the same live tree.
        foreach (var (expression, count, strategy) in cases)
        {
            // Act: evaluate independently, ensuring the optimization really executed.
            var baseline = full.FindElements(root, expression);
            var actual = fast.FindElements(root, expression);

            // Assert: do not let two empty results hide a broken projection.
            Assert.HasCount(count, actual, expression);
            Assert.AreEqual(strategy, fast.LastDiagnostics!.Strategy, expression);

            // Assert: equal counts alone cannot detect duplicate or reordered elements.
            Assert.AreSequenceEqual(
                GetIds(baseline),
                GetIds(actual),
                expression
            );
        }
    }

    [TestMethod(DisplayName = "Verify explicit contexts, strict absolute paths and driver scope.")]
    public void ResolveContextTest()
    {
        // Arrange: use the first group as context while the document contains both groups.
        using var fixture = new Fixture(2);
        var root = new CUIAutomation8().ElementFromHandle(fixture.Handle);
        var driver = new XPathResolver();
        var strict = new XPathResolver(new XPathResolverOptions { Mode = XPathModes.Strict });
        var group = driver.FindElement(root, "//Group")!;
        var query = new XPathQuery
        {
            Root = root,
            Context = group,
            Expression = "//Button"
        };

        // Act: an explicit context affects driver searches and relative axes.
        var scoped = driver.FindElements(query);
        var absolute = strict.FindElements(query);
        var parent = driver.FindElement(new XPathQuery
        {
            Root = root,
            Context = scoped[0],
            Expression = ".."
        });

        // Assert: the document boundary remains independent of the current node.
        Assert.HasCount(2, scoped);
        Assert.HasCount(4, absolute);
        Assert.AreEqual(group.CurrentName, parent!.CurrentName);
        Assert.HasCount(1, strict.FindElements(root, "//Window"));
        Assert.IsEmpty(driver.FindElements(root, "//Window"));
    }

    [TestMethod(DisplayName = "Verify binding reuse, password protection, maps and cancellation.")]
    public void EvaluateLiveTest()
    {
        // Arrange: retain a compiled expression while changing its dynamic variable.
        using var fixture = new Fixture(2);
        var root = new CUIAutomation8().ElementFromHandle(fixture.Handle);
        var resolver = new XPathResolver(new XPathResolverOptions { EnableDiagnostics = true });
        var variables = new Dictionary<string, object> { ["label"] = "Save" };
        var query = new XPathQuery
        {
            Root = root,
            Expression = "//Button[@Name=$label]",
            Variables = variables
        };

        // Act: execute both bindings before requesting unrelated projections.
        var matches = resolver.FindElements(query);
        variables["label"] = "Other 0";
        var next = resolver.FindElements(query);

        // Assert: compiled plans never retain old COM results or values.
        Assert.HasCount(2, matches);
        Assert.HasCount(1, next);
        Assert.IsTrue(resolver.LastDiagnostics!.CacheHit);

        // Act: check both password projection channels on a known password control.
        const string ProtectedValues = "//Edit[@IsPassword='true']/(@ValueValue | text())";

        // Assert: a missing control cannot pass the redaction check.
        Assert.IsEmpty(resolver.Evaluate(root, ProtectedValues));
        Assert.HasCount(1, resolver.FindElements(root, "//Edit[@IsPassword='true']"));

        // Act: a general result can hold a nested sequence independently of the element API.
        var map = resolver.Evaluate(root, "map{'a': [1,2]}").Single();

        // Assert: the element API rejects scalar results instead of returning an empty list.
        Assert.IsInstanceOfType<Dictionary<object, object[]>>(map);
        Assert.ThrowsExactly<InvalidOperationException>(
            action: () => resolver.FindElement(root, "count(//Button)")
        );

        // Act and Assert: cancellation takes precedence over provider access.
        var cancelled = new XPathQuery
        {
            Root = root,
            Expression = "//*",
            CancellationToken = new CancellationToken(canceled: true)
        };

        Assert.ThrowsExactly<OperationCanceledException>(() => resolver.Evaluate(cancelled));
    }

    [TestMethod(DisplayName = "Verify query limits, tree views, namespaces and bounded cache eviction.")]
    public void InvokeLimitsTest()
    {
        // Arrange: keep the provider identical while changing one search policy at a time.
        using var fixture = new Fixture(2);
        var root = new CUIAutomation8().ElementFromHandle(fixture.Handle);
        var options = new XPathResolverOptions
        {
            CacheCapacity = 1,
            EnableDiagnostics = true
        };

        var resolver = new XPathResolver(options);
        string[] views =
        [
            AutomationTreeViews.Raw,
            AutomationTreeViews.Control,
            AutomationTreeViews.Content
        ];

        // Act: force traversal through each view rather than the driver's native shortcut.
        foreach (var view in views)
        {
            // Act: override only the view so all other settings stay equal.
            var query = new XPathQuery
            {
                Root = root,
                Expression = "//Button",
                TreeView = view
            };

            // Assert: all repeated action controls remain accessible.
            var buttons = resolver.FindElements(query);
            Assert.HasCount(4, buttons, view);
        }

        // Act: declare a namespace for a standard XPath function and then evict its compiled plan.
        var names = new Dictionary<string, string> { ["f"] = "http://www.w3.org/2005/xpath-functions" };
        var bound = new XPathQuery
        {
            Root = root,
            Namespaces = names,
            Expression = "f:count(//Button)"
        };

        var count = resolver.Evaluate(bound);

        // Act: force eviction with a distinct query, then recompile the original expression.
        resolver.FindElement(root, "//Button");
        resolver.Evaluate(bound);

        // Assert: dynamic values are independent of namespace compilation and FIFO eviction.
        Assert.AreEqual("4", count.Single().ToString());
        Assert.IsFalse(resolver.LastDiagnostics!.CacheHit);

        // Arrange: a two-level tree exceeds both small traversal budgets.
        var small = new XPathResolver(new XPathResolverOptions { MaximumNodes = 1 });
        var shallow = new XPathResolver(new XPathResolverOptions { MaximumDepth = 1 });
        var shortWait = new XPathResolver(new XPathResolverOptions { Timeout = TimeSpan.FromTicks(1) });

        // Act and Assert: no partial sequence escapes an exhausted budget.
        Assert.ThrowsExactly<InvalidOperationException>(() => small.Evaluate(root, "//*"));
        Assert.ThrowsExactly<InvalidOperationException>(() => shallow.Evaluate(root, "//*"));
        Assert.ThrowsExactly<TimeoutException>(() => shortWait.Evaluate(root, "//*"));
    }

    [TestMethod(DisplayName = "Verify closing a provider invalidates a retained root.")]
    public void FindStaleRootTest()
    {
        // Arrange: retain only a live COM reference after its provider exits.
        var resolver = new XPathResolver();
        IUIAutomationElement root;

        // Arrange: close the window at the end of this block while the root reference stays in scope.
        using (var fixture = new Fixture(2))
        {
            root = new CUIAutomation8().ElementFromHandle(fixture.Handle);
            Assert.IsNotNull(resolver.FindElement(root, "//Button"));
        }

        // Assert: the resolver surfaces a stale-element failure.
        Assert.ThrowsExactly<InvalidOperationException>(
            action: () => resolver.Evaluate(root, "count(//Button)")
        );
    }

    private static string[] GetIds(IEnumerable<IUIAutomationElement> elements)
    {
        // Compare live runtime identities instead of non-unique button labels.
        var identifiers = elements.Select(element => element.GetRuntimeId().Cast<int>());

        // Join the parts into text so sequences compare by value.
        return [.. identifiers.Select(parts => string.Join(".", parts))];
    }
}
