using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml;

using Uia.Xpath.Planning;
using Uia.Xpath.Projection;

using UIAutomationClient;

namespace Uia.Xpath.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("XPath")]
[TestCategory("UnitTest")]
public sealed class PatternReaderTests
{
    [TestMethod(DisplayName = "Verify a property-only query requests no unrelated pattern or element text.")]
    #region *** Data Set ***
    [DataRow("//Edit/@Text.DocumentRange")]
    [DataRow("//Button[@Invoke.IsAvailable='true']")]
    [DataRow("@BoundingRectangle.Width")]
    [DataRow("//ProgressBar[@RangeValue.Value > 50]")]
    [DataRow("attribute::ClickablePointX")]
    #endregion
    public void RequestOnlyNamedPropertyTest(string expression)
    {
        // Arrange: full XPath evaluation can still omit the implicit text node for simple property reads.
        var plan = QueryPlanner.NewPlan(expression, compatibility: true, optimize: false);

        // Assert: include only the single canonical property and skip fallback text probes.
        Assert.HasCount(1, plan.Attributes);
        Assert.IsFalse(plan.IncludeText);
    }

    [TestMethod(DisplayName = "Verify clickable coordinates share one probe and never invent a missing point.")]
    #region *** Data Set ***
    [DataRow(0)]
    [DataRow(1)]
    #endregion
    public void ReadClickablePointTest(int available)
    {
        // Arrange: a negative X coordinate is valid on a monitor left of the primary screen.
        var calls = 0;
        var provider = ProviderProxy.NewProvider<IUIAutomationElement>((method, args) =>
        {
            // Arrange: count the probes so the test can prove that both coordinates share one.
            if (method == "GetClickablePoint")
            {
                calls++;
                args[0] = new tagPOINT
                {
                    x = -80,
                    y = 0
                };

                // Arrange: the flag decides whether the point counts as present.
                return available;
            }

            // Arrange: every other call reads the button's cached type or password state.
            return method == "get_CachedIsPassword"
                ? 0
                : UIA_ControlTypeIds.UIA_ButtonControlTypeId;
        });

        // Act: request both axes in a single projection using the production reader.
        const string Source = "(@ClickablePoint.X, @ClickablePoint.Y)";
        var plan = QueryPlanner.NewPlan(Source, compatibility: true, optimize: false);
        var reader = new ElementReader(new ElementReader.ReaderOptions
        {
            CheckLimits = () => { },
            Diagnostics = new XPathDiagnostics(),
            Plan = plan,
            ResolverOptions = new XPathResolverOptions()
        });

        var node = reader.ReadElement(new XmlDocument(), provider);

        // Assert: the success flag distinguishes zero from an unavailable coordinate.
        var expectedX = available == 0
            ? ""
            : "-80";
        var expectedY = available == 0
            ? ""
            : "0";

        Assert.AreEqual(1, calls);
        Assert.AreEqual(expectedX, node.GetAttribute("ClickablePointX"));
        Assert.AreEqual(expectedY, node.GetAttribute("ClickablePointY"));
    }

    [TestMethod(DisplayName = "Verify text child ranges respect their containing document's password flag.")]
    #region *** Data Set ***
    [DataRow(0, "child")]
    [DataRow(1, null)]
    #endregion
    public void ReadChildRangeTest(int password, string? expected)
    {
        // Arrange: the enclosing control and child reference are separate UIA elements.
        int[] runtimeId =
        [
            42,
            19
        ];

        var parent = ProviderProxy.NewProvider<IUIAutomationElement>((method, _) => method switch
        {
            "get_CurrentIsPassword" => password,
            "GetRuntimeId" => runtimeId,
            _ => throw new InvalidOperationException(method)
        });

        // Arrange: unexpected access to the protected range fails even if the result is later discarded.
        var child = ProviderProxy.NewProvider<IUIAutomationTextChildPattern>((method, _) => method switch
        {
            "get_TextContainer" => parent,
            "get_TextRange" when password == 0 => NewRange("child"),
            _ => throw new InvalidOperationException(method)
        });

        // Act: use the same text child provider for metadata and the protected range.
        var reader = NewReader(child);
        var text = reader.Read("TextChildTextRange");
        var container = reader.Read("TextChildTextContainer");

        // Assert: a runtime identifier contains no document content.
        Assert.AreEqual(expected, text);
        Assert.AreEqual("[42,19]", container);
    }

    [TestMethod(DisplayName = "Verify ordered range JSON, empty selections and combined collection limits.")]
    public void ReadRangeCollectionTest()
    {
        // Arrange: exercise quoting, line breaks and an empty range in one provider sequence.
        string[] values =
        [
            "a\"",
            "",
            "b\n"
        ];

        var ranges = ProviderProxy.NewProvider<IUIAutomationTextRangeArray>((method, args) => method switch
        {
            "get_Length" => values.Length,
            "GetElement" => NewRange(values[(int)args[0]!]),
            _ => throw new InvalidOperationException(method)
        });

        // Arrange: return the same collection for both provider methods.
        var pattern = ProviderProxy.NewProvider<IUIAutomationTextPattern>((_, _) => ranges);
        var reader = NewReader(pattern);

        // Act: validate the array shape after a JSON round trip.
        var selection = JsonSerializer.Deserialize<string[]>(reader.Read("TextSelection")!);
        var visible = JsonSerializer.Deserialize<string[]>(reader.Read("TextVisibleRanges")!);

        // Assert: no member is flattened or discarded, including the zero-length selection.
        Assert.AreSequenceEqual(values, selection);
        Assert.AreSequenceEqual(values, visible);

        // Assert: neither an oversize collection nor a combined length overflow returns partial JSON.
        var shortText = NewReader(pattern, new XPathResolverOptions { MaximumTextLength = 3 });
        var fewItems = NewReader(pattern, new XPathResolverOptions { MaximumPatternItems = 2 });

        Assert.ThrowsExactly<InvalidOperationException>(() => shortText.Read("TextSelection"));
        Assert.ThrowsExactly<InvalidOperationException>(() => fewItems.Read("TextVisibleRanges"));
    }

    [TestMethod(DisplayName = "Verify caret state and composition ranges use their matching providers.")]
    public void ReadEditingPatternsTest()
    {
        // Arrange: a collapsed caret is active even when it has no selected text.
        var calls = 0;
        var caret = ProviderProxy.NewProvider<IUIAutomationTextPattern2>((method, args) =>
        {
            Assert.AreEqual("GetCaretRange", method);
            calls++;
            args[0] = 1;

            // Arrange: an empty range still marks a present caret.
            return NewRange("");
        });

        // Arrange: composition and conversion target must remain independently addressable.
        var edit = ProviderProxy.NewProvider<IUIAutomationTextEditPattern>((method, _) => method switch
        {
            "GetActiveComposition" => NewRange("composition"),
            "GetConversionTarget" => NewRange("target"),
            _ => throw new InvalidOperationException(method)
        });

        // Act: request both halves of one caret observation.
        var reader = NewReader(caret);
        var active = reader.Read("Text2IsCaretActive");
        var text = reader.Read("Text2CaretRange");

        // Assert: a single COM read supplies the pair and the edit properties remain distinct.
        Assert.AreEqual("true", active);
        Assert.AreEqual("", text);
        Assert.AreEqual(1, calls);
        var editing = NewReader(edit);

        Assert.AreEqual("composition", editing.Read("TextEditActiveComposition"));
        Assert.AreEqual("target", editing.Read("TextEditConversionTarget"));
    }

    [TestMethod(DisplayName = "Verify style arrays preserve localized duplicate keys and release native storage.")]
    public void ReadStyleArrayTest()
    {
        // Arrange: emulate the SDK's ExtendedProperty** contract with two pairs of owned BSTRs.
        var styles = ProviderProxy.NewProvider<IUIAutomationStylesPattern>((method, args) =>
        {
            Assert.AreEqual("GetCurrentExtendedPropertiesAsArray", method);

            // Arrange: repeat the localized name so a dictionary conversion loses an entry.
            string[] fields =
            [
                "שם",
                "a\"",
                "שם",
                "b"
            ];
            var block = Marshal.AllocCoTaskMem(fields.Length * IntPtr.Size);

            // Arrange: fill the array with name and value pairs in provider order.
            for (var index = 0; index < fields.Length; index++)
            {
                // Transfer both the strings and their outer array to the production cleanup path.
                var address = Marshal.StringToBSTR(fields[index]);
                Marshal.WriteIntPtr(block, index * IntPtr.Size, address);
            }

            // Arrange: publish the array address and the entry count through the output arguments.
            Marshal.WriteIntPtr((IntPtr)args[0]!, block);
            args[1] = 2;

            // Arrange: the native method returns nothing. Its results are the output arguments.
            return null;
        });

        // Act: parse the structured property without splitting localized display strings.
        var reader = NewReader(styles);
        var json = reader.Read("StylesExtendedPropertiesAsArray");
        using var entries = JsonDocument.Parse(json!);

        // Assert: the two entries have the same name but distinct values in source order.
        var array = entries.RootElement;
        Assert.AreEqual(2, array.GetArrayLength());
        Assert.AreEqual("שם", array[0].GetProperty("Name").GetString());
        Assert.AreEqual("a\"", array[0].GetProperty("Value").GetString());
        Assert.AreEqual("שם", array[1].GetProperty("Name").GetString());
        Assert.AreEqual("b", array[1].GetProperty("Value").GetString());

        // Assert: failure after the provider allocates its output also exercises cleanup.
        var options = new XPathResolverOptions { MaximumPatternItems = 1 };
        var limited = NewReader(styles, options);

        Assert.ThrowsExactly<InvalidOperationException>(() => limited.Read("StylesExtendedPropertiesAsArray"));
    }

    [TestMethod(DisplayName = "Verify collection cancellation interrupts a provider sequence before the next range.")]
    public void CancelRangeCollectionTest()
    {
        // Arrange: request cancellation while the first provider range is being read.
        using var source = new CancellationTokenSource();
        var first = ProviderProxy.NewProvider<IUIAutomationTextRange>((_, _) =>
        {
            source.Cancel();

            // Arrange: the first range still succeeds after the cancellation request.
            return "first";
        });

        // Arrange: any request for the second element indicates a missed cancellation check.
        var ranges = ProviderProxy.NewProvider<IUIAutomationTextRangeArray>((method, args) => method switch
        {
            "get_Length" => 2,
            "GetElement" when (int)args[0]! == 0 => first,
            _ => throw new InvalidOperationException(method)
        });

        var text = ProviderProxy.NewProvider<IUIAutomationTextPattern>((_, _) => ranges);
        var element = ProviderProxy.NewProvider<IUIAutomationElement>((_, _) => text);

        // Act: forward the query cancellation token through the real collection reader.
        var reader = new PatternReader(
            element,
            new XPathResolverOptions(),
            source.Token.ThrowIfCancellationRequested
        );

        // Assert: the partial list cannot be returned as a successful selection.
        Assert.ThrowsExactly<OperationCanceledException>(() => reader.Read("TextSelection"));
    }

    private static PatternReader NewReader(object pattern)
    {
        // Use the published limits when a test does not check them.
        return NewReader(pattern, new XPathResolverOptions());
    }

    private static PatternReader NewReader(object pattern, XPathResolverOptions options)
    {
        // One provider per test keeps all calls deterministic without requiring a desktop.
        var element = ProviderProxy.NewProvider<IUIAutomationElement>((_, _) => pattern);

        // The empty limit check keeps deadlines out of these tests.
        return new PatternReader(element, options, () => { });
    }

    private static IUIAutomationTextRange NewRange(string value)
    {
        // Respect the caller's maximum just as the native GetText operation does.
        return ProviderProxy.NewProvider<IUIAutomationTextRange>((method, args) =>
        {
            // Any other call means the reader used an unexpected range member.
            Assert.AreEqual("GetText", method);
            var length = Math.Min(value.Length, (int)args[0]!);

            // Return only the requested prefix, as a real provider does.
            return value[..length];
        });
    }
}
