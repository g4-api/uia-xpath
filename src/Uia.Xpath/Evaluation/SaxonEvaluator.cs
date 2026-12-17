using Saxon.Api;

using System.Xml;

namespace Uia.Xpath.Evaluation
{
    /// <summary>
    /// Separates XPath compilation from UI Automation traversal and live element ownership.
    /// </summary>
    internal interface IXPathEvaluator
    {
        /// <summary>
        /// Binds static names once and accepts a different document and variable values on every call.
        /// </summary>
        Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> NewExpression(
            string expression,
            XPathQuery query
        );
    }

    /// <summary>
    /// Evaluates XPath 3.1 over an in-memory XML document with external resource loading disabled.
    /// </summary>
    internal sealed class SaxonEvaluator : IXPathEvaluator
    {
        #region *** Fields       ***

        // Compilers and selectors remain local to each operation on this processor.
        private readonly Processor _processor = new();

        #endregion

        #region *** Constructors ***

        internal SaxonEvaluator()
        {
            // Throw instead of returning null because Saxon otherwise attempts direct resolution.
            _processor.SetResourceResolver(
                _ => throw new UnauthorizedAccessException("External XPath resources are disabled."),
                false
            );
        }

        #endregion

        #region *** Methods      ***

        /// <summary>
        /// Compiles the static context once and creates a fresh selector for each dynamic context.
        /// </summary>
        public Func<XmlNode, IReadOnlyDictionary<string, object>, object[]> NewExpression(
            string expression,
            XPathQuery query
        )
        {
            // Fix the grammar even when the underlying processor supports later extensions.
            var compiler = _processor.NewXPathCompiler();
            compiler.XPathLanguageVersion = "3.1";

            // Resolve namespace prefixes while compiling the static context.
            foreach (var binding in query.Namespaces)
            {
                compiler.DeclareNamespace(binding.Key, binding.Value);
            }

            // Variable values live only for the duration of the invocation.
            foreach (var name in query.Variables.Keys)
            {
                compiler.DeclareVariable(new QName(name));
            }

            // Wrapping preserves XmlElement identity without synthetic attributes in the XPath data.
            var executable = compiler.Compile(expression);

            return (context, variables) =>
            {
                // Each selector owns its context item, so simultaneous queries cannot overwrite it.
                var builder = _processor.NewDocumentBuilder();
                var document = builder.Wrap(context.OwnerDocument!);
                var selector = executable.Load();
                selector.ContextItem = builder.Wrap(document, context);

                // Bind the current values only after loading a fresh selector for this invocation.
                foreach (var binding in variables)
                {
                    selector.SetVariable(new QName(binding.Key), XdmValue.MakeValue(binding.Value));
                }

                return ConvertSequence(selector.Evaluate());
            };
        }

        private static object[] ConvertSequence(XdmValue value)
        {
            // Preserve sequence boundaries inside maps and arrays, including empty members.
            return [.. value.GetList().Select(ConvertItem)];
        }

        private static object[][] ConvertArray(XdmArray array)
        {
            // Keep array members as distinct sequences, including zero-length sequences.
            return [.. array.AsList().Select(ConvertSequence)];
        }

        private static object ConvertItem(XdmItem item)
        {
            // Retain element references until the resolver restores the original COM objects.
            return item switch
            {
                XdmNode node when node.GetUnderlyingXmlNode() is XmlElement element => element,
                XdmNode node => node.StringValue,
                XdmAtomicValue atomic => atomic.Value,
                XdmArray array => ConvertArray(array),
                XdmMap map => map.AsDictionary().ToDictionary(
                    pair => pair.Key.Value,
                    pair => ConvertSequence(pair.Value)
                ),
                _ => item.ToString()!
            };
        }

        #endregion
    }
}
