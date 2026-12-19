# Uia.Xpath

Search live Windows UI Automation (UIA) trees with XPath 3.1. The standalone .NET 10 library returns chainable controls with access to their live COM elements. The console supports interactive queries and execution diagnostics.

**New to Uia.Xpath?** Follow the [six-module learning path](docs/learning-path/README.md) to find the right **Save** button in a two-row Windows form, run a C# example and compare query strategies. Each step includes a screenshot and an expected result.

## Install

Use a Windows project targeting `net10.0-windows`. The package includes the UI Automation COM interop assembly and restores SaxonCS-HE as a dependency.

```powershell
dotnet add package Uia.Xpath
```

## Build and run

1. Use Windows with an interactive desktop, the .NET 10 SDK and Windows Desktop runtime.
2. Build and test from the solution directory.

```powershell
dotnet restore
dotnet build -c Release
dotnet test -c Release --no-build
```

3. Open Notepad and run a query.

```powershell
dotnet run -c Release --project src/Uia.Xpath.Console -- --process notepad --xpath "//Button"
dotnet run -c Release --project src/Uia.Xpath.Console -- --process notepad --xpath "count(//Button)" --evaluate
dotnet run -c Release --project src/Uia.Xpath.Console -- --process notepad --xpath "//Button[last()]" --explain
```

Omit `--xpath` for an interactive session. A blank line exits. Use `--full` to disable planner shortcuts, `--strict` for standard XPath scope, or `--view Raw`, `--view Control` or `--view Content` for an explicit view. Omitting the process selects the desktop. Prefer a window root to avoid expensive system-wide searches.

## Use the library

Open the two-row window from [Module 1](docs/learning-path/01-build-and-launch.md). Run this example in a separate console application.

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

The output is `save1`, `Row 1`, `2` and `4`. The resolver and every returned control implement `IXPathSearchContext`. You can pass either to the same search method. Use `TryFindElement` when an empty result is expected.

A leading `/Desktop` starts a fresh search at the automation root, even from a closed window. Prefer `/Window` for desktop child windows in compatibility mode and `/Desktop/Window` in either mode. See [scope rules](docs/compatibility.md) and [return types](docs/xpath-reference.md).

## Guides

| Topic | Guide |
| --- | --- |
| Planning and resource limits | [Architecture](docs/architecture.md) |
| Expressions and results | [XPath reference](docs/xpath-reference.md) |
| Tree views and aliases | [Compatibility](docs/compatibility.md) |
| Integration and licenses | [Migration](docs/migration.md) |
| Timings and correctness | [Performance](docs/performance.md) |
| 105 live XPath examples with expected results | [Live cases](docs/live-cases.md) |
| Test coverage | [Validation](docs/validation.md) |
