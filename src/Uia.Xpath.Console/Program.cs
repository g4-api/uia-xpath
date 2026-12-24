using System.Diagnostics;
using System.Text.Json;

using UIAutomationClient;

using Terminal = System.Console;

namespace Uia.Xpath.Console;

/// <summary>
/// Runs a single XPath request or keeps a compiled-plan cache alive for an interactive session.
/// </summary>
internal static class Program
{
    #region *** Methods      ***

    private static string? GetOption(string[] arguments, string name)
    {
        // The value of an option is always the next argument.
        var index = Array.IndexOf(arguments, name);

        // Missing values must never turn an explicit process name into a desktop-wide search.
        if (index < 0)
        {
            return null;
        }

        // Null marks an option at the end of the command line.
        var value = arguments.ElementAtOrDefault(index + 1);

        // Another option in this position means the value was left out.
        if (string.IsNullOrWhiteSpace(value)
            || value.StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Missing value for {name}.", nameof(arguments));
        }

        // Return the value as typed. Callers validate its meaning.
        return value;
    }

    private static IUIAutomationElement? GetRoot(IUIAutomation automation, string processName)
    {
        // Prefer the first visible window and retain only its UIA reference.
        var processes = Process.GetProcessesByName(processName);

        // Release every process wrapper, including the ones that were not selected.
        try
        {
            var target = processes.FirstOrDefault(item => item.MainWindowHandle != IntPtr.Zero);

            // A process without a visible window has no tree to search.
            return target == null
                ? null
                : automation.ElementFromHandle(target.MainWindowHandle);
        }
        finally
        {
            // Releasing process wrappers never closes the applications being inspected.
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static void InvokeQueries(string[] args)
    {
        // Resolve an explicit process window once so interactive queries retain the same boundary.
        var automation = new CUIAutomation8();
        var processName = GetOption(args, "--process");
        var root = processName == null
            ? null
            : GetRoot(automation, processName);

        // Refuse a missing process rather than silently scanning every application on the desktop.
        if (processName != null && root == null)
        {
            Terminal.Error.WriteLine($"No visible window for process '{processName}'.");
            Environment.ExitCode = 1;

            // Stop before any search because the requested boundary does not exist.
            return;
        }

        // Share compilation across interactive commands, never the results of a prior lookup.
        var options = new XPathResolverOptions
        {
            Mode = args.Contains("--strict")
                ? XPathModes.Strict
                : XPathModes.Compatibility,
            TreeView = GetOption(args, "--view") ?? AutomationTreeViews.DriverDefault,
            EnableOptimization = !args.Contains("--full"),
            EnableDiagnostics = true
        };

        // A supplied expression exits after one iteration, including a failed evaluation.
        var resolver = automation.NewResolver(options);
        var context = root == null
            ? automation.FindByXpath("/Desktop")
            : automation.AttachResolver(root);
        var supplied = GetOption(args, "--xpath");

        // Run once for a supplied expression. Otherwise keep reading until the input ends.
        do
        {
            // EOF and blank lines terminate interactive use without a desktop search.
            if (supplied == null)
            {
                Terminal.Write("xpath> ");
            }

            var expression = supplied ?? Terminal.ReadLine();

            // Blank input and end of file both end the session.
            if (string.IsNullOrWhiteSpace(expression))
            {
                break;
            }

            // Keep a failure inside one query so the next one can still run.
            try
            {
                // Plan inspection validates the expression without traversing the UI tree.
                if (args.Contains("--explain"))
                {
                    var plan = resolver.Attach(context).GetExecutionPlan(expression);
                    Terminal.WriteLine(plan);
                    continue;
                }

                // Print the public contract in a stable form without enumerating COM properties.
                IEnumerable<object> values = args.Contains("--evaluate")
                    ? context.EvaluateXpath(expression)
                    : context.FindAllByXpath(expression);

                // Avoid serializing opaque COM objects into the diagnostic stream.
                foreach (var value in values)
                {
                    Terminal.WriteLine(value is IUIAutomationElement element
                        ? $"{element.CurrentControlType} {element.CurrentAutomationId} {element.CurrentName}"
                        : JsonSerializer.Serialize(value));
                }

                // Print diagnostics after the result rows so the last line describes this query.
                Terminal.WriteLine(JsonSerializer.Serialize(resolver.LastDiagnostics));
            }
            catch (Exception e)
            {
                // Preserve the interactive session after a malformed expression.
                Terminal.Error.WriteLine(e.GetBaseException().Message);
                Environment.ExitCode = 1;
            }
        }
        while (supplied == null);
    }

    private static void Main(string[] args)
    {
        // Report malformed command lines and startup errors through the same console exit contract.
        try
        {
            InvokeQueries(args);
        }
        catch (Exception e)
        {
            // Print the root cause only and signal the failure to scripts through the exit code.
            Terminal.Error.WriteLine(e.GetBaseException().Message);
            Environment.ExitCode = 1;
        }
    }

    #endregion
}
