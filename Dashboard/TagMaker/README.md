# اتیکت‌ساز پارس سولفیت — standalone tag maker

WPF (.NET 8) desktop app that does one thing: build a run of product tags
(اتیکت) and put them on paper. It makes two of them, picked with «نوع اتیکت» at
the top of the form:

- **شماره جامبو** — the numbered tag off the company's `اتیکت.docx` template.
  Product code, Lab.No, a running number the size of the page, date/shift, and
  an optional comment. Six to an A5 sheet.
- **لیست** — a plain sheet of one label repeated. The label is one, two or three
  typed lines — «برگشتی F21» on its own, or «سولفات سدیم / سبک / 1405/05/23» —
  bold and underlined in **B Nazanin**, every one on the sheet identical. Nothing
  else is on it: no Lab.No, no date, no numbering, no comment.

This is the dashboard's tag-maker page lifted out into its own app — same sheet
layout, same preview/print/PDF pipeline — with the delivery form, the Excel
report and the navigation drawer left behind.

## Run it

From this folder:

```bash
dotnet run --project ParSulfiteTagMaker/ParSulfiteTagMaker.csproj
```

Or open `ParSulfiteTagMaker.sln` in Visual Studio 2022+ and press F5.

## Building the one-file exe

One ~1 MB executable, no folder of DLLs beside it. This is what
`LabelMaker-v1.exe` on the desktop was built from:

```bash
dotnet publish ParSulfiteTagMaker/ParSulfiteTagMaker.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o out
```

The file it writes is `out/ParSulfiteTagMaker.exe`; rename it to whatever the
operators should see. It needs the **.NET 8 Desktop Runtime** on the machine it
runs on. For a machine that has no .NET at all, swap `--self-contained false`
for `--self-contained` — the same command then produces a ~90 MB exe that
carries the runtime with it.

`Assets/logo.ico` (generated from `logo.png`, sizes 16–256) is the exe's icon in
Explorer and on the taskbar; the window's own icon still comes from the PNG.

The app references nothing outside the .NET 8 SDK — no NuGet packages, no
project reference to the dashboard — so the `TagMaker` folder can be moved
anywhere or given its own repository as is.

## Using it

**نوع اتیکت** picks the tag. Choosing «لیست» swaps the form down to the label and
how it sits on the page:

- **تعداد خطوط اتیکت** — یک/دو/سه خط. Picking it shows that many boxes, each
  typed free.
- **تعداد خطوط در برگ** — how many text lines an A5 sheet is split into, 2 to
  10. Only the counts that divide evenly by the label's height are offered, so a
  three-line label gets 3, 6 or 9 and never leaves one hanging off the bottom. It
  opens on 6, the one count that divides by one, two and three alike. Growing or
  shrinking the label moves this to the nearest count that still fits.
- **تعداد برگ** — how many sheets.

A label's printed size does not change with the split: it is laid out at a fixed
size and only shrinks if its row is too small for it, so ten to a sheet are the
same tags as two to a sheet, just closer together.

Everything below is for **شماره جامبو**:

1. **مشخصات اتیکت** — the four printed lines, then the number range: شماره شروع
   (first number) and تعداد شماره (how many numbers the run covers).
2. **تکرار شماره در هر سطر** (on by default) prints each number twice, both
   cells of a row, three numbers to a sheet — `1 1 / 2 2 / 3 3`. Off, each cell
   gets its own number, six to a sheet, reading left to right along each row as
   in the template — `1 2 / 3 4 / 5 6`. Unused cells on the last sheet stay
   blank.
3. **توضیحات اتیکت** — the «چاپ توضیحات» switch decides whether the tags
   carry a comment at all; it is off by default and, while it is off, the
   settings under it are greyed out and nothing extra prints. With it on, every
   tag gets **one** more line under the date/shift line, its parts joined by
   «و»:
   - **دانه رنگی و نیدل** — one pick of four, the first being the default:

     ```
     بدون دانه رنگی
     بدون دانه رنگی و با نیدل
     با دانه رنگی
     با دانه رنگی و نیدل
     ```

     Each button is labelled by `TagSheetSpec.GranuleAndNeedle`, the same call
     that writes the line, so a button can never offer a wording the tag would
     not print. Note the «با» rule: opening with «با دانه رنگی» carries
     through to نیدل, while «بدون دانه رنگی» leaves it needing its own.
   - «اسانس» — one of «بدون اسانس» (the default), «اسانس کارناک», «اسانس رز»،
     «اسانس لوش والی», «اسانس لیمویی». The same «با» rule applies: without the
     colour granule the fragrance reads «با اسانس ...»; with it, none is added.
     «بدون اسانس» is never prefixed either way.

   The box under the pickers shows the exact line before you print. It comes out
   like this:

   ```
   با دانه رنگی و نیدل و بدون اسانس
   بدون دانه رنگی و با اسانس کارناک
   بدون دانه رنگی و با نیدل و با اسانس کارناک
   با دانه رنگی و اسانس رز
   ```
4. The preview on the left is the sheet that will print; قبلی/بعدی page through
   a multi-sheet run, and are disabled when the run is a single sheet.
5. **The preview is tinted the colour of the paper the run belongs on**, and the
   note under it says which stock to load. This is شماره جامبو only — a لیست
   run carries no fragrance, so there is no paper to ask for and the note is not
   shown at all:

   | اسانس | paper |
   | --- | --- |
   | اسانس کارناک، اسانس لوش والی | آبی |
   | اسانس رز | صورتی |
   | اسانس لیمویی | زرد |
   | بدون اسانس, or the comment turned off | سفید |

   **Nothing is ever printed in those colours.** The sheets leave the printer
   and the PDF white, because the colour comes from the stock in the tray, not
   from ink — the tint is a loading reminder and lives only on screen.
6. **چاپ اتیکت** sends the run to a printer, **خروجی PDF** saves it and opens
   the file.
7. **The clock button in the bottom-left corner** opens the history, out of the
   corner it sits in: the last 20 runs, newest first — what each one was, how
   big it was, whether it went to the printer or to a PDF, and when. Clicking a
   row puts that run back in the form exactly as it went out, ready to be
   printed again or edited into the next one. «پاک کردن» empties the list and
   asks first, in the foot of the panel itself. Escape, the button again, or a
   click anywhere outside closes it.

Numbers print as typed, without a leading zero — `1`, not `01`. The number is a
position within a batch, which the template keeps to at most two digits, so a
run may not cross ۹۹; the app refuses one that would.

## What's inside

- `MainWindow.xaml(.cs)` — the whole UI: banner, fields, live preview, action
  bar. (In the dashboard this was `Views/TagMakerView`, hosted in a drawer
  shell.)
- `Controls/ProductTag.xaml(.cs)` — one tag: four centred lines of bold
  underlined Times New Roman at the template's 18/18/80/16pt, then the optional
  comment line, which the template does not have. The comment is Persian, so it
  uses the app's Persian font stack rather than Times New Roman and drops the
  underline, which sits badly under Persian descenders. It is sized so the
  longest wording — «بدون دانه رنگی و با نیدل و با اسانس لوش والی» — still fits one line
  across a cell; wrapping is only the fallback if a longer wording is ever
  added. The tag sits in a `Viewbox` set to `DownOnly` so that a comment can
  never push a line off the cell edge, while an uncommented tag still prints at
  exactly the template's sizes.
- `Controls/TagSheetPage.xaml(.cs)` — one A5 sheet (148×210mm, 7mm margins, two
  columns 12.7mm apart, three rows), six tag cells. Preview, printer and PDF all
  render this same control, so a sheet can only come out one way. Its XAML paints
  it White; `ShowPaper` repaints it as the coloured stock and **only the preview
  instance ever calls it**, which is what keeps the printed sheets white.
- `Controls/ListSheetPage.xaml(.cs)` — the لیست sheet, in **B Nazanin**. Its rows
  are built in code, since how many there are is part of the run. Each label sits
  in one `DownOnly` `Viewbox` — one around the whole label, not around each line,
  so the lines of a label share a scale and a short word like «سبک» is not drawn
  larger than the «سولفات سدیم» above it. Same page and margins as the jumbo
  sheet, so one paginator prints both.
- `Models/ListSheetSpec.cs` — a لیست run: the label's lines, the sheet split, and
  how many sheets. `LineCountsFor` is what keeps the split divisible by the
  label's height. Every label on a sheet is the same, so there is no numbering to
  work out and no page index — which is why the pager is dead on a لیست preview.
- `Models/TagSheetSpec.cs` — the جامبو run: shared lines, the comment, first number,
  how many numbers it covers, and which number lands in which cell. Every word
  the comment can contain, and `BuildComment` which joins them, live here — so
  the dashboard's copy of the page words its tags identically.
- `Services/RunHistoryStore.cs` — **new in the standalone app.** Keeps the last
  20 runs in `%AppData%\ParSulfiteTagMaker\history.json`, newest first, so the
  app opens on the most recent one rather than on an empty form and the history
  panel can offer the rest back. A `last-run.json` left by an earlier build is
  read once and carried into the history, so nothing is lost on the upgrade.
- `Models/RunHistoryEntry.cs` — one row of that panel: a run said back in the
  operator's own terms, with the record carried along so the row can put the run
  back in the form.
- `Services/PdfExportService.cs` — rasterises each sheet at 300 dpi and wraps
  them in a hand-written multi-page PDF, so the PDF path adds no package
  dependency.
- `Services/SheetPaginator.cs` — feeds the run to the printer, one sheet per
  page. Printing asks for A5 where the printer offers it, and otherwise centres
  each sheet on the chosen paper at its true physical size (it is never scaled
  up to fill a bigger sheet).
- `Utils/PersianDate.cs`, `Utils/PersianDigits.cs` — Jalali month/day for the
  date line; Persian digits for the on-screen counts.

## Behaviour that differs from the dashboard page

- **It opens where the last run stopped.** On startup the shared lines, the
  layout and `تعداد شماره` come back from the most recent run, and شماره شروع is
  set to the number after it (or back to ۱ if that run ended at ۹۹). Nothing is
  advanced automatically while the app is open, so a jammed print can be sent
  again unchanged. A run taken from the **history panel** is the other way
  round: it keeps the numbers it was printed with, since the point of reaching
  back for it is to have it again as it was.
- **Lab.No is typed, not derived.** The dashboard worked it out per category and
  per day; there is no delivery record here to derive it from.

## Notes / next steps

- **Persian font**: the UI falls back through `Vazirmatn, B Nazanin, Tahoma,
  Segoe UI`. Only Tahoma/Segoe UI ship with Windows; for nicer typography,
  install [Vazirmatn](https://github.com/rastikerdar/vazirmatn) (free, OFL
  license) on the target machines, or embed it as an application resource. The
  jumbo tag prints in Times New Roman as the template does; the لیست tag prints
  in **B Nazanin**, which does *not* ship with Windows — a machine without it
  falls back to Tahoma and the لیست sheets come out looking different. Worth
  installing the B family on the production machines, or embedding B Nazanin as
  an application resource.
- **Digits on the لیست tag are Persian.** In a right-to-left run WPF substitutes
  ۰-۹ for typed 0-9, so `1405/05/23` prints as `۱۴۰۵/۰۵/۲۳` — right for a date,
  but it also turns `F21` into `F۲۱`, where the Word original had Latin digits.
  To force Latin digits everywhere, add
  `NumberSubstitution.Substitution="European"` to the `ListLine` style in
  `Controls/ListSheetPage.xaml`.
- **PDF text is raster, not vector**: sheets are rasterised at 300 dpi and
  embedded as images, which prints correctly but is not selectable or
  searchable.
- **The tag code now exists twice** — here and in
  `../ParSulfiteDashboard/Views/TagMakerView`. They will drift. Worth deciding
  whether the dashboard's page should go, or whether both should reference a
  shared class library.
- **Product codes are free text.** If a fixed list is wanted, the dashboard's
  `Models/ProductCatalog.cs` already has one to copy.
