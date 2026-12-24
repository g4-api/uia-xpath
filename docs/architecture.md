# Execution architecture

## Search contexts

The public extensions live in `Uia.Xpath` so one import enables XPath on both UIA interfaces. Each `XPathResolver` holds a client reference, a lazy desktop context and a bounded plan cache. The host owns an injected client. The resolver makes that client's first call alone, because Windows can crash when several threads make it together. Both the native API and the original `XPathElement` API use the same internal `ElementContext` to apply the [scope rules](compatibility.md).

`ResolverRegistry` uses two `ConditionalWeakTable` instances. One maps an automation client to its default resolver. The other maps a managed element reference to its context. Neither table keeps an otherwise unreachable key alive. A new managed proxy for the same Windows control can have a different association. UIA runtime IDs never act as registry keys.

1. An explicit resolver wins for this call. Otherwise the registry uses the receiver’s association or creates a driver-compatible default.
2. A newly selected reference inherits the effective resolver, including elements in XPath maps and arrays.
3. A reference already in the registry keeps its settings, including when a query selects itself. Use `automation.AttachResolver(element)` to reassign it deliberately.
4. Calling `automation.NewResolver(options)` replaces the client default. Previously returned references keep their original settings. An invalid configuration leaves the working default in place.

The resolver discovers a desktop match's top-level ancestor using the raw walker. Searches inside that window inherit the document. An explicit desktop directive selects the desktop before any access to the old control, so that lookup survives a stale receiver.

## Query lifecycle

1. The resolver validates options and computes a key from the expression, namespace bindings, variable names and optimization eligibility.
2. The planner protects quoted strings and nested comments, checks resource access and applies enabled driver conventions.
3. SaxonCS-HE compiles XPath 3.1 with static bindings. The default first-in, first-out cache holds 128 plans. Set `CacheCapacity` to zero to disable it.
4. The executor selects the UIA scope, requests cached properties in batches and creates an XML projection when needed.
5. A fresh selector receives the current context and variable values. The resolver maps selected XML elements back to live UIA objects by node identity.
6. The query releases its document index for garbage collection. Reusing a resolver never reuses a live result.

## Strategies

| Strategy | Eligible example | Work |
| --- | --- | --- |
| Native | `//Button[@Name='Save']` | Use control and property conditions. Stop at FindFirst for a single match. |
| Hybrid | `//Button[matches(@Name,'^S')]` | Narrow by type in UIA and evaluate the independent predicate on each candidate. |
| Hybrid | `//Group/Button[@Name='Save']` | Locate matching groups and evaluate the original path over disjoint subtrees. |
| Hybrid | `/Desktop/Window[@Name='App']/Group[2]/Button[1]` | Open one level at a time and only below the elements that match. |
| Hybrid | `/Desktop/Window[@Name='App']//Button[@Name='Save']/..` | Search in the matching window and climb from each live match. |
| Hybrid | `/Desktop/Window[@Name='App']/Group[Button]/Edit` | Read the matching branch only and evaluate the rest of the path on it. |
| Hybrid | `/Desktop/Window/Edit \| /Desktop/Pane/Edit` | Run each side separately, remove duplicates and restore document order. |
| Full | `//Group[Button]/Edit` | Retain the selected tree and evaluate with the complete context. |

Scoped execution accepts two downward steps with independent filters. It tracks runtime IDs to avoid duplicate nested anchors. Explicit tree views and paths without a proven shortcut use the full evaluator. When a desktop search requests descendants, the native path visits top-level branches in order and includes each branch root. A direct `/Desktop/Window` lookup needs only desktop children.

A path of child steps opens level by level, so `/Desktop/Window[@Name='App']/Group[2]/Button[1]` never reads the contents of other windows. Each step can test the control's own attributes and its position. UIA finds the children directly for a control type, an exact `Name`, `AutomationId` or `ClassName`, and a position. Other tests read that one level and use the evaluator. A parenthesized path accepts one position.

The path can continue with one descendant step such as `//Button[@Name='Save'][2]`. UIA finds the controls and the resolver counts them below each live parent. Parent steps climb from those controls, and more child steps can follow. A single lookup checks whether an ancestor of the first match comes earlier in document order.

Any other path after the leading steps runs on the matching branches when nothing in it can observe an unread element. Child, descendant and sibling steps, common functions and a final ancestor step qualify. Absolute paths, variables and `..` inside a predicate do not.

A single lookup follows the first match at each level. It searches the remaining branches only if that branch has no result, so the first match in document order never changes. A path without a proven shortcut may still require the whole desktop. Prefer finding the window first for expensive expressions.

The planner optimizes a subset of XPath syntax. Saxon handles the broader language.

## Pattern projection

The property catalog resolves aliases before planning so each canonical attribute is requested once per control.
The element reader batches native properties and checks password status before requesting protected content.
Simple property paths and scalar predicates skip implicit element text. General expressions may need a text node
for XPath string conversion. A wildcard requests the complete projection, including available text ranges.

The pattern reader shares UIA interfaces for one control during the current projection. The two clickable coordinates
come from a single provider call. A single caret lookup supplies both its range and activity flag.
Text selections, visible ranges and extended style entries become ordered JSON arrays for `parse-json()`.
The style reader copies the native strings and releases their COM storage even when conversion fails.

## Resource boundaries

The default traversal budget is 50,000 managed nodes, 256 levels and 30 seconds. Cancellation and deadline checks run between operations. Blocking COM calls, native searches and a running Saxon evaluation cannot be interrupted by these checks. The limits do not cap XPath-generated sequences.

By default, `MaximumTextLength` allows 1,048,576 UTF-16 code units per text range, combined range list or
extended style array. `MaximumPatternItems` allows 4,096 entries per pattern collection. Oversize results raise
`InvalidOperationException` before evaluation. No partial collection or truncated range is used to match a control.
These budgets apply to each projected property, so narrow the root before inspecting large documents.

The evaluator rejects external resource requests and blocks functions that read documents, collections, JSON, text or environment variables. Dynamic function lookup, XML parsing and transformation entry points are restricted. Use process isolation and operating system resource limits before accepting untrusted remote expressions.

UIA exposes a changing tree. Native extensions and bound searches report `StaleElementReferenceException` when UIA reports an unavailable control. The original raw overloads preserve `InvalidOperationException`. Retry with a fresh root when appropriate. A query cannot see virtualized items the provider has not exposed.
