# Integration and dependencies

## Upgrade from the native API

Existing calls such as `resolver.FindElement(nativeWindow, xpath)` retain their native return types and empty-result behavior. The explicit `/Desktop` prefix now reaches the automation desktop in strict mode too. Use the following pattern when your application already owns an automation client and a live window.

```csharp
var driver = new XPathResolver(automation);
var window = driver.Attach(nativeWindow);

if (window.TryFindElement("//Button[@Name='Save']", out var save))
{
    Console.WriteLine(save.NativeElement.CurrentAutomationId);
}
```

Keep the automation client alive while its contexts are in use. Run UIA work on a client thread separate from the target UI thread. Reuse the resolver on that thread for compiled plans. No process-wide registry holds application windows.

## Adopt the resolver

1. Run `dotnet add package Uia.Xpath` in your Windows project. For source builds, reference the [library project](../src/Uia.Xpath/Uia.Xpath.csproj) and the bundled UIAutomationClient interop assembly.
2. Create a resolver for each configuration and reuse it across queries.
3. Call `driver.Attach(nativeWindow)` for a session window. Use `XPathQuery` when a call needs variables, namespaces, a different view or cancellation.
4. Dispatch OCR and coordinate locators separately.
5. Convert returned UIA objects into the host's element models and assign session identifiers there.
6. Map empty results, invalid XPath, unavailable elements, timeouts and cancellation to the host's protocol responses.
7. Compare ordered runtime IDs on representative applications before switching over.

The production projects have no reference to the server's domain or session assemblies. The optional benchmark reads a prebuilt copy when available. The existing server is unchanged.

## Distribution

The bundled [interop assembly](../lib/Interop.UIAutomationClient.dll) matches the server's Windows UIAutomationClient COM wrapper. Its SHA-256 is `08BCF1A10434EEF95846B1D6811E54EB14946A6856521B8BDED84AA7D229079E`. The server and Uia.Xpath share the [Apache 2.0 license](../LICENSE).

The library uses [SaxonCS-HE 13.1.0](https://www.nuget.org/packages/SaxonCS-HE/13.1.0) for XPath 3.1 compilation, typing and evaluation. The built-in .NET XPath engine covers XPath 1.0. Saxon supplies sequences, maps, arrays and higher-order functions without a separate Java runtime.

SaxonCS-HE ships under the [Mozilla Public License 2.0](SaxonCS-HE-LICENSE.txt). Saxonica publishes its [Java source archive](https://github.com/Saxonica/Saxon-HE/tree/main/13/source). The archive contains Java source and omits the generated C# files. Retain applicable notices and source availability information when redistributing the executable.
