namespace Epharma.Labs.Tests;

using System.Text.RegularExpressions;
using Epharma.Labs.FileMapping;

/// <summary>Runs only when the folder with real client files exists.</summary>
// A pasta samples fica fora do git (dados pessoais), então estes testes só rodam
// na máquina de quem tem os arquivos; no resto, aparecem como ignorados.
public sealed class SamplesFactAttribute : FactAttribute
{
    public SamplesFactAttribute()
    {
        if (SampleFiles.Folder is null) Skip = "The folder Epharma/Labs/samples does not exist.";
    }
}

internal static class SampleFiles
{
    public static readonly string? Folder = FindFolder();

    private static string? FindFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Epharma", "Labs", "samples");
            if (Directory.Exists(Path.Combine(candidate, "templates"))) return candidate;
        }
        return null;
    }

    public static IEnumerable<string> DataFiles() =>
        Directory.EnumerateFiles(Folder!)
            .Where(f => !f.Contains(":Zone.Identifier", StringComparison.Ordinal))
            .Order();

    // A versão do layout fica nas posições 3-6 do header; não é dado pessoal.
    public static string LayoutVersion(string file) =>
        File.ReadLines(file).First(l => !string.IsNullOrWhiteSpace(l)).Substring(2, 4);

    public static ClientTemplate Template(string version) =>
        FileMappingJson.ReadTemplate(File.ReadAllText(Path.Combine(Folder!, "templates", $"layout-{version}.json")));
}

public class SampleFilesTests
{
    // Nas asserções sobre valores, a mensagem tem arquivo, linha e campo, nunca o valor:
    // os arquivos têm dados pessoais, e o xUnit imprime os valores comparados quando falha.
    private static readonly Regex Date = new(@"^\d{2}/\d{2}/\d{4}$");
    private static readonly Regex Digits17 = new(@"^\d{17}$");

    [SamplesFact]
    public void Templates_AreValid_ExceptForTheMissingMappings()
    {
        foreach (var version in new[] { "0200", "0310" })
        {
            var issues = TemplateValidator.ValidateTemplate(SampleFiles.Template(version), FileMappingTestData.Schema());

            // Os rascunhos ainda não têm mapeamentos: falta o layout do CSV padrão.
            var issue = Assert.Single(issues);
            Assert.Equal("source.records", issue.Path);
        }
    }

    [SamplesFact]
    public void AllFiles_AreRead_WithCorrectStructure()
    {
        var files = SampleFiles.DataFiles().ToList();
        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            var layout = SampleFiles.Template(SampleFiles.LayoutVersion(file)).Source;

            using var stream = File.OpenRead(file);
            var rows = SourceReader.Read(stream, layout).ToList();

            // Conta independente das linhas com conteúdo, para conferir o leitor.
            var nonBlankLines = File.ReadLines(file).Count(l => !string.IsNullOrWhiteSpace(l));
            Assert.True(rows.Count == nonBlankLines, $"{name}: {rows.Count} rows, {nonBlankLines} non-blank lines.");
            Assert.True(rows[0].Record.Role == RecordRole.Header, $"{name}: the first row is not the header.");
            Assert.True(rows[^1].Record.Role == RecordRole.Trailer, $"{name}: the last row is not the trailer.");
            Assert.True(rows.Count(r => r.Record.Role == RecordRole.Detail) > 0, $"{name}: no detail rows.");
        }
    }

    [SamplesFact]
    public void DetailFields_HaveTheExpectedShape()
    {
        foreach (var file in SampleFiles.DataFiles())
        {
            var name = Path.GetFileName(file);
            var layout = SampleFiles.Template(SampleFiles.LayoutVersion(file)).Source;

            using var stream = File.OpenRead(file);
            foreach (var row in SourceReader.Read(stream, layout).Where(r => r.Record.Role == RecordRole.Detail))
            {
                var where = $"{name}, line {row.LineNumber}, record {row.Record.Code}";
                AssertShape(row, "DT_INI_VIGENCIA", Date, where);

                if (row.Record.Code == "01")
                {
                    AssertShape(row, "DT_NASCIMENTO", Date, where);
                    AssertShape(row, "NR_CPF", new Regex(@"^\d{11}$"), where);
                    AssertShape(row, "TP_SEXO", new Regex("^[MF]$"), where);
                    AssertShape(row, "TP_MANUTENCAO", new Regex("^[IAE]$"), where);
                }
                else if (row.Record.Code == "04")
                {
                    AssertShape(row, "NR_LIMITE", Digits17, where);
                }
            }
        }
    }

    private static void AssertShape(SourceRow row, string field, Regex shape, string where) =>
        Assert.True(shape.IsMatch(row.Values[field]), $"{where}: field {field} has an unexpected shape.");
}
