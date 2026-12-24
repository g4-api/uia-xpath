# Integration and dependencies

## Extend an existing UIA client

Import `Uia.Xpath` alongside `UIAutomationClient`. If you already have a window handle, attach your client’s settings to its native element once.

```csharp
var automation = new CUIAutomation8();
var options = new XPathResolverOptions { EnableDiagnostics = true };
var resolver = automation.NewResolver(options);
var window = automation.ElementFromHandle(handle);
automation.AttachResolver(window);

if (window.TryFindByXpath("//Button[@Name='Save']", out var save))
{
    Console.WriteLine(save.CurrentAutomationId);
    Console.WriteLine(resolver.LastDiagnostics?.Strategy);
}
```

An independently acquired UIA reference has no link back to its creating client. If you skip attachment, the first implicit search creates a separate driver-compatible resolver. You can pass `window.FindByXpath("//Button", resolver)` to override one search. Its new results inherit the override. A previously associated reference retains its settings.

## Migrate a wrapped search

| Existing call | Native extension |
| --- | --- |
| `new XPathResolver(automation, options)` | `automation.NewResolver(options)` installs the default |
| `driver.FindElement(xpath)` | `automation.FindByXpath(xpath)` |
| `driver.Attach(nativeWindow)` | `automation.AttachResolver(nativeWindow)` |
| `row.FindElements(xpath)` | `row.FindAllByXpath(xpath)` |
| `save.NativeElement.CurrentName` | `save.CurrentName` |
| `row.Evaluate(xpath)` | `row.EvaluateXpath(xpath)` |

All original overloads remain available. In particular, `resolver.FindElement(nativeWindow, xpath)` still returns null for an empty result. The new `FindByXpath` throws `NoSuchElementException` for that case. Use `TryFindByXpath` when absence is expected.

Keep UIA work on a client thread separate from the target UI thread. Reuse the client for compiled plans.

## Upgrade from an earlier version

No public signature was removed or changed. Check these behavior changes:

- An invalid XPath raises `InvalidSelectorException` on every API. Code that catches `SaxonApiException` needs an update.
- Every side of a union can start with `/Desktop`. Earlier versions searched below the desktop for a control named `Desktop` on the later sides and found nothing.
- Plans for desktop paths, grouped positions and parent steps changed from Full to Hybrid. Update code that compares the text from `GetExecutionPlan`.

## Adopt the resolver

1. Run `dotnet add package Uia.Xpath` in your Windows project. For source builds, reference the [library project](../src/Uia.Xpath/Uia.Xpath.csproj) and the bundled UIAutomationClient interop assembly.
2. Use the automatic default or call `automation.NewResolver(options)` for custom settings.
3. Call `automation.AttachResolver(nativeWindow)` for a session window. Use `XPathQuery` when a call needs variables, namespaces, a different view or cancellation.
4. Dispatch OCR and coordinate locators separately.
5. Convert returned UIA objects into the host's element models and assign session identifiers there.
6. Map empty results, invalid XPath, unavailable elements, timeouts and cancellation to the host's protocol responses.
7. Compare ordered runtime IDs on representative applications before switching over.

The production projects have no reference to the server's domain or session assemblies. The optional benchmark reads a prebuilt copy when available. The existing server is unchanged.

## Distribution

The bundled [interop assembly](../lib/Interop.UIAutomationClient.dll) matches the server's Windows UIAutomationClient COM wrapper. Its SHA-256 is `08BCF1A10434EEF95846B1D6811E54EB14946A6856521B8BDED84AA7D229079E`. The server and Uia.Xpath share the [Apache 2.0 license](../LICENSE).

The library uses [SaxonCS-HE 13.1.0](https://www.nuget.org/packages/SaxonCS-HE/13.1.0) for XPath 3.1 compilation, typing and evaluation. The built-in .NET XPath engine covers XPath 1.0. Saxon supplies sequences, maps, arrays and higher-order functions without a separate Java runtime.

SaxonCS-HE ships under the [Mozilla Public License 2.0](SaxonCS-HE-LICENSE.txt). Saxonica publishes its [Java source archive](https://github.com/Saxonica/Saxon-HE/tree/main/13/source). The archive contains Java source and omits the generated C# files. Retain applicable notices and source availability information when redistributing the executable.
