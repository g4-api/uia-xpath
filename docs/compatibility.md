# Driver compatibility

## Scope

The default mode is `XPathModes.Compatibility`. Set `XPathModes.Strict` for XPath 3.1 syntax without legacy rewrites. When the root is a window and the context is a group, the following rules apply.

| Expression | Compatibility | Strict |
| --- | --- | --- |
| `//Button` | Buttons below the group | Buttons across the document |
| `.//Button` | Buttons below the group | Buttons below the group |
| `.` | Current element | Current element |
| `..` | Raw parent within the boundary in DriverDefault | Parent in the configured tree |
| `/desktop/Window` | Desktop child windows | Ordinary absolute path |

Use a separate `Root` and `Context` when navigating to parents. The convenience overload uses its element as both. Only the leading compatibility markers `/root` and `/desktop` override that boundary.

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

Compatibility recognizes case-insensitive UIA control names, property names after `@`, quoted partial matches and the ObjectModel prefix. Property values retain case. The aliases `@Value.Value` and `@ValuePattern.Value` resolve to the canonical `@ValueValue`. Strict queries use canonical names. The catalog is generated from the bundled interop constants. Custom provider extensions outside that catalog require additional mappings.

The projection exposes runtime identifiers as JSON arrays, element references as runtime identifiers and geometry as Left, Top, Right, Bottom, Width and Height. Use `@*` to request all supported attributes. This can be expensive.

The resolver keeps every qualifying intermediate branch and applies XPath predicate positions per context. Use `(//Button)[1]` for one global match. OCR and coordinate locators remain separate server strategies.
