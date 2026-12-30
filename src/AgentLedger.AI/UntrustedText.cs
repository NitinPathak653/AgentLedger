namespace AgentLedger.AI;

/// <summary>for every text from outside that goes into a prompt between markers such as &lt;invoice&gt;.</summary>
public static class UntrustedText
{
    /// <summary>Without real angle brackets, no text can close our markers and pretend to be the rest of the prompt.</summary>
    public static string WithoutMarkers(string text) => text.Replace('<', '‹').Replace('>', '›');
}