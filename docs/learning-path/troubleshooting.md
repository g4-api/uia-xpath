# Troubleshooting

[⬅ Back to overview](README.md)

Start with the symptom closest to what you see. Run the commands in PowerShell from the directory containing `Uia.Xpath.slnx`.

## The build cannot find a compatible SDK

**Symptom:** The build stops before compiling, or a Windows Desktop runtime is missing.

**Cause:** The solution’s `global.json` selects a .NET 10 SDK. The Windows Forms fixture also needs the Windows Desktop runtime.

**Fix:**

1. Run `dotnet --list-sdks` and look for a 10.x entry.
2. Run `dotnet --list-runtimes` and check for `Microsoft.WindowsDesktop.App 10.x`.
3. Install the missing .NET 10 Windows components. Reopen PowerShell and run `dotnet restore` followed by `dotnet build Uia.Xpath.slnx -c Release`.
4. If restore fails, check package source access with `dotnet nuget list source`. The library uses `SaxonCS-HE` version `13.1.0`.

Return to [Module 1](01-build-and-launch.md).

## PowerShell cannot find the console

**Symptom:** PowerShell reports an invalid call operator argument or fails to start the console.

**Cause:** You opened a new shell, changed directories or built only the Debug configuration.

**Fix:**

1. Run `Test-Path .\Uia.Xpath.slnx`. If it returns False, change to the solution directory.
2. Restore the variables and check the executable path with the block below.
3. If the result is False, rebuild as described in [Module 1](01-build-and-launch.md).
4. Pass an expression after `--xpath`. To enter interactive mode, omit the whole option. The console reports a missing value when an option has no argument.

```powershell
$cli = '.\src\Uia.Xpath.Console\bin\Release\net10.0-windows\Uia.Xpath.Console.exe'
$target = 'Uia.Xpath.TestApplication'
$query = @('--process', $target, '--evaluate', '--xpath')
$tests = 'tests/Uia.Xpath.IntegrationTests'
Test-Path $cli
```

## The fixture is missing or there are too many windows

**Symptom:** The console reports **No visible window**, or the C# sample reports that the sequence contains more than one element.

**Cause:** The console needs a process with a visible window. The C# example uses `Single()` to require exactly one fixture process.

**Fix:**

1. Wait for any live tests or benchmarks to finish.
2. Run `Get-Process Uia.Xpath.TestApplication -ErrorAction SilentlyContinue | Select-Object Id, MainWindowTitle`.
3. If no instance exists, start the fixture in [Module 1](01-build-and-launch.md). If several exist, close only the extra test windows you launched.
4. If you reopened PowerShell, identify your own window by its process ID. Use `$fixture = Get-Process -Id 1234` with that ID in place of `1234` before using the cleanup command.

## A query returns two Save buttons or the wrong row

**Symptom:** An expression that you expected to select one control returns both **Save** buttons.

**Cause:** Both buttons share a label. A nested absolute predicate can also pass for both groups.

**Fix:**

1. Inspect both IDs with `& $cli @query "//Button[@Name='Save']/@AutomationId"`.
2. Use `//Group[.//Button[@Name='Other 1']]` to restrict the condition to each group.
3. Use `(//Button)[1]` only when you really want the first button across the whole document. For the **Save** button beside **Value 1**, follow [Module 4](04-compose-expressions.md).

Review [Module 3](03-navigate-the-tree.md) for the effect of parentheses and relative paths.

## An element lookup fails after the window changes

**Symptom:** A lookup throws `NoSuchElementException` or `StaleElementReferenceException`.

**Cause:** An empty match means no control met the locator. A stale reference means the provider lost a control you already found.

**Fix:**

1. Check the current window title and use `TryFindByXpath` for an optional match.
2. After a window closes or redraws, locate it again with `automation.FindByXpath("/Desktop/Window[@Name='XPath fixture']")`.
3. Repeat the search from the new window. A leading `/Desktop` also works on a stale native reference.

## A value expression fails as a locator

**Symptom:** The resolver says the locator selected non-elements.

**Cause:** `count(//Button)`, `//@Name` and maps can return values that cannot be used as live controls.

**Fix:**

1. Run `& $cli @query 'count(//Button)'` and check for `4`.
2. In C#, use `EvaluateXpath` for numbers, strings, maps and arrays. Use `FindByXpath` or `FindAllByXpath` for controls.
3. If you need to act on a button, remove the final `/@Name` from the locator and read `CurrentName` from the returned element.

See [Module 2](02-find-elements.md).

## An XPath variable disappears or a prefix is unknown

**Symptom:** A loop that uses `$b` fails to compile, or the evaluator reports an undeclared name.

**Cause:** PowerShell expands dollar-prefixed names in double-quoted strings. The C# evaluator also needs the variable and namespace names before compilation.

**Fix:**

1. Run `& $cli @query 'for $b in //Button return $b/@Name'` with the outer single quotes.
2. For C# input, use `$label` in XPath and `label` in `XPathQuery.Variables`.
3. Register a custom prefix with `XPathQuery.Namespaces`. For a driver property alias such as `@Value.Value`, use compatibility mode or the canonical `@ValueValue`.

See [Module 5](05-use-the-api.md) and the [binding reference](../xpath-reference.md#variables-and-namespaces).

## A live test fails or an element disappears

**Symptom:** A test cannot open the fixture, or the resolver reports that an element is no longer available.

**Cause:** A desktop session may be locked, a provider may have closed, or the control may have been recreated.

**Fix:**

1. Run on an unlocked, interactive Windows desktop.
2. Reacquire the application window and its root before retrying the query. A compiled plan cannot revive a stale element.
3. Rebuild and rerun the affected case by name. For example, use `dotnet test $tests -c Release --filter 'FullyQualifiedName~FindStaleRootTest'`.

See [Module 6](06-test-and-measure.md).

## A search takes too long or a function is blocked

**Symptom:** A query exceeds a traversal limit, or a function such as `doc()` raises an access error.

**Cause:** A large projection can be expensive. The evaluator also restricts external resources, environment access and dynamic lookup.

**Fix:**

1. Select an application window with `--process` and inspect the plan with `--explain`. In C#, name the window in the path, as in `/Desktop/Window[@Name='XPath fixture']//Button`. A **Full** plan from the desktop reads every open window.
2. Narrow the root or select the necessary attributes explicitly. Compare the same expression with `--full`.
3. For external data, read it in trusted application code and pass the needed value as a variable. A timeout increase cannot enable a blocked function.

The default timeout is cooperative. A synchronous provider call can run past it. See [resource boundaries](../architecture.md#resource-boundaries).

## A native control uses the default mode

**Symptom:** You set strict mode on the client, but a group obtained with `FindFirst` only sees its own buttons.

**Cause:** The native reference does not identify the client that created it. An unassociated control gets a separate default resolver.

**Fix:**

1. Call `automation.AttachResolver(group)` to use the client’s current resolver.
2. Run `group.FindAllByXpath("//Button")` again, or pass an explicit resolver for a single search.
3. Compare the results with [Module 5](05-use-the-api.md).

---

[⬅ Back to overview](README.md) · [Browse the live examples](../live-cases.md)
