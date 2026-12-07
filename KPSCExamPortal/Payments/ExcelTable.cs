using System;
using ClosedXML.Excel;

namespace KPSCExamPortal.Payments
{
    /// <summary>
    /// Lays out an admin Excel download as a table: a "Sl. No." column first,
    /// a bold shaded header row (frozen), and a thin border round every cell.
    /// Every value is written as text, so nothing a candidate typed can run as
    /// a formula.
    /// </summary>
    internal static class ExcelTable
    {
        /// <summary>
        /// Writes the header row and rowCount rows to the sheet. headers and
        /// value(row, column) are for the data columns only (zero-based); the
        /// Sl. No. column is added in front. Data columns are width wide, and
        /// wideColumn (zero-based, -1 for none) is wideWidth wide.
        /// </summary>
        public static void Write(IXLWorksheet sheet, string[] headers, int rowCount,
                                 Func<int, int, string> value,
                                 double width, int wideColumn, double wideWidth)
        {
            int lastColumn = headers.Length + 1;

            sheet.Cell(1, 1).SetValue("Sl. No.");

            for (int c = 0; c < headers.Length; c++)
                sheet.Cell(1, c + 2).SetValue(headers[c]);

            for (int r = 0; r < rowCount; r++)
            {
                sheet.Cell(r + 2, 1).SetValue(r + 1);

                for (int c = 0; c < headers.Length; c++)
                    sheet.Cell(r + 2, c + 2).SetValue(value(r, c) ?? "");
            }

            IXLRange header = sheet.Range(1, 1, 1, lastColumn);
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9D9D9");

            IXLRange table = sheet.Range(1, 1, rowCount + 1, lastColumn);
            table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            table.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;

            sheet.Range(1, 1, rowCount + 1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            sheet.SheetView.FreezeRows(1);
            sheet.Column(1).Width = 8;
            sheet.Columns(2, lastColumn).Width = width;

            if (wideColumn >= 0)
                sheet.Column(wideColumn + 2).Width = wideWidth;
        }
    }
}
