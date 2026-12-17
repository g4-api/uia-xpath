# Module 5: Use the C# API and driver modes

[⬅ Back to overview](README.md) · [⬅ Module 4](04-compose-expressions.md)

⏱️ **About 10 minutes**

In this module, you will:

- Pass separate root and context elements to the resolver.
- Use XPath variables to bind values safely.
- Compile a small C# program and verify its output.

---

## Step 1: Check the search boundary

The **root** defines the document. The **context** is the element where a relative expression starts. For this exercise, the window is the root and the first group is the context.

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
using System.Diagnostics;

using Uia.Xpath;

using UIAutomationClient;

// Attach to the one fixture you opened in Module 1.
using var target = Process.GetProcessesByName("Uia.Xpath.TestApplication").Single();
var automation = new CUIAutomation8();
var window = automation.ElementFromHandle(target.MainWindowHandle);

// Use the first group as a relative starting point inside the whole window.
var driver = new XPathResolver();
var strict = new XPathResolver(new XPathResolverOptions { Mode = XPathModes.Strict });
var group = driver.FindElement(window, "//Group")
    ?? throw new InvalidOperationException("The fixture has no groups.");

var query = new XPathQuery
{
    Root = window,
    Context = group,
    Expression = "//Button"
};

// Compare the same expression under two scoping policies.
Console.WriteLine($"Compatibility = {driver.FindElements(query).Count}");
Console.WriteLine($"Strict = {strict.FindElements(query).Count}");

// Keep user input separate from the expression, including quotes and slashes.
var labels = new Dictionary<string, object> { ["label"] = "Save" };
var lookup = new XPathQuery
{
    Root = window,
    Expression = "//Button[@Name=$label]",
    Variables = labels
};

// Reuse the compiled expression while reading a fresh set of live controls.
var resolver = new XPathResolver(new XPathResolverOptions { EnableDiagnostics = true });
var saves = resolver.FindElements(lookup);
Console.WriteLine($"Save buttons = {saves.Count}");

labels["label"] = "Other 0";

var other = resolver.FindElement(lookup);
Console.WriteLine($"Second lookup = {other?.CurrentName}");
Console.WriteLine($"Cache hit = {resolver.LastDiagnostics?.CacheHit}");

// General evaluation accepts a number as the final result.
var count = resolver.Evaluate(window, "count(//Button)").Single();
Console.WriteLine($"All buttons = {count}");
```

Run the project and compare the six lines below.

```powershell
dotnet run --project $sample -c Release
```

Use `FindElement` for a first match or null, `FindElements` for a collection that can be empty, and `Evaluate` for general XPath results. To repeat the example with a different label, change the dictionary value and run the project again.

> **💡 Tip:** If a control disappears between lookup and use, reacquire it from the current window. The resolver returns live references, so a provider can invalidate them.

![The C# program prints 2 in compatibility mode, 4 in strict mode, 2 Save buttons, Other 0, a cache hit and 4 total buttons.](images/05-sample.png)

---

## ✔ Check your work

- [ ] Both filtered integration tests passed.
- [ ] The same expression returned two buttons in Compatibility and four in Strict.
- [ ] Changing the binding selected Other 0 and reported a cache hit.

---

**Next up** 👉 [Module 6: Test, diagnose and benchmark](06-test-and-measure.md).
