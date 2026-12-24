static class Recovery
{
    public static void Run(string root, Action<bool,string> check)
    {
        var file = Path.Combine(root,"failure.json");
        var book = new Notebook(file);
        book.Edit("初稿",false);
        Directory.CreateDirectory(file+".draft.new");
        try { book.Edit("最后一行",true); }
        catch (UnauthorizedAccessException) {}
        book = new(file);
        check(book.Data.Draft=="最后一行" && book.Data.Todo,"draft staging failure survives restart");
        Directory.CreateDirectory(file+".new");
        try { book.Save(); throw new Exception("unexpected success"); }
        catch (UnauthorizedAccessException) {}
        book = new(file);
        check(book.Data.Draft=="最后一行" && book.Data.Todo && book.Data.Notes.Length==0,"blocked commit keeps newest draft");
        try { book.Edit("无法写入",false); throw new Exception("unexpected edit"); }
        catch (UnauthorizedAccessException) {}
        check(book.Data.Draft=="最后一行" && new Notebook(file).Data.Draft==book.Data.Draft,"total write failure preserves last durable state");
        Directory.Delete(file+".new");
        Directory.Delete(file+".draft.new");
        check(book.Save() && !new Notebook(file).Save(),"retry creates one note across process restart");
    }
}
