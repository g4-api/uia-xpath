# Uia.Xpath

Find live Windows UI Automation elements with XPath 3.1. The package targets `net10.0-windows`, includes the UI Automation COM types and uses SaxonCS-HE for XPath evaluation.

## Find a control

Set the window title and control names to match your application. The example expects a window called **XPath fixture** with a **Save** button in the **Row 1** group.

```csharp
using System;
using System.Linq;

using Uia.Xpath;

// Start at the desktop and locate a top-level window by its accessible name.
var driver = new XPathResolver();
var window = driver.FindElement("/Window[@Name='XPath fixture']");
var row = window.FindElement("//Group[@Name='Row 1']");
var save = row.FindElement("//Button[@Name='Save']");

// The same controls support parent navigation and an explicit desktop redirect.
Console.WriteLine(save.NativeElement.CurrentAutomationId);
Console.WriteLine(save.FindElement("..").NativeElement.CurrentName);
Console.WriteLine(row.FindElements("//Button").Count);
Console.WriteLine(window.Evaluate("count(//Button)").Single());
var desktop = save.FindElement("/Desktop");
```

## Choose a search scope

The resolver starts at the desktop. Each `XPathElement` searches from its own control. Use `/Desktop/Window` to reach another application from any depth. Prefer a specific top-level window over a desktop-wide descendant search.

In the default compatibility mode, `row.FindElements("//Button")` searches below that row. Strict mode starts `//Button` at the enclosing document. Use `.//Button` to stay below the row in both modes.

## Handle missing controls

`FindElement(string)` throws `NoSuchElementException` when there is no match. Use `TryFindElement` for an optional control or `FindElements` for a collection. If a control disappears, reacquire it from a live ancestor or the desktop.

Hosts that already use UI Automation can call `new XPathResolver(automation).Attach(nativeWindow)`. The original native overloads remain available.

Follow the [learning path](https://github.com/g4-api/uia-xpath/tree/main/docs/learning-path) for a working Windows fixture, complete examples and troubleshooting.
