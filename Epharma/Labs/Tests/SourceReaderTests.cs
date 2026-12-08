namespace Epharma.Labs.Tests;

using System.Text;
using Epharma.Labs.FileMapping;
using static FileMappingTestData;

public class SourceReaderTests
{
    // Linhas fictícias no layout de FixedWidthTemplate():
    // 00 = header, 01 = beneficiário, 02 = médico (ignorado), 06 = demissão, 99 = trailer.
    private const string Header = "0000012320261201";
    private const string Beneficiario = "01I1234567890120261115000015000";
    private const string Medico = "02CRM123";
    private const string Demissao = "06987654321002026113";
    private const string Trailer5 = "99000005";

    private static Stream Text(string content, Encoding? encoding = null) =>
        new MemoryStream((encoding ?? Encoding.UTF8).GetBytes(content));

    private static List<SourceRow> ReadFixedWidth(string content, Encoding? encoding = null) =>
        SourceReader.Read(Text(content, encoding), FixedWidthTemplate().Source).ToList();

    private static SourceFileException ReadFixedWidthFails(string content) =>
        Assert.Throws<SourceFileException>(() => ReadFixedWidth(content));

    private static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    // --- Largura fixa ---

    [Fact]
    public void FixedWidth_ReadsAllRows_WithRawValues()
    {
        var rows = ReadFixedWidth(Lines(Header, Beneficiario, Medico, Demissao, Trailer5));

        Assert.Equal(["00", "01", "02", "06", "99"], rows.Select(r => r.Record.Code));
        Assert.Equal([1, 2, 3, 4, 5], rows.Select(r => r.LineNumber));
        Assert.Equal("000123", rows[0].Values["NR_CLIENTE"]);
        Assert.Equal("I", rows[1].Values["TP_MANUT"]);
        Assert.Equal("000015000", rows[1].Values["VL_LIMITE"]);
        Assert.Equal("CRM123", rows[2].Values["NR_CRM"]);
    }

    [Fact]
    public void FixedWidth_FieldNames_IgnoreCase()
    {
        var rows = ReadFixedWidth(Lines(Header, Beneficiario, Trailer("03")));

        Assert.Equal("I", rows[1].Values["tp_manut"]);
    }

    [Fact]
    public void FixedWidth_ShortLine_GivesPartialAndEmptyValues()
    {
        // O sistema do cliente pode cortar os espaços do fim da linha.
        var rows = ReadFixedWidth(Lines(Header, "0698765", Trailer("03")));

        Assert.Equal("98765", rows[1].Values["NR_DOC"]);
        Assert.Equal("", rows[1].Values["DT_DEMISSAO"]);
    }

    [Fact]
    public void BlankLines_AreIgnored_AndNotCounted()
    {
        // Um dos arquivos reais tem uma linha em branco entre cada registro.
        var rows = ReadFixedWidth("\n" + Header + "\r\n\r\n" + Beneficiario + "\n   \n" + Trailer("03") + "\n\n");

        Assert.Equal(3, rows.Count);
        Assert.Equal([2, 4, 6], rows.Select(r => r.LineNumber));
    }

    [Fact]
    public void MixedLineEnds_AndNoFinalLineEnd_AreAccepted()
    {
        var rows = ReadFixedWidth(Header + "\r\n" + Beneficiario + "\n" + Trailer("03"));

        Assert.Equal(3, rows.Count);
        Assert.Equal("03", rows[2].Values["QT_REGISTROS"][^2..]);
    }

    [Fact]
    public void LegacyEncoding_IsRead()
    {
        // windows-1252: "É" é um único byte, que em UTF-8 seria inválido.
        var rows = ReadFixedWidth(Lines(Header, "02CRMÉ12", Trailer("03")), TextEncodings1252());

        Assert.Equal("CRMÉ12", rows[1].Values["NR_CRM"]);
    }

    [Fact]
    public void SkipLines_IgnoresTheFirstLines()
    {
        var layout = FixedWidthTemplate().Source with { SkipLines = 2 };

        var rows = SourceReader.Read(Text(Lines("lixo", "", Header, Trailer("02"))), layout).ToList();

        Assert.Equal(2, rows.Count);
        Assert.Equal(3, rows[0].LineNumber);
    }

    [Fact]
    public void RecordCount_ByDetailRows()
    {
        var layout = WithTrailerScope(RecordCountScope.DetailRows);

        var rows = SourceReader.Read(Text(Lines(Header, Beneficiario, Demissao, Trailer("02"))), layout).ToList();

        Assert.Equal(4, rows.Count);
    }

    // --- Problemas estruturais ---

    [Fact]
    public void UnknownRecordType_Fails_WithoutTheLineText()
    {
        var error = ReadFixedWidthFails(Lines(Header, "0312345678901", Trailer("03")));

        Assert.Equal(SourceFileError.UnknownRecordType, error.Error);
        Assert.Equal(2, error.LineNumber);
        // A linha pode ter dados pessoais: a mensagem não pode repetir o conteúdo.
        Assert.DoesNotContain("12345678901", error.Message);
    }

    [Fact]
    public void LineShorterThanTheCode_IsUnknownRecordType()
    {
        Assert.Equal(SourceFileError.UnknownRecordType, ReadFixedWidthFails(Lines(Header, "0", Trailer("03"))).Error);
    }

    [Fact]
    public void FirstRowNotHeader_Fails()
    {
        var error = ReadFixedWidthFails(Lines(Beneficiario, Header, Trailer("03")));

        Assert.Equal(SourceFileError.MissingHeader, error.Error);
        Assert.Equal(1, error.LineNumber);
    }

    [Fact]
    public void SecondHeader_Fails()
    {
        var error = ReadFixedWidthFails(Lines(Header, Header, Trailer("03")));

        Assert.Equal(SourceFileError.DuplicateHeader, error.Error);
        Assert.Equal(2, error.LineNumber);
    }

    [Fact]
    public void RowAfterTrailer_Fails()
    {
        var error = ReadFixedWidthFails(Lines(Header, Trailer("03"), Beneficiario));

        Assert.Equal(SourceFileError.RowAfterTrailer, error.Error);
        Assert.Equal(3, error.LineNumber);
    }

    [Fact]
    public void MissingTrailer_Fails()
    {
        Assert.Equal(SourceFileError.MissingTrailer, ReadFixedWidthFails(Lines(Header, Beneficiario)).Error);
    }

    [Fact]
    public void EmptyFile_WithHeaderInTemplate_Fails()
    {
        Assert.Equal(SourceFileError.MissingHeader, ReadFixedWidthFails("\n\n").Error);
    }

    [Fact]
    public void RecordCountMismatch_Fails()
    {
        var error = ReadFixedWidthFails(Lines(Header, Beneficiario, Trailer("09")));

        Assert.Equal(SourceFileError.RecordCountMismatch, error.Error);
        Assert.Equal(3, error.LineNumber);
    }

    [Fact]
    public void RecordCountNotNumeric_Fails()
    {
        Assert.Equal(SourceFileError.InvalidRecordCount, ReadFixedWidthFails(Lines(Header, "99ABCDEF")).Error);
    }

    [Fact]
    public void RowsBeforeAStructuralError_AreGiven()
    {
        // O erro do trailer só aparece no fim: quem converte não pode gravar
        // o resultado antes de a leitura terminar.
        var given = new List<SourceRow>();
        var reading = SourceReader.Read(Text(Lines(Header, Beneficiario, Trailer("09"))), FixedWidthTemplate().Source);

        Assert.Throws<SourceFileException>(() => { foreach (var row in reading) given.Add(row); });
        Assert.Equal(3, given.Count);
    }

    [Fact]
    public void NullArgument_FailsAtTheCall_NotAtTheEnumeration()
    {
        Assert.Throws<ArgumentNullException>(() => SourceReader.Read(null!, FixedWidthTemplate().Source));
    }

    // --- CSV ---

    [Fact]
    public void Csv_FindsColumnsByHeaderName()
    {
        var csv = "Nome,Documento do Cliente,Outro,Data\nFulano de Tal,123,x,01/12/2026\n";

        var row = Assert.Single(SourceReader.Read(Text(csv), CsvTemplate().Source));

        Assert.Equal("123", row.Values["doc"]);
        Assert.Equal("01/12/2026", row.Values["data"]);
        Assert.Equal(2, row.LineNumber);
    }

    [Fact]
    public void Csv_QuotedValues_WithDelimiterQuoteAndLineBreak()
    {
        var csv = "Nome,Documento do Cliente,Outro,Data\n" +
                  "\"Tal, Fulano\",\"12\n34\",\"diz \"\"oi\"\"\",01/12/2026\n" +
                  "x,56,y,02/12/2026\n";

        var rows = SourceReader.Read(Text(csv), CsvTemplate().Source).ToList();

        Assert.Equal("12\n34", rows[0].Values["doc"]);
        Assert.Equal("01/12/2026", rows[0].Values["data"]);
        // A linha seguinte começa na linha física 4, porque o valor entre aspas ocupou duas.
        Assert.Equal([2, 4], rows.Select(r => r.LineNumber));
    }

    [Fact]
    public void Csv_QuoteInTheMiddleOfAValue_IsText()
    {
        var row = Assert.Single(SourceReader.Read(Text("Documento do Cliente\n12\"34\n"), CsvTemplate().Source));

        Assert.Equal("12\"34", row.Values["doc"]);
    }

    [Fact]
    public void Csv_MissingColumnAtTheEnd_IsEmpty()
    {
        var row = Assert.Single(SourceReader.Read(Text("Documento do Cliente\n123\n"), CsvTemplate().Source));

        Assert.Equal("", row.Values["data"]);
    }

    [Fact]
    public void Csv_HeaderNameNotFound_Fails()
    {
        var error = Assert.Throws<SourceFileException>(
            () => SourceReader.Read(Text("Nome,Doc\nx,1\n"), CsvTemplate().Source).ToList());

        Assert.Equal(SourceFileError.ColumnNotFound, error.Error);
    }

    [Fact]
    public void Csv_UnclosedQuote_Fails()
    {
        var error = Assert.Throws<SourceFileException>(
            () => SourceReader.Read(Text("Documento do Cliente\n\"123\n456\n"), CsvTemplate().Source).ToList());

        Assert.Equal(SourceFileError.UnclosedQuote, error.Error);
        Assert.Equal(2, error.LineNumber);
    }

    [Fact]
    public void Csv_ManyRecordTypes_CodeIsTrimmed()
    {
        var csv = "H;20261201\nD;111\n D ;222\nT;2\n";

        var rows = SourceReader.Read(Text(csv), MultiRecordCsvTemplate().Source).ToList();

        Assert.Equal(["H", "D", "D", "T"], rows.Select(r => r.Record.Code));
        Assert.Equal("222", rows[2].Values["doc"]);
    }

    [Fact]
    public void Csv_RecordCountByDetailRows_Fails_WhenWrong()
    {
        var error = Assert.Throws<SourceFileException>(
            () => SourceReader.Read(Text("H;20261201\nD;111\nT;4\n"), MultiRecordCsvTemplate().Source).ToList());

        Assert.Equal(SourceFileError.RecordCountMismatch, error.Error);
    }

    // --- Ajudantes ---

    private static string Trailer(string count) => "99" + count.PadLeft(6, '0');

    private static Encoding TextEncodings1252()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding("windows-1252");
    }

    private static SourceLayout WithTrailerScope(RecordCountScope scope)
    {
        var layout = FixedWidthTemplate().Source;
        var records = layout.Records.Select(r => r.Role == RecordRole.Trailer ? r with { RecordCountScope = scope } : r).ToList();
        return layout with { Records = records };
    }
}
