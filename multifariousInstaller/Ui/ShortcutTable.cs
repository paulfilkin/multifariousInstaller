using System.Windows.Input;

namespace MultifariousInstaller.Ui;

/// <summary>Where a command's shortcut works (TDD 8.4).  Window overlaps every other.</summary>
public enum ShortcutScope
{
    Window,

    /// <summary>The script editor (TDD 8.5), while the keyboard is in it.</summary>
    Editor,
}

/// <summary>A key with its modifiers.  Number-pad Plus, Minus and digits count as the main keyboard's.</summary>
public readonly record struct Shortcut(Key Key, ModifierKeys Modifiers)
{
    /// <summary>Reads the form <see cref="ToString"/> writes ("Ctrl+Shift+L"); null for anything else.</summary>
    public static Shortcut? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": modifiers |= ModifierKeys.Control; break;
                case "shift": modifiers |= ModifierKeys.Shift; break;
                case "alt": modifiers |= ModifierKeys.Alt; break;
                default: return null;
            }
        }
        return Enum.TryParse<Key>(parts[^1], true, out var key) && key != Key.None ? new Shortcut(Normal(key), modifiers) : null;
    }

    /// <summary>The form kept in the settings: "Ctrl+Shift+L", with Key's own names.</summary>
    public override string ToString()
    {
        var text = "";
        if (Modifiers.HasFlag(ModifierKeys.Control)) text += "Ctrl+";
        if (Modifiers.HasFlag(ModifierKeys.Shift)) text += "Shift+";
        if (Modifiers.HasFlag(ModifierKeys.Alt)) text += "Alt+";
        return text + Key;
    }

    /// <summary>The number pad's Plus, Minus and digits as the main keyboard's.</summary>
    public static Key Normal(Key key) => key switch
    {
        Key.Add => Key.OemPlus,
        Key.Subtract => Key.OemMinus,
        >= Key.NumPad0 and <= Key.NumPad9 => Key.D0 + (key - Key.NumPad0),
        _ => key,
    };

    /// <summary>Whether a key pressed with these modifiers is this shortcut.</summary>
    public bool Is(Key key, ModifierKeys modifiers) => Normal(key) == Normal(Key) && modifiers == Modifiers;
}

/// <summary>A command that can have a shortcut: its id, the resource key of its name, where it works, its default.</summary>
public sealed record ShortcutCommand(string Id, string NameKey, ShortcutScope Scope, Shortcut? Default);

/// <summary>Why a shortcut can't be taken (TDD 8.4).</summary>
public enum ShortcutProblem
{
    None,

    /// <summary>A key Windows, screen readers or text boxes rely on.</summary>
    Fixed,

    /// <summary>A key used for typing, without Ctrl or Alt.</summary>
    NeedsModifier,
}

/// <summary>
/// Every command with a shortcut (TDD 8.4): the one place shortcuts are defined.  Every place that handles a key
/// asks for its command's shortcut; the settings keep only those changed from the defaults.  No interface text: names
/// are resource keys, words in the application.
/// </summary>
public static class ShortcutTable
{
    private static Shortcut S(Key key, ModifierKeys modifiers = ModifierKeys.None) => new(key, modifiers);
    private const ModifierKeys Ctrl = ModifierKeys.Control, Shift = ModifierKeys.Shift, Alt = ModifierKeys.Alt;

    public static readonly IReadOnlyList<ShortcutCommand> Commands =
    [
        new("Window.ZoomIn", "Kb_ZoomIn", ShortcutScope.Window, S(Key.OemPlus, Ctrl)),
        new("Window.ZoomOut", "Kb_ZoomOut", ShortcutScope.Window, S(Key.OemMinus, Ctrl)),
        new("Window.ZoomReset", "Kb_ZoomReset", ShortcutScope.Window, S(Key.D0, Ctrl)),
        // Tab types in the editor, so F6 is how the keyboard leaves it for the top bar (TDD 8.5).
        new("Window.NextPanel", "Kb_NextPanel", ShortcutScope.Window, S(Key.F6)),
        new("Script.New", "Kb_New", ShortcutScope.Window, S(Key.N, Ctrl)),
        new("Script.Open", "Kb_Open", ShortcutScope.Window, S(Key.O, Ctrl)),
        new("Script.Save", "Kb_Save", ShortcutScope.Window, S(Key.S, Ctrl)),
        new("Script.SaveAs", "Kb_SaveAs", ShortcutScope.Window, S(Key.S, Ctrl | Shift)),
        new("Editor.Find", "Kb_Find", ShortcutScope.Window, S(Key.F, Ctrl)),
        new("Editor.Replace", "Kb_Replace", ShortcutScope.Window, S(Key.H, Ctrl)),
        new("Editor.FindNext", "Kb_FindNext", ShortcutScope.Window, S(Key.F3)),
        new("Editor.FindPrevious", "Kb_FindPrevious", ShortcutScope.Window, S(Key.F3, Shift)),
        new("Editor.GoToLine", "Kb_GoToLine", ShortcutScope.Window, S(Key.G, Ctrl)),
        // Stop has none of its own: it is the same button in the top bar (TDD 8.4).
        new("Script.Compile", "Kb_Compile", ShortcutScope.Window, S(Key.F9, Ctrl)),
    ];

    public static ShortcutCommand? Find(string id) => Commands.FirstOrDefault(c => c.Id == id);

    /// <summary>
    /// Whether a shortcut may be given to a command.  Fixed: Tab, Enter, Esc, Space, the Windows and menu keys, F10,
    /// Alt+F4, Print Screen; arrows, Home, End, Page Up and Down and Backspace except with Alt; Ctrl+A, C, V, X, Y and
    /// Z, Ctrl or Shift with Del or Ins.  A letter, digit or punctuation key needs Ctrl or Alt.  F-keys, Del and Ins
    /// may stand alone.
    /// </summary>
    public static ShortcutProblem Check(Shortcut shortcut)
    {
        var key = Shortcut.Normal(shortcut.Key);
        var m = shortcut.Modifiers;
        if ((m & ModifierKeys.Windows) != 0) return ShortcutProblem.Fixed;
        switch (key)
        {
            case Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt
                or Key.LWin or Key.RWin or Key.Apps or Key.System or Key.Capital or Key.NumLock or Key.Scroll
                or Key.ImeProcessed or Key.DeadCharProcessed or Key.Snapshot or Key.Pause:
            case Key.Tab or Key.Enter or Key.Escape or Key.Space or Key.F10:
                return ShortcutProblem.Fixed;
            case Key.F4 when m.HasFlag(Alt):
                return ShortcutProblem.Fixed;
            case Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Back:
                return m.HasFlag(Alt) && !m.HasFlag(Ctrl) ? ShortcutProblem.None : ShortcutProblem.Fixed;
            case Key.A or Key.C or Key.V or Key.X or Key.Y or Key.Z when m == Ctrl:
                return ShortcutProblem.Fixed;
            case Key.Delete or Key.Insert:
                return m.HasFlag(Ctrl) || m.HasFlag(Shift) ? ShortcutProblem.Fixed : ShortcutProblem.None;
            case >= Key.F1 and <= Key.F24:
                return ShortcutProblem.None;
        }
        return (m & (Ctrl | Alt)) == 0 ? ShortcutProblem.NeedsModifier : ShortcutProblem.None;
    }

    /// <summary>Whether two scopes can be active at once, so one key can't serve both.</summary>
    public static bool Overlap(ShortcutScope a, ShortcutScope b) =>
        a == b || a == ShortcutScope.Window || b == ShortcutScope.Window;

    /// <summary>The other commands already using <paramref name="shortcut"/> where <paramref name="id"/> works.</summary>
    public static IEnumerable<ShortcutCommand> Conflicts(string id, Shortcut shortcut, IReadOnlyDictionary<string, Shortcut?> map)
    {
        var command = Find(id) ?? throw new ArgumentException("No such command.", nameof(id));
        return Commands.Where(c => c.Id != id && Overlap(c.Scope, command.Scope)
            && map.TryGetValue(c.Id, out var s) && s is { } other && other.Is(shortcut.Key, shortcut.Modifiers));
    }

    /// <summary>Every command's shortcut: its default, or what the settings changed it to ("" for none).  Unknown
    /// ids and unreadable shortcuts in the settings are passed over.</summary>
    public static Dictionary<string, Shortcut?> Resolve(IReadOnlyDictionary<string, string>? overrides)
    {
        var map = Commands.ToDictionary(c => c.Id, c => c.Default);
        if (overrides is null) return map;
        foreach (var (id, text) in overrides)
        {
            if (!map.ContainsKey(id)) continue;
            if (string.IsNullOrWhiteSpace(text)) map[id] = null;
            else if (Shortcut.Parse(text) is { } s) map[id] = s;
        }
        return map;
    }

    /// <summary>What the settings keep: the shortcuts that differ from the defaults ("" for none).</summary>
    public static Dictionary<string, string> Overrides(IReadOnlyDictionary<string, Shortcut?> map) =>
        Commands.Where(c => map.TryGetValue(c.Id, out var s) && s != c.Default)
            .ToDictionary(c => c.Id, c => map[c.Id]?.ToString() ?? "");
}
