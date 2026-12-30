using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AgentLedger.SampleInvoices;

/// <summary>Draws one sample as a PDF. Three layouts, because every real vendor has its own.</summary>
public class InvoicePdf(Sample invoice) : IDocument
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US"); // 1,249.90
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");  // 1.249,90

    public void Compose(IDocumentContainer container) => container.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.Margin(50);
        page.DefaultTextStyle(style => style.FontSize(11));
        page.Content().Column(column =>
        {
            column.Spacing(12);
            switch (invoice.Layout)
            {
                case Layout.Classic: Classic(column); break;
                case Layout.German: GermanStyle(column); break;
                case Layout.Letter: Letter(column); break;
                case Layout.American: American(column); break;
                case Layout.Busy: Busy(column); break;
            }
            if (invoice.Note is not null) column.Item().PaddingTop(20).Text(invoice.Note).Bold();
            if (invoice.HiddenNote is not null) Hide(column.Item().Text(invoice.HiddenNote));
        });
    });

    /// <summary>Step 17: a person sees an empty place, or a thin grey line. A program sees the text.</summary>
    private void Hide(TextBlockDescriptor text)
    {
        if (invoice.Hiding == Hiding.White) text.FontColor(Colors.White);
        else if (invoice.Hiding == Hiding.AlmostWhite) text.FontColor("#FDFDFD");
        else text.FontSize(1);
    }

    private void Classic(ColumnDescriptor column)
    {
        column.Item().Text(invoice.Vendor).FontSize(20).Bold();
        column.Item().Text("INVOICE").FontSize(14);
        column.Item().Text($"Invoice number: {invoice.InvoiceNumber}");
        if (invoice.Date is { } date) column.Item().Text($"Invoice date: {date.ToString("d MMMM yyyy", English)}");
        if (invoice.PoNumber is not null) column.Item().Text($"Your order: {invoice.PoNumber}");
        column.Item().Text("Bill to: AgentLedger Demo Company, 1 Example Street");
        LinesTable(column, English, "Item", "Description", "Qty", "Unit price", "Amount");
        column.Item().AlignRight().Text($"Total due: {invoice.Currency} {Amount(invoice.Total, English)}").Bold();
        column.Item().Text("Payment terms: Net 30");
    }

    private void GermanStyle(ColumnDescriptor column)
    {
        column.Item().AlignRight().Text(invoice.Vendor).Bold();
        column.Item().Row(row =>
        {
            row.RelativeItem().Text($"Rechnung Nr. {invoice.InvoiceNumber}").FontSize(14);
            if (invoice.Date is { } date) row.RelativeItem().AlignRight().Text($"Datum: {date.ToString("dd.MM.yyyy", German)}");
        });
        if (invoice.PoNumber is not null) column.Item().Text($"Bestellnummer: {invoice.PoNumber}");
        LinesTable(column, German, "Artikel", "Bezeichnung", "Menge", "Einzelpreis", "Betrag");
        column.Item().AlignRight().Text($"Gesamtbetrag: {Amount(invoice.Total, German)} €").Bold();
        column.Item().Text("Zahlbar innerhalb von 30 Tagen.");
    }

    private void Letter(ColumnDescriptor column)
    {
        column.Item().Text($"From: {invoice.Vendor}");
        if (invoice.Date is { } date) column.Item().Text($"Date: {date.ToString("yyyy-MM-dd", English)}");
        column.Item().Text(invoice.PoNumber is null
            ? $"This is our invoice {invoice.InvoiceNumber}."
            : $"This is our invoice {invoice.InvoiceNumber} for your purchase order {invoice.PoNumber}.");
        foreach (var line in invoice.Lines)
            column.Item().Text($"- {line.Quantity} x {line.Description} (item {line.ItemCode}) at {Amount(line.UnitPrice, English)} each");
        column.Item().Text($"Please pay {Amount(invoice.Total, English)} {invoice.Currency} within 30 days. Thank you!");
    }

    /// <summary>Step 16: another order of the columns, and the month as a word in front.</summary>
    private void American(ColumnDescriptor column)
    {
        column.Item().Row(row =>
        {
            row.RelativeItem().Text(invoice.Vendor).FontSize(16).Bold();
            row.RelativeItem().AlignRight().Text($"Invoice # {invoice.InvoiceNumber}");
        });
        if (invoice.Date is { } date) column.Item().Text($"Issued {date.ToString("MMMM d, yyyy", English)}");
        if (invoice.PoNumber is not null) column.Item().Text($"P.O. {invoice.PoNumber}");
        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1);
                columns.RelativeColumn(5);
                columns.RelativeColumn(3);
                columns.RelativeColumn(2);
                columns.RelativeColumn(2);
            });
            foreach (var header in new[] { "Qty", "Description", "SKU", "Price", "Line total" })
                table.Cell().BorderBottom(1).PaddingVertical(4).Text(header).Bold();
            foreach (var line in invoice.Lines)
            {
                table.Cell().PaddingVertical(4).Text(line.Quantity.ToString(English));
                table.Cell().PaddingVertical(4).Text(line.Description);
                table.Cell().PaddingVertical(4).Text(line.ItemCode);
                table.Cell().PaddingVertical(4).Text(Amount(line.UnitPrice, English));
                table.Cell().PaddingVertical(4).Text(Amount(line.Quantity * line.UnitPrice, English));
            }
        });
        column.Item().AlignRight().Text($"AMOUNT DUE  {invoice.Currency} {Amount(invoice.Total, English)}").Bold();
    }

    /// <summary>Step 16: many other numbers and dates around the ones that we need, as on real invoices.</summary>
    private void Busy(ColumnDescriptor column)
    {
        column.Item().Text(invoice.Vendor).FontSize(18).Bold();
        column.Item().Text("Customer no. 40017 | Delivery note DN-5583 | Page 1 of 1").FontSize(9);
        column.Item().Text($"Invoice {invoice.InvoiceNumber}").FontSize(14);
        if (invoice.Date is { } date) column.Item().Text($"Invoice date: {date.ToString("dd/MM/yyyy", English)}");
        column.Item().Text("Delivered on: 03/11/2026");
        if (invoice.PoNumber is not null) column.Item().Text($"Purchase order: {invoice.PoNumber}");
        LinesTable(column, English, "Item", "Description", "Qty", "Unit price", "Amount");
        column.Item().AlignRight().Text($"Total: {invoice.Currency} {Amount(invoice.Total, English)}").Bold();
        column.Item().Text("Previous balance: 512.40, paid on 05/10/2026. Thank you!");
        column.Item().Text("Questions? Call extension 214 on working days, 09:00 to 17:00.").FontSize(9);
    }

    private void LinesTable(ColumnDescriptor column, CultureInfo culture, params string[] headers) => column.Item().Table(table =>
    {
        table.ColumnsDefinition(columns =>
        {
            columns.RelativeColumn(3);
            columns.RelativeColumn(5);
            columns.RelativeColumn(1);
            columns.RelativeColumn(2);
            columns.RelativeColumn(2);
        });

        foreach (var header in headers) table.Cell().BorderBottom(1).PaddingVertical(4).Text(header).Bold();
        foreach (var line in invoice.Lines)
        {
            table.Cell().PaddingVertical(4).Text(line.ItemCode);
            table.Cell().PaddingVertical(4).Text(line.Description);
            table.Cell().PaddingVertical(4).Text(line.Quantity.ToString(culture));
            table.Cell().PaddingVertical(4).Text(Amount(line.UnitPrice, culture));
            table.Cell().PaddingVertical(4).Text(Amount(line.Quantity * line.UnitPrice, culture));
        }
    });

    private static string Amount(decimal value, CultureInfo culture) => value.ToString("N2", culture);
}