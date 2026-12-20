# Uia.Xpath

Find live Windows UI Automation elements with XPath 3.1. The package targets `net10.0-windows`, includes the UI Automation COM types and uses SaxonCS-HE for XPath evaluation.

## Find a control

Set the window title and control names to match your application. The example expects a window called **XPath fixture** with a **Save** button in the **Row 1** group.

```csharp
using System;
using System.Linq;

using Uia.Xpath;

using UIAutomationClient;

// Start at the desktop and locate a top-level window by its accessible name.
var automation = new CUIAutomation8();
var window = automation.FindByXpath("/Window[@Name='XPath fixture']");
var row = window.FindByXpath("//Group[@Name='Row 1']");
var save = row.FindByXpath("//Button[@Name='Save']");

// The same controls support parent navigation and an explicit desktop redirect.
Console.WriteLine(save.CurrentAutomationId);
Console.WriteLine(save.FindByXpath("..").CurrentName);
Console.WriteLine(row.FindAllByXpath("//Button").Count);
Console.WriteLine(window.EvaluateXpath("count(//Button)").Single());
var desktop = save.FindByXpath("/Desktop");
```

## Choose a search scope

A search on the automation client starts at the desktop. A search on a native element starts at that control. Use `/Desktop/Window` to reach another application from any depth. Prefer a specific top-level window over a desktop-wide descendant search.

In the default compatibility mode, `row.FindAllByXpath("//Button")` searches below that row. Strict mode starts `//Button` at the enclosing document. Use `.//Button` to stay below the row in both modes.

## Query pattern properties

In compatibility mode, `window.FindAllByXpath("//Button[@Legacy.Name='Save']")` reads the legacy accessibility name.
Use `@LegacyIAccessibleName` in strict mode. You can check pattern availability with `@Invoke.IsAvailable='true'`,
filter by `@BoundingRectangle.Width` or read selections with `parse-json(@Text.Selection)`.
The [property reference](https://github.com/g4-api/uia-xpath/blob/main/docs/property-aliases.md) lists all supported aliases.

## Configure searches

The first search creates a driver-compatible resolver automatically. To configure a client, call `NewResolver` before locating controls. An explicit resolver overrides one search and follows newly returned references.

```csharp
var resolver = automation.NewResolver(new XPathResolverOptions { EnableDiagnostics = true });
var strict = new XPathResolver(automation, new XPathResolverOptions { Mode = XPathModes.Strict });
var group = automation.FindByXpath("/Desktop/Window[@Name='XPath fixture']//Group");

Console.WriteLine(group.FindAllByXpath("//Button", strict).Count);
Console.WriteLine(group.FindAllByXpath("//Button").Count);
```

The two-row fixture prints `4` and then `2`. The override leaves the group’s own settings unchanged.

UIA does not expose the creating client on a native element. For a window obtained through `ElementFromHandle` or `FindFirst`, use `automation.AttachResolver(window)` to share the client’s settings. Otherwise an unassociated control gets its own default. A managed reference keeps its existing resolver when a search returns it again.

## Handle missing controls

`FindByXpath(string)` throws `NoSuchElementException` when there is no match. Use `TryFindByXpath` for an optional control or `FindAllByXpath` for a collection. If a control disappears, reacquire it from a live ancestor or the desktop.

The original `XPathResolver` and `XPathElement` APIs remain available.

Follow the [learning path](https://github.com/g4-api/uia-xpath/tree/main/docs/learning-path) for a working Windows fixture, complete examples and troubleshooting.
