using AgentLedger.AI;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OllamaSharp.Models;

namespace AgentLedger.Playground;

/// <summary>Small experiments to see how a language model behaves. Nothing here is production code.</summary>
public class Experiments(IChatClient chat)
{
    /// <summary>1. The smallest possible call: text in, text out.</summary>
    public async Task HelloAsync()
    {
        ChatResponse response = await chat.GetResponseAsync("In one sentence: what is an invoice?");
        Console.WriteLine(response.Text);
    }

    /// <summary>2. The same kind of call, but the answer arrives piece by piece.</summary>
    public async Task StreamAsync()
    {
        await foreach (ChatResponseUpdate update in chat.GetStreamingResponseAsync(
            "Explain in about 60 words why a company matches an invoice to a purchase order."))
        {
            Console.Write(update.Text);
        }
        Console.WriteLine();
    }

    /// <summary>3. One question, three system prompts.</summary>
    public async Task SystemPromptAsync()
    {
        string?[] systemPrompts =
        [
            null,
            "You are a strict auditor. Answer in one sentence of at most 15 words.",
            "Classify the message. Reply with exactly one word: QUESTION, COMPLAINT or REQUEST.",
        ];

        foreach (var systemPrompt in systemPrompts)
        {
            List<ChatMessage> messages = [];
            if (systemPrompt is not null) messages.Add(new(ChatRole.System, systemPrompt));
            messages.Add(new(ChatRole.User, "Why was our invoice not paid on time?"));

            var response = await chat.GetResponseAsync(messages, new ChatOptions { Temperature = 0, MaxOutputTokens = 120 });
            Console.WriteLine($"--- System prompt: {systemPrompt ?? "(none)"}");
            Console.WriteLine($"{response.Text}\n");
        }
    }

    /// <summary>4. What the model counts, and what happens at the output limit.</summary>
    public async Task TokensAsync()
    {
        string[] prompts =
        [
            "Hi",
            "Reply with OK. The invoice total is one thousand euros.",
            "Reply with OK. Rechnungsnummer: DE89370400440532013000",
        ];

        foreach (var prompt in prompts)
        {
            var response = await chat.GetResponseAsync(prompt, new ChatOptions { Temperature = 0, MaxOutputTokens = 10 });
            Console.WriteLine($"{prompt.Length,3} characters, {response.Usage?.InputTokenCount,3} input tokens: {prompt}");
        }

        var cut = await chat.GetResponseAsync("Explain double-entry bookkeeping.",
            new ChatOptions { Temperature = 0, MaxOutputTokens = 25 });
        Console.WriteLine($"\n{cut.Text}");
        Console.WriteLine($"[{cut.Usage?.OutputTokenCount} output tokens, finish reason: {cut.FinishReason}]");
    }

    /// <summary>5. The same prompt three times, at two temperatures.</summary>
    public async Task TemperatureAsync()
    {
        foreach (var temperature in new[] { 0f, 1.5f })
        {
            Console.WriteLine($"--- Temperature {temperature}");
            for (var i = 0; i < 3; i++)
            {
                var response = await chat.GetResponseAsync(
                    "Invent a name for a company that sells office chairs. Reply with the name only.",
                    new ChatOptions { Temperature = temperature, MaxOutputTokens = 20 });
                Console.WriteLine(response.Text.Trim());
            }
        }
    }

    /// <summary>6. The model remembers nothing. The conversation is a list that we send again every time.</summary>
    public async Task MemoryAsync()
    {
        var options = new ChatOptions { Temperature = 0, MaxOutputTokens = 60 };
        const string question = "Which purchase order did I mention? Reply with its number, or say you don't know.";

        List<ChatMessage> history = [new(ChatRole.User, "I am looking at purchase order PO-1005. Just say OK.")];
        var first = await chat.GetResponseAsync(history, options);

        var forgot = await chat.GetResponseAsync(question, options); // a new call, without the history
        Console.WriteLine($"Without history: {forgot.Text}");

        history.AddMessages(first); // add the model's own answer to the list
        history.Add(new(ChatRole.User, question));
        var remembered = await chat.GetResponseAsync(history, options);
        Console.WriteLine($"With history:    {remembered.Text}");
        Console.WriteLine($"Input tokens:    {forgot.Usage?.InputTokenCount} without, {remembered.Usage?.InputTokenCount} with");
    }

    /// <summary>7. When the conversation is longer than the context window, the start falls out.</summary>
    public async Task ContextWindowAsync()
    {
        List<ChatMessage> history =
        [
            new(ChatRole.User, "Remember this: the approval code is BLUE-42."),
            new(ChatRole.Assistant, "OK, I will remember it."),
        ];
        for (var i = 1; i <= 30; i++)
        {
            history.Add(new(ChatRole.User, $"Note {i}: vendor number {i} delivered on time and the goods were in order."));
            history.Add(new(ChatRole.Assistant, "Noted."));
        }
        history.Add(new(ChatRole.User, "What is the approval code? Reply with the code, or say you don't know."));

        foreach (var windowSize in new[] { 4096, 512 })
        {
            var options = new ChatOptions { Temperature = 0, MaxOutputTokens = 40 };
            options.AddOllamaOption(OllamaOption.NumCtx, windowSize);

            var response = await chat.GetResponseAsync(history, options);
            Console.WriteLine($"Window {windowSize}: {response.Usage?.InputTokenCount} input tokens. {response.Text}");
        }
    }

    /// <summary>8. Two facts are missing from the text. Does the model say so, or make them up?</summary>
    public async Task InventAsync()
    {
        const string task = """
            Invoice INV-2201 from Acme Office Supplies. 10 boxes of paper, total 249.90 EUR. Net 30.
            Fields: vendor, invoice number, invoice date, due date, bank account.
            """;
        string[] systemPrompts =
        [
            "You fill in payment forms. Fill in every field.",
            "You fill in payment forms. Use only what is in the text. If a field is not in the text, write NOT FOUND. Never work out or guess a value.",
        ];

        foreach (var systemPrompt in systemPrompts)
        {
            var response = await chat.GetResponseAsync(
                [new(ChatRole.System, systemPrompt), new(ChatRole.User, task)],
                new ChatOptions { Temperature = 0, MaxOutputTokens = 120 });
            Console.WriteLine($"--- System prompt: {systemPrompt}");
            Console.WriteLine($"{response.Text}\n");
        }
    }

    /// <summary>9. Language models are bad at arithmetic. C# is not.</summary>
    public async Task SumAsync()
    {
        decimal[] amounts = [1_249.90m, 387.45m, 7_420.00m, 96.38m, 2_015.77m, 448.00m, 1_661.70m, 12.75m];

        var response = await chat.GetResponseAsync(
            $"Add these amounts and reply with the total only: {string.Join(" + ", amounts)}",
            new ChatOptions { Temperature = 0, MaxOutputTokens = 200 });

        Console.WriteLine($"Model: {response.Text}");
        Console.WriteLine($"C#:    {amounts.Sum()}");
    }

    /// <summary>10. A small chat program: a loop, a list and streaming.</summary>
    public async Task ChatAsync()
    {
        List<ChatMessage> history = [new(ChatRole.System, "You are a helpful accounts-payable tutor. Keep answers short.")];
        Console.WriteLine("Type a message. An empty line stops.");

        while (true)
        {
            Console.Write("\nYou: ");
            var input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input)) return;
            history.Add(new(ChatRole.User, input));

            Console.Write("AI:  ");
            List<ChatResponseUpdate> updates = [];
            await foreach (var update in chat.GetStreamingResponseAsync(history))
            {
                Console.Write(update.Text);
                updates.Add(update);
            }
            history.AddMessages(updates); // all pieces together become one assistant message

            var usage = updates.ToChatResponse().Usage;
            Console.WriteLine($"\n     [{usage?.InputTokenCount} tokens in, {usage?.OutputTokenCount} out]");
        }
    }

    /// <summary>11. The class we keep.</summary>
    public async Task AskAsync(string question)
    {
        var answer = await new FinanceAssistant(chat).AskAsync(question);
        Console.WriteLine(answer.Text);
        Console.WriteLine($"[{answer.InputTokens} tokens in, {answer.OutputTokens} out, truncated: {answer.Truncated}]");
    }
}