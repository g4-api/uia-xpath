# Live XPath test cases

These are the inputs and expected results for the 105 data rows in [LiveExpressionTests.cs](../tests/Uia.Xpath.IntegrationTests/LiveExpressionTests.cs). The [search context tests](../tests/Uia.Xpath.IntegrationTests/SearchContextTests.cs) also check chained searches and desktop redirects. See [Validation](validation.md) for the full run.

## Fixture

The [Windows Forms application](../tests/Uia.Xpath.TestApplication/Program.cs) creates a borderless window. In UI Automation (UIA), the two groups each contain two buttons and one editable field. A separate password field sits directly under the window.

```text
Window "XPath fixture"
  Group "Row 0"
    Button "Save"
    Button "Other 0"
    Edit with value "Value 0"
  Group "Row 1"
    Button "Save"
    Button "Other 1"
    Edit with value "Value 1"
  Password edit
```

The scalar cases run in Strict and Compatibility modes. Each returns exactly one value. An empty sequence fails even when the expected value is false. The ordered cases read names from live elements and compare the native identity of the first match with a separate single-element lookup.

## Positions, filters and sets

| Case | Expression | Expected result |
| --- | --- | --- |
| 1 | `count(//Button[1])` | `2` |
| 2 | `count((//Button)[1])` | `1` |
| 3 | `count(//Button[position() mod 2 = 0])` | `2` |
| 4 | `count(//Button[not(@Name='Save')])` | `2` |
| 5 | `count(//Group[Button[@Name='Other 1']])` | `1` |
| 6 | `count(//Button \| //Button)` | `4` |
| 7 | `count(//Button except (//Button)[1])` | `3` |
| 8 | `count(//Button intersect //Group[1]/Button)` | `2` |

## The thirteen axes

| Case | Expression | Expected result |
| --- | --- | --- |
| 9 | `string((//Button)[last()]/preceding::Button[1]/@Name)` | `Save` |
| 10 | `string((//Button)[1]/following::Button[1]/@Name)` | `Other 0` |
| 11 | `string((//Button)[1]/following-sibling::Button/@Name)` | `Other 0` |
| 12 | `string((//Button)[2]/preceding-sibling::Button/@Name)` | `Save` |
| 13 | `count(//Button/ancestor::Window)` | `1` |
| 14 | `count(//Button/ancestor-or-self::*)` | `7` |
| 15 | `count(//Button/parent::Group)` | `2` |
| 16 | `count(//Group/child::Button)` | `4` |
| 17 | `count(//Group/descendant::Button)` | `4` |
| 18 | `count(//Group/descendant-or-self::*)` | `8` |
| 19 | `count(//Button/self::Button)` | `4` |
| 20 | `count(//Button/attribute::Name)` | `4` |
| 21 | `count(self::Window/namespace::*)` | `1` |

## Functions, expressions and quoted values

| Case | Expression | Expected result |
| --- | --- | --- |
| 22 | `count(//Button[matches(@Name, '^Other [01]$')])` | `2` |
| 23 | `count(//Button[ends-with(lower-case(@Name),'ve')])` | `2` |
| 24 | `normalize-space((//Button)[1]/text())` | `Save` |
| 25 | `string-join(for $b in //Button return $b/@Name, ',')` | `Save,Other 0,Save,Other 1` |
| 26 | `some $b in //Button satisfies $b/@Name='Other 1'` | `True` |
| 27 | `//Button => count()` | `4` |
| 28 | `map{'values':[1,2,count(//Button)]}?values?3` | `4` |
| 29 | `fold-left(//Group, 0, function($a,$b){$a+count($b/Button)})` | `4` |
| 30 | `string-join((1 to count(//Button)) ! string(.),'-')` | `1-2-3-4` |
| 31 | `count(//Button[@Name='Save' or @Name='Other 1' and false()])` | `2` |
| 32 | `count(//Button[(: nested (: comment :) :) @Name='Save'])` | `2` |
| 33 | `concat((//Button)[1]/@Name,'a/b=c''d')` | `Savea/b=c'd` |

## Grouped paths, arithmetic and text

| Case | Expression | Expected result |
| --- | --- | --- |
| 34 | `count(//Button[@Name='Save'][2])` | `0` |
| 35 | `count((//Button[@Name='Save'])[2])` | `1` |
| 36 | `count(//Button[0])` | `0` |
| 37 | `count(//Button[last()-1])` | `2` |
| 38 | `count(//Button[position() > last()])` | `0` |
| 39 | `count(//Button/../Button)` | `4` |
| 40 | `count(//Button[starts-with(@Name,'Other') and not(contains(@Name,'1'))])` | `1` |
| 41 | `count(//Group[Edit and Button[@Name='Save']][last()]/Button)` | `2` |
| 42 | `string((//Button)[last()]/preceding::Button[2]/@Name)` | `Other 0` |
| 43 | `string(((//Button)[last()]/preceding::Button)[1]/@Name)` | `Save` |
| 44 | `count(//Group[every $b in Button satisfies $b/@IsEnabled='true'])` | `2` |
| 45 | `upper-case(substring((//Button)[1]/@Name,2))` | `AVE` |
| 46 | `replace((//Button)[2]/@Name,'[0-9]','X')` | `Other X` |
| 47 | `count(distinct-values(//Button/@Name))` | `3` |
| 48 | `sum(//Group ! count(Button))` | `4` |
| 49 | `max(//Button/@Width ! xs:integer(.)) gt 0` | `True` |
| 50 | `count(//Edit[@IsPassword='true']/text())` | `0` |
| 51 | `count(//Button[@Missing])` | `0` |
| 52 | `count(//Button[empty(@Missing)])` | `4` |
| 53 | `if (exists(//Group)) then count(//Group) else -1` | `2` |
| 54 | `count(//Group[./Button[2][contains(@Name,'1')]]/Edit)` | `1` |
| 55 | `string-join(reverse(//Group/@Name),',')` | `Row 1,Row 0` |
| 56 | `string-join(//Button ! lower-case(@Name),';')` | `save;other 0;save;other 1` |
| 57 | `let $a := //Group return count($a/descendant::Edit)` | `2` |
| 58 | `count(//Button[.='Save'])` | `2` |
| 59 | `count(//Group[Edit/text()='Value 1'])` | `1` |
| 60 | `count(//Button[@Name="Save"])` | `2` |
| 61 | `count(//Button[normalize-space(@Name) = 'Save'])` | `2` |
| 62 | `count(//Button[ends-with(@Name,'/a=b')])` | `0` |
| 63 | `count(//Button/@Name/parent::Button)` | `4` |
| 64 | `count(//Button[. is (//Button)[1]])` | `1` |

## Absolute paths inside predicates

The nested absolute path starts at the document. A leading dot keeps the search inside the current group. The node identity test catches accidental changes of context.

| Case | Expression | Expected result |
| --- | --- | --- |
| 65 | `count(//Group[count(//Button)=4])` | `2` |
| 66 | `count(//Group[count(.//Button)=2])` | `2` |
| 67 | `count(//Group[(//Button)[4][@Name='Other 1']])` | `2` |
| 68 | `count(//Group[.//Button[@Name='Other 1']])` | `1` |
| 69 | `count(//Group[//Button[@Name='Other 1']])` | `2` |

## Restricted resource access

These cases expect rejection in both modes before an external resource can be read.

| Case | Expression | Expected result |
| --- | --- | --- |
| 70 | `doc('file:///not-read')` | `UnauthorizedAccessException` |
| 71 | `fn:unparsed-text (: hidden :) ('https://example.invalid')` | `UnauthorizedAccessException` |
| 72 | `Q{http://www.w3.org/2005/xpath-functions}collection()` | `UnauthorizedAccessException` |
| 73 | `function-lookup#2` | `UnauthorizedAccessException` |
| 74 | `environment-variable('PATH')` | `UnauthorizedAccessException` |
| 75 | `parse-xml('<a/>')` | `UnauthorizedAccessException` |
| 76 | `json-doc('x')` | `UnauthorizedAccessException` |
| 77 | `doc-available('ignored')` | `UnauthorizedAccessException` |
| 78 | `fn:unparsed-text-lines#1` | `UnauthorizedAccessException` |
| 79 | `available-environment-variables()` | `UnauthorizedAccessException` |
| 80 | `uri-collection()` | `UnauthorizedAccessException` |
| 81 | `parse-xml-fragment('<foo/>')` | `UnauthorizedAccessException` |

## Element sequences in result order

Arrows separate successive names. Repeated names represent distinct sequence positions.

| Case | Expression | Names in order |
| --- | --- | --- |
| 82 | `(//Button)[last()]/preceding::Button[1]` | `Save` |
| 83 | `((//Button)[last()]/preceding::Button)[1]` | `Save` |
| 84 | `reverse(//Button)` | `Other 1 → Save → Other 0 → Save` |
| 85 | `(//Button[2],//Button[2])` | `Other 0 → Other 1 → Other 0 → Other 1` |
| 86 | `//Button[2] \| //Button[2]` | `Other 0 → Other 1` |
| 87 | `//Button[2] except (//Button)[last()]` | `Other 0` |
| 88 | `//Button[2] intersect //Group[last()]/Button` | `Other 1` |
| 89 | `//Group[Edit[text()='Value 1']]/Button[last()]` | `Other 1` |
| 90 | `//Group[Button[@Name='Other 0']]/following-sibling::Group/Button[2]` | `Other 1` |
| 91 | `//Button[@Name='Other 1']/ancestor::Group/preceding-sibling::Group` | `Row 0` |
| 92 | `for $g in reverse(//Group) return $g/Button[2]` | `Other 1 → Other 0` |
| 93 | `//Group//Button[starts-with(@Name,'Other')]` | `Other 0 → Other 1` |

## Driver aliases and extensions

| Case | Expression | Match count |
| --- | --- | --- |
| 94 | `//button[@name='Save']` | `2` |
| 95 | `//Edit[@Value.Value='Value 1']` | `1` |
| 96 | `//Edit[@ValuePattern.Value='Value 0']` | `1` |
| 97 | `//Edit[@ValueValue='Value 0']` | `1` |
| 98 | `//Edit[@Annotation.DateTime='missing']` | `0` |
| 99 | `//Button[@PartialName='ther']` | `2` |
| 100 | `//Button[@partialAutomationId="save"]` | `2` |
| 101 | `//Group/ObjectModel:Button` | `4` |
| 102 | `//Group/./Button/../Edit` | `2` |
| 103 | `//Button[@Name='@PartialName=//button']` | `0` |
| 104 | `//Edit[@Name='a/b=c']` | `0` |
| 105 | `//Button[@Name='Save']/following-sibling::Edit` | `2` |
