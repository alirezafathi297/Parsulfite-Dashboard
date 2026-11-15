# Delivery voucher layout checks

Run on Windows with the .NET 8 SDK. This checks the actual WPF voucher and
printer layout without sending a job to a physical printer or opening a window.

```powershell
dotnet build Dashboard/Tests/VoucherLayoutChecks/VoucherLayoutChecks.csproj --artifacts-path "$env:TEMP\ParsulfiteVoucherBuild"
& "$env:TEMP\ParsulfiteVoucherBuild\bin\VoucherLayoutChecks\debug\VoucherLayoutChecks.exe"
```

Pass an output directory as the executable's first argument to choose where the
PNG previews are saved. By default they go in `$env:TEMP\ParsulfiteVoucherChecks`.

Numbering checks use temporary history files to exercise initial values,
multiple reports on one day, per-category Lab.No sequences, manual corrections,
date gaps, backdated submissions, legacy unnumbered reports, and reopening the app.
They do not load or change user history.

Material-request checks cover all three request types, separate drafts and headers,
the WAH-FO-08 workbook fields, live pending-row previews, Persian/Arabic decimal
kilogram weights, optional integer package counts, editable packaging, Lab.No,
deadlines/approval roles, edits/cancellation, the five-row limit, category selector
and tab synchronization, zoom, validation, removal and one-page A5 output.

Checks cover embedded B Zar/B Nazanin regular and bold font resolution, the
approximately 197 x 116 mm form measured from the user's ideal printed A5
reference, small paper margins, double rules, and merged
signature boxes, editable preview cells, and placement inside the safe printable
area on landscape, portrait, borderless, A4, and asymmetric-margin pages. Printer
extents exceeding the paper are clamped; unusable printable areas are rejected.
The form keeps its physical size when its content fits; only content that
exceeds the printer's imageable area is reduced, without adding page margins twice.
Border checks render at 300 DPI to verify two separate 0.8-DIP strokes,
and assert that both the A5 sheet and outside form dimensions remain unchanged.
Checks also serialize a one-page A5 XPS print job, exercise missing printer media
capabilities, and verify that exported Excel reports enable one-page fitting
with nonzero margins and preserve their data/artwork.
The serialized print job must contain vector outlines and no font resources or
XPS Glyphs, preventing Cambria font-subsetting failures on affected Windows
runtime versions. Its rendered appearance is compared with the original page.

Product-entry checks use an in-memory data-store fixture without loading or saving
user reports. They exercise product dropdowns, added/removed entry rows, unit
recommendations, repeated products with different weights, category switching,
the seven-row limit, and editing without overwriting unfinished quantities.

History checks cover chronological order, category filtering, searches with Persian,
Arabic-Indic and Latin numbers, Jalali dates, empty results, saved signatures and
metadata, read-only previews, font-independent reprints, and returning to an
unchanged draft. These checks also use in-memory fixtures and do not save reports.
The compact flyout also checks opening a row's preview, returning to the filtered
list, and restoring the form when its closing animation completes.
History-import checks cover original/today metadata, row-specific Lab.No values,
separate editable copies, the seven-row limit, old calendar dates, category-draft
preservation, import choices, and a read-only large preview inside the page. The
preview icon must not create a window, closing the overlay preserves the selected
report, and the import action stays at the top-left beside the heading. Tests do not
show dialogs or write user history.
