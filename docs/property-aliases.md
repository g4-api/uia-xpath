# UI Automation property aliases

The resolver recognizes 343 dotted spellings for 138 distinct attributes, including the availability flags
for all 35 Windows UI Automation (UIA) patterns in the bundled interop assembly.

Use the tables for [legacy accessibility](#legacy-accessibility), [control patterns](#other-control-patterns),
[geometry](#screen-geometry), [text and styles](#text-and-structured-results) and [availability](#checking-provider-support).

In compatibility mode, a dotted name selects a UIA property or a value derived from a pattern.
For example, `@Legacy.Name` reads `@LegacyIAccessibleName`. The core `@Name` property is separate.
Both attributes can exist on the same control and their values can differ.

```csharp
var saves = window.FindAllByXpath("//Button[@Legacy.Name='Save']");
var first = window.FindByXpath("//Edit[@Legacy.Value='Value 0']");
var actions = window.EvaluateXpath("//Button/@Legacy.DefaultAction");
```

The two-row [test application](learning-path/01-build-and-launch.md) has two **Save** buttons.
Action names depend on the provider and the Windows display language.

## Choosing a spelling

- In compatibility mode, `@Legacy.Name`, `@legacy.name` and `attribute::Legacy.Name` select the same attribute.
  Value comparisons retain case. `@PartialLegacy.Name='av'` tests for a substring.
- In strict mode, use the exact canonical spelling from the left column. For example, use
  `.//Button[@LegacyIAccessibleName='Save']`.
- Aliases apply to named attribute steps. XPath strings and variables retain their original text.
  For example, `@*[name()='LegacyIAccessibleName']` tests the name stored in the document.
- `@*` lists each available property once. Selecting both aliases in an explicit sequence can repeat the same node.
- A missing or unknown member such as `@Legacy.SomePropertyName` selects nothing. Password controls omit value
  attributes even when queried through an alias or wildcard.

## Legacy accessibility

The four dotted prefixes in this table refer to the same UIA pattern. Use the member name that matches the value
you want to read, such as `@Legacy.Role` for the legacy role or `@Legacy.DefaultAction` for the default action.

| Canonical attribute | Compatibility aliases |
| --- | --- |
| `@LegacyIAccessibleChildId` | `@LegacyIAccessible.ChildId`, `@LegacyIAccessiblePattern.ChildId`, `@Legacy.ChildId`, `@LegacyPattern.ChildId` |
| `@LegacyIAccessibleName` | `@LegacyIAccessible.Name`, `@LegacyIAccessiblePattern.Name`, `@Legacy.Name`, `@LegacyPattern.Name` |
| `@LegacyIAccessibleValue` | `@LegacyIAccessible.Value`, `@LegacyIAccessiblePattern.Value`, `@Legacy.Value`, `@LegacyPattern.Value` |
| `@LegacyIAccessibleDescription` | `@LegacyIAccessible.Description`, `@LegacyIAccessiblePattern.Description`, `@Legacy.Description`, `@LegacyPattern.Description` |
| `@LegacyIAccessibleRole` | `@LegacyIAccessible.Role`, `@LegacyIAccessiblePattern.Role`, `@Legacy.Role`, `@LegacyPattern.Role` |
| `@LegacyIAccessibleState` | `@LegacyIAccessible.State`, `@LegacyIAccessiblePattern.State`, `@Legacy.State`, `@LegacyPattern.State` |
| `@LegacyIAccessibleHelp` | `@LegacyIAccessible.Help`, `@LegacyIAccessiblePattern.Help`, `@Legacy.Help`, `@LegacyPattern.Help` |
| `@LegacyIAccessibleKeyboardShortcut` | `@LegacyIAccessible.KeyboardShortcut`, `@LegacyIAccessiblePattern.KeyboardShortcut`, `@Legacy.KeyboardShortcut`, `@LegacyPattern.KeyboardShortcut` |
| `@LegacyIAccessibleSelection` | `@LegacyIAccessible.Selection`, `@LegacyIAccessiblePattern.Selection`, `@Legacy.Selection`, `@LegacyPattern.Selection` |
| `@LegacyIAccessibleDefaultAction` | `@LegacyIAccessible.DefaultAction`, `@LegacyIAccessiblePattern.DefaultAction`, `@Legacy.DefaultAction`, `@LegacyPattern.DefaultAction` |

## Other control patterns

The versioned selection and transform patterns accept both positions of the number in the pattern name.
Inherited members use their base property IDs. For example, `@Transform2.CanMove` and `@Transform.CanMove` select
the same attribute. To require the newer interface, also test `@Transform2.IsAvailable='true'`.

| Canonical attribute | Compatibility aliases |
| --- | --- |
| `@AnnotationAnnotationTypeId` | `@Annotation.AnnotationTypeId`, `@AnnotationPattern.AnnotationTypeId` |
| `@AnnotationAnnotationTypeName` | `@Annotation.AnnotationTypeName`, `@AnnotationPattern.AnnotationTypeName` |
| `@AnnotationAuthor` | `@Annotation.Author`, `@AnnotationPattern.Author` |
| `@AnnotationDateTime` | `@Annotation.DateTime`, `@AnnotationPattern.DateTime` |
| `@AnnotationTarget` | `@Annotation.Target`, `@AnnotationPattern.Target` |
| `@DockDockPosition` | `@Dock.DockPosition`, `@DockPattern.DockPosition` |
| `@DragIsGrabbed` | `@Drag.IsGrabbed`, `@DragPattern.IsGrabbed` |
| `@DragDropEffect` | `@Drag.DropEffect`, `@DragPattern.DropEffect` |
| `@DragDropEffects` | `@Drag.DropEffects`, `@DragPattern.DropEffects` |
| `@DragGrabbedItems` | `@Drag.GrabbedItems`, `@DragPattern.GrabbedItems` |
| `@DropTargetDropTargetEffect` | `@DropTarget.DropTargetEffect`, `@DropTargetPattern.DropTargetEffect` |
| `@DropTargetDropTargetEffects` | `@DropTarget.DropTargetEffects`, `@DropTargetPattern.DropTargetEffects` |
| `@ExpandCollapseExpandCollapseState` | `@ExpandCollapse.ExpandCollapseState`, `@ExpandCollapsePattern.ExpandCollapseState` |
| `@GridRowCount` | `@Grid.RowCount`, `@GridPattern.RowCount` |
| `@GridColumnCount` | `@Grid.ColumnCount`, `@GridPattern.ColumnCount` |
| `@GridItemRow` | `@GridItem.Row`, `@GridItemPattern.Row` |
| `@GridItemColumn` | `@GridItem.Column`, `@GridItemPattern.Column` |
| `@GridItemRowSpan` | `@GridItem.RowSpan`, `@GridItemPattern.RowSpan` |
| `@GridItemColumnSpan` | `@GridItem.ColumnSpan`, `@GridItemPattern.ColumnSpan` |
| `@GridItemContainingGrid` | `@GridItem.ContainingGrid`, `@GridItemPattern.ContainingGrid` |
| `@MultipleViewCurrentView` | `@MultipleView.CurrentView`, `@MultipleViewPattern.CurrentView` |
| `@MultipleViewSupportedViews` | `@MultipleView.SupportedViews`, `@MultipleViewPattern.SupportedViews` |
| `@RangeValueValue` | `@RangeValue.Value`, `@RangeValuePattern.Value` |
| `@RangeValueIsReadOnly` | `@RangeValue.IsReadOnly`, `@RangeValuePattern.IsReadOnly` |
| `@RangeValueMinimum` | `@RangeValue.Minimum`, `@RangeValuePattern.Minimum` |
| `@RangeValueMaximum` | `@RangeValue.Maximum`, `@RangeValuePattern.Maximum` |
| `@RangeValueLargeChange` | `@RangeValue.LargeChange`, `@RangeValuePattern.LargeChange` |
| `@RangeValueSmallChange` | `@RangeValue.SmallChange`, `@RangeValuePattern.SmallChange` |
| `@ScrollHorizontalScrollPercent` | `@Scroll.HorizontalScrollPercent`, `@ScrollPattern.HorizontalScrollPercent` |
| `@ScrollHorizontalViewSize` | `@Scroll.HorizontalViewSize`, `@ScrollPattern.HorizontalViewSize` |
| `@ScrollVerticalScrollPercent` | `@Scroll.VerticalScrollPercent`, `@ScrollPattern.VerticalScrollPercent` |
| `@ScrollVerticalViewSize` | `@Scroll.VerticalViewSize`, `@ScrollPattern.VerticalViewSize` |
| `@ScrollHorizontallyScrollable` | `@Scroll.HorizontallyScrollable`, `@ScrollPattern.HorizontallyScrollable` |
| `@ScrollVerticallyScrollable` | `@Scroll.VerticallyScrollable`, `@ScrollPattern.VerticallyScrollable` |
| `@SelectionSelection` | `@Selection.Selection`, `@SelectionPattern.Selection`, `@Selection2.Selection`, `@SelectionPattern2.Selection`, `@Selection2Pattern.Selection` |
| `@SelectionCanSelectMultiple` | `@Selection.CanSelectMultiple`, `@SelectionPattern.CanSelectMultiple`, `@Selection2.CanSelectMultiple`, `@SelectionPattern2.CanSelectMultiple`, `@Selection2Pattern.CanSelectMultiple` |
| `@SelectionIsSelectionRequired` | `@Selection.IsSelectionRequired`, `@SelectionPattern.IsSelectionRequired`, `@Selection2.IsSelectionRequired`, `@SelectionPattern2.IsSelectionRequired`, `@Selection2Pattern.IsSelectionRequired` |
| `@Selection2FirstSelectedItem` | `@Selection2.FirstSelectedItem`, `@Selection2Pattern.FirstSelectedItem`, `@SelectionPattern2.FirstSelectedItem` |
| `@Selection2LastSelectedItem` | `@Selection2.LastSelectedItem`, `@Selection2Pattern.LastSelectedItem`, `@SelectionPattern2.LastSelectedItem` |
| `@Selection2CurrentSelectedItem` | `@Selection2.CurrentSelectedItem`, `@Selection2Pattern.CurrentSelectedItem`, `@SelectionPattern2.CurrentSelectedItem` |
| `@Selection2ItemCount` | `@Selection2.ItemCount`, `@Selection2Pattern.ItemCount`, `@SelectionPattern2.ItemCount` |
| `@SelectionItemIsSelected` | `@SelectionItem.IsSelected`, `@SelectionItemPattern.IsSelected` |
| `@SelectionItemSelectionContainer` | `@SelectionItem.SelectionContainer`, `@SelectionItemPattern.SelectionContainer` |
| `@SpreadsheetItemFormula` | `@SpreadsheetItem.Formula`, `@SpreadsheetItemPattern.Formula` |
| `@SpreadsheetItemAnnotationObjects` | `@SpreadsheetItem.AnnotationObjects`, `@SpreadsheetItemPattern.AnnotationObjects` |
| `@SpreadsheetItemAnnotationTypes` | `@SpreadsheetItem.AnnotationTypes`, `@SpreadsheetItemPattern.AnnotationTypes` |
| `@StylesStyleId` | `@Styles.StyleId`, `@StylesPattern.StyleId` |
| `@StylesStyleName` | `@Styles.StyleName`, `@StylesPattern.StyleName` |
| `@StylesFillColor` | `@Styles.FillColor`, `@StylesPattern.FillColor` |
| `@StylesFillPatternStyle` | `@Styles.FillPatternStyle`, `@StylesPattern.FillPatternStyle` |
| `@StylesShape` | `@Styles.Shape`, `@StylesPattern.Shape` |
| `@StylesFillPatternColor` | `@Styles.FillPatternColor`, `@StylesPattern.FillPatternColor` |
| `@StylesExtendedProperties` | `@Styles.ExtendedProperties`, `@StylesPattern.ExtendedProperties` |
| `@TableRowHeaders` | `@Table.RowHeaders`, `@TablePattern.RowHeaders` |
| `@TableColumnHeaders` | `@Table.ColumnHeaders`, `@TablePattern.ColumnHeaders` |
| `@TableRowOrColumnMajor` | `@Table.RowOrColumnMajor`, `@TablePattern.RowOrColumnMajor` |
| `@TableItemRowHeaderItems` | `@TableItem.RowHeaderItems`, `@TableItemPattern.RowHeaderItems` |
| `@TableItemColumnHeaderItems` | `@TableItem.ColumnHeaderItems`, `@TableItemPattern.ColumnHeaderItems` |
| `@ToggleToggleState` | `@Toggle.ToggleState`, `@TogglePattern.ToggleState` |
| `@TransformCanMove` | `@Transform.CanMove`, `@TransformPattern.CanMove`, `@Transform2.CanMove`, `@TransformPattern2.CanMove`, `@Transform2Pattern.CanMove` |
| `@TransformCanResize` | `@Transform.CanResize`, `@TransformPattern.CanResize`, `@Transform2.CanResize`, `@TransformPattern2.CanResize`, `@Transform2Pattern.CanResize` |
| `@TransformCanRotate` | `@Transform.CanRotate`, `@TransformPattern.CanRotate`, `@Transform2.CanRotate`, `@TransformPattern2.CanRotate`, `@Transform2Pattern.CanRotate` |
| `@Transform2CanZoom` | `@Transform2.CanZoom`, `@Transform2Pattern.CanZoom`, `@TransformPattern2.CanZoom` |
| `@Transform2ZoomLevel` | `@Transform2.ZoomLevel`, `@Transform2Pattern.ZoomLevel`, `@TransformPattern2.ZoomLevel` |
| `@Transform2ZoomMinimum` | `@Transform2.ZoomMinimum`, `@Transform2Pattern.ZoomMinimum`, `@TransformPattern2.ZoomMinimum` |
| `@Transform2ZoomMaximum` | `@Transform2.ZoomMaximum`, `@Transform2Pattern.ZoomMaximum`, `@TransformPattern2.ZoomMaximum` |
| `@ValueValue` | `@Value.Value`, `@ValuePattern.Value` |
| `@ValueIsReadOnly` | `@Value.IsReadOnly`, `@ValuePattern.IsReadOnly` |
| `@WindowCanMaximize` | `@Window.CanMaximize`, `@WindowPattern.CanMaximize` |
| `@WindowCanMinimize` | `@Window.CanMinimize`, `@WindowPattern.CanMinimize` |
| `@WindowWindowVisualState` | `@Window.WindowVisualState`, `@WindowPattern.WindowVisualState` |
| `@WindowWindowInteractionState` | `@Window.WindowInteractionState`, `@WindowPattern.WindowInteractionState` |
| `@WindowIsModal` | `@Window.IsModal`, `@WindowPattern.IsModal` |
| `@WindowIsTopmost` | `@Window.IsTopmost`, `@WindowPattern.IsTopmost` |

## Screen geometry

Rectangle coordinates are physical screen coordinates. X and Y are synonyms for the left and top edges.
Width and height are edge differences. A clickable point comes directly from UIA. Both coordinates are absent
when the provider reports no point. Zero and negative coordinates are valid.

```xpath
//Button[@BoundingRectangle.Width > 80 and @ClickablePoint.X >= 0]
```

| Canonical attribute | Compatibility aliases |
| --- | --- |
| `@Left` | `@BoundingRectangle.Left`, `@BoundingRectangle.X` |
| `@Top` | `@BoundingRectangle.Top`, `@BoundingRectangle.Y` |
| `@Right` | `@BoundingRectangle.Right` |
| `@Bottom` | `@BoundingRectangle.Bottom` |
| `@Width` | `@BoundingRectangle.Width` |
| `@Height` | `@BoundingRectangle.Height` |
| `@ClickablePointX` | `@ClickablePoint.X` |
| `@ClickablePointY` | `@ClickablePoint.Y` |

## Text and structured results

`@Text.DocumentRange` returns document text. `@Text.SupportedTextSelection` returns the UIA number
`0` for none, `1` for single or `2` for multiple. A text child’s container is a JSON runtime ID.
A caret can have an empty range even when active. Use `@Text2.IsCaretActive` to check its state.

- `@Text.Selection` and `@Text.VisibleRanges` contain JSON arrays of strings in provider order.
  An empty collection is `[]`. A collapsed range is an empty string inside the array.
- `@TextChild.TextRange`, `@Text2.CaretRange`, `@TextEdit.ActiveComposition` and `@TextEdit.ConversionTarget`
  return the text of each available range.
- `@Styles.ExtendedPropertiesAsArray` contains an ordered JSON array of objects with `Name` and `Value`
  fields. Names can be localized and repeated. The original `@Styles.ExtendedProperties` retains the display string.
- Password controls omit text, range, style-array and value data. Availability flags remain readable.
  A child’s text range is also omitted when its container is protected or unavailable.

```xpath
//Document[contains(@Text.DocumentRange, 'Invoice')]
//Edit[@Text.Selection][exists(parse-json(@Text.Selection)?1)]
//Edit[parse-json(@Text.VisibleRanges)?1='Value 1']
//*[@Styles.ExtendedPropertiesAsArray][parse-json(@Styles.ExtendedPropertiesAsArray)?*?Name='Language']
```

Use `EvaluateXpath` to return parsed arrays or individual values. XPath array indexes start at one.
A named property requests that member for the projected controls. A wildcard such as `@*` can read all
available ranges and styles. See the [resource limits](architecture.md#resource-boundaries) for large documents.

| Canonical attribute | Compatibility aliases |
| --- | --- |
| `@TextDocumentRange` | `@Text.DocumentRange`, `@TextPattern.DocumentRange`, `@Text2.DocumentRange`, `@TextPattern2.DocumentRange`, `@Text2Pattern.DocumentRange`, `@TextEdit.DocumentRange`, `@TextEditPattern.DocumentRange` |
| `@TextSupportedTextSelection` | `@Text.SupportedTextSelection`, `@TextPattern.SupportedTextSelection`, `@Text2.SupportedTextSelection`, `@TextPattern2.SupportedTextSelection`, `@Text2Pattern.SupportedTextSelection`, `@TextEdit.SupportedTextSelection`, `@TextEditPattern.SupportedTextSelection` |
| `@TextSelection` | `@Text.Selection`, `@TextPattern.Selection`, `@Text2.Selection`, `@TextPattern2.Selection`, `@Text2Pattern.Selection`, `@TextEdit.Selection`, `@TextEditPattern.Selection` |
| `@TextVisibleRanges` | `@Text.VisibleRanges`, `@TextPattern.VisibleRanges`, `@Text2.VisibleRanges`, `@TextPattern2.VisibleRanges`, `@Text2Pattern.VisibleRanges`, `@TextEdit.VisibleRanges`, `@TextEditPattern.VisibleRanges` |
| `@TextChildTextContainer` | `@TextChild.TextContainer`, `@TextChildPattern.TextContainer` |
| `@TextChildTextRange` | `@TextChild.TextRange`, `@TextChildPattern.TextRange` |
| `@Text2CaretRange` | `@Text2.CaretRange`, `@TextPattern2.CaretRange`, `@Text2Pattern.CaretRange` |
| `@Text2IsCaretActive` | `@Text2.IsCaretActive`, `@TextPattern2.IsCaretActive`, `@Text2Pattern.IsCaretActive` |
| `@TextEditActiveComposition` | `@TextEdit.ActiveComposition`, `@TextEditPattern.ActiveComposition` |
| `@TextEditConversionTarget` | `@TextEdit.ConversionTarget`, `@TextEditPattern.ConversionTarget` |
| `@StylesExtendedPropertiesAsArray` | `@Styles.ExtendedPropertiesAsArray`, `@StylesPattern.ExtendedPropertiesAsArray` |

## Checking provider support

A control can expose one pattern and omit another. For example, a slider may expose its position through
`@Value.Value` while a progress bar exposes a numeric `@RangeValue.Value`.

```xpath
//ProgressBar[@IsRangeValuePatternAvailable='true' and @RangeValue.Value > 50]
```

Compare the flag with `'true'` or `'false'`. An existence test alone also matches a flag whose value is false.
For example, `//Button[@Invoke.IsAvailable='true']` selects buttons reporting Invoke support.

| Canonical attribute | Compatibility aliases |
| --- | --- |
| `@IsAnnotationPatternAvailable` | `@Annotation.IsAvailable`, `@AnnotationPattern.IsAvailable` |
| `@IsCustomNavigationPatternAvailable` | `@CustomNavigation.IsAvailable`, `@CustomNavigationPattern.IsAvailable` |
| `@IsDockPatternAvailable` | `@Dock.IsAvailable`, `@DockPattern.IsAvailable` |
| `@IsDragPatternAvailable` | `@Drag.IsAvailable`, `@DragPattern.IsAvailable` |
| `@IsDropTargetPatternAvailable` | `@DropTarget.IsAvailable`, `@DropTargetPattern.IsAvailable` |
| `@IsExpandCollapsePatternAvailable` | `@ExpandCollapse.IsAvailable`, `@ExpandCollapsePattern.IsAvailable` |
| `@IsGridItemPatternAvailable` | `@GridItem.IsAvailable`, `@GridItemPattern.IsAvailable` |
| `@IsGridPatternAvailable` | `@Grid.IsAvailable`, `@GridPattern.IsAvailable` |
| `@IsInvokePatternAvailable` | `@Invoke.IsAvailable`, `@InvokePattern.IsAvailable` |
| `@IsItemContainerPatternAvailable` | `@ItemContainer.IsAvailable`, `@ItemContainerPattern.IsAvailable` |
| `@IsLegacyIAccessiblePatternAvailable` | `@LegacyIAccessible.IsAvailable`, `@LegacyIAccessiblePattern.IsAvailable`, `@Legacy.IsAvailable`, `@LegacyPattern.IsAvailable` |
| `@IsMultipleViewPatternAvailable` | `@MultipleView.IsAvailable`, `@MultipleViewPattern.IsAvailable` |
| `@IsObjectModelPatternAvailable` | `@ObjectModel.IsAvailable`, `@ObjectModelPattern.IsAvailable` |
| `@IsRangeValuePatternAvailable` | `@RangeValue.IsAvailable`, `@RangeValuePattern.IsAvailable` |
| `@IsScrollItemPatternAvailable` | `@ScrollItem.IsAvailable`, `@ScrollItemPattern.IsAvailable` |
| `@IsScrollPatternAvailable` | `@Scroll.IsAvailable`, `@ScrollPattern.IsAvailable` |
| `@IsSelectionItemPatternAvailable` | `@SelectionItem.IsAvailable`, `@SelectionItemPattern.IsAvailable` |
| `@IsSelectionPattern2Available` | `@Selection2.IsAvailable`, `@SelectionPattern2.IsAvailable`, `@Selection2Pattern.IsAvailable` |
| `@IsSelectionPatternAvailable` | `@Selection.IsAvailable`, `@SelectionPattern.IsAvailable` |
| `@IsSpreadsheetItemPatternAvailable` | `@SpreadsheetItem.IsAvailable`, `@SpreadsheetItemPattern.IsAvailable` |
| `@IsSpreadsheetPatternAvailable` | `@Spreadsheet.IsAvailable`, `@SpreadsheetPattern.IsAvailable` |
| `@IsStylesPatternAvailable` | `@Styles.IsAvailable`, `@StylesPattern.IsAvailable` |
| `@IsSynchronizedInputPatternAvailable` | `@SynchronizedInput.IsAvailable`, `@SynchronizedInputPattern.IsAvailable` |
| `@IsTableItemPatternAvailable` | `@TableItem.IsAvailable`, `@TableItemPattern.IsAvailable` |
| `@IsTablePatternAvailable` | `@Table.IsAvailable`, `@TablePattern.IsAvailable` |
| `@IsTextChildPatternAvailable` | `@TextChild.IsAvailable`, `@TextChildPattern.IsAvailable` |
| `@IsTextEditPatternAvailable` | `@TextEdit.IsAvailable`, `@TextEditPattern.IsAvailable` |
| `@IsTextPattern2Available` | `@Text2.IsAvailable`, `@TextPattern2.IsAvailable`, `@Text2Pattern.IsAvailable` |
| `@IsTextPatternAvailable` | `@Text.IsAvailable`, `@TextPattern.IsAvailable` |
| `@IsTogglePatternAvailable` | `@Toggle.IsAvailable`, `@TogglePattern.IsAvailable` |
| `@IsTransformPattern2Available` | `@Transform2.IsAvailable`, `@TransformPattern2.IsAvailable`, `@Transform2Pattern.IsAvailable` |
| `@IsTransformPatternAvailable` | `@Transform.IsAvailable`, `@TransformPattern.IsAvailable` |
| `@IsValuePatternAvailable` | `@Value.IsAvailable`, `@ValuePattern.IsAvailable` |
| `@IsVirtualizedItemPatternAvailable` | `@VirtualizedItem.IsAvailable`, `@VirtualizedItemPattern.IsAvailable` |
| `@IsWindowPatternAvailable` | `@Window.IsAvailable`, `@WindowPattern.IsAvailable` |

Check [driver compatibility](compatibility.md) for search boundaries and tree views.
See [validation](validation.md) for the coverage of aliases and provider-specific values.
