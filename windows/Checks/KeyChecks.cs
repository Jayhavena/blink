static class KeyChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string dir = Directory.CreateDirectory(Path.Combine(root, "keys")).FullName;
        var taken = new Chord(2, 0x4B);
        var first = new Chord(1, 0x58);
        var second = new Chord(3, 0x4A);
        var active = new Dictionary<int, Chord>();
        bool Register(int id, Chord chord) => chord != taken && !active.ContainsValue(chord) && active.TryAdd(id, chord);
        Hotkeys Restart()
        {
            active.Clear();
            return new Hotkeys(dir, Register, active.Remove);
        }
        var keys = Restart();
        check(keys.Start() == null && keys.ActiveId == 0 && !keys.HasUndo, "tray-only first launch");
        check(keys.Change(new(3, 0x42)) != null && keys.Change(new(1, 0x51)) != null &&
            keys.Change(new(0, 65)) != null && keys.Change(new(2, 0x56)) != null && !active.Any(), "known shortcut rejection");
        check(keys.Change(first) == null && active.Single().Value == first && keys.HasUndo, "enable one shortcut");
        check(keys.Change(taken) != null && active.Single().Value == first && keys.Configured == first, "collision keeps active registration");
        Directory.CreateDirectory(Path.Combine(dir, "hotkey.json.new"));
        check(keys.Change(second) != null && active.Single().Value == first && keys.Configured == first,
            "settings stage failure releases candidate only");
        Directory.Delete(Path.Combine(dir, "hotkey.json.new"));
        string config = Path.Combine(dir, "hotkey.json");
        File.Move(config, config + ".backup");
        Directory.CreateDirectory(config);
        check(keys.Change(second) != null && active.Single().Value == first && keys.ActiveId == 1, "rollback when settings commit fails");
        Directory.Delete(config);
        File.Move(config + ".backup", config);
        check(keys.Change(second) == null && keys.ActiveId == 2 && active.Single().Value == second, "replace shortcut without overlap");
        keys = Restart();
        check(keys.Start() == null && keys.Configured == second && keys.Undo() == null &&
            active.Single().Value == first && !keys.HasUndo, "persist and undo across restart");
        keys = new Hotkeys(dir, (_, _) => false, _ => false);
        check(keys.Start() != null && keys.Configured == first && keys.ActiveId == 0, "busy on launch retains config and tray");
        keys = Restart();
        check(keys.Start() == null && keys.Change(null) == null && !active.Any() &&
            keys.Undo() == null && active.Single().Value == first, "disable and recover old key");
    }
}
