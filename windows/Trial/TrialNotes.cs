using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// One v2 notebook per test item. Saving invalidates its own draft atomically,
// without touching a different parked sentence or changing the v2 schema.
internal sealed class TrialNotes
{
    readonly string folder;
    readonly Stack<Notebook> parked = new();
    Notebook? current;
    public bool CanResume => current == null && parked.Count > 0;
    public bool FailNextSave { get; set; }

    public TrialNotes(string folder)
    {
        this.folder = folder;
        // v2 can recover from either the snapshot or the versioned sidecar.
        var files = Directory.EnumerateFiles(folder, "trial-*.json*")
            .Where(p => p.EndsWith(".json") || p.EndsWith(".json.draft"))
            .GroupBy(p => p.EndsWith(".draft") ? p[..^6] : p)
            .OrderBy(group => group.Max(File.GetLastWriteTimeUtc));
        foreach (var group in files)
        {
            var item = new Notebook(group.Key);
            if (!string.IsNullOrWhiteSpace(item.Data.Draft)) parked.Push(item);
        }
    }

    public string Resume()
    {
        if (!CanResume) throw new InvalidOperationException();
        current = parked.Pop();
        return current.Data.Draft;
    }

    Notebook Edit(string text)
    {
        current ??= new Notebook(Path.Combine(folder, $"trial-{Guid.NewGuid():N}.json"));
        current.Edit(text, false);
        return current;
    }

    public void Park(string text)
    {
        if (!string.IsNullOrWhiteSpace(text)) parked.Push(Edit(text));
        else if (current != null) current.Edit("", false);
        current = null;
    }

    public bool Save(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var item = Edit(text);
        if (FailNextSave)
        {
            FailNextSave = false;
            throw new IOException("试玩模拟写入失败");
        }
        if (!item.Save()) return false;
        current = null;
        return true;
    }
}
