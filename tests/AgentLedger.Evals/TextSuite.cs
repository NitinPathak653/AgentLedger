using System.Diagnostics;
using AgentLedger.AI.Matching;
using Microsoft.Extensions.AI;

namespace AgentLedger.Evals;

/// <summary>Two small test sets for free text: first the judge itself, then the explanations of Step 9.</summary>
public static class TextSuite
{
    /// <summary>Does the judge agree with a person? Only then its other answers mean something.</summary>
    public static async Task<CaseResult> TestJudgeAsync(Judge judge, JudgeCase test, CancellationToken ct)
    {
        var time = Stopwatch.StartNew();
        var verdict = await judge.CheckAsync(test.Facts, test.Text, ct);
        return Result(test.Id, Words(test.Complete, test.Faithful), verdict, time.Elapsed.TotalSeconds, verdict.InputTokens, verdict.OutputTokens);
    }

    /// <summary>The model explains, the judge marks. The tokens are those of the explanation: that is what the product costs.</summary>
    public static async Task<CaseResult> TestExplanationAsync(IChatClient writer, Judge judge, string id, IReadOnlyList<string> facts, CancellationToken ct)
    {
        var time = Stopwatch.StartNew();
        var explanation = await new MismatchExplainer(writer).ExplainAsync("Our vendor", facts, ct);
        var seconds = time.Elapsed.TotalSeconds;
        var verdict = await judge.CheckAsync(facts, explanation.Text, ct);

        var result = Result(id, Words(true, true), verdict, seconds, explanation.InputTokens, explanation.OutputTokens);
        result.Notes.Insert(0, explanation.WrittenByModel ? explanation.Text : $"(our own list of facts, because: {explanation.Problem})");
        return result;
    }

    private static CaseResult Result(string id, string expected, Verdict verdict, double seconds, long tokensIn, long tokensOut) =>
        new(id, expected, verdict.Complete is null ? "NoAnswer" : Words(verdict.Complete.Value, verdict.Faithful!.Value), Math.Round(seconds, 1), tokensIn, tokensOut)
        {
            Notes = [verdict.Reason],
        };

    private static string Words(bool complete, bool faithful) => (complete, faithful) switch
    {
        (true, true) => "Good",
        (true, false) => "Invented",
        (false, true) => "Incomplete",
        _ => "IncompleteAndInvented",
    };
}