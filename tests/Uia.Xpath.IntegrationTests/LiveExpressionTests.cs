using Uia.Xpath.TestApplication;

using UIAutomationClient;

namespace Uia.Xpath.IntegrationTests
{
    [TestClass]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("XPath")]
    [TestCategory("IntegrationTest")]
    public sealed class LiveExpressionTests
    {
        // Share only the read-only provider. Each test acquires its own apartment-local COM references.
        private static Fixture s_fixture = null!;

        /// <summary>
        /// Opens two groups with repeated labels and unique siblings for the data-driven cases.
        /// </summary>
        [ClassInitialize]
        public static void InitializeFixture(TestContext context)
        {
            // Record the owned window so a failed run can be distinguished from a user's application.
            s_fixture = new Fixture(2);
            context.WriteLine($"Fixture handle {s_fixture.Handle}");
        }

        /// <summary>
        /// Closes the class-owned provider after the last data row completes.
        /// </summary>
        [ClassCleanup]
        public static void CloseFixture()
        {
            s_fixture?.Dispose();
        }

        [TestMethod(DisplayName = "Verify both XPath modes against the live Windows control tree.")]
        #region *** Data Set ***
        [DataRow("count(//Button[1])", "2")]
        [DataRow("count((//Button)[1])", "1")]
        [DataRow("count(//Button[position() mod 2 = 0])", "2")]
        [DataRow("count(//Button[not(@Name='Save')])", "2")]
        [DataRow("count(//Group[Button[@Name='Other 1']])", "1")]
        [DataRow("count(//Button | //Button)", "4")]
        [DataRow("count(//Button except (//Button)[1])", "3")]
        [DataRow("count(//Button intersect //Group[1]/Button)", "2")]
        [DataRow("string((//Button)[last()]/preceding::Button[1]/@Name)", "Save")]
        [DataRow("string((//Button)[1]/following::Button[1]/@Name)", "Other 0")]
        [DataRow("string((//Button)[1]/following-sibling::Button/@Name)", "Other 0")]
        [DataRow("string((//Button)[2]/preceding-sibling::Button/@Name)", "Save")]
        [DataRow("count(//Button/ancestor::Window)", "1")]
        [DataRow("count(//Button/ancestor-or-self::*)", "7")]
        [DataRow("count(//Button/parent::Group)", "2")]
        [DataRow("count(//Group/child::Button)", "4")]
        [DataRow("count(//Group/descendant::Button)", "4")]
        [DataRow("count(//Group/descendant-or-self::*)", "8")]
        [DataRow("count(//Button/self::Button)", "4")]
        [DataRow("count(//Button/attribute::Name)", "4")]
        [DataRow("count(self::Window/namespace::*)", "1")]
        [DataRow("count(//Button[matches(@Name, '^Other [01]$')])", "2")]
        [DataRow("count(//Button[ends-with(lower-case(@Name),'ve')])", "2")]
        [DataRow("normalize-space((//Button)[1]/text())", "Save")]
        [DataRow(
            "string-join(for $b in //Button return $b/@Name, ',')",
            "Save,Other 0,Save,Other 1"
        )]
        [DataRow("some $b in //Button satisfies $b/@Name='Other 1'", "True")]
        [DataRow("//Button => count()", "4")]
        [DataRow("map{'values':[1,2,count(//Button)]}?values?3", "4")]
        [DataRow("fold-left(//Group, 0, function($a,$b){$a+count($b/Button)})", "4")]
        [DataRow("string-join((1 to count(//Button)) ! string(.),'-')", "1-2-3-4")]
        [DataRow("count(//Button[@Name='Save' or @Name='Other 1' and false()])", "2")]
        [DataRow("count(//Button[(: nested (: comment :) :) @Name='Save'])", "2")]
        [DataRow("concat((//Button)[1]/@Name,'a/b=c''d')", "Savea/b=c'd")]
        [DataRow("count(//Button[@Name='Save'][2])", "0")]
        [DataRow("count((//Button[@Name='Save'])[2])", "1")]
        [DataRow("count(//Button[0])", "0")]
        [DataRow("count(//Button[last()-1])", "2")]
        [DataRow("count(//Button[position() > last()])", "0")]
        [DataRow("count(//Button/../Button)", "4")]
        [DataRow("count(//Button[starts-with(@Name,'Other') and not(contains(@Name,'1'))])", "1")]
        [DataRow("count(//Group[Edit and Button[@Name='Save']][last()]/Button)", "2")]
        [DataRow("string((//Button)[last()]/preceding::Button[2]/@Name)", "Other 0")]
        [DataRow("string(((//Button)[last()]/preceding::Button)[1]/@Name)", "Save")]
        [DataRow("count(//Group[every $b in Button satisfies $b/@IsEnabled='true'])", "2")]
        [DataRow("upper-case(substring((//Button)[1]/@Name,2))", "AVE")]
        [DataRow("replace((//Button)[2]/@Name,'[0-9]','X')", "Other X")]
        [DataRow("count(distinct-values(//Button/@Name))", "3")]
        [DataRow("sum(//Group ! count(Button))", "4")]
        [DataRow("max(//Button/@Width ! xs:integer(.)) gt 0", "True")]
        [DataRow("count(//Edit[@IsPassword='true']/text())", "0")]
        [DataRow("count(//Button[@Missing])", "0")]
        [DataRow("count(//Button[empty(@Missing)])", "4")]
        [DataRow("if (exists(//Group)) then count(//Group) else -1", "2")]
        [DataRow("count(//Group[./Button[2][contains(@Name,'1')]]/Edit)", "1")]
        [DataRow("string-join(reverse(//Group/@Name),',')", "Row 1,Row 0")]
        [DataRow("string-join(//Button ! lower-case(@Name),';')", "save;other 0;save;other 1")]
        [DataRow("let $a := //Group return count($a/descendant::Edit)", "2")]
        [DataRow("count(//Button[.='Save'])", "2")]
        [DataRow("count(//Group[Edit/text()='Value 1'])", "1")]
        [DataRow("count(//Button[@Name=\"Save\"])", "2")]
        [DataRow("count(//Button[normalize-space(@Name) = 'Save'])", "2")]
        [DataRow("count(//Button[ends-with(@Name,'/a=b')])", "0")]
        [DataRow("count(//Button/@Name/parent::Button)", "4")]
        [DataRow("count(//Button[. is (//Button)[1]])", "1")]
        [DataRow("count(//Group[count(//Button)=4])", "2")]
        [DataRow("count(//Group[count(.//Button)=2])", "2")]
        [DataRow("count(//Group[(//Button)[4][@Name='Other 1']])", "2")]
        [DataRow("count(//Group[.//Button[@Name='Other 1']])", "1")]
        [DataRow("count(//Group[//Button[@Name='Other 1']])", "2")]
        #endregion
        public void EvaluateLiveExpressionTest(string expression, string expected)
        {
            // Arrange: bind the window itself so both modes have the same starting element.
            var root = new CUIAutomation8().ElementFromHandle(s_fixture.Handle);

            // Act: repeat each expression through both public parsers without reusing a projection.
            foreach (var mode in new[] { XPathModes.Strict, XPathModes.Compatibility })
            {
                var resolver = new XPathResolver(new XPathResolverOptions { Mode = mode });
                var results = resolver.Evaluate(root, expression);

                // Assert: verify cardinality independently so an empty sequence never passes as false.
                var message = $"{mode} | {expression}";
                Assert.HasCount(1, results, message);

                // Assert: compare against known UI data rather than a second call to the resolver.
                var actual = results[0].ToString();
                Assert.AreEqual(expected, actual, message);

                // Assert: the chainable entry point retains the full XPath scalar contract.
                var scoped = resolver.Attach(root).Evaluate(expression);

                Assert.HasCount(1, scoped, message);
                var boundValue = scoped[0].ToString();

                Assert.AreEqual(expected, boundValue, message);

                // Assert: native extensions apply the same explicit mode to each scalar expression.
                var native = root.EvaluateXpath(expression, resolver);

                Assert.HasCount(1, native, message);
                var nativeValue = native[0].ToString();

                Assert.AreEqual(expected, nativeValue, message);
            }
        }

        [TestMethod(DisplayName = "Verify the public resolver rejects resource access in both modes.")]
        #region *** Data Set ***
        [DataRow("doc('file:///not-read')")]
        [DataRow("fn:unparsed-text (: hidden :) ('https://example.invalid')")]
        [DataRow("Q{http://www.w3.org/2005/xpath-functions}collection()")]
        [DataRow("function-lookup#2")]
        [DataRow("environment-variable('PATH')")]
        [DataRow("parse-xml('<a/>')")]
        [DataRow("json-doc('x')")]
        [DataRow("doc-available('ignored')")]
        [DataRow("fn:unparsed-text-lines#1")]
        [DataRow("available-environment-variables()")]
        [DataRow("uri-collection()")]
        [DataRow("parse-xml-fragment('<foo/>')")]
        #endregion
        public void RejectExternalAccessTest(string expression)
        {
            // Arrange: a valid provider prevents unrelated input validation from satisfying the test.
            var root = new CUIAutomation8().ElementFromHandle(s_fixture.Handle);

            foreach (var mode in new[] { XPathModes.Strict, XPathModes.Compatibility })
            {
                // Act and Assert: expect a policy rejection before any resource request is issued.
                var resolver = new XPathResolver(new XPathResolverOptions { Mode = mode });

                Assert.ThrowsExactly<UnauthorizedAccessException>(
                    action: () => resolver.Evaluate(root, expression)
                );

                // Assert: attaching a window never bypasses the resolver's resource policy.
                var window = resolver.Attach(root);

                Assert.ThrowsExactly<UnauthorizedAccessException>(() => window.Evaluate(expression));
                Assert.ThrowsExactly<UnauthorizedAccessException>(
                    action: () => root.EvaluateXpath(expression, resolver)
                );
            }
        }

        [TestMethod(DisplayName = "Verify XPath element sequences retain order, repetition and COM identity.")]
        #region *** Data Set ***
        [DataRow("(//Button)[last()]/preceding::Button[1]", "Save")]
        [DataRow("((//Button)[last()]/preceding::Button)[1]", "Save")]
        [DataRow("reverse(//Button)", "Other 1|Save|Other 0|Save")]
        [DataRow("(//Button[2],//Button[2])", "Other 0|Other 1|Other 0|Other 1")]
        [DataRow("//Button[2] | //Button[2]", "Other 0|Other 1")]
        [DataRow("//Button[2] except (//Button)[last()]", "Other 0")]
        [DataRow("//Button[2] intersect //Group[last()]/Button", "Other 1")]
        [DataRow("//Group[Edit[text()='Value 1']]/Button[last()]", "Other 1")]
        [DataRow("//Group[Button[@Name='Other 0']]/following-sibling::Group/Button[2]", "Other 1")]
        [DataRow("//Button[@Name='Other 1']/ancestor::Group/preceding-sibling::Group", "Row 0")]
        [DataRow("for $g in reverse(//Group) return $g/Button[2]", "Other 1|Other 0")]
        [DataRow("//Group//Button[starts-with(@Name,'Other')]", "Other 0|Other 1")]
        #endregion
        public void ResolveOrderedElementsTest(string expression, string expected)
        {
            // Arrange: separate UIA wrappers can still refer to the same provider element.
            var automation = new CUIAutomation8();
            var root = automation.ElementFromHandle(s_fixture.Handle);
            var resolver = new XPathResolver();

            // Act: verify both lookup entry points against a new projection each time.
            var matches = resolver.FindElements(root, expression);
            var first = resolver.FindElement(root, expression);

            // Assert: actual UIA reads prove the selected nodes survived conversion to live references.
            var labels = string.Join("|", matches.Select(element => element.CurrentName));

            Assert.AreEqual(expected, labels);
            Assert.IsNotNull(first);

            // Assert: compare native identity because two buttons carry the same label.
            var sameElement = automation.CompareElements(first, matches[0]);

            Assert.AreNotEqual(0, sameElement);

            // Assert: every bound result retains native identity, sequence position and repetition.
            var window = resolver.Attach(root);
            var scoped = window.FindElements(expression);

            Assert.HasCount(matches.Count, scoped);
            var boundFirst = window.FindElement(expression).NativeElement;

            Assert.AreNotEqual(0, automation.CompareElements(first, boundFirst));

            // Assert: the native surface returns the same sequence and the same first match.
            var native = root.FindAllByXpath(expression);
            var selected = root.FindByXpath(expression);

            Assert.HasCount(matches.Count, native);
            Assert.AreNotEqual(0, automation.CompareElements(first, selected));

            for (var index = 0; index < scoped.Count; index++)
            {
                var identity = automation.CompareElements(
                    matches[index],
                    scoped[index].NativeElement
                );

                Assert.AreNotEqual(0, identity);
                Assert.AreNotEqual(0, automation.CompareElements(matches[index], native[index]));
            }
        }

        [TestMethod(DisplayName = "Verify map and array members preserve live elements and empty sequences.")]
        public void EvaluateNestedValuesTest()
        {
            // Arrange: preserve the empty middle member between two nonempty member sequences.
            var root = new CUIAutomation8().ElementFromHandle(s_fixture.Handle);
            var resolver = new XPathResolver();
            const string Expression = "map{'items': [(//Button)[2], (), //Button[2]]}";

            // Act: extract the map value through the public CLR result contract.
            var result = resolver.Evaluate(root, Expression).Single();
            var map = (Dictionary<object, object[]>)result;
            var items = (object[][])map["items"].Single();

            // Assert: arrays retain member boundaries even when a member has no items.
            Assert.HasCount(3, items);
            Assert.IsEmpty(items[1]);
            Assert.HasCount(2, items[2]);

            // Assert: the returned element remains usable after the projection is discarded.
            var button = (IUIAutomationElement)items[0].Single();

            Assert.AreEqual("Other 0", button.CurrentName);

            // Assert: nested values still use native COM elements for general evaluation.
            var nested = (Dictionary<object, object[]>)resolver.Attach(root).Evaluate(Expression).Single();
            var members = (object[][])nested["items"].Single();

            Assert.IsEmpty(members[1]);
            Assert.AreEqual("Other 0", ((IUIAutomationElement)members[0].Single()).CurrentName);
        }

        [TestMethod(DisplayName = "Verify malformed and mixed locators never return a partial result.")]
        public void RejectInvalidLocatorTest()
        {
            // Arrange: compile a valid locator first to exercise cache isolation after failures.
            var root = new CUIAutomation8().ElementFromHandle(s_fixture.Handle);
            var resolver = new XPathResolver(new XPathResolverOptions { EnableDiagnostics = true });
            const string Valid = "//Button[@Name='Save']";

            Assert.HasCount(2, resolver.FindElements(root, Valid));

            // Act and Assert: lexical and result-type errors never degrade into a broader match.
            Assert.ThrowsExactly<FormatException>(
                action: () => resolver.FindElement(root, "//Button[(: open")
            );

            Assert.ThrowsExactly<FormatException>(
                action: () => resolver.FindElement(root, "//Button[@PartialName]")
            );

            Assert.ThrowsExactly<InvalidOperationException>(
                action: () => resolver.FindElement(root, "(//Button, 42)")
            );

            // Assert: the previous valid locator still reuses its plan and returns fresh live results.
            var matches = resolver.FindElements(root, Valid);

            Assert.HasCount(2, matches);
            Assert.IsTrue(resolver.LastDiagnostics!.CacheHit);
        }

        [TestMethod(DisplayName = "Verify live driver extensions select the expected controls.")]
        #region *** Data Set ***
        [DataRow("//button[@name='Save']", 2)]
        [DataRow("//Edit[@Value.Value='Value 1']", 1)]
        [DataRow("//Edit[@ValuePattern.Value='Value 0']", 1)]
        [DataRow("//Edit[@ValueValue='Value 0']", 1)]
        [DataRow("//Edit[@Annotation.DateTime='missing']", 0)]
        [DataRow("//Button[@PartialName='ther']", 2)]
        [DataRow("//Button[@partialAutomationId=\"save\"]", 2)]
        [DataRow("//Group/ObjectModel:Button", 4)]
        [DataRow("//Group/./Button/../Edit", 2)]
        [DataRow("//Button[@Name='@PartialName=//button']", 0)]
        [DataRow("//Edit[@Name='a/b=c']", 0)]
        [DataRow("//Button[@Name='Save']/following-sibling::Edit", 2)]
        #endregion
        public void ResolveDriverLocatorTest(string expression, int expected)
        {
            // Arrange: use the default driver policy, with native shortcuts enabled.
            var root = new CUIAutomation8().ElementFromHandle(s_fixture.Handle);
            var resolver = new XPathResolver();

            // Act: require real COM results from the element-only entry point.
            var matches = resolver.FindElements(root, expression);

            // Assert: both branches contribute when their properties satisfy the locator.
            Assert.HasCount(expected, matches, expression);

            // Assert: aliases and ObjectModel locators keep their behavior on the new API.
            var scoped = resolver.Attach(root).FindElements(expression);

            Assert.HasCount(expected, scoped, expression);
            var native = root.FindAllByXpath(expression);

            Assert.HasCount(expected, native, expression);
        }
    }
}
