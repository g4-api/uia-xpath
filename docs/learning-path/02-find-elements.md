# Module 2: Find and inspect elements

[⬅ Back to overview](README.md) · [⬅ Module 1](01-build-and-launch.md)

⏱️ **About 6 minutes**

In this module, you will:

- Read the fields returned for a live control.
- Use a property to select a single button.
- Switch from element lookup to value evaluation.

---

## Step 1: List all buttons

XPath describes a route through a tree. The resolver represents a Windows button as a `Button` element. Starting at the fixture window, `//Button` searches the descendants for every button.

```powershell
& $cli --process $target --xpath '//Button'
```

Read each result from left to right. The first field is the UIA control type number, the second is the automation ID, and the last is the accessible name. An empty middle field means this control has no automation ID. The final JSON object describes the execution.

> **⚠️ Important:** Keep `--process $target` in the command. Omitting it selects the Windows desktop, which can include thousands of unrelated controls.

![Four live buttons appear in order, followed by diagnostics showing the Native strategy.](images/02-buttons.png)

---

## Step 2: Tell the two Save buttons apart

A condition inside square brackets is a predicate. XPath checks it for each candidate. An `@` selects a property, which XPath calls an attribute.

```powershell
& $cli --process $target --xpath "//Button[@Name='Save']"
& $cli --process $target --xpath "//Button[@AutomationId='save1']"
```

The name matches both `save0` and `save1`. The second expression returns only `save1`. Automation IDs are useful when the provider supplies stable values. Check uniqueness within your search boundary before relying on an ID.

![The name predicate returns two Save controls. Filtering by automation ID returns only save1.](images/02-inspect.png)

---

## Step 3: Read values and count matches

Element lookup returns controls you can interact with. To read strings or calculate a number, use `--evaluate`. The `@query` argument list from Module 1 already includes it.

```powershell
& $cli @query '//Button/@Name'
& $cli @query 'count(//Button)'
```

The first expression returns four strings. **Save** appears twice because each button owns a different attribute. The second expression returns the number `4`. The diagnostic line after each result describes that query only.

![PowerShell displays the four accessible names and a separate count of four buttons.](images/02-values.png)

---

## ✔ Check your work

- [ ] You can identify the two Save buttons by their automation IDs.
- [ ] Filtering by `save1` returns one live control.
- [ ] You can explain why `count(//Button)` requires `--evaluate`.

---

**Next up** 👉 [Module 3: Navigate axes and positions](03-navigate-the-tree.md).
