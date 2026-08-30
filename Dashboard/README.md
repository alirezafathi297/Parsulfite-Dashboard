# داشبورد گزارش روزانه تحویل - پارس سولفیت شیمیایی

WPF (.NET 8) desktop demo: Persian/RTL data-entry form for the daily delivery
report (product code, quantity, unit, Lab.No, destination, driver), a live
table, a bar chart of quantity per product code, two signature pads, and
Excel/PDF export.

## Prerequisite: install the .NET 8 SDK

This machine currently has the **.NET 8 runtime** but not the **SDK**, so the
project can't be built or run yet. Install it from:

https://dotnet.microsoft.com/download/dotnet/8.0

(pick the ".NET SDK x64" Windows installer). Restart your terminal after
installing, then verify:

```bash
dotnet --version
```

## Run the demo

```bash
dotnet restore
dotnet run --project ParSulfiteDashboard/ParSulfiteDashboard.csproj
```

Or open `ParSulfiteDashboard.sln` in Visual Studio 2022+ and press F5.

## What's included

- `ParSulfiteDashboard/Models/DeliveryEntry.cs` — one delivery-report row.
- `ParSulfiteDashboard/MainWindow.xaml(.cs)` — the shell: banner, the ☰ drawer
  on the right (Esc or a click outside closes it), and the page being shown.
  Pages are created once and kept alive, so a half-filled form survives a trip
  to the other page.
- `ParSulfiteDashboard/Views/DeliveryEntryView.xaml(.cs)` — page one, the RTL
  Persian entry form: date, product code, quantity/Lab.No, signatures, and the
  Excel export.
- `ParSulfiteDashboard/Services/ExcelExportService.cs` — writes the entries
  to a formatted `.xlsx` via ClosedXML.
- **Tag maker (اتیکت)** — page two, `Views/TagMakerView.xaml(.cs)`, reached from
  the drawer. «نوع اتیکت» at the top picks between two tags. **شماره جامبو** is
  the one rebuilt from the company's `اتیکت.docx` template: type the shared
  lines (product code, Lab.No, production date), set the shift and the number
  range, optionally add the «دانه رنگی»/«اسانس» comment. **لیست** is a plain
  sheet of one label repeated — one to three typed lines in B Nazanin, «برگشتی
  F21» or «سولفات سدیم / سبک / 1405/05/23» — with no numbering, no Lab.No and
  no comment; picking it swaps the form down to the label, how many text lines
  the sheet is split into (2–10, always divisible by the label's height) and a
  sheet count. Either prints or saves as PDF. The same page also ships on its
  own, as `TagMaker/` — see that folder's README.
  - `Controls/ListSheetPage.xaml(.cs)`, `Models/ListSheetSpec.cs` — the لیست
    sheet and its run. Same A5 page and margins as the jumbo sheet, so one
    paginator prints both. B Nazanin does not ship with Windows: a machine
    without it falls back to Tahoma, and its لیست sheets come out looking
    different.
  - `Controls/ProductTag.xaml(.cs)` — one tag: four centred lines of bold
    underlined Times New Roman at the template's 18/18/80/16pt, then the
    optional comment line that the «چاپ توضیحات» switch turns on — the colour
    granule and نیدل as one pick of four («بدون دانه رنگی», «بدون دانه رنگی و
    با نیدل», «با دانه رنگی», «با دانه رنگی و نیدل») then the اسانس choice,
    joined by «و», e.g. «با دانه رنگی و نیدل و اسانس رز». Those four labels come
    from `TagSheetSpec.GranuleAndNeedle`, the same call that writes the line. The comment is Persian, so it uses the app's Persian font stack
    and no underline; the tag sits in a DownOnly `Viewbox`, so a comment can
    never push a line off the cell edge and an uncommented tag still prints at
    the template's exact sizes.
  - `Controls/TagSheetPage.xaml(.cs)` — one A5 sheet (148×210mm, 7mm margins,
    two columns 12.7mm apart, three rows), six tag cells. Preview, printer and
    PDF all render this same control, so a sheet can only come out one way. The
    fragrance decides which coloured stock a run belongs on — کارناک and لوش
    والی آبی, رز صورتی, لیمویی زرد — and the preview is tinted to match, with a
    note under it naming the paper to load — شماره جامبو only, since a لیست run
    has no fragrance and so no paper to ask for. `ShowPaper` does the tinting and
    only the preview instance calls it: the printer and the PDF always get white
    sheets, because the colour is the paper's and not ink.
  - `Models/TagSheetSpec.cs` — the run: shared lines, first number, and how many
    numbers it covers. «تکرار شماره در هر سطر» (on by default) prints each
    number twice, both cells of a row, three numbers to a sheet — `1 1 / 2 2
    / 3 3`. Off, each cell gets its own number, six to a sheet, reading left
    to right along each row as in the template — `1 2 / 3 4 / 5 6`. Unused
    cells on the last sheet stay blank. Numbers print as typed, without a
    leading zero. The number is a position within a batch, which the template
    keeps to at most two digits, so a run may not cross 99; the page refuses one
    that would.
  - `Services/PdfExportService.cs` — rasterises each sheet at 300 dpi and wraps
    them in a hand-written multi-page PDF, so the PDF path adds no package
    dependency.
  - `Services/SheetPaginator.cs` — feeds the run to the printer, one sheet per
    page. Printing asks for A5 where the printer offers it, and otherwise
    centres each sheet on the chosen paper at its true physical size (it is
    never scaled up to fill a bigger sheet).

## Notes / next steps for a real deployment

- **Persian font**: the UI falls back through `Vazirmatn, B Nazanin, Tahoma,
  Segoe UI`. Only Tahoma/Segoe UI ship with Windows; for nicer typography,
  install [Vazirmatn](https://github.com/rastikerdar/vazirmatn) (free, OFL
  license) on the target machines, or embed it as an application resource.
- **PDF text is raster, not vector**: sheets are rasterised at 300 dpi and
  embedded as images, which prints correctly but is not selectable or
  searchable. Going vector would mean a second description of the layout, or a
  PDF package (and QuestPDF's community licence, which the project no longer
  uses, has a revenue limit worth checking first).
- **Persistence**: entries currently live in memory only (cleared on close).
  A real version would need a database or local file store, plus product
  master data instead of free-text product code/name.
- **Validation**: only product code, quantity, and Lab.No are required
  right now — extend as needed (e.g. numeric Lab.No format, duplicate row
  checks).
