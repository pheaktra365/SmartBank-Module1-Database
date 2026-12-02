using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SmartBank.Application.DTOs;
using SmartBank.Application.Interfaces;

namespace SmartBank.Infrastructure.Services;

public class StatementExporter : IStatementExporter
{
    static StatementExporter()
    {
        // Free for individuals and companies under USD 1M annual revenue - see questpdf.com/license
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] ToPdf(StatementData d)
    {
        var fmt = d.Account.Currency == "KHR" ? "N0" : "N2";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(9));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("SmartBank").FontSize(20).Bold().FontColor(Colors.Blue.Darken3);
                            c.Item().Text(d.Account.BranchName);
                        });
                        row.RelativeItem().AlignRight().Column(c =>
                        {
                            c.Item().AlignRight().Text("ACCOUNT STATEMENT").FontSize(14).Bold();
                            c.Item().AlignRight().Text($"{d.From:dd MMM yyyy} - {d.To:dd MMM yyyy}");
                        });
                    });
                    col.Item().PaddingVertical(8).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"Account holder: {d.Account.CustomerName}").Bold();
                            c.Item().Text($"Account number: {d.Account.AccountNo}");
                            c.Item().Text($"Type / Currency: {d.Account.AccountType} / {d.Account.Currency}");
                        });
                        row.RelativeItem().AlignRight().Column(c =>
                        {
                            c.Item().AlignRight().Text($"Opening balance: {d.OpeningBalance.ToString(fmt)}");
                            c.Item().AlignRight().Text($"Total credits: {d.TotalCredits.ToString(fmt)}");
                            c.Item().AlignRight().Text($"Total debits: {d.TotalDebits.ToString(fmt)}");
                            c.Item().AlignRight().Text($"Closing balance: {d.ClosingBalance.ToString(fmt)}").Bold();
                        });
                    });
                });

                page.Content().PaddingTop(12).Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(78);   // date
                        c.ConstantColumn(110);  // reference
                        c.RelativeColumn();     // description
                        c.ConstantColumn(70);   // debit
                        c.ConstantColumn(70);   // credit
                        c.ConstantColumn(80);   // balance
                    });

                    table.Header(h =>
                    {
                        h.Cell().Element(HeaderCell).Text("Date");
                        h.Cell().Element(HeaderCell).Text("Reference");
                        h.Cell().Element(HeaderCell).Text("Description");
                        h.Cell().Element(HeaderCell).AlignRight().Text("Debit");
                        h.Cell().Element(HeaderCell).AlignRight().Text("Credit");
                        h.Cell().Element(HeaderCell).AlignRight().Text("Balance");
                    });

                    if (d.Transactions.Count == 0)
                    {
                        table.Cell().ColumnSpan(6).Element(BodyCell).AlignCenter().Text("No transactions in this period.");
                    }

                    foreach (var t in d.Transactions)
                    {
                        table.Cell().Element(BodyCell).Text(t.CreatedAt.ToString("dd/MM/yyyy HH:mm"));
                        table.Cell().Element(BodyCell).Text(t.ReferenceNo);
                        table.Cell().Element(BodyCell).Text($"{t.TxnType.Replace('_', ' ')} - {t.Description}");
                        table.Cell().Element(BodyCell).AlignRight().Text(t.IsCredit ? "" : t.Amount.ToString(fmt));
                        table.Cell().Element(BodyCell).AlignRight().Text(t.IsCredit ? t.Amount.ToString(fmt) : "");
                        table.Cell().Element(BodyCell).AlignRight().Text(t.BalanceAfter.ToString(fmt));
                    }
                });

                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text($"Generated {d.GeneratedAt:dd MMM yyyy HH:mm}. This is a computer-generated statement.")
                        .FontSize(7).FontColor(Colors.Grey.Darken1);
                    row.ConstantItem(80).AlignRight().Text(x =>
                    {
                        x.Span("Page ");
                        x.CurrentPageNumber();
                        x.Span(" / ");
                        x.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }

    public byte[] ToExcel(StatementData d)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Statement");
        var money = d.Account.Currency == "KHR" ? "#,##0" : "#,##0.00";

        ws.Cell(1, 1).Value = "SmartBank - Account Statement";
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        ws.Cell(2, 1).Value = "Account holder"; ws.Cell(2, 2).Value = d.Account.CustomerName;
        ws.Cell(3, 1).Value = "Account number"; ws.Cell(3, 2).Value = d.Account.AccountNo;
        ws.Cell(4, 1).Value = "Currency";       ws.Cell(4, 2).Value = d.Account.Currency;
        ws.Cell(5, 1).Value = "Period";         ws.Cell(5, 2).Value = $"{d.From:yyyy-MM-dd} to {d.To:yyyy-MM-dd}";
        ws.Cell(6, 1).Value = "Opening balance"; ws.Cell(6, 2).Value = (double)d.OpeningBalance;
        ws.Cell(7, 1).Value = "Closing balance"; ws.Cell(7, 2).Value = (double)d.ClosingBalance;
        ws.Range(6, 2, 7, 2).Style.NumberFormat.Format = money;
        ws.Range(2, 1, 7, 1).Style.Font.SetBold();

        const int headerRow = 9;
        string[] headers = { "Date", "Reference", "Type", "Description", "Debit", "Credit", "Balance" };
        for (var i = 0; i < headers.Length; i++) ws.Cell(headerRow, i + 1).Value = headers[i];
        var header = ws.Range(headerRow, 1, headerRow, headers.Length);
        header.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#1F4E79")).Font.SetFontColor(XLColor.White);

        var r = headerRow + 1;
        foreach (var t in d.Transactions)
        {
            ws.Cell(r, 1).Value = t.CreatedAt;
            ws.Cell(r, 1).Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
            ws.Cell(r, 2).Value = t.ReferenceNo;
            ws.Cell(r, 3).Value = t.TxnType;
            ws.Cell(r, 4).Value = t.Description ?? "";
            if (t.IsCredit) ws.Cell(r, 6).Value = (double)t.Amount;
            else ws.Cell(r, 5).Value = (double)t.Amount;
            ws.Cell(r, 7).Value = (double)t.BalanceAfter;
            r++;
        }
        if (r > headerRow + 1)
        {
            ws.Range(headerRow + 1, 5, r - 1, 7).Style.NumberFormat.Format = money;
            ws.Cell(r, 4).Value = "Totals";
            ws.Cell(r, 4).Style.Font.SetBold();
            ws.Cell(r, 5).FormulaA1 = $"SUM(E{headerRow + 1}:E{r - 1})";
            ws.Cell(r, 6).FormulaA1 = $"SUM(F{headerRow + 1}:F{r - 1})";
            ws.Range(r, 5, r, 6).Style.NumberFormat.Format = money;
            ws.Range(r, 5, r, 6).Style.Font.SetBold();
        }

        ws.SheetView.FreezeRows(headerRow);
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static IContainer HeaderCell(IContainer c) =>
        c.Background(Colors.Blue.Darken3).PaddingVertical(4).PaddingHorizontal(3).DefaultTextStyle(x => x.FontColor(Colors.White).Bold());

    private static IContainer BodyCell(IContainer c) =>
        c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingHorizontal(3);
}
