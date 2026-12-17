# Uia.Xpath

Find live Windows UI Automation elements with XPath 3.1. The package targets `net10.0-windows`, includes the UI Automation COM types and uses SaxonCS-HE for XPath evaluation.

## Find a button

Open Notepad in your Windows session. Run this example from a console application on a separate thread from the target window.

```csharp
using System;
using System.Diagnostics;
using System.Linq;

using Uia.Xpath;

using UIAutomationClient;

using var target = Process.GetProcessesByName("notepad")
    .First(process => process.MainWindowHandle != IntPtr.Zero);

// Limit the search to the selected window.
var automation = new CUIAutomation8();
var window = automation.ElementFromHandle(target.MainWindowHandle);
var resolver = new XPathResolver();

// Read a live control and evaluate a scalar against the same window.
var first = resolver.FindElement(window, "(//Button)[1]");
Console.WriteLine(first?.CurrentName ?? "No button found");
Console.WriteLine(resolver.Evaluate(window, "count(//Button)").Single());
```

## Choose a search scope

Use `FindElements` for ordered live controls and `Evaluate` for values such as names, counts and sequences. The default mode follows the UIA driver’s locator conventions. Set `XPathResolverOptions.Mode` to `XPathModes.Strict` for standard XPath scope when the context differs from the root.

Keep the root as narrow as possible. Windows providers can expose different trees and a live element can disappear when the application closes or redraws its controls.
