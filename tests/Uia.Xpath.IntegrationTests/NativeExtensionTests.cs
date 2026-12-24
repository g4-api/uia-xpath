using System.Runtime.CompilerServices;

using Uia.Xpath.TestApplication;

using UIAutomationClient;

namespace Uia.Xpath.IntegrationTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("XPath")]
[TestCategory("IntegrationTest")]
public sealed class NativeExtensionTests
{
    [TestMethod(DisplayName = "Verify default searches return native references across two windows.")]
    public void FindNativeControlsTest()
    {
        // Arrange: both windows expose identical rows and controls, so compare actual UIA identities.
        var id = Guid.NewGuid().ToString("N");
        using var first = new Fixture(2, $"First {id}");
        using var second = new Fixture(2, $"Second {id}");
        var automation = new CUIAutomation8();

        // Act: use only native interfaces from the desktop down to a specific button.
        IUIAutomationElement window = automation.FindByXpath($"/Window[@Name='First {id}']");
        var row = window.FindByXpath("//Group[@Name='Row 1']");
        var save = row.FindByXpath("//Button[@Name='Save']");
        var parent = save.FindByXpath("..");

        // Assert: native property reads and reverse axes stay in the first window.
        Assert.AreEqual("save1", save.CurrentAutomationId);
        Assert.AreNotEqual(0, automation.CompareElements(row, parent));
        Assert.AreSame(save, save.FindByXpath("."));
        Assert.IsEmpty(window.FindAllByXpath(".."));
        Assert.HasCount(2, row.FindAllByXpath("//Button"));

        // Act: switch documents explicitly and navigate back up from the returned control.
        var path = $"/desktop/Window[@Name='Second {id}']//Button";
        var matches = save.FindAllByXpath(path);
        var ancestor = matches[0].FindByXpath("ancestor::Window");
        var expected = automation.ElementFromHandle(second.Handle);

        // Assert: the new document applies to every redirected result and leaves the first row intact.
        Assert.HasCount(4, matches);
        Assert.AreNotEqual(0, automation.CompareElements(expected, ancestor));
        Assert.AreEqual($"First {id}", row.FindByXpath("ancestor::Window").CurrentName);
        Assert.AreSame(automation.FindByXpath("."), save.FindByXpath("/Desktop"));
    }

    [TestMethod(DisplayName = "Verify each returned native control inherits the client mode and cache.")]
    #region *** Data Set ***
    [DataRow(XPathModes.Strict, 4)]
    [DataRow(XPathModes.Compatibility, 2)]
    #endregion
    public void InheritResolverTest(string mode, int count)
    {
        // Arrange: use the base client interface to verify extension discovery for existing hosts.
        var title = Guid.NewGuid().ToString("N");
        using var fixture = new Fixture(2, title);
        IUIAutomation automation = new CUIAutomation8();
        var options = new XPathResolverOptions
        {
            Mode = mode,
            EnableDiagnostics = true
        };
        var resolver = automation.NewResolver(options);

        // Act: all rows come from a single desktop selection across a window boundary.
        var rows = automation.FindAllByXpath($"/Desktop/Window[@Name='{title}']//Group");

        // Assert: the shared plan is evaluated independently for each receiving control.
        Assert.HasCount(2, rows);
        Assert.HasCount(count, rows[0].FindAllByXpath("//Button"));
        Assert.HasCount(count, rows[1].FindAllByXpath("//Button"));
        Assert.IsTrue(resolver.LastDiagnostics!.CacheHit);
        Assert.HasCount(2, rows[1].FindAllByXpath(".//Button"));
    }

    [TestMethod(DisplayName = "Verify explicit overrides affect new results and preserve the receiver.")]
    public void OverrideResolverTest()
    {
        // Arrange: choose different absolute path semantics for the same automation instance.
        var title = Guid.NewGuid().ToString("N");
        using var fixture = new Fixture(2, title);
        var automation = new CUIAutomation8();
        var standard = automation.NewResolver();
        var options = new XPathResolverOptions { Mode = XPathModes.Strict };
        var strict = new XPathResolver(automation, options);
        var path = $"/Desktop/Window[@Name='{title}']";

        // Act: select a row with an override on the automation client.
        var strictRow = automation.FindByXpath($"{path}//Group", strict);
        var window = automation.FindByXpath(path);
        var row = window.FindByXpath("//Group[@Name='Row 1']");

        // Assert: the new strict result inherits its override and the default remains local.
        Assert.HasCount(4, strictRow.FindAllByXpath("//Button"));
        Assert.HasCount(2, row.FindAllByXpath("//Button"));
        Assert.HasCount(4, row.FindAllByXpath("//Button", strict));
        Assert.HasCount(2, row.FindAllByXpath("//Button"));

        // Act: returning the exact same managed proxy must not replace its stored resolver.
        var self = row.FindByXpath(".", strict);
        var child = row.FindByXpath(".//Button", strict);

        // Assert: only a previously unseen child inherits the temporary override.
        Assert.AreSame(row, self);
        Assert.HasCount(2, self.FindAllByXpath("//Button"));
        Assert.HasCount(4, child.FindAllByXpath("//Button"));
        Assert.IsEmpty(child.FindAllByXpath("//Button", standard));
    }

    [TestMethod(DisplayName = "Verify attaching a native reference deliberately changes only that reference.")]
    public void AttachNativeReferenceTest()
    {
        // Arrange: acquire a row through native UIA without passing through an XPath result.
        using var fixture = new Fixture(2);
        var automation = new CUIAutomation8();
        var options = new XPathResolverOptions { Mode = XPathModes.Strict };
        var strict = automation.NewResolver(options);
        var window = automation.ElementFromHandle(fixture.Handle);
        var condition = automation.CreatePropertyCondition(30005, "Row 0");
        var row = window.FindFirst(TreeScope.TreeScope_Descendants, condition);

        // Assert: an unknown reference uses a local default until explicitly attached.
        Assert.HasCount(4, row.FindAllByXpath("//Button", strict));
        Assert.HasCount(2, row.FindAllByXpath("//Button"));
        Assert.AreSame(row, automation.AttachResolver(row));
        Assert.HasCount(4, row.FindAllByXpath("//Button"));

        // Act: a new client default must leave previously attached controls intact.
        var child = row.FindByXpath(".//Button");
        automation.NewResolver();

        // Assert: explicit reattachment changes this row while its child retains strict semantics.
        Assert.HasCount(4, row.FindAllByXpath("//Button"));
        automation.AttachResolver(row);
        Assert.HasCount(2, row.FindAllByXpath("//Button"));
        Assert.HasCount(4, child.FindAllByXpath("//Button"));
    }

    [TestMethod(DisplayName = "Verify optional matches, empty sequences and locator errors remain distinct.")]
    public void HandleOptionalControlsTest()
    {
        // Arrange: a unique name prevents accidental matches on another application.
        var title = Guid.NewGuid().ToString("N");
        using var fixture = new Fixture(2, title);
        var automation = new CUIAutomation8();
        var path = $"/Desktop/Window[@Name='{title}']";
        var missing = $"/Desktop/Window[@Name='Missing {title}']";
        var options = new XPathResolverOptions { Mode = XPathModes.Strict };
        var strict = new XPathResolver(automation, options);

        // Assert: successful optional lookups propagate the resolver and the native reference.
        Assert.IsTrue(automation.TryFindByXpath(path, out var window));
        Assert.IsTrue(window.TryFindByXpath(".//Group", strict, out var row));
        Assert.HasCount(4, row.FindAllByXpath("//Button"));
        Assert.IsTrue(automation.TryFindByXpath(path, strict, out var found));
        Assert.AreEqual(title, found.CurrentName);

        // Assert: absence never masks an invalid selector or a non-element sequence.
        Assert.IsFalse(automation.TryFindByXpath(missing, out var absent));
        Assert.IsNull(absent);
        Assert.IsFalse(window.TryFindByXpath("//List", out var list));
        Assert.IsNull(list);
        Assert.IsEmpty(automation.FindAllByXpath(missing, strict));
        Assert.ThrowsExactly<NoSuchElementException>(() => automation.FindByXpath(missing));
        Assert.ThrowsExactly<InvalidSelectorException>(() => window.FindByXpath(" "));
        Assert.ThrowsExactly<InvalidSelectorException>(() => window.FindAllByXpath("(., 1)"));
        Assert.ThrowsExactly<InvalidSelectorException>(
            action: () => window.TryFindByXpath("//[", out _)
        );
    }

    [TestMethod(DisplayName = "Verify native results inside maps and arrays inherit their resolver.")]
    public void EvaluateNativeResultsTest()
    {
        // Arrange: evaluate from a strict window so inheritance is observable on a nested row.
        var title = Guid.NewGuid().ToString("N");
        using var fixture = new Fixture(2, title);
        var automation = new CUIAutomation8();
        var strict = automation.NewResolver(new XPathResolverOptions { Mode = XPathModes.Strict });
        var path = $"/Desktop/Window[@Name='{title}']";

        // Act: retain the actual nested sequence shape and its native leaf.
        var window = (IUIAutomationElement)automation.EvaluateXpath(path, strict).Single();
        var result = window.EvaluateXpath("map{'rows': [(), (.//Group)[1]]}");
        var map = (Dictionary<object, object[]>)result.Single();
        var rows = (object[][])map["rows"].Single();
        var row = (IUIAutomationElement)rows[1].Single();

        // Assert: the row can search the entire document, even after the evaluation has finished.
        Assert.IsEmpty(rows[0]);
        Assert.HasCount(4, row.FindAllByXpath("//Button"));
        Assert.AreEqual("2", row.EvaluateXpath("count(.//Button)").Single().ToString());
        var desktop = automation.EvaluateXpath("/Desktop").Single();
        Assert.AreSame(strict.RootElement.NativeElement, desktop);
    }

    [TestMethod(DisplayName = "Verify stale native controls can redirect before ancestry discovery.")]
    public void RedirectStaleReferenceTest()
    {
        // Arrange: retain an independent native reference and a previously bound child.
        var automation = new CUIAutomation8();
        var resolver = automation.NewResolver();
        IUIAutomationElement stale;
        IUIAutomationElement row;

        // Arrange: close the window so both references become stale.
        using (var fixture = new Fixture(2))
        {
            stale = automation.ElementFromHandle(fixture.Handle);
            row = stale.FindByXpath("//Group", resolver);
        }

        // Assert: the explicit desktop path bypasses both stale providers.
        var desktop = automation.FindByXpath("/Desktop");

        Assert.AreSame(desktop, stale.FindByXpath("/desktop", resolver));
        Assert.AreSame(desktop, row.FindByXpath("/Desktop"));
        Assert.ThrowsExactly<StaleElementReferenceException>(() => row.FindByXpath("."));
        Assert.ThrowsExactly<StaleElementReferenceException>(() => stale.FindAllByXpath("//Group"));
    }

    [TestMethod(DisplayName = "Verify simultaneous clients and overrides keep independent search modes.")]
    public void IsolateConcurrentClientsTest()
    {
        // Arrange: two clients use different defaults against the same live application.
        var title = Guid.NewGuid().ToString("N");
        using var fixture = new Fixture(2, title);
        var standard = new CUIAutomation8();
        var custom = new CUIAutomation8();
        var strict = custom.NewResolver(new XPathResolverOptions { Mode = XPathModes.Strict });
        var path = $"/Desktop/Window[@Name='{title}']//Group";

        // Act: exercise implicit client creation and per-call selection on concurrent workers.
        var results = new (int Default, int Override)[8];
        Parallel.For(
            fromInclusive: 0,
            toExclusive: results.Length,
            body: index =>
            {
                // Act: alternate the clients so both defaults are in use at the same time.
                var client = index % 2 == 0
                    ? standard
                    : custom;
                var row = client.FindByXpath(path);
                var count = row.FindAllByXpath("//Button").Count;

                // Act: record both counts so an accidental change to either resolver is visible.
                results[index] = (count, row.FindAllByXpath("//Button", strict).Count);
            }
        );

        // Assert: strict overrides reach the whole window without changing either client default.
        for (var index = 0; index < results.Length; index++)
        {
            var expected = index % 2 == 0
                ? 2
                : 4;

            Assert.AreEqual(expected, results[index].Default);
            Assert.AreEqual(4, results[index].Override);
        }
    }

    [TestMethod(DisplayName = "Verify many threads can make the first call on a new client together.")]
    public void StartConcurrentClientsTest()
    {
        // Arrange: without a guarded first call, Windows fails or ends the process within a few rounds.
        const int Rounds = 200;
        const int Workers = 8;
        var count = 0;

        // Act: every round starts a new client, so its first call always runs under contention.
        for (var round = 0; round < Rounds; round++)
        {
            var client = new CUIAutomation8();

            Parallel.For(
                fromInclusive: 0,
                toExclusive: Workers,
                body: _ =>
                {
                    // Act: a desktop lookup reads no other window, so only the client is under test.
                    var matches = client.FindAllByXpath("/Desktop");
                    Interlocked.Add(ref count, matches.Count);
                }
            );
        }

        // Assert: every worker of every round received the desktop.
        Assert.AreEqual(Rounds * Workers, count);
    }

    [TestMethod(DisplayName = "Verify weak associations release unused automation clients and controls.")]
    public void ReleaseAssociationsTest()
    {
        // Arrange: move all strong references outside the collecting stack frame.
        using var fixture = new Fixture(2);
        var (resolver, window) = GetReferences(fixture.Handle);

        // Act: reclaim the managed associations even while the provider still exists.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        // Assert: neither direction of the client and element cycles can root the resolver.
        Assert.IsFalse(resolver.IsAlive);
        Assert.IsFalse(window.IsAlive);
    }

    // Prevent the JIT from keeping the local COM references alive across the collection.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Resolver, WeakReference Window) GetReferences(IntPtr handle)
    {
        // Bind a real provider reference to a resolver that holds its own client key.
        var automation = new CUIAutomation8();
        var resolver = automation.NewResolver();
        var window = automation.ElementFromHandle(handle);
        automation.AttachResolver(window);

        // Only weak references leave this frame, so nothing here keeps the objects alive.
        return (new WeakReference(resolver), new WeakReference(window));
    }
}
