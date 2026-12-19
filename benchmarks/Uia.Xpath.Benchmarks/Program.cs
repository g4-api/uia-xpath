using System.Diagnostics;
using System.Globalization;
using Uia.Xpath.TestApplication;

using UIAutomationClient;

#if DRIVER
using Uia.DriverServer.Domain;
using Uia.DriverServer.Models;
#endif

namespace Uia.Xpath.Benchmarks
{
    /// <summary>
    /// Compares ordered UIA results and query cost on owned fixtures and accessible application windows.
    /// </summary>
    internal static class Program
    {
        #region *** Methods      ***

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
            foreach (var size in new[] { 2, 10 })
            {
                // Close each owned window before the next fixture starts to keep their trees separate.
                using var fixture = new Fixture(size);
                var root = automation.ElementFromHandle(fixture.Handle);

                MeasureTree(automation, $"Fixture-{size}", root);
            }

            // Optional applications remain open after their process handles are released.
            MeasureApplication(automation, "notepad");
            MeasureApplication(automation, "CalculatorApp");
            MeasureApplication(automation, "ApplicationFrameHost");
        }

        // Windows can expose Calculator through a shared frame host alongside unrelated applications.
        private static void MeasureApplication(CUIAutomation8 automation, string processName)
        {
            // Keep all process wrappers in scope until selection finishes, including skipped windows.
            var candidates = Process.GetProcessesByName(processName);
            var isFrameHost = processName == "ApplicationFrameHost";

            try
            {
                foreach (var candidate in candidates)
                {
                    // Skip background processes before asking UIA to open a window.
                    var handle = candidate.MainWindowHandle;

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
                    var target = isFrameHost ? "Calculator" : processName;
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

            foreach (var expression in expressions)
            {
                // Compare every returned identity, including the order of repeated labels.
                var expected = GetIds(reference.FindElements(root, expression));

#if DRIVER
                // The server parser cannot evaluate contains. Exclude it from this comparison.
                if (!expression.Contains("contains(", StringComparison.Ordinal))
                {
                    MeasureDriver(target, root, expression, expected);
                }
#endif

                // Fresh resolver instances separate first compilation from subsequent cache hits.
                foreach (var optimize in new[] { true, false })
                {
                    // The positional case already takes the full path with optimization enabled.
                    if (!optimize && expression == "//Button[1]")
                    {
                        continue;
                    }

                    // Cache compilation only within this strategy and expression.
                    var options = new XPathResolverOptions
                    {
                        EnableOptimization = optimize,
                        EnableDiagnostics = true
                    };

                    var resolver = new XPathResolver(automation, options);

                    // Attach once so timed lookups measure the same window-scoped API as application code.
                    var window = resolver.Attach(root);

                    MeasureQuery(
                        target,
                        expression,
                        expected,
                        () => [.. window.FindElements(expression).Select(item => item.NativeElement)],
                        () => resolver.LastDiagnostics,
                        "Wrapper"
                    );

                    // Give extensions a separate cold cache and resolve the window before timing.
                    var native = automation.NewResolver(options);
                    automation.AttachResolver(root);
                    _ = root.FindByXpath(".");

                    MeasureQuery(
                        target,
                        expression,
                        expected,
                        () => root.FindAllByXpath(expression),
                        () => native.LastDiagnostics,
                        "Extension"
                    );
                }
            }
        }

#if DRIVER
        // Keep the optional server dependencies out of the standalone measurement path.
        private static void MeasureDriver(
            string target,
            IUIAutomationElement root,
            string expression,
            string[] expected
        )
        {
            // Isolate the server's element cache from every other expression.
            var session = new UiaSessionResponseModel { ApplicationRoot = root };
            var sessions = new Dictionary<string, UiaSessionResponseModel> { ["fixture"] = session };
            var driver = new ElementsRepository(sessions);
            var locator = new LocationStrategyModel { Using = "xpath", Value = expression };

            // Force enumeration inside the timed delegate, matching the materialized resolver contract.
            MeasureQuery(target, expression, expected, FindDriverElements, () => null, "Driver");

            return;

            // Discard the server wrappers after extracting the original UIA references.
            IUIAutomationElement[] FindDriverElements()
            {
                var matches = driver.FindElements("fixture", locator);

                return [.. matches.Select(item => item.UIAutomationElement)];
            }
        }
#endif

        // Time only the query delegate. Identity checks and reporting run outside each sample.
        private static void MeasureQuery(
            string target,
            string expression,
            string[] expected,
            Func<IEnumerable<IUIAutomationElement>> find,
            Func<XPathDiagnostics?> diagnostics,
            string api
        )
        {
            // Exclude ID serialization and comparison from provider latency and allocation counts.
            var timer = Stopwatch.StartNew();
            var result = find();
            var cold = timer.Elapsed.TotalMilliseconds;

            // Capture cold correctness before a later query can update provider state.
            var correct = expected.SequenceEqual(GetIds(result));
            var samples = new double[10];
            long bytes = 0;

            // Reuse the same delegate for ten warm samples on this thread.
            for (var index = 0; index < samples.Length; index++)
            {
                var start = GC.GetAllocatedBytesForCurrentThread();
                timer.Restart();
                result = find();
                samples[index] = timer.Elapsed.TotalMilliseconds;
                bytes += GC.GetAllocatedBytesForCurrentThread() - start;

                // Preserve any earlier failure even if subsequent runs match.
                correct &= expected.SequenceEqual(GetIds(result));
            }

            // Nearest-rank p95 is the maximum for this small exploratory sample.
            Array.Sort(samples);
            var report = diagnostics();
            var median = (samples[4] + samples[5]) / 2;

            // Leave unavailable server counters empty so they cannot be mistaken for zero work.
            var engine = report == null ? api : $"{api}-{report.Strategy}";
            var row = $"{target},\"{expression}\",{engine},{result.Count()}," +
                $"{cold:F3},{median:F3},{samples[^1]:F3},{bytes / samples.Length}," +
                $"{report?.VisitedNodes},{report?.PropertyReads},{correct}";

            Console.WriteLine(row);
        }

        private static string[] GetIds(IEnumerable<IUIAutomationElement> elements)
        {
            // Compare runtime IDs because labels and automation identifiers can repeat.
            var identifiers = elements.Select(element => element.GetRuntimeId().Cast<int>());

            return [.. identifiers.Select(parts => string.Join(".", parts))];
        }

        #endregion
    }
}
