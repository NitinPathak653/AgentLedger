using AgentLedger.SampleContracts;

var folder = Directory.CreateDirectory(args.FirstOrDefault() ?? "data/contracts");
foreach (var contract in Contracts.All)
{
    var text = contract.ToMarkdown();
    File.WriteAllText(Path.Combine(folder.FullName, contract.FileName), text);
    Console.WriteLine($"{contract.FileName,-30} {text.Length,6:N0} characters");
}