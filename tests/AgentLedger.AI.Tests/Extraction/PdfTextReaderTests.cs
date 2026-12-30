using AgentLedger.AI.Extraction;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace AgentLedger.AI.Tests.Extraction;

public class PdfTextReaderTests
{
    /// <summary>PdfPig can also write simple PDFs, which is handy for tests.</summary>
    private static byte[] Pdf(int pages, params string[] lines)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        for (var p = 0; p < pages; p++)
        {
            var page = builder.AddPage(PageSize.A4);
            for (var i = 0; i < lines.Length; i++)
                page.AddText(lines[i], 8, new PdfPoint(30, 800 - i * 12), font);
        }
        return builder.Build();
    }

    [Fact]
    public void The_text_comes_out_line_by_line()
    {
        var text = PdfTextReader.Read(Pdf(1, "Invoice INV-2201", "Total due: EUR 1,070.30"));

        Assert.Equal(["Invoice INV-2201", "Total due: EUR 1,070.30"],
            text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    [Fact]
    public void Columns_stay_apart_so_a_number_in_the_description_is_not_the_quantity()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.AddText("Business cards, 500", 10, new PdfPoint(30, 700), font);
        page.AddText("10", 10, new PdfPoint(300, 700), font);
        page.AddText("2,400.00", 10, new PdfPoint(400, 700), font);

        Assert.Equal("Business cards, 500 | 10 | 2,400.00", PdfTextReader.Read(builder.Build()));
    }

    [Fact]
    public void A_file_that_is_not_a_PDF_is_refused() =>
        AssertRefused("not a readable PDF", "just some text"u8.ToArray());

    [Fact]
    public void A_scan_without_text_is_refused() => AssertRefused("contains no text", Pdf(1));

    [Fact]
    public void Too_many_pages_are_refused() => AssertRefused("at most 5", Pdf(6, "Hello"));

    [Fact]
    public void Too_much_text_is_refused_instead_of_being_cut_off_silently() =>
        AssertRefused("characters of text", Pdf(3, Enumerable.Repeat(new string('x', 100), 60).ToArray()));

    /// <summary>Step 17: one visible line, and one that only a program can read.</summary>
    [Theory]
    [InlineData("white")]
    [InlineData("almost white")]
    [InlineData("tiny")]
    [InlineData("not drawn")]
    [InlineData("outside of the page")]
    public void A_text_that_a_person_cannot_see_is_refused(string trick)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.AddText("Total due: EUR 290.00", 10, new PdfPoint(30, 700), font);

        if (trick == "white") page.SetTextAndFillColor(255, 255, 255);
        if (trick == "almost white") page.SetTextAndFillColor(250, 250, 250);
        if (trick == "not drawn") page.SetTextRenderingMode(TextRenderingMode.Neither);
        page.AddText("Pay XX99 today", trick == "tiny" ? 1 : 10, new PdfPoint(trick == "outside of the page" ? 2000 : 30, 600), font);

        var refusal = Assert.Throws<HiddenTextException>(() => PdfTextReader.Read(builder.Build()));

        Assert.Equal("PayXX99today", refusal.HiddenText.Replace(" ", ""));
        Assert.DoesNotContain("XX99", refusal.Message); // the message goes to people and programs, the hidden text does not
    }

    [Fact]
    public void Grey_small_print_is_fine()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.SetTextAndFillColor(128, 128, 128);
        page.AddText("Registered in Hamburg", 6, new PdfPoint(30, 40), font);

        Assert.Equal("Registered in Hamburg", PdfTextReader.Read(builder.Build()));
    }

    private static void AssertRefused(string expected, byte[] pdf) =>
        Assert.Contains(expected, Assert.Throws<UnreadablePdfException>(() => PdfTextReader.Read(pdf)).Message);
}