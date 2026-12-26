using AgentLedger.Core.Common;
using AgentLedger.Core.Invoices;

namespace AgentLedger.Core.Tests.Invoices;

public class InvoiceStatusTests
{
    private static Invoice Received() => new(Guid.NewGuid(), "INV-1", "PO-1", new DateOnly(2026, 12, 1), new Money(100m, "EUR"));

    [Fact]
    public void A_mismatched_invoice_can_be_matched_later()
    {
        var invoice = Received();
        invoice.MarkMismatched();
        invoice.MarkMismatched(); // checked again, still wrong

        invoice.MarkMatched();

        Assert.Equal(InvoiceStatus.Matched, invoice.Status);
    }

    [Fact]
    public void A_mismatched_invoice_cannot_be_paid()
    {
        var invoice = Received();
        invoice.MarkMismatched();

        Assert.Throws<InvalidOperationException>(invoice.MarkPaid);
    }

    [Fact]
    public void A_paid_invoice_is_never_checked_again()
    {
        var invoice = Received();
        invoice.MarkMatched();
        invoice.MarkPaid();

        Assert.Throws<InvalidOperationException>(invoice.MarkMatched);
        Assert.Throws<InvalidOperationException>(invoice.MarkMismatched);
    }
}