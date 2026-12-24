# XPath reference

## Examples

| Expression | Result |
| --- | --- |
| `//Button[1]` | First button under each parent |
| `(//Button)[1]` | First button across all parents |
| `//Button[position() mod 2 = 0]` | Even positions under each parent |
| `//Edit/ancestor::Window[1]` | Nearest enclosing window for each edit |
| `//Text[@Name='User']/following-sibling::Edit[1]` | Next edit sibling after each matching label |
| `//Group[.//Edit and not(.//Button)]` | Groups with edits and no buttons |
| `//Button[matches(lower-case(@Name),'^save')]` | Buttons whose names start with Save regardless of case |
| `//Button except //Button[@IsEnabled='false']` | Buttons excluding explicitly disabled ones |
| `for $b in //Button return upper-case($b/@Name)` | Uppercase labels |
| `map{'buttons': array { //Button }}` | Map containing an array of live buttons |

## Desktop paths

A leading `/Desktop` starts at the desktop from any element. Name the window in the next step so the search opens only that window.

| Expression | Result |
| --- | --- |
| `/Desktop/Window[@Name='App']/Group[2]/Button[1]` | First button in the second group of that window |
| `/Desktop/Window[@Name='App']//Button[@Name='Save']/..` | Parent of each **Save** button |
| `/Desktop/Window[@Name='App']//Button[@Name='Save']/../Edit` | Edits next to a **Save** button |
| `(/Desktop/Window[@Name='App']//Button)[2]` | Second button across the whole window |
| `/Desktop/Window[@Name='A']/Edit \| /Desktop/Window[@Name='B']/Edit` | Edits of two windows in desktop order |

See [desktop path timings](performance.md#desktop-paths) and [when a path reads more](architecture.md#strategies).

## Pattern properties

Use `//Button[@Legacy.Name='Save']` to search by the legacy accessibility name in compatibility mode.
The same expression in strict mode uses `//Button[@LegacyIAccessibleName='Save']`.
Use `//Edit[@Text.IsAvailable='true' and contains(@Text.DocumentRange, 'Invoice')]` for document text.
Use `//Button[@BoundingRectangle.Width > 80 and @ClickablePoint.X]` to require a wide button with a clickable point.
See the [pattern property reference](property-aliases.md) for all canonical names and dotted aliases.

## Result contract

Import `Uia.Xpath` to enable these methods on `IUIAutomation` (including `CUIAutomation8`) and `IUIAutomationElement`.

| Extension | Result |
| --- | --- |
| `FindByXpath(xpath)` | First native `IUIAutomationElement`, or `NoSuchElementException` |
| `FindAllByXpath(xpath)` | Ordered `IReadOnlyList<IUIAutomationElement>`, possibly empty |
| `TryFindByXpath(xpath, out match)` | False and null only for an empty result |
| `EvaluateXpath(xpath)` | Native controls or values, including maps and arrays |

Each method also accepts a resolver immediately after the XPath, as in `row.TryFindByXpath(xpath, strict, out var match)`. A null override uses the default. See [resolver inheritance](architecture.md#search-contexts) for reused references and [migration](migration.md) for native acquisition.

### Original API

Both `XPathResolver` and `XPathElement` implement `IXPathSearchContext`.

| Call | Result |
| --- | --- |
| `FindElement(xpath)` | First `XPathElement`, or `NoSuchElementException` |
| `FindElements(xpath)` | Ordered collection of chainable elements, possibly empty |
| `TryFindElement(xpath, out element)` | False and null only for an empty result |
| `Evaluate(xpath)` | Sequence of native UIA elements or values |
| `GetExecutionPlan(xpath)` | Strategy, reason and normalized XPath |

An invalid expression or a locator selecting values raises `InvalidSelectorException` on the XPath-only search API. A lost UIA reference raises `StaleElementReferenceException`. The optional lookup propagates these errors. Resource restrictions and timeouts also propagate.

The original `FindElement(nativeRoot, xpath)` and `FindElement(query)` return a native element or null. They also raise `InvalidSelectorException` when the XPath compiler rejects an expression. XPath paths and unions apply standard ordering and duplicate rules. Explicit sequences preserve repetitions.

`EvaluateXpath` and `Evaluate` return an outer sequence of CLR objects. Elements become live UIA references. Other XML nodes return their string values. Atomic values use Saxon's CLR conversion. Maps become dictionaries with sequence values. Arrays become arrays of member sequences. Standalone function items are rendered as text. Higher-order calls run inside Saxon.

## Variables and namespaces

Bind dynamic data instead of interpolating it into a locator.

```csharp
var driver = automation.NewResolver();
var query = new XPathQuery
{
    Root = window,
    Context = group,
    Expression = ".//Button[@Name=$label]",
    Variables = new Dictionary<string, object> { ["label"] = "Save" },
    Namespaces = new Dictionary<string, string> { ["f"] = "http://www.w3.org/2005/xpath-functions" }
};
var matches = driver.FindElements(query);
```

Use simple unprefixed variable names. The context must belong to the configured tree. Keep bindings stable during execution.

## Data model

The document has the supplied UIA root as its document element. Control names become tags. Properties become untyped XML attributes. Boolean values use lowercase strings. Unsupported properties are absent. Numeric comparisons can use explicit casts such as `xs:integer(@Width) gt 100`.

The reader uses UIA value, text, second-generation text, text-edit and text-child patterns in that order, then the accessible name. Nonempty content becomes a direct text child. Element string values include descendant text. Password controls omit text and value properties. Accessible names and other metadata can still be sensitive.

The projection has no application-defined XML namespaces, comments or processing instructions. Those XPath tests can validly select an empty sequence. The evaluator supports the non-schema-aware language available in SaxonCS-HE, subject to the [resource restrictions](architecture.md).
