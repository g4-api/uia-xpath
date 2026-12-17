# Module 3: Navigate axes and positions

[⬅ Back to overview](README.md) · [⬅ Module 2](02-find-elements.md)

⏱️ **About 8 minutes**

In this module, you will:

- Predict how many elements a position selects.
- Move between neighboring controls and their parents.
- Keep a nested condition inside the current group.

---

## Step 1: Compare two meanings of first

XPath positions start at 1. Try predicting the IDs before you run each line. These commands reuse the `@query` arguments from [Module 1](01-build-and-launch.md).

```powershell
& $cli @query '//Button[1]/@AutomationId'
& $cli @query '(//Button)[1]/@AutomationId'
```

In `//Button[1]`, the predicate belongs to the child step. Each parent contributes its first button. Both rows qualify, so you get `save0` and `save1`.

The parentheses in `(//Button)[1]` gather all matching buttons before applying the position. Only `save0` remains. The same distinction applies to `last()`.

![The first query returns save0 and save1. The grouped query returns save0 alone.](images/03-positions.png)

---

## Step 2: Move sideways and upward

An axis tells XPath which direction to follow from the current node. A sibling shares a parent. An ancestor contains the current node somewhere below it.

```powershell
& $cli @query "//Button[@Name='Other 1']/preceding-sibling::Button[1]/@AutomationId"
& $cli @query "//Button[@AutomationId='save1']/ancestor::Group[1]/@Name"
```

The first query starts at **Other 1** and moves backward among sibling buttons. The nearest one is `save1`. The second starts at `save1` and walks up to the nearest group, **Row 1**.

> **💡 Tip:** On a reverse axis, `[1]` means nearest in that direction. Try changing `preceding-sibling` to `following-sibling` and the starting name to `Save`. Both rows now contribute a neighboring button.

![Two reverse-axis queries identify save1 and its enclosing group Row 1.](images/03-axes.png)

---

## Step 3: Limit a predicate to its own group

Look for a group that contains **Other 1**. Compare the expressions carefully. The second has a dot just inside the first bracket.

```powershell
& $cli @query "//Group[//Button[@Name='Other 1']]/@Name"
& $cli @query "//Group[.//Button[@Name='Other 1']]/@Name"
```

Inside the predicate, `//Button` searches from the document root. Both groups pass because the window contains **Other 1**. The dot in `.//Button` starts at the group being tested. Only **Row 1** passes.

For a direct child, use `Button` inside the brackets. Use `.//Button` when the control might be nested more deeply. See [the thirteen axes in live tests](../live-cases.md#the-thirteen-axes) for other directions.

![A document-wide predicate returns Row 0 and Row 1. A group-relative predicate returns only Row 1.](images/03-scope.png)

---

## ✔ Check your work

- [ ] You can predict the difference between `//Button[1]` and `(//Button)[1]`.
- [ ] You reached `save1` from its neighboring control.
- [ ] Your local predicate selected only Row 1.

---

**Next up** 👉 [Module 4: Compose XPath 3.1 expressions](04-compose-expressions.md).
