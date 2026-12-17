using System.Xml;

using Uia.Xpath.Evaluation;
using Uia.Xpath.Planning;

namespace Uia.Xpath.UnitTests
{
    [TestClass]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("XPath")]
    [TestCategory("UnitTest")]
    public sealed class EvaluationTests
    {
        [TestMethod(DisplayName = "Verify XPath 3.1 results against the fixed two-branch tree.")]
        #region *** Data Set ***
        [DataRow("count(//Button[1])", "2")]
        [DataRow("count((//Button)[1])", "1")]
        [DataRow("count(//Button[position() mod 2 = 0])", "1")]
        [DataRow("count(//Button[not(@Name='A')])", "2")]
        [DataRow("count(//Pane[Button[@Name='C']])", "1")]
        [DataRow("count(//Button | //Button)", "3")]
        [DataRow("count(//Button except (//Button)[1])", "2")]
        [DataRow("count(//Button intersect //Pane[1]/Button)", "2")]
        [DataRow("string((//Button)[last()]/preceding::Button[1]/@Name)", "B")]
        [DataRow("string((//Button)[1]/following::Button[1]/@Name)", "B")]
        [DataRow("string((//Button)[1]/following-sibling::Button/@Name)", "B")]
        [DataRow("string((//Button)[2]/preceding-sibling::Button/@Name)", "A")]
        [DataRow("count(//Button/ancestor::Window)", "1")]
        [DataRow("count(//Button/ancestor-or-self::*)", "6")]
        [DataRow("count(//Button/parent::Pane)", "2")]
        [DataRow("count(//Pane/child::Button)", "3")]
        [DataRow("count(//Pane/descendant::Button)", "3")]
        [DataRow("count(//Pane/descendant-or-self::*)", "5")]
        [DataRow("count(//Button/self::Button)", "3")]
        [DataRow("count(//Button/attribute::Name)", "3")]
        [DataRow("count(self::Window/namespace::*)", "1")]
        [DataRow("count(//Button[matches(@Name, '^[AB]$')])", "2")]
        [DataRow("count(//Button[ends-with(lower-case(@Name),'c')])", "1")]
        [DataRow("normalize-space((//Button)[1]/text())", "First")]
        [DataRow("string-join(for $b in //Button return $b/@Name, ',')", "A,B,C")]
        [DataRow("some $b in //Button satisfies $b/@Name='B'", "True")]
        [DataRow("//Button => count()", "3")]
        [DataRow("map{'values': [1,2,3]}?values?2", "2")]
        [DataRow("fold-left((1,2,3), 0, function($a,$b){$a+$b})", "6")]
        [DataRow("string-join((1 to 3) ! string(.),'-')", "1-2-3")]
        [DataRow("count(//Button[@Name='A' or @Name='B' and false()])", "1")]
        [DataRow("count(//Button[(: nested (: comment :) :) @Name='A'])", "1")]
        [DataRow("string('a/b=c''d')", "a/b=c'd")]
        #endregion
        public void EvaluateTreeTest(string expression, string expected)
        {
            // Arrange: a deterministic tree makes XPath semantics independent of the desktop locale.
            const string Markup = "<Window><Pane><Button Name='A'> First </Button><Button Name='B'/></Pane>" +
                "<Pane><Button Name='C'/></Pane></Window>";

            var tree = new XmlDocument();
            tree.LoadXml(Markup);

            // Arrange: compilation needs only static bindings, so no live UIA root is requested.
            var query = new XPathQuery { Root = null!, Expression = expression };
            var evaluator = new SaxonEvaluator();

            // Act: exercise both the standard grammar and the driver's lexical transformations.
            foreach (var compatible in new[] { false, true })
            {
                var plan = QueryPlanner.NewPlan(expression, compatible, false);
                var evaluate = evaluator.NewExpression(plan.Expression, query);
                var result = evaluate(tree.DocumentElement!, query.Variables);

                // Assert: every expression has exactly one scalar result.
                var actual = result.Single().ToString();

                Assert.AreEqual(expected, actual, plan.Expression);
            }
        }

        [TestMethod(DisplayName = "Verify resource functions are blocked before evaluation.")]
        #region *** Data Set ***
        [DataRow("doc('file:///not-read')")]
        [DataRow("fn:unparsed-text (: hidden :) ('https://example.invalid')")]
        [DataRow("Q{http://www.w3.org/2005/xpath-functions}collection()")]
        [DataRow("function-lookup#2")]
        [DataRow("environment-variable('PATH')")]
        [DataRow("parse-xml('<a/>')")]
        [DataRow("json-doc('x')")]
        #endregion
        public void RejectResourceTest(string expression)
        {
            // Act and Assert: rejection precedes compilation and provider access.
            Assert.ThrowsExactly<UnauthorizedAccessException>(
                action: () => QueryPlanner.NewPlan(expression, false, false)
            );
        }
    }
}
