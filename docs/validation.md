# Validation

## Automated tests

| Suite | Tests | Coverage |
| --- | ---: | --- |
| Unit | 40 | All thirteen axes, predicates, sets, functions, maps, arrays, higher-order expressions and resource policy |
| Compatibility | 18 | Aliases, root markers, current and parent steps, quoted literals and ObjectModel |
| Integration | 138 | All axes on live controls, complex predicates, sequences, security, aliases and provider lifecycle |
| Total | 196 | All cases passed in the Release run with zero skips |

The integration suite launches its own Windows Forms provider. It checks repeated controls in separate groups and compares optimized searches with the full evaluator. The [benchmark results](performance.md) add real application comparisons. The suite is a regression sample and does not certify the entire W3C conformance corpus.

## Live coverage

The [105 data rows](live-cases.md) pair exact expressions with expected scalar results, ordered names, rejection types or element counts. These cases run through the raw resolver, the wrapper and the native extensions. The [native extension tests](../tests/Uia.Xpath.IntegrationTests/NativeExtensionTests.cs) add 10 cases for inheritance, overrides, native acquisition, reference reuse, garbage collection, concurrent clients, errors and stale redirects. The [search context tests](../tests/Uia.Xpath.IntegrationTests/SearchContextTests.cs) add 16 cases for window isolation, redirects, stale references, empty matches and strategy parity. Seven additional tests exercise the following scenarios.

| Test | Failure it detects |
| --- | --- |
| CompareStrategiesTest | Divergence in ordered runtime IDs, element counts or execution strategy |
| ResolveContextTest | Absolute paths escaping the intended scope or an incorrect parent |
| EvaluateLiveTest | Leaked bindings, password exposure, mixed result contracts or ignored cancellation |
| InvokeLimitsTest | View selection errors, missing bindings, stale plans or traversal budget failures |
| FindStaleRootTest | Returning an old result after the provider exits |
| EvaluateNestedValuesTest | Flattened array members, dropped empty sequences or lost live references |
| RejectInvalidLocatorTest | Partial results from invalid locators or a poisoned plan cache |

## Run the tests

1. Run `dotnet restore` in the solution directory.
2. Run `dotnet build -c Release --no-restore`.
3. Run `dotnet test -c Release --no-build` on a Windows interactive desktop.
