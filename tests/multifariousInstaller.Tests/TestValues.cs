namespace MultifariousInstaller.Tests;

/// <summary>Values for constants, as setup would give them.</summary>
internal sealed class TestValues : IConstantValues
{
    public Dictionary<string, string> Folders { get; } = new()
    {
        ["app"] = @"C:\Programs\Sample Notes",
        ["group"] = @"C:\Start Menu\Sample Notes",
        ["sd"] = @"C:\",
    };

    public Dictionary<string, string> Parameters { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Value(string name) => Folders.GetValueOrDefault(name);

    public string CustomMessage(string name, IReadOnlyList<string> arguments) =>
        arguments.Count == 0 ? $"<{name}>" : $"<{name}:{string.Join("|", arguments)}>";

    public string? Parameter(string name) => Parameters.GetValueOrDefault(name);
}
