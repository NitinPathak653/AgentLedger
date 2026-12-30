using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace AgentLedger.AI.Extraction;

/// <summary>We cannot get usable text out of this file. The message is safe to show to a person.</summary>
public class UnreadablePdfException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Step 17: a program would read more than a person sees. HiddenText is for the audit log, never for a model.</summary>
public sealed class HiddenTextException(string hiddenText)
    : UnreadablePdfException("The PDF contains text that a person cannot see. It was not read; a person has to look at it.")
{
    public string HiddenText { get; } = hiddenText.Length <= 300 ? hiddenText : hiddenText[..300];
}

/// <summary>Reads the text of a PDF. No AI here: a PDF with text in it already contains the letters.</summary>
public static class PdfTextReader
{
    public const int MaxPages = 5;
    private const double SmallestVisibleSize = 4; // points; small print is usually 6 or more
    public const int MaxCharacters = 5_000; // text + prompt + two answers must fit in a context window of 4,096 tokens

    public static string Read(byte[] pdf)
    {
        string text;
        try
        {
            using var document = PdfDocument.Open(pdf);
            if (document.NumberOfPages > MaxPages)
                throw new UnreadablePdfException($"The PDF has {document.NumberOfPages} pages; at most {MaxPages} are allowed.");

            var hidden = string.Concat(document.GetPages().SelectMany(page => page.Letters.Where(l => IsHidden(l, page))).Select(l => l.Value));
            if (hidden.Length > 0) throw new HiddenTextException(hidden);

            text = string.Join("\n", document.GetPages().Select(ReadPage)).Trim();
        }
        catch (Exception ex) when (ex is not UnreadablePdfException) // PdfPig throws many kinds of exception on a broken file
        {
            throw new UnreadablePdfException("The file is not a readable PDF.", ex);
        }

        if (text.Length == 0)
            throw new UnreadablePdfException("The PDF contains no text. It is probably a scan, and we do not read images.");
        if (text.Length > MaxCharacters)
            throw new UnreadablePdfException($"The PDF has {text.Length} characters of text; at most {MaxCharacters} are allowed.");

        return text;
    }

    /// <summary>
    /// Not drawn, too small, almost white, or outside of the page. When in doubt it says yes: a white word on a dark
    /// background is visible, and it is refused all the same. That costs a person two minutes.
    /// </summary>
    private static bool IsHidden(Letter letter, Page page)
    {
        if (string.IsNullOrWhiteSpace(letter.Value)) return false;
        if (letter.RenderingMode is TextRenderingMode.Neither or TextRenderingMode.NeitherClip) return true;
        if (letter.PointSize < SmallestVisibleSize) return true;

        var (red, green, blue) = letter.Color.ToRGBValues();
        if (Math.Min(red, Math.Min(green, blue)) > 0.9) return true; // 0 is black, 1 is white

        var (paper, position) = (page.CropBox.Bounds, letter.StartBaseLine);
        return position.X < paper.Left || position.X > paper.Right || position.Y < paper.Bottom || position.Y > paper.Top;
    }

    /// <summary>
    /// A PDF has no lines and no tables, only words at positions. We rebuild the lines from the
    /// positions, and mark a wide gap with " | ", so that the columns of a table stay visible.
    /// </summary>
    private static string ReadPage(Page page)
    {
        var lines = new List<List<Word>>();
        foreach (var word in page.GetWords().OrderByDescending(Height)) // from the top of the page down
        {
            if (lines.Count == 0 || Height(lines[^1][0]) - Height(word) > 3) lines.Add([]);
            lines[^1].Add(word);
        }
        return string.Join("\n", lines.Select(ReadLine));
    }

    private static string ReadLine(List<Word> words)
    {
        var text = new StringBuilder();
        Word? previous = null;
        foreach (var word in words.OrderBy(w => w.BoundingBox.Left))
        {
            if (previous is not null)
            {
                var gap = word.BoundingBox.Left - previous.BoundingBox.Right;
                text.Append(gap > word.Letters[0].PointSize ? " | " : " ");
            }
            text.Append(word.Text);
            previous = word;
        }
        return text.ToString();
    }

    /// <summary>How high the word stands on the page. In a PDF, zero is at the bottom.</summary>
    private static double Height(Word word) => word.Letters[0].StartBaseLine.Y;
}