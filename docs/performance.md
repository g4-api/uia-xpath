# Benchmark results

The [raw results](benchmarks.csv) contain 52 measurements from a Release build on this Windows desktop. Each row records the first query on a fresh resolver or driver session and ten subsequent queries. Warm median and nearest-rank p95 are in milliseconds. With ten samples the reported p95 is the maximum. These exploratory timings vary with provider activity and other desktop work.

## Selected warm medians

| Target | Query | Driver | Optimized resolver | Full evaluator |
| --- | --- | ---: | ---: | ---: |
| Notepad | `//Button` | 53.412 | 60.273 | 81.325 |
| Calculator | `//Button` | 108.115 | 67.824 | 110.334 |
| Calculator | `//Button[contains(@Name,'a')]` | Unsupported | 64.821 | 110.475 |
| Ten groups | `//Group/Button[@Name='Save']` | 107.921 for one result | 648.581 for ten | 293.687 for ten |
| Ten groups | `//Button[1]` | 237.503 for one result | Full evaluation | 235.643 for ten |

## Interpretation

Every new resolver row matched the reference sequence of runtime IDs. The original server diverged on six rows. It returned only the first matching group on both fixtures and treated `//Button[1]` as one global position on all four targets. The driver comparison omits the unsupported contains function.

The hybrid strategy can cost more than a full projection when most controls lie under selected anchors. The ten-group example visits nearly the whole provider and adds identity checks. Set `EnableOptimization` to false to measure the full path independently for a workload.

The comparison measures current-thread managed allocations and excludes identity serialization from timing. Visited counts refer to managed traversal or candidates returned by UIA. UIA's internal scans are opaque. Property counts include requested cached values and exclude provider-internal work and text-pattern probes. The original driver also constructs session models. Its prebuilt comparison binary came from its Debug directory.

## Current benchmark

The saved table predates the native extensions. The current harness compares `window.FindAllByXpath(expression)` with `window.FindElements(expression)` on the same window. The engine column identifies the API and plan, for example `Extension-Native` and `Wrapper-Native`. Each API gets a separate resolver. Window discovery and attachment happen before timing.

The extension measurements include associating returned native references with their resolver. Wrapper measurements include extracting each native element. Both paths compare every ordered runtime ID with a full evaluation outside the timed interval. Compare matching target, expression and strategy rows. A single run cannot establish a general speed advantage.

## Desktop paths

The benchmark also times single lookups that start with `/Desktop`, on windows with 3 and 60 groups. A locator passes when its warm median is at most twice the server's. When the server cannot run it, the limit is one second. Each verdict goes to the error stream.

A parent step such as `//Button[@Name='Save']/..` can miss that limit in a large window. XPath returns the first parent in document order, so the resolver checks whether an ancestor also has a matching child. The server skips that check. Finding all matches also asks for every top-level window, which adds about 0.1 seconds. The server follows only the first matching window.

## Reproduce

1. Open Notepad and Calculator if those read-only targets are desired.
2. To include the original driver, pass `-p:DriverDirectory="C:\path\to\driver\bin"` to `dotnet run` with the directory containing `Uia.DriverServer.Domain.dll` and `Uia.DriverServer.Models.dll`. By default, the benchmark measures the standalone resolver.
3. Run the benchmark from the solution directory.

```powershell
dotnet run -c Release --project benchmarks/Uia.Xpath.Benchmarks
```

The fixture processes close automatically. The harness leaves existing application windows open. Calculator may appear under ApplicationFrameHost on Windows.
