# Execution architecture

## Search contexts

One `XPathResolver` owns a UIA client reference, a lazy desktop wrapper and a bounded plan cache. An injected client remains owned by the host. Each `XPathElement` carries its resolver, its current native element and its document root. The [scope rules](compatibility.md) describe how calls choose a starting node.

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
| Full | `(//Button)[last()]` | Retain the selected tree and evaluate with the complete context. |

Scoped execution accepts two downward steps with independent filters. It tracks runtime IDs to avoid duplicate nested anchors. General axes, positional predicates and explicit tree views use the full evaluator. When a desktop search requests descendants, the native path visits top-level branches in order and includes each branch root. A direct `/Desktop/Window` lookup needs only desktop children. A two-step locator such as `/Desktop/Window[@Name='XPath fixture']//Button` can narrow the projection to matching windows. A general expression may still require the whole desktop. Prefer finding the window first for expensive expressions.

The planner optimizes a subset of XPath syntax. Saxon handles the broader language.

## Resource boundaries

The default traversal budget is 50,000 managed nodes, 256 levels and 30 seconds. Cancellation and deadline checks run between operations. Blocking COM calls, native searches and a running Saxon evaluation cannot be interrupted by these checks. The limits do not cap XPath-generated sequences.

The evaluator rejects external resource requests and blocks functions that read documents, collections, JSON, text or environment variables. Dynamic function lookup, XML parsing and transformation entry points are restricted. Use process isolation and operating system resource limits before accepting untrusted remote expressions.

UIA exposes a changing tree. The resolver translates UIA element-unavailable failures into an invalid operation with the original COM exception attached. Retry with a fresh root when appropriate. A query cannot see virtualized items the provider has not exposed.
