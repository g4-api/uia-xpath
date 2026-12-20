using System.Xml;

using Uia.Xpath.Evaluation;
using Uia.Xpath.Planning;
using Uia.Xpath.Properties;

namespace Uia.Xpath.UnitTests
{
    [TestClass]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("XPath")]
    [TestCategory("UnitTest")]
    public sealed class PropertyAliasTests
    {
        [TestMethod(DisplayName = "Verify every dotted spelling reads a unique canonical value in both axes.")]
        public void EvaluateAllAliasesTest()
        {
            // Arrange: give every property a distinct value, even for patterns absent from the live form.
            var document = new XmlDocument();
            var root = document.CreateElement("Window");
            document.AppendChild(root);

            foreach (var name in PropertyCatalog.Aliases.Values.Distinct())
            {
                // A wrong mapping must produce a different result, never an empty comparison.
                root.SetAttribute(name, name);
            }

            // Arrange: exercise mixed case and the explicit attribute axis for every supported spelling.
            var aliases = PropertyCatalog.Aliases.Where(pair => pair.Key.Contains('.')).ToArray();
            var steps = aliases.Select(pair => $"(@{pair.Key.ToLowerInvariant()}, attribute::{pair.Key})");
            var source = string.Join(", ", steps);
            var query = new XPathQuery { Expression = source, Root = null! };

            // Act: compile the complete sequence once and preserve every occurrence in XPath order.
            var plan = QueryPlanner.NewPlan(source, compatibility: true, optimize: false);
            var evaluator = new SaxonEvaluator();
            var evaluate = evaluator.NewExpression(plan.Expression, query);
            var values = evaluate(root, query.Variables);

            // Assert: both syntaxes use one projected attribute per distinct native property.
            Assert.HasCount(343, aliases);
            Assert.HasCount(138, plan.Attributes);
            Assert.HasCount(aliases.Length * 2, values);

            for (var index = 0; index < aliases.Length; index++)
            {
                // Assert: neither spelling changes the canonical identity of its selected attribute.
                var (alias, canonical) = aliases[index];
                Assert.AreEqual(canonical, values[index * 2], alias);
                Assert.AreEqual(canonical, values[index * 2 + 1], alias);
            }

            // Assert: strict mode never requests dotted properties or rewrites the expression.
            var strict = QueryPlanner.NewPlan(source, compatibility: false, optimize: false);

            Assert.IsEmpty(strict.Attributes);
            Assert.AreEqual(source, strict.Expression);
        }

        [TestMethod(DisplayName = "Verify wildcard projection contains only unique canonical properties.")]
        #region *** Data Set ***
        [DataRow("@*")]
        [DataRow("attribute::*")]
        [DataRow("attribute::node()")]
        #endregion
        public void ProjectCanonicalNamesTest(string wildcard)
        {
            // Arrange: combine both legacy spellings with a wildcard and a regular control property.
            var source = $"({wildcard}, @Name, @Legacy.Name, @LegacyIAccessiblePattern.Name)";

            // Act: inspect the exact attribute set requested from the provider.
            var plan = QueryPlanner.NewPlan(source, compatibility: true, optimize: false);
            var names = plan.Attributes.ToHashSet(StringComparer.Ordinal);

            // Assert: geometry, id and explicit provider members each appear once.
            var expected = PropertyCatalog.Properties.Count + PropertyCatalog.PatternMembers.Count + 9;

            Assert.HasCount(expected, names);
            Assert.HasCount(names.Count, plan.Attributes);
            Assert.IsTrue(names.IsSupersetOf(PropertyCatalog.Properties.Keys));
            Assert.DoesNotContain(name => name.Contains('.'), names);
        }
    }
}
