using EfcToXamarinAndroid.Core.Diagnostics;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    var help = args.Any(arg => arg is "-h" or "--help" or "/?");
    var input = ReadInput(args);

    if (help || string.IsNullOrWhiteSpace(input))
    {
        Console.WriteLine("FinApp diagnostics digest");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  dotnet run --project Tools/DiagnosticsDigest -- <folder-or-zip> [--out digest.md] [--max-chars 60000]");
        Console.WriteLine();
        Console.WriteLine("The input is the folder exported by the app (or the exported ZIP).");
        Console.WriteLine("The output is a Markdown digest ready to paste into an AI assistant.");
        return help ? 0 : 1;
    }

    var output = ReadOption(args, "--out");
    var maxChars = 60000;
    var maxCharsRaw = ReadOption(args, "--max-chars");
    if (!string.IsNullOrWhiteSpace(maxCharsRaw) &&
        int.TryParse(maxCharsRaw, out var parsedMaxChars) &&
        parsedMaxChars > 0)
    {
        maxChars = parsedMaxChars;
    }

    try
    {
        var digest = await DiagnosticsDigestBuilder.BuildAsync(input, maxChars);

        if (string.IsNullOrWhiteSpace(output))
        {
            Console.WriteLine(digest);
        }
        else
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(output));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(output, digest);
            Console.WriteLine($"Digest written to {Path.GetFullPath(output)} ({digest.Length} chars).");
        }

        return 0;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"Failed to build digest: {exception.Message}");
        return 2;
    }
}

static string? ReadOption(string[] args, string name)
{
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
        {
            return args[i + 1];
        }
    }

    return null;
}

static string? ReadInput(string[] args)
{
    for (var i = 0; i < args.Length; i++)
    {
        var arg = args[i];
        if (arg.StartsWith("-", StringComparison.Ordinal))
        {
            if (string.Equals(arg, "--out", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(arg, "--max-chars", StringComparison.OrdinalIgnoreCase))
            {
                i++;
            }

            continue;
        }

        return arg;
    }

    return null;
}
