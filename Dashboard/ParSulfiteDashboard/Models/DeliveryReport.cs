using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace ParSulfiteDashboard.Models;

/// <summary>One product line of a report — a row of the voucher.</summary>
public class ReportLine
{
    public ProductCategory Category { get; set; }

    public string ProductCode { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public string Unit { get; set; } = string.Empty;

    public int LabNo { get; set; }

    /// <summary>Printed row, zero-based. Older reports use the line's list position.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? VoucherRowIndex { get; set; }
}

/// <summary>
/// One daily delivery report: a single voucher page of up to
/// <see cref="MaxLines"/> product lines, filled in and registered together.
/// Each category is reported on a form of its own, so every line of a report
/// is of its <see cref="Category"/>.
/// </summary>
public class DeliveryReport
{
    /// <summary>Rows the printed form has room for.</summary>
    public const int MaxLines = 7;

    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Removed from history and suggestions; retained only as a numbering reference.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>The product category the report is for — the file it is kept in.</summary>
    public ProductCategory Category { get; set; }

    /// <summary>The delivery date the report is for — what prints as تاریخ.</summary>
    public DateTime ReportDate { get; set; }

    /// <summary>
    /// The report's شماره, suggested from the system day and editable on the
    /// form. Null when it was left for the pen.
    /// </summary>
    public int? Number { get; set; }

    /// <summary>When ثبت اطلاعات was pressed.</summary>
    public DateTime SubmittedAt { get; set; }

    public List<ReportLine> Lines { get; set; } = new();

    public IEnumerable<(int Row, ReportLine Line)> PositionedLines() =>
        Lines.Select((line, index) => (line.VoucherRowIndex ?? index, line));

    /// <summary>
    /// Whether each signature is on the report. The artwork itself is fixed and
    /// lives in Assets/, so only the choice is stored.
    /// </summary>
    public bool LabOfficerSignature { get; set; }

    public bool WarehouseReceiverSignature { get; set; }

    public bool ProductionDelivererSignature { get; set; }
}
