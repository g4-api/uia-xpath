using System.Diagnostics;
using System.Globalization;

using Uia.Xpath.TestApplication;

using UIAutomationClient;

#if DRIVER
using Uia.DriverServer.Domain;
using Uia.DriverServer.Models;
#endif

namespace Uia.Xpath.Benchmarks;

/// <summary>
/// Compares ordered UIA results and query cost on owned fixtures and accessible application windows.
/// </summary>
internal static class Program
{
    #region *** Methods      ***

    private static string[] GetIds(IEnumerable<IUIAutomationElement> elements)
    {
        // Compare runtime IDs because labels and automation identifiers can repeat.
        var identifiers = elements.Select(element => element.GetRuntimeId().Cast<int>());

        // Join the parts into text so sequences compare by value.
        return [.. identifiers.Select(parts => string.Join(".", parts))];
    }

    // Write one CSV stream for the whole run. Only the controlled fixture processes belong to us.
    private static void Main()
    {
        // Keep decimal points independent of the current Windows display language.
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        // Publish the schema before any provider calls so a partial run remains readable.
        const string Header = "target,expression,engine,results,cold_ms,median_ms,p95_ms," +
            "bytes,visited,reads,correct";

        Console.WriteLine(Header);

        // Reuse one UIA client on this thread while acquiring fresh roots for each target.
        var automation = new CUIAutomation8();

        // Vary the number of sibling groups to reveal plans that inspect only the first branch.
        int[] sizes =
        [
            2,
            10
        ];

        // Measure the small tree first so its numbers are a baseline for the larger one.
        foreach (var size in sizes)
        {
            // Close each owned window before the next fixture starts to keep their trees separate.
            using var fixture = new Fixture(size);
            var root = automation.ElementFromHandle(fixture.Handle);

            MeasureTree(automation, target: $"Fixture-{size}", root);
        }

        // Compare paths that start at the desktop with the server, on a small and a large window.
        MeasureDesktop(automation, size: 3);
        MeasureDesktop(automation, size: 60);

        // Optional applications remain open after their process handles are released.
        MeasureApplication(automation, processName: "notepad");
        MeasureApplication(automation, processName: "CalculatorApp");
        MeasureApplication(automation, processName: "ApplicationFrameHost");
    }

    // Windows can expose Calculator through a shared frame host alongside unrelated applications.
    private static void MeasureApplication(CUIAutomation8 automation, string processName)
    {
        // Keep all process wrappers in scope until selection finishes, including skipped windows.
        var candidates = Process.GetProcessesByName(processName);
        var isFrameHost = processName == "ApplicationFrameHost";

        // Release every process wrapper even when a provider fails.
        try
        {
            // Take the first usable window for this process name.
            foreach (var candidate in candidates)
            {
                // Skip background processes before asking UIA to open a window.
                var handle = candidate.MainWindowHandle;

                // A process without a window has no tree to measure.
                if (handle == IntPtr.Zero)
                {
                    continue;
                }

                // Check every host until the Calculator frame is found.
                if (isFrameHost && candidate.MainWindowTitle != "Calculator")
                {
                    continue;
                }

                // Use one representative window per process name to keep the sample count stable.
                var target = isFrameHost
                    ? "Calculator"
                    : processName;
                var window = automation.ElementFromHandle(handle);

                MeasureTree(automation, target, window);

                break;
            }
        }
        finally
        {
            // Release local handles even when a provider fails during measurement.
            foreach (var candidate in candidates)
            {
                candidate.Dispose();
            }
        }
    }

    // A desktop path passes within twice the server's time, or within a second when it cannot run there.
    private static void MeasureDesktop(CUIAutomation8 automation, int size)
    {
        // A unique title keeps other open windows out of every result.
        var title = Guid.NewGuid().ToString("N");
        using var fixture = new Fixture(size, title);
        var window = automation.ElementFromHandle(fixture.Handle);

        // Judge the optimized resolver by the full evaluator on the same window.
        var options = new XPathResolverOptions { EnableOptimization = false };
        var reference = new XPathResolver(automation, options).Attach(window);
        var resolver = new XPathResolver(
            automation,
            options: new XPathResolverOptions { EnableDiagnostics = true }
        );
        var path = $"/Desktop/Window[@Name='{title}']";

        // Cover the steps that once needed the whole desktop next to an ordinary path.
        string[] suffixes =
        [
            "/Group[2]/Button[1]",
            "//Button[@Name='Save']",
            "//Button[@Name='Save'][1]",
            "//Button[@Name='Save']/..",
            "//Button[@Name='Other 1']/../Edit",
            "/Group[Button[@Name='Other 1']]/Edit"
        ];

        // Measure a single lookup because that is what most recorded steps run.
        foreach (var suffix in suffixes)
        {
            // The full evaluator reads only this window, so the reference stays cheap.
            var first = reference.FindElement($".{suffix}").NativeElement;
            var query = new QueryCase
            {
                Api = "First",
                Diagnostics = () => resolver.LastDiagnostics,
                Expected = GetIds([first]),
                Expression = $"/Desktop/Window{suffix}",
                Find = () => [resolver.FindElement(path + suffix).NativeElement],
                Target = $"Desktop-{size}"
            };
            var median = MeasureQuery(query);

            // Without the server, only the fixed limit applies.
#if DRIVER
            var limit = GetDriverLimit(window, query, path + suffix);
#else
            const double limit = 1000;
#endif

            // Report on the error stream so the CSV stays machine-readable.
            var verdict = median <= limit
                ? "PASS"
                : "SLOW";
            Console.Error.WriteLine($"{verdict} {query.Target} {query.Expression} {median:F0}/{limit:F0} ms");
        }
    }

#if DRIVER
    // Returns twice the server's median, or one second when the server finds a different element.
    private static double GetDriverLimit(
        IUIAutomationElement root,
        QueryCase query,
        string expression
    )
    {
        // Give the server its own session so its element cache starts empty.
        const double DefaultLimit = 1000;
        var session = new UiaSessionResponseModel { ApplicationRoot = root };
        var sessions = new Dictionary<string, UiaSessionResponseModel> { ["fixture"] = session };
        var driver = new ElementsRepository(sessions);
        var locator = new LocationStrategyModel
        {
            Using = "xpath",
            Value = expression
        };

        // An unsupported locator gives a different result, so its time is no useful limit.
        if (!query.Expected.SequenceEqual(GetIds(FindDriverElement())))
        {
            return DefaultLimit;
        }

        var median = MeasureQuery(new QueryCase
        {
            Api = "Driver-First",
            Diagnostics = () => null,
            Expected = query.Expected,
            Expression = query.Expression,
            Find = FindDriverElement,
            Target = query.Target
        });

        return 2 * median;

        // Returns the element of a successful lookup, or nothing for a status error.
        // Runs inside each timed sample, so its own cost has to stay small.
        IUIAutomationElement[] FindDriverElement()
        {
            var (_, element) = driver.FindElement("fixture", locator);

            return element?.UIAutomationElement == null
                ? []
                : [element.UIAutomationElement];
        }
    }

    // Keep the optional server dependencies out of the standalone measurement path.
    private static void MeasureDriver(IUIAutomationElement root, QueryCase query)
    {
        // Isolate the server's element cache from every other expression.
        var session = new UiaSessionResponseModel { ApplicationRoot = root };
        var sessions = new Dictionary<string, UiaSessionResponseModel> { ["fixture"] = session };
        var driver = new ElementsRepository(sessions);
        var locator = new LocationStrategyModel
        {
            Using = "xpath",
            Value = query.Expression
        };

        // Force enumeration inside the timed delegate, matching the materialized resolver contract.
        MeasureQuery(new QueryCase
        {
            Api = "Driver",
            Diagnostics = () => null,
            Expected = query.Expected,
            Expression = query.Expression,
            Find = FindDriverElements,
            Target = query.Target
        });

        return;

        // Discards the server wrappers after extracting the original UIA references.
        // Runs inside each timed sample, so server failures reach the measurement loop.
        IUIAutomationElement[] FindDriverElements()
        {
            // Search the prepared session so its creation is not part of the sample.
            var matches = driver.FindElements("fixture", locator);

            // Convert to the shared result type so identities can be compared.
            return [.. matches.Select(item => item.UIAutomationElement)];
        }
    }
#endif

    // Time only the query delegate. Identity checks and reporting run outside each sample.
    private static double MeasureQuery(QueryCase query)
    {
        // Exclude ID serialization and comparison from provider latency and allocation counts.
        var timer = Stopwatch.StartNew();
        var result = query.Find();
        var cold = timer.Elapsed.TotalMilliseconds;

        // Capture cold correctness before a later query can update provider state.
        var isCorrect = query.Expected.SequenceEqual(GetIds(result));
        var samples = new double[10];
        long bytes = 0;

        // Reuse the same delegate for ten warm samples on this thread.
        for (var index = 0; index < samples.Length; index++)
        {
            // Time and count allocations for the query alone.
            var start = GC.GetAllocatedBytesForCurrentThread();
            timer.Restart();
            result = query.Find();
            samples[index] = timer.Elapsed.TotalMilliseconds;
            bytes += GC.GetAllocatedBytesForCurrentThread() - start;

            // Preserve any earlier failure even if subsequent runs match.
            isCorrect &= query.Expected.SequenceEqual(GetIds(result));
        }

        // Nearest-rank p95 is the maximum for this small exploratory sample.
        Array.Sort(samples);
        var report = query.Diagnostics();
        var median = (samples[4] + samples[5]) / 2;

        // Leave unavailable server counters empty so they cannot be mistaken for zero work.
        var engine = report == null
            ? query.Api
            : $"{query.Api}-{report.Strategy}";
        var row = $"{query.Target},\"{query.Expression}\",{engine},{result.Count()}," +
            $"{cold:F3},{median:F3},{samples[^1]:F3},{bytes / samples.Length}," +
            $"{report?.VisitedNodes},{report?.PropertyReads},{isCorrect}";

        Console.WriteLine(row);

        // Let the caller compare engines without parsing the row.
        return median;
    }

    // The reference pass establishes expected identities before any timed query starts.
    private static void MeasureTree(
        IUIAutomation automation,
        string target,
        IUIAutomationElement root
    )
    {
        // Compare identities against the full XPath path, independent of the timed resolver.
        var reference = new XPathResolver(new XPathResolverOptions { EnableOptimization = false });

        // Keep the expressions identical across targets so the CSV can be grouped by query.
        string[] expressions =
        [
            "//Button",
            "//Button[@Name='Save']",
            "//Button[contains(@Name,'a')]",
            "//Group/Button[@Name='Save']",
            "//Button[1]"
        ];

        // Measure each expression separately so one slow query cannot hide another.
        foreach (var expression in expressions)
        {
            // Compare every returned identity, including the order of repeated labels.
            var expected = GetIds(reference.FindElements(root, expression));

#if DRIVER
            // The server parser cannot evaluate contains. Exclude it from this comparison.
            if (!expression.Contains("contains(", StringComparison.Ordinal))
            {
                MeasureDriver(root, new QueryCase
                {
                    Expected = expected,
                    Expression = expression,
                    Target = target
                });
            }
#endif

            // Fresh resolver instances separate first compilation from subsequent cache hits.
            bool[] strategies =
            [
                true,
                false
            ];

            // Measure with native shortcuts first and then with the full evaluator only.
            foreach (var isOptimized in strategies)
            {
                // The positional case already takes the full path with optimization enabled.
                if (!isOptimized && expression == "//Button[1]")
                {
                    continue;
                }

                // Cache compilation only within this strategy and expression.
                var options = new XPathResolverOptions
                {
                    EnableOptimization = isOptimized,
                    EnableDiagnostics = true
                };

                var resolver = new XPathResolver(automation, options);

                // Attach once so timed lookups measure the same window-scoped API as application code.
                var window = resolver.Attach(root);

                MeasureQuery(new QueryCase
                {
                    Api = "Wrapper",
                    Diagnostics = () => resolver.LastDiagnostics,
                    Expected = expected,
                    Expression = expression,
                    Find = () => [.. window.FindElements(expression).Select(item => item.NativeElement)],
                    Target = target
                });

                // Give extensions a separate cold cache and resolve the window before timing.
                var native = automation.NewResolver(options);
                automation.AttachResolver(root);
                _ = root.FindByXpath(".");

                MeasureQuery(new QueryCase
                {
                    Api = "Extension",
                    Diagnostics = () => native.LastDiagnostics,
                    Expected = expected,
                    Expression = expression,
                    Find = () => root.FindAllByXpath(expression),
                    Target = target
                });
            }
        }
    }

    #endregion

    #region *** Nested Types ***

    // Describes one measured query together with the identities it has to return.
    private sealed class QueryCase
    {
        // Names the measured API in the engine column. The driver path sets it later.
        internal string Api { get; init; } = string.Empty;

        // Reads the counters of the last call. Null means the engine has no counters.
        internal Func<XPathDiagnostics?> Diagnostics { get; init; } = () => null;

        // Ordered runtime IDs from the full evaluator, which define a correct result.
        internal required string[] Expected { get; init; }

        // The exact locator, repeated in the output so rows can be grouped.
        internal required string Expression { get; init; }

        // Runs the query once. Every timed sample calls it again.
        internal Func<IEnumerable<IUIAutomationElement>> Find { get; init; } = () => [];

        // Names the fixture or application in the first output column.
        internal required string Target { get; init; }
    }

    #endregion
}
