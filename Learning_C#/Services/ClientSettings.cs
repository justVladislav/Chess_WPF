using System.IO;
using System.Text.Json;

namespace Learning_C_.Services;

public sealed record ClientSettings
{
    public const string FileName = "appsettings.json";
    // Значение по умолчанию: файла нет или в нём нет ключа.
    // Совпадает с Kestrel:Endpoints в Chess.Server/appsettings.json.
    public string ServerUrl { get; init; } = "http://localhost:7001/chess";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static ClientSettings Load(string[] args)
    {
        ClientSettings settings = ReadFile() ?? new ClientSettings();

        int i = Array.IndexOf(args, "--server");
        if (i >= 0 && i + 1 < args.Length)
            settings = settings with { ServerUrl = args[i + 1] };

        if (!Uri.TryCreate(settings.ServerUrl, UriKind.Absolute, out Uri? uri) ||
            uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                $"ServerUrl must be an http(s) address, got: '{settings.ServerUrl}'");
        }

        return settings;
    }

    private static ClientSettings? ReadFile()
    {
        
        string path = Path.Combine(AppContext.BaseDirectory, FileName);

        return File.Exists(path)
            ? JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(path), Json)
            : null;
    }
}