# Uia.Xpath — From a Windows control to a tested locator

Welcome! 👋

Imagine a form with two **Save** buttons. Your automation needs the one beside **Value 1**, even if someone rearranges the rows. You’ll start by inspecting both buttons, then build a locator that uses the surrounding controls to find the right one. Finally, you’ll verify the result from C# and measure the cost of the search.

Plan for about **45 minutes** the first time through.

---

## Who is this for?

This path is for Windows testers and .NET developers. You’ll need basic PowerShell skills. Module 5 introduces the C# API through runnable tests. You can start without knowing XPath.

## What you'll do

- Read the tree of controls that Windows UI Automation (UIA) exposes.
- Write XPath expressions that select controls, read properties and calculate values.
- Check the difference between the driver’s compatibility mode and strict XPath.
- Compare live results before choosing a faster search strategy.

## Prerequisites

- An interactive Windows desktop with PowerShell, the .NET 10 SDK and the .NET 10 Windows Desktop runtime.
- A local copy of [the solution](../../Uia.Xpath.slnx) and access to its NuGet dependencies on the first restore.
- One PowerShell session for the whole path. Start in the folder containing `Uia.Xpath.slnx`.

> **💡 Tip:** The exercises use the included Windows Forms test application. You can leave your own applications alone. If you reopen PowerShell, [restore the session variables](troubleshooting.md#powershell-cannot-find-the-console).

---

## Modules

| # | Module | What you'll do | Time |
| --- | --- | --- | --- |
| 1 | [Build and launch the fixture](01-build-and-launch.md) | Open a safe, repeatable Windows target. | 5 min |
| 2 | [Find and inspect elements](02-find-elements.md) | Distinguish two controls with the same label. | 6 min |
| 3 | [Navigate axes and positions](03-navigate-the-tree.md) | Choose the right branch, sibling and position. | 8 min |
| 4 | [Compose XPath 3.1 expressions](04-compose-expressions.md) | Filter groups and transform their values. | 8 min |
| 5 | [Use the C# API and driver modes](05-use-the-api.md) | Bind variables and control the search boundary. | 10 min |
| 6 | [Test, diagnose and benchmark](06-test-and-measure.md) | Verify identity and compare query strategies. | 8 min |

**Stuck along the way?** See [Troubleshooting](troubleshooting.md). For more examples, explore [105 live XPath cases](../live-cases.md).

---

**Ready?** 👉 Start with [Module 1: Build and launch the fixture](01-build-and-launch.md).
