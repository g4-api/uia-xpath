# Module 6: Test, diagnose and benchmark

[⬅ Back to overview](README.md) · [⬅ Module 5](05-use-the-api.md)

⏱️ **About 8 minutes**

In this module, you will:

- Inspect how a locator will run before searching.
- Compare ordered runtime identities across execution strategies.
- Read saved results and collect a fresh benchmark.

---

## Step 1: Explain three plans

An execution plan describes the work the resolver intends to do. The `--explain` option compiles the query and prints the strategy without running the search.

```powershell
& $cli --process $target --explain --xpath '//Button'
& $cli --process $target --explain --xpath "//Button[contains(@Name,'ave')]"
& $cli --process $target --explain --xpath '//Group[Button]/Edit'
```

| Strategy | Why it fits this example |
| --- | --- |
| Native | Windows can filter by control type directly. |
| Hybrid | Windows finds candidates and Saxon tests the substring. |
| Full | The predicate tests other controls, so Saxon needs the complete tree. |

Remove `--explain` to run a query. Add `--full` to disable planner shortcuts. Compare the selected IDs first, then the diagnostic line. `VisitedNodes` counts the work visible to managed code. Native UIA can examine additional nodes internally.

![The console explains Native, Hybrid and Full execution for three different expressions.](images/06-plan.png)

---

## Step 2: Check identity before speed

Two results labeled **Save** can represent different buttons. The integration test compares ordered runtime IDs, the identifiers Windows gives to live elements. It also checks the expected count and strategy. That prevents two unexpectedly empty results from passing.

```powershell
$tests = 'tests/Uia.Xpath.IntegrationTests'
dotnet test $tests -c Release --no-build --filter 'FullyQualifiedName~CompareStrategiesTest'
```

For the complete suite, run `dotnet test Uia.Xpath.slnx -c Release --no-build`. The [validation report](../validation.md) records the test counts for this version. To extend coverage, pick a new expression and a known outcome using the fixture in [the live case library](../live-cases.md).

> **📝 Note:** Keep the desktop unlocked. The live cases create and close their own fixture processes. A window appearing briefly during a test is expected.

![The ordered identity and strategy comparison passes on the live fixture.](images/06-results.png)

---

## Step 3: Read a saved comparison

The repository includes a CSV file with one row per target, query and strategy. Load the saved measurement for the ten-group fixture. It searches for every group’s **Save** button.

```powershell
$rows = Import-Csv .\docs\benchmarks.csv
$group = $rows | Where-Object { $_.target -eq 'Fixture-10' -and $_.expression -like '*Group/Button*' }
$group | Format-Table engine, results, correct, median_ms, p95_ms
```

Read **results** and **correct** first. The original driver found only one of ten buttons. Its time covers less work. Both new strategies returned the right ten controls.

The median is the middle of the warm timings. In this run, Full took about 294 ms and Hybrid about 649 ms. Hybrid visited most of the tree and paid for extra identity checks. The p95 column uses the nearest rank, so with ten warm samples it shows the slowest sample. [Performance notes](../performance.md) explain the measurement boundaries.

![The original driver returns one result with False. Hybrid and Full both return ten with True.](images/06-benchmark.png)

---

## Step 4: Run your own comparison and close the fixture

The benchmark opens two controlled windows in turn. It also reads available Notepad and Calculator windows. Close any sensitive documents before running it, or use the saved file from Step 3. The original driver rows require its optional prebuilt binary.

```powershell
$project = 'benchmarks/Uia.Xpath.Benchmarks'
$measurements = dotnet run --project $project -c Release --no-build | ConvertFrom-Csv
$measurements | Group-Object target | Format-Table Name, Count
$measurements | Where-Object { $_.engine -notlike 'Driver*' -and $_.correct -ne 'True' }
```

The **engine** column pairs the API with its strategy. Compare `Extension-Native` with `Wrapper-Native` for the same target and expression. The saved comparison in Step 3 uses the original strategy names.

The **Desktop-3** and **Desktop-60** rows time single lookups that start with `/Desktop`. Their engine names start with `First`. The console also prints **PASS** or **SLOW** for each of them. [Performance notes](../performance.md#desktop-paths) explain the limit.

First confirm that **Fixture-2** and **Fixture-10** have rows. The final command lists unexpected differences from the full evaluator. No output on that line means all measured resolver rows agreed. The number of rows can vary with open applications and driver availability.

Close the original fixture using its saved process handle. The temporary C# project remains in `$sample` for further experiments.

```powershell
if (-not $fixture.HasExited) {
    [void]$fixture.CloseMainWindow()
}
$fixture.Dispose()
```

🎉 You’ve located a control by its surroundings, verified its identity and compared the cost of answering the same query in different ways.

![A fresh benchmark reports both fixture sizes and Notepad. The subsequent mismatch filter returns no rows.](images/06-run.png)

---

## ✔ Check your work

- [ ] You can name a query that uses each strategy.
- [ ] The identity comparison test passed.
- [ ] You checked the result count and correctness before reading timing columns.
- [ ] You closed the original fixture without closing another application.

---

**Next up** 👉 [Troubleshooting](troubleshooting.md) · [Try the live case library](../live-cases.md).
