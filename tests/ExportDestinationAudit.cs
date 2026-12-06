using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

internal static class ExportDestinationAudit
{
    static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
    }

    static void ExpectRejection(Action write)
    {
        try { write(); }
        catch (InvalidDataException) { return; }
        catch (NotSupportedException) { return; } // Some Framework versions reject stream paths during normalization.
        throw new Exception("An unsuitable destination was accepted.");
    }

    static void AssertSourcePreserved(string source, Action write)
    {
        byte[] before = File.ReadAllBytes(source);
        ExpectRejection(write);
        Check(File.ReadAllBytes(source).SequenceEqual(before), "A protected file changed.");
    }

    static int ExportCommand(params string[] arguments)
    {
        var main = typeof(CharmDesk).GetMethod("Main", BindingFlags.Static | BindingFlags.NonPublic);
        return (int)main.Invoke(null, new object[] { arguments });
    }

    static int Main()
    {
        string folder = Path.Combine(Path.GetTempPath(), "mhws-export-target-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
            var inventory = new Inventory { characterName = "甲", characterSlot = 1, talismans = new List<Charm>(),
                decorations = new List<DecorationRow>() };
            var selected = new HashSet<string> { "攻击" };
            var targets = new[] { new BuildTarget { weapon = "弓", name = "测试流派", basis = "测试",
                skills = new Dictionary<string, int> { { "攻击", 1 } } } };
            string save = Path.Combine(folder, "data001Slot.bin");
            File.WriteAllText(save, "Synthetic input sentinel");
            AssertSourcePreserved(save, () => ExcelExport.Save(save, inventory, save));
            AssertSourcePreserved(save, () => ExcelExport.Save(save, inventory, "自定义", selected, save));
            AssertSourcePreserved(save, () => ExcelExport.SaveTargets(save, inventory, "弓", "测试流派", targets, save));
            AssertSourcePreserved(save, () => ExcelExport.SaveDecorations(save, inventory, save));
            foreach (var invalid in new[] { "report", "report.xlsx.txt", "report.xlsx.", "report.xlsx ", ".xlsx",
                "report.bin:note.xlsx", "NUL.xlsx", "con.status.XLSX", "LPT2.xlsx" })
                ExpectRejection(() => ExcelExport.Save(Path.Combine(folder, invalid), inventory));
            string hiddenFolder = Path.Combine(folder, "not-created");
            ExpectRejection(() => ExcelExport.Save(Path.Combine(hiddenFolder, "report.bin"), inventory));
            Check(!Directory.Exists(hiddenFolder), "Rejected extension created an output directory.");

            string report = Path.Combine(folder, "清单.v2.XlSx");
            ExcelExport.Save(report, inventory, save);
            byte[] originalReport = File.ReadAllBytes(report);
            inventory.characterName = "乙";
            ExcelExport.Save(report, inventory, save);
            Check(!File.ReadAllBytes(report).SequenceEqual(originalReport), "Did not replace a real workbook.");
            using (var input = File.OpenRead(report))
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
            using (var reader = new StreamReader(zip.GetEntry("xl/workbook.xml").Open()))
                Check(reader.ReadToEnd().Contains("乙护石"), "Updated workbook was not readable.");
            Directory.CreateDirectory(Path.Combine(folder, "child"));
            string same = Path.Combine(folder, "child", "..", "清单.V2.XLSX");
            AssertSourcePreserved(report, () => ExcelExport.Save(report, inventory, same));
            string disguised = Path.Combine(folder, "不属于工作簿.xlsx");
            File.Copy(save, disguised);
            AssertSourcePreserved(disguised, () => ExcelExport.Save(disguised, inventory, save));
            string unrelatedZip = Path.Combine(folder, "其他压缩包.xlsx");
            using (var file = File.Create(unrelatedZip))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create)) zip.CreateEntry("other.txt");
            AssertSourcePreserved(unrelatedZip, () => ExcelExport.SaveDecorations(unrelatedZip, inventory, save));
            ExcelExport.SaveDecorations(report, inventory, save);
            ExcelExport.SaveTargets(report, inventory, "弓", "测试流派", targets, save);
            ExcelExport.Save(report, inventory, "自定义", selected, save);
            byte[] beforeLock = File.ReadAllBytes(report);
            using (var block = File.Open(report, FileMode.Open, FileAccess.Read, FileShare.None)) {
                bool refused = false;
                try { ExcelExport.Save(report, inventory); } catch (IOException) { refused = true; }
                Check(refused, "Unexpected overwrite of a locked workbook.");
            }
            Check(File.ReadAllBytes(report).SequenceEqual(beforeLock), "Locked workbook changed.");
            Check(!Directory.GetFiles(folder, "*.tmp").Any(), "Temporary file remained after rejection.");
            Check(ExportCommand("--export") != 0, "Missing CLI arguments were accepted.");
            Check(ExportCommand("--export", Path.Combine(folder, "absent.bin"), folder) != 0, "Missing CLI input succeeded.");
            Console.WriteLine("PASS: output names, source protection, workbook validation, atomic overwrite, locks, and CLI errors.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Directory.Delete(folder, true); }
    }
}
