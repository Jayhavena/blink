static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
var dir = Directory.CreateTempSubdirectory();
var path = Path.Combine(dir.FullName, "local.json");
var book = new Notebook(path);
book.Edit("  ",false);
Check(!book.Save(),"empty");
book.Edit("选择\n原文",true);
book = new(path);
Check(book.Data.Draft=="选择\n原文" && book.Data.Todo,"restart draft");
Directory.CreateDirectory(path+".new");
try { book.Save(); throw new Exception("expected IO error"); }
catch (UnauthorizedAccessException) {}
Check(new Notebook(path).Data.Draft==book.Data.Draft && book.Data.Notes.Length==0,"failed save");
Directory.Delete(path+".new");
Check(book.Save() && !book.Save(),"double submit");
File.WriteAllText(path+".new","partial");
book = new(path);
Check(!book.Save() && book.Data.Notes.Single().Content=="选择\n原文","restart after commit");
