using System;
using System.Collections.Generic;

namespace ParSulfiteDashboard.Models;

/// <summary>One delivery line of a voucher, as it lands on the printed form.</summary>
public class DeliveryVoucherRow
{
    public int LabNo { get; init; }

    public string Unit { get; init; } = string.Empty;

    public int Quantity { get; init; }

    public string ProductCode { get; init; } = string.Empty;

    /// <summary>
    /// Set for the line still being typed, which the export includes but that
    /// nothing has registered yet. The preview marks it so the operator can tell
    /// what they are about to add from what is already filed; it is a screen
    /// affordance only and never reaches the workbook.
    /// </summary>
    public bool IsPending { get; init; }

    /// <summary>
    /// Set for a line carried over from the last report as a suggestion. It is
    /// drawn faint and is on the page only until it is taken up or dropped —
    /// writing in it makes it a line of this report.
    /// </summary>
    public bool IsSuggested { get; init; }
}

/// <summary>
/// One voucher block of the daily report — the company's WAH-FO-21 form, which
/// carries a single category's deliveries for one day. The workbook holds four
/// of these, so the report is previewed and paged one block at a time.
/// </summary>
public class DeliveryVoucherSpec
{
    /// <summary>
    /// Data lines a block has room for. Must match ExcelReportService, which
    /// writes this many and drops the rest.
    /// </summary>
    public const int RowsPerVoucher = 7;

    public DateTime ReportDate { get; init; } = DateTime.Today;

    /// <summary>The report's شماره; null leaves its box empty for the pen.</summary>
    public int? Number { get; init; }

    /// <summary>Null on the empty form, before anything has been entered.</summary>
    public ProductCategory? Category { get; init; }

    public IReadOnlyList<DeliveryVoucherRow> Rows { get; init; } = Array.Empty<DeliveryVoucherRow>();

    /// <summary>
    /// How many of the sheet's lines can be written on: the ones already on the
    /// page, plus the first empty one, which starts a new line when it is
    /// written in. The rest are out of reach until the page reaches them.
    /// </summary>
    public int EditableRows { get; init; }

    /// <summary>
    /// Whether each signature is on the block. The export takes all three from
    /// the block's first line, so these follow that line and not the form.
    /// </summary>
    public bool LabOfficerSignature { get; init; }

    public bool WarehouseReceiverSignature { get; init; }

    public bool ProductionDelivererSignature { get; init; }

    /// <summary>Lines past what the form has room for, which the export drops.</summary>
    public int DroppedRows => Math.Max(0, Rows.Count - RowsPerVoucher);
}
