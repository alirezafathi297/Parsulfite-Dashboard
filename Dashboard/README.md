# Parsulfite Dashboard

Parsulfite Dashboard is a Persian-language Windows desktop app for daily warehouse deliveries and product labels. It uses WPF and .NET 8.

## Daily work

- **تحویل روزانه** has separate forms for روانساز, شوینده and متابی سولفیت. Enter products in کالا و مقدار and add them to the voucher. Each A5 landscape voucher holds up to seven rows. Lab.No is used for روانساز and شوینده. The متابی سولفیت voucher leaves that column blank.
- **ثبت اطلاعات** saves the voucher to its category history. Use history to search, preview, reprint, remove, or import a saved voucher with either its original header and Lab.No or today's values. Removed reports are retained in storage as numbering references. Printing and Excel export are available from the delivery form.
- **تاریخ** defaults to the system date. Changing it suggests a **شماره** from the selected report date. The form reuses that date’s saved number or adds one to the latest earlier numbered report. You can still edit the suggested number. **Lab.No** advances by one after each submitted report, separately for روانساز and شوینده, including multiple reports on the same day; calendar gaps do not advance it.
- **ساخت اتیکت محصول** creates and previews A5 labels for printing or PDF export. The [standalone label maker](TagMaker/README.md) uses the same label history.
- **فرم ثبت درخواست مواد اولیه از انبار** opens from the main menu and follows the supplied WAH-FO-08 workbook: five material rows with description, product code, R/P specifications, kilogram weight, packaging, optional package count and Lab.No. It includes the requested delivery date/time, production supervisor, approver and four handover roles. The page uses the daily-delivery layout, category selector, preview tabs, scrolling and zoom. روانساز, شوینده and متابی سولفیت each keep a separate in-memory draft, including pending row edits. The A5 landscape preview updates as you type and can be printed. The request uses the same date picker and number suggestions as daily delivery. Printing a request leaves delivery history and its numbering references intact. Request drafts are cleared when the app closes.
- **مقادیر مواد اولیه شوینده** shows each recipe’s Excel preview with row labels from Sheet1 column NM. Use **نمایش ردیف‌های پنهان** to show the worksheet’s hidden rows.

## Build and run

From the repository root on Windows with the .NET 8 SDK:

```powershell
dotnet run --project Dashboard/ParSulfiteDashboard/ParSulfiteDashboard.csproj --artifacts-path "$env:TEMP\ParsulfiteAppBuild"
```

For an x64 PC that already has the .NET 8 Desktop Runtime, publish a framework-dependent single-file build:

```powershell
dotnet publish Dashboard/ParSulfiteDashboard/ParSulfiteDashboard.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None --artifacts-path "$env:TEMP\ParsulfitePublish"
```

## Local data

| Data | Location |
| --- | --- |
| Delivery history and starting Lab.No values | `%APPDATA%\ParSulfiteDashboard\` in `ravansaz.json`, `shooyande.json` and `metabisulfite.json` |
| Label run history | `%APPDATA%\ParSulfiteTagMaker\history.json` |

Copy both folders with the apps closed to back up or move history. Delivery drafts stay in memory until submitted. Builds that used a single `data.json` keep it as `data.json.migrated` after migration.

## Code and checks

The main project is in [ParSulfiteDashboard](ParSulfiteDashboard/). `Views` contains the entry forms and history, `Controls` contains the printable previews, and `Services` handles persistence, printing, and export. `Assets` contains the report template and bundled fonts.

To refresh the bundled detergent recipes, save the recalculated workbook in Excel, then run `python Dashboard/Tools/build_detergent_catalog.py "path-to-workbook.xlsx"` with `openpyxl` installed and rebuild the dashboard.

Run the [voucher regression checks](Tests/VoucherLayoutChecks/README.md) for product entry, history, voucher layout, printer sizing, XPS, and Excel export. They use test data and do not send physical print jobs.
