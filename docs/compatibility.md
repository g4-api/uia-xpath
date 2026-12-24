# Driver compatibility

## Scope

The default mode is `XPathModes.Compatibility`. Set `XPathModes.Strict` for XPath 3.1 syntax without legacy rewrites. When the root is a window and the context is a group, the following rules apply.

| Expression | Compatibility | Strict |
| --- | --- | --- |
| `//Button` | Buttons below the group | Buttons across the document |
| `.//Button` | Buttons below the group | Buttons below the group |
| `.` | Current element | Current element |
| `..` | Raw parent within the boundary in DriverDefault | Parent in the configured tree |
| `/desktop/Window` | Desktop child windows | Desktop child windows |

Searches on `IUIAutomation` and the original resolver start at the desktop. A desktop match belongs to the document rooted at the first raw UIA child of the desktop on its ancestry path. This is usually the application window. An element keeps that boundary as you chain calls. At the boundary, `FindAllByXpath("..")` is empty. Within the window, `..` and sibling axes can leave a row.

A complete leading `/Desktop` segment, ignoring case, selects the resolver's automation root for that call. It works even when the previous element is stale. The segment can also open a parenthesized path, as in `(/Desktop/Window//Button)[2]`, or start each side of a union. When the first side starts with it, every other side also starts at the desktop. This extension also applies to strict mode and the native overloads. The older `/root` alias is available only in compatibility mode. Neither `//Desktop`, `/DesktopPane` nor a quoted string redirects a search.

For the original native overloads, the supplied element is both root and context. To navigate to a parent with those overloads, supply separate `XPathQuery.Root` and `XPathQuery.Context` values.

## Nested scope

In a driver query, the outer `//Group` starts below the supplied element. Inside a predicate, `//Button` starts at the document root. Use `.//Button` for a search below the current group.

| Query | Result on the two-group fixture |
| --- | --- |
| `//Group[//Button[@Name='Other 1']]` | Both groups, because the window contains that button |
| `//Group[.//Button[@Name='Other 1']]` | Row 1 only |
| `count(//Button[. is (//Button)[1]])` | One button has the identity of the first button in the document |

See the [live test matrix](live-cases.md) for the exact fixture and expected results.

## Views

`DriverDefault` uses native FindFirst and FindAll for eligible locators, the control walker for general evaluation, the raw walker for explicit parent lookups and raw projection for ObjectModel locators. This approximates the server's mixed traversal for complex XPath. A single XPath document has one parent per node. Compound reverse axes follow the projected tree. For consistent parentage, explicitly choose Raw, Control or Content on the options or query.

## Names and values

Compatibility recognizes case-insensitive UIA control names, named attribute steps, quoted partial matches and the ObjectModel prefix. Property values retain case. For example, `@Legacy.Name` selects `@LegacyIAccessibleName` and `attribute::Value.Value` selects `@ValueValue`. Strict queries use canonical names. See the [complete property alias table](property-aliases.md) for every supported spelling.

The projection exposes runtime identifiers as JSON arrays, element references as runtime identifiers and geometry as Left, Top, Right, Bottom, Width and Height. Use `@*` to request all supported attributes. This can be expensive.

The resolver keeps every qualifying intermediate branch and applies XPath predicate positions per context. Use `(//Button)[1]` for one global match. OCR and coordinate locators remain separate server strategies.

## Differences from UiaDriverServer

Compatibility mode keeps the scope rules of the server. The following results follow standard XPath instead.

| Locator | UiaDriverServer | Uia.Xpath |
| --- | --- | --- |
| `//Button[2]` | Second match overall | Second button under each parent |
| `(//Button)[2]` | Error | Second match overall |
| `//Button[contains(@Name,'Save')]` | Ignores the filter | Applies the filter |
| `//Button[@Name='Save']/..` | Parent of the first match | First parent in document order |
| All matches of a longer path | Follows only the first match of each earlier step | Follows every match |
