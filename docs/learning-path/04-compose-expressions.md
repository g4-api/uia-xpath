# Module 4: Compose XPath 3.1 expressions

[⬅ Back to overview](README.md) · [⬅ Module 3](03-navigate-the-tree.md)

⏱️ **About 8 minutes**

In this module, you will:

- Select a button by the text in a nearby field.
- Use regular expressions, sequences, maps and arrays.
- Keep XPath variables intact when using PowerShell.

---

## Step 1: Filter the group before selecting Save

Suppose the automation ID changes between builds. You still know that the correct **Save** button belongs to the group containing **Value 1**. Describe that relationship first.

```powershell
$path = "//Group[Edit[text()='Value 1'] and Button[@Name='Save']]/Button[@Name='Save']"
& $cli @query "$path/@AutomationId"
```

The outer predicate checks two conditions on the same group. Its `Edit` must have the direct text **Value 1**, and it must contain a **Save** button. The last step selects the matching button. Reading its ID confirms `save1`.

To get the live control instead of its ID, run `& $cli --process $target --xpath $path`. Try changing the value in the expression to **Value 0**. The ID changes to `save0`.

> **📝 Note:** The resolver reads text from supported Windows patterns and falls back to the accessible name. Password fields omit text and value properties. See [the UIA data model](../xpath-reference.md#data-model).

![The compound predicate selects the Save button identified by save1.](images/04-filter.png)

---

## Step 2: Match a pattern and transform a sequence

A regular expression describes a pattern in a string. Here, `^` and `$` anchor the name at both ends and `[0-9]+` requires at least one digit.

```powershell
& $cli @query "//Button[matches(@Name,'^Other [0-9]+$')]/@Name"
& $cli @query 'for $b in //Button[2] return upper-case($b/@Name)'
```

The first query returns **Other 0** and **Other 1**. The second loops over each group’s second button, binds it to `$b` and emits its uppercase name. XPath calls the ordered list of results a sequence.

> **⚠️ Important:** Use single quotes around a PowerShell string containing XPath variables such as `$b`. Double quotes let PowerShell substitute its own variables before the resolver sees the expression.

![The regular expression returns Other 0 and Other 1. The loop returns their uppercase names.](images/04-functions.png)

---

## Step 3: Extract one item and calculate a total

A map pairs a key with a value. An array groups values by position. The first expression puts all four names in an array under the key `names`, then looks up member 4.

```powershell
& $cli @query "map{'names':array{ //Button/@Name }}?names?4"
& $cli @query 'fold-left(//Group, 0, function($n,$g){$n + count($g/Button)})'
```

You get **Other 1** from the array. The second expression starts at zero and adds each group’s button count to the running total. Two buttons in each group produce `4`.

For a simple count, `count(//Button)` is shorter. Reach for `fold-left` when you need your own rule for combining values. The [XPath reference](../xpath-reference.md) describes how these values reach C#.

![The array lookup returns Other 1 and the running total returns 4.](images/04-collections.png)

---

## ✔ Check your work

- [ ] The group predicate finds `save1` without using its ID as a filter.
- [ ] The loop returns two uppercase labels.
- [ ] The array lookup returns Other 1 and the total is 4.

---

**Next up** 👉 [Module 5: Use the C# API and driver modes](05-use-the-api.md).
