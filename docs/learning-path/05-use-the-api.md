# Module 5: Use the C# API and driver modes

[⬅ Back to overview](README.md) · [⬅ Module 4](04-compose-expressions.md)

⏱️ **About 10 minutes**

In this module, you will:

- Search from the desktop, then narrow the search to a window and a group.
- Use XPath variables to bind values safely.
- Compile a small C# program and verify its output.

---

## Step 1: Check the search boundary

Your UI Automation client starts at the desktop. The `Uia.Xpath` namespace adds search methods to the client and each native element. Find the fixture window, then call `window.FindByXpath("//Group")`. That first group becomes your **context**. The window stays the **document root** for absolute paths and ancestor searches.

To leave that window, use `group.FindByXpath("/Desktop")`. You can append a path such as `/Desktop/Window[@Name='XPath fixture']`. This works in both modes and leaves the group unchanged.

Open [ResolveContextTest in LiveTests.cs](../../tests/Uia.Xpath.IntegrationTests/LiveTests.cs) in your editor. Run just that test in PowerShell.

```powershell
$tests = 'tests/Uia.Xpath.IntegrationTests'
dotnet test $tests -c Release --no-build --filter 'FullyQualifiedName~ResolveContextTest'
```

The test starts its own fixture, verifies these results and closes that window. Your original fixture stays open.

| Expression | Compatibility | Strict |
| --- | --- | --- |
| `//Button` | Two controls below the group | Four across the document |
| `.//Button` | Two below the group | Two below the group |
| `..` from a button | Raw parent in DriverDefault | Parent in the selected tree |

**DriverDefault** follows the server’s native searches for supported locators. Explicit **Raw**, **Control** and **Content** views give the whole projection a consistent tree. Read [compatibility and views](../compatibility.md) before changing the default.

![The filtered ResolveContextTest run succeeds with one test and no failures.](images/05-context.png)

---

## Step 2: Verify a variable binding

Read `EvaluateLiveTest` in the same file. It binds a variable named `label` to **Save**, changes it to **Other 0** and evaluates the same XPath again.

```powershell
dotnet test $tests -c Release --no-build --filter 'FullyQualifiedName~EvaluateLiveTest'
```

Notice the two spellings. The expression contains `$label`, and the C# dictionary key is `"label"`. Binding the value separately keeps quotation marks, slashes and brackets in a label from changing the expression.

A cache hit means the resolver reused the compiled plan. It still queried live controls with the current binding. The test also checks that password content stays hidden and cancellation stops the lookup.

![PowerShell reports one successful test for live variable binding, plan reuse and protection checks.](images/05-bind.png)

---

## Step 3: Run the C# example against your window

Keep exactly one copy of the fixture open. Create a new temporary folder for the example. These commands leave the solution unchanged.

```powershell
$sample = Join-Path $env:TEMP ("UiaXpathGuide-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $sample
$projectFile = Join-Path $sample 'Guide.csproj'
$programFile = Join-Path $sample 'Program.cs'
```

Create **Guide.csproj** with the following PowerShell block. Run it from the solution root so `$PWD` expands to the correct folder. The first reference supplies the resolver. The second exposes the UIA COM interfaces used by your program.

```powershell
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="$PWD\src\Uia.Xpath\Uia.Xpath.csproj" />
    <Reference Include="Interop.UIAutomationClient" HintPath="$PWD\lib\Interop.UIAutomationClient.dll" />
  </ItemGroup>
</Project>
"@ | Set-Content -Encoding utf8 $projectFile
New-Item -ItemType File -Path $programFile
notepad.exe $programFile
```

Paste this entire example into **Program.cs**. Save with **Ctrl+S** and return to PowerShell. The first half compares the modes. The second uses the same compiled query with two different inputs.

```csharp
using Uia.Xpath;

using UIAutomationClient;

// Locate the same window in both modes without a process handle.
const string WindowPath = "/Desktop/Window[@Name='XPath fixture']";
var automation = new CUIAutomation8();
var driver = automation.NewResolver(new XPathResolverOptions { EnableDiagnostics = true });
var strict = new XPathResolver(automation, new XPathResolverOptions { Mode = XPathModes.Strict });
var window = automation.FindByXpath(WindowPath);
var group = window.FindByXpath("//Group");

// Compare the same expression under two scoping policies.
Console.WriteLine($"Compatibility = {group.FindAllByXpath("//Button").Count}");
Console.WriteLine($"Strict = {group.FindAllByXpath("//Button", strict).Count}");

// Keep user input separate from the expression, including quotes and slashes.
var labels = new Dictionary<string, object> { ["label"] = "Save" };
var lookup = new XPathQuery
{
    Root = window,
    Expression = "//Button[@Name=$label]",
    Variables = labels
};

// Reuse the compiled expression while reading a fresh set of live controls.
var saves = driver.FindElements(lookup);
Console.WriteLine($"Save buttons = {saves.Count}");

labels["label"] = "Other 0";

var other = driver.FindElement(lookup);
Console.WriteLine($"Second lookup = {other?.CurrentName}");
Console.WriteLine($"Cache hit = {driver.LastDiagnostics?.CacheHit}");

// General evaluation accepts a number as the final result.
var count = window.EvaluateXpath("count(//Button)").Single();
Console.WriteLine($"All buttons = {count}");
```

Run the project and compare the six lines below.

```powershell
dotnet run --project $sample -c Release
```

The first search uses the resolver you installed with `NewResolver`. The group inherits it. Passing `strict` changes that call and any newly returned references. Try the first call again to confirm the group still sees two buttons.

`FindByXpath` returns an `IUIAutomationElement` or throws `NoSuchElementException`. Read `group.CurrentName` to see its native UIA name. For optional controls, use `group.TryFindByXpath("//Button", out var button)`. The advanced `XPathQuery` overload accepts bindings and returns a native element or null. To repeat the example with a different label, change the dictionary value and run the project again.

> **💡 Tip:** If a control disappears between lookup and use, reacquire it from the current window. The resolver returns live references, so a provider can invalidate them.

![The C# program prints 2 in compatibility mode, 4 in strict mode, 2 Save buttons, Other 0, a cache hit and 4 total buttons.](images/05-sample.png)

---

## ✔ Check your work

- [ ] Both filtered integration tests passed.
- [ ] The same expression returned two buttons in Compatibility and four in Strict.
- [ ] Changing the binding selected Other 0 and reported a cache hit.

---

**Next up** 👉 [Module 6: Test, diagnose and benchmark](06-test-and-measure.md).
