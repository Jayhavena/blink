using System;
using System.IO;
using System.Text.Json;

internal sealed record Chord(uint Mods, int Key)
{
    // MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4. Never take a Win shortcut.
    public string? Problem => (Mods, Key) switch
    {
        (0 or 4 or > 7, _) => "请按住 Ctrl 或 Alt，再按字母、数字、空格或 F1–F11。",
        (3, 0x42) => "Ctrl + Alt + B 在 IDEA 中跳转到实现，请换一组。",
        (1, 0x51) => "Alt + Q 在 IDEA 中查看上下文，请换一组。",
        (1, 0x52) => "Alt + R 用于继续上次，请换一组。",
        (1, 0x73 or 0x20) or (2, 0x20 or 0x41 or 0x43 or 0x46 or 0x53 or 0x56 or 0x58 or 0x59 or 0x5A)
            => "这组键常用于窗口、输入法或编辑操作，请换一组。",
        (_, >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39 or >= 0x70 and <= 0x7A or 0x20) => null,
        _ => "请使用字母、数字、空格或 F1–F11。"
    };
    public override string ToString() =>
        ((Mods & 2) != 0 ? "Ctrl + " : "") + ((Mods & 1) != 0 ? "Alt + " : "") +
        ((Mods & 4) != 0 ? "Shift + " : "") +
        (Key == 32 ? "Space" : Key >= 112 ? $"F{Key - 111}" : ((char)Key).ToString());
}

internal sealed class Hotkeys(string folder, Func<int, Chord, bool> register, Func<int, bool> release)
{
    record Settings(Chord? Key, Chord? Previous, bool HasUndo);
    readonly string file = Path.Combine(folder, "hotkey.json");
    Settings config = new(null, null, false);
    public Chord? Configured => config.Key;
    public bool HasUndo => config.HasUndo;
    public int ActiveId { get; private set; }
    public string Label => Configured == null ? "设置快捷键" : ActiveId == 0 ? "快捷键不可用" : Configured.ToString()!;

    public string? Start()
    {
        if (!File.Exists(file)) return null;
        try
        {
            var stored = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(file));
            if (stored == null || stored.Key?.Problem != null) return "快捷键设置无效，可从托盘重新设置。";
            config = stored;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        { return "无法读取快捷键设置，可从托盘速记。"; }
        if (Configured != null)
        {
            if (!register(1, Configured)) return $"{Configured} 已被占用，设置保留。请从托盘速记或改键。";
            ActiveId = 1;
        }
        return null;
    }

    public string? Undo() => !HasUndo ? "没有可撤销的改键。" : Change(config.Previous, true);

    public string? Change(Chord? next, bool undo = false)
    {
        if (next?.Problem is string reason) return reason;
        if (next == Configured && ActiveId != 0) return null;
        int id = next == null ? 0 : ActiveId == 1 ? 2 : 1;
        if (next != null && !register(id, next)) return "快捷键已被占用，原设置保持不变。";
        var updated = undo ? new Settings(next, null, false) :
            next == Configured ? config : new Settings(next, Configured, true);
        // Reserve the replacement before touching the existing registration.
        // Prepare settings first so a write failure cannot silently lose the old key.
        int previousId = ActiveId;
        try
        {
            File.WriteAllBytes(file + ".new", JsonSerializer.SerializeToUtf8Bytes(updated));
            if (previousId != 0 && !release(previousId))
            {
                if (id != 0) release(id);
                return "无法停用原快捷键。请退出后重试。";
            }
            ActiveId = 0;
            File.Move(file + ".new", file, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (id != 0) release(id);
            if (ActiveId == 0 && previousId != 0 && Configured != null)
            {
                if (!register(previousId, Configured)) return "原键已不可用，请从托盘速记。";
                ActiveId = previousId;
            }
            return "设置未写入，请检查磁盘后重试。";
        }
        config = updated;
        ActiveId = id;
        return null;
    }
}
