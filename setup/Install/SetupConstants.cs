using System.Runtime.Versioning;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// The constants' values while setup runs (TDD 4.4): Windows' folders from an <see cref="IInstallPlaces"/>, the
/// installation's own once they are chosen, the messages of setup's language, and the switches on its command line.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SetupConstants(IInstallPlaces places, Language language, IReadOnlyDictionary<string, string>? parameters = null)
    : IConstantValues
{
    /// <summary>The installation folder, for <c>{app}</c> and <c>{uninstallexe}</c>.  Null until it is chosen.</summary>
    public string? AppFolder { get; set; }

    /// <summary>The Start menu folder's name, for <c>{group}</c>.  Null until it is chosen.</summary>
    public string? GroupName { get; set; }

    public string? Value(string name) => name switch
    {
        "app" => AppFolder,
        "group" => GroupName is null || Value("autoprograms") is not { } programs ? null : Path.Combine(programs, GroupName),
        "uninstallexe" => AppFolder is null ? null : Path.Combine(AppFolder, Installer.UninstallerName),
        _ when name.StartsWith("auto", StringComparison.Ordinal) => places.Folder(Auto(name[4..])),
        _ => places.Folder(name),
    };

    public string CustomMessage(string name, IReadOnlyList<string> arguments) => language.CustomMessage(name, arguments);

    public string? Parameter(string name)
    {
        if (parameters is null) return null;
        foreach (var (key, value) in parameters)
        {
            if (key.Equals(name, StringComparison.OrdinalIgnoreCase)) return value;
        }

        return null;
    }

    /// <summary>A text with its constants' values put in.</summary>
    public string Expand(string text) => Constants.Expand(text, this);

    /// <summary>
    /// The constant an <c>auto</c> constant stands for, from what follows <c>auto</c> in its name: the
    /// <c>common</c> one in an installation for all users, the <c>user</c> one otherwise.  One person has a single
    /// Program Files and a single Common Files, whatever the number after the name.
    /// </summary>
    private string Auto(string rest)
    {
        if (places.AllUsers) return "common" + rest;
        if (rest.StartsWith("pf", StringComparison.Ordinal)) return "userpf";
        if (rest.StartsWith("cf", StringComparison.Ordinal)) return "usercf";
        return "user" + rest;
    }
}
