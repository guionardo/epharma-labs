namespace Epharma.Labs.Tests;

using Epharma.Labs.FileMapping;
using static FileMappingTestData;

public class TemplateValidatorTests
{
    // Índices dos registros em FixedWidthTemplate().
    private const int Header = 0, Beneficiario = 1, Medico = 2, Demissao = 3, Trailer = 4;

    // Afirma o caminho do problema, não o texto: a mensagem pode mudar sem quebrar o teste.
    private static void AssertSingleIssue(ClientTemplate template, string path)
    {
        var issue = Assert.Single(TemplateValidator.ValidateTemplate(template, Schema()));
        Assert.Equal(path, issue.Path);
    }

    private static void AssertSingleIssue(TargetSchema schema, string path)
    {
        var issue = Assert.Single(TemplateValidator.ValidateSchema(schema));
        Assert.Equal(path, issue.Path);
    }

    private static ClientTemplate WithSource(ClientTemplate template, Func<SourceLayout, SourceLayout> change) =>
        template with { Source = change(template.Source) };

    private static ClientTemplate WithRecord(ClientTemplate template, int index, Func<SourceRecord, SourceRecord> change) =>
        WithSource(template, source =>
        {
            var records = source.Records.ToList();
            records[index] = change(records[index]);
            return source with { Records = records };
        });

    private static ClientTemplate WithMapping(ClientTemplate template, int record, int index, FieldMapping mapping) =>
        WithRecord(template, record, r =>
        {
            var mappings = r.Mappings.ToList();
            mappings[index] = mapping;
            return r with { Mappings = mappings };
        });

    [Fact]
    public void ValidSchemaAndTemplates_HaveNoIssues()
    {
        Assert.Empty(TemplateValidator.ValidateSchema(Schema()));
        Assert.Empty(TemplateValidator.ValidateTemplate(FixedWidthTemplate(), Schema()));
        Assert.Empty(TemplateValidator.ValidateTemplate(CsvTemplate(), Schema()));
        Assert.Empty(TemplateValidator.ValidateTemplate(MultiRecordCsvTemplate(), Schema()));
    }

    [Fact]
    public void Validate_ReturnsAllIssues_NotOnlyTheFirst()
    {
        var template = FixedWidthTemplate() with { Id = "", Version = 0 };

        var issues = TemplateValidator.ValidateTemplate(template, Schema());

        Assert.Equal(["id", "version"], issues.Select(i => i.Path));
    }

    // --- Schema ---

    [Fact]
    public void Schema_DuplicateNameIgnoringCase_IsIssue()
    {
        AssertSingleIssue(Schema() with { Fields = [new() { Name = "doc" }, new() { Name = "DOC" }] }, "fields[1].name");
    }

    [Fact]
    public void Schema_InvalidPattern_IsIssue()
    {
        AssertSingleIssue(Schema() with { Fields = [new() { Name = "doc", Pattern = "[0-9" }] }, "fields[0].pattern");
    }

    [Fact]
    public void Schema_MinOnTextField_IsIssue()
    {
        AssertSingleIssue(Schema() with { Fields = [new() { Name = "doc", Min = 1 }] }, "fields[0]");
    }

    [Fact]
    public void Schema_MinGreaterThanMax_IsIssue()
    {
        AssertSingleIssue(Schema() with { Fields = [new() { Name = "valor", Type = FieldType.Decimal, Min = 10, Max = 1 }] }, "fields[0]");
    }

    [Fact]
    public void Schema_UnknownEncoding_IsIssue()
    {
        AssertSingleIssue(Schema() with { Encoding = "nao-existe" }, "encoding");
    }

    // --- Template: cabeçalho ---

    [Fact]
    public void Template_ForOtherSchemaVersion_IsIssue()
    {
        AssertSingleIssue(FixedWidthTemplate() with { TargetSchemaVersion = 2 }, "targetSchemaId");
    }

    // --- Tipos de registro ---

    [Fact]
    public void RecordType_DuplicateCode_IsIssue()
    {
        // Mesmo defeito do '04' testado duas vezes no layout 0302 do legado.
        var template = WithRecord(FixedWidthTemplate(), Demissao, r => r with { Code = "01" });

        AssertSingleIssue(template, "source.records[3].code");
    }

    [Fact]
    public void RecordType_CodeWithWrongLength_IsIssue()
    {
        var template = WithRecord(FixedWidthTemplate(), Demissao, r => r with { Code = "6" });

        AssertSingleIssue(template, "source.records[3].code");
    }

    [Fact]
    public void RecordType_RecordWithoutCode_IsIssue()
    {
        var template = WithRecord(FixedWidthTemplate(), Medico, r => r with { Code = null });

        AssertSingleIssue(template, "source.records[2].code");
    }

    [Fact]
    public void RecordType_TwoHeaders_IsIssue()
    {
        var template = WithRecord(FixedWidthTemplate(), Medico, r => r with { Role = RecordRole.Header });

        AssertSingleIssue(template, "source.records");
    }

    [Fact]
    public void RecordType_FixedWidthLocatorWithoutLength_IsIssue()
    {
        var template = WithSource(FixedWidthTemplate(), s => s with { RecordType = new() { Start = 0 } });

        AssertSingleIssue(template, "source.recordType.length");
    }

    [Fact]
    public void RecordType_CsvLocatorWithStart_IsIssue()
    {
        var template = WithSource(MultiRecordCsvTemplate(), s => s with { RecordType = new() { Column = 0, Start = 0 } });

        AssertSingleIssue(template, "source.recordType");
    }

    [Fact]
    public void SingleRecordType_TwoRecords_IsIssue()
    {
        var template = WithSource(CsvTemplate(), s => s with { Records = [.. s.Records, s.Records[0]] });

        AssertSingleIssue(template, "source.records");
    }

    [Fact]
    public void SingleRecordType_RecordWithCode_IsIssue()
    {
        var template = WithRecord(CsvTemplate(), 0, r => r with { Code = "D" });

        AssertSingleIssue(template, "source.records[0].code");
    }

    [Fact]
    public void MappingsInHeader_IsIssue()
    {
        var template = WithRecord(FixedWidthTemplate(), Header,
            r => r with { Mappings = [new() { Target = "cliente", Source = "NR_CLIENTE" }] });

        AssertSingleIssue(template, "source.records[0].mappings");
    }

    [Fact]
    public void NoRecordWithMappings_IsIssue()
    {
        var template = WithRecord(CsvTemplate(), 0, r => r with { Mappings = [] });

        AssertSingleIssue(template, "source.records");
    }

    // --- Contagem do trailer ---

    [Fact]
    public void RecordCount_UnknownField_IsIssue()
    {
        var template = WithRecord(FixedWidthTemplate(), Trailer, r => r with { RecordCountField = "QT_TOTAL" });

        AssertSingleIssue(template, "source.records[4].recordCountField");
    }

    [Fact]
    public void RecordCount_InDetailRecord_IsIssue()
    {
        var template = WithRecord(FixedWidthTemplate(), Demissao, r => r with { RecordCountField = "NR_DOC" });

        AssertSingleIssue(template, "source.records[3].recordCountField");
    }

    // --- Campos: largura fixa ---

    [Fact]
    public void FixedWidth_OverlappingFields_IsIssue()
    {
        var template = WithRecord(FixedWidthTemplate(), Demissao, r => r with
        {
            Fields = [new() { Name = "NR_DOC", Start = 2, Length = 11 }, new() { Name = "DT_DEMISSAO", Start = 12, Length = 8 }],
        });

        AssertSingleIssue(template, "source.records[3].fields[1]");
    }

    [Fact]
    public void FixedWidth_OverlapIsFound_WhenFieldsAreNotInOrder()
    {
        var template = WithRecord(FixedWidthTemplate(), Demissao, r => r with
        {
            Fields = [new() { Name = "DT_DEMISSAO", Start = 12, Length = 8 }, new() { Name = "NR_DOC", Start = 2, Length = 11 }],
        });

        AssertSingleIssue(template, "source.records[3].fields[0]");
    }

    [Fact]
    public void FixedWidth_FieldWithoutLength_IsIssue()
    {
        var template = WithRecord(FixedWidthTemplate(), Medico, r => r with { Fields = [new() { Name = "NR_CRM", Start = 2 }] });

        AssertSingleIssue(template, "source.records[2].fields[0].length");
    }

    [Fact]
    public void FixedWidth_FieldWithColumn_IsIssue()
    {
        var template = WithRecord(FixedWidthTemplate(), Medico,
            r => r with { Fields = [new() { Name = "NR_CRM", Start = 2, Length = 6, Column = 0 }] });

        AssertSingleIssue(template, "source.records[2].fields[0]");
    }

    [Fact]
    public void SameFieldNameInTwoRecords_IsValid()
    {
        // NR_DOC existe no 01 e no 06: os nomes são únicos dentro de cada registro.
        Assert.Empty(TemplateValidator.ValidateTemplate(FixedWidthTemplate(), Schema()));
    }

    // --- Campos: CSV ---

    [Fact]
    public void Csv_FieldWithColumnAndHeader_IsIssue()
    {
        var template = WithRecord(CsvTemplate(), 0, r => r with
        {
            Fields = [new() { Name = "doc", Header = "Documento do Cliente", Column = 0 }, new() { Name = "data", Column = 3 }],
        });

        AssertSingleIssue(template, "source.records[0].fields[0]");
    }

    [Fact]
    public void Csv_HeaderWithoutHeaderRow_IsIssue()
    {
        var template = WithSource(CsvTemplate(), s => s with { HasHeader = false });

        AssertSingleIssue(template, "source.records[0].fields[0].header");
    }

    [Fact]
    public void Csv_HeaderNameWithManyRecordTypes_IsIssue()
    {
        var template = WithRecord(MultiRecordCsvTemplate(), 1,
            r => r with { Fields = [new() { Name = "doc", Header = "Documento" }] });
        template = WithSource(template, s => s with { HasHeader = true });

        AssertSingleIssue(template, "source.records[1].fields[0].header");
    }

    [Fact]
    public void Csv_DuplicateColumn_IsIssue()
    {
        var template = WithRecord(CsvTemplate(), 0, r => r with
        {
            Fields = [new() { Name = "doc", Column = 3 }, new() { Name = "data", Column = 3 }],
        });

        AssertSingleIssue(template, "source.records[0].fields[1].column");
    }

    [Fact]
    public void Csv_DelimiterEqualsQuote_IsIssue()
    {
        AssertSingleIssue(WithSource(CsvTemplate(), s => s with { Delimiter = '"' }), "source.delimiter");
    }

    // --- Mapeamentos ---

    [Fact]
    public void Mapping_UnknownTarget_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 4, new() { Target = "nao_existe", Constant = "X" });

        AssertSingleIssue(template, "source.records[1].mappings[4].target");
    }

    [Fact]
    public void Mapping_SourceFromOtherDetailRecord_IsIssue()
    {
        // DT_DEMISSAO é do registro 06; o 01 não enxerga campos de outro detalhe.
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 2,
            new() { Target = "data_referencia", Source = "DT_DEMISSAO", Format = "yyyyMMdd" });

        AssertSingleIssue(template, "source.records[1].mappings[2].source");
    }

    [Fact]
    public void Mapping_SameTargetTwice_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 4, new() { Target = "VALOR", Constant = "0" });

        AssertSingleIssue(template, "source.records[1].mappings[4].target");
    }

    [Theory]
    [InlineData("NR_DOC", "X")]
    [InlineData(null, null)]
    public void Mapping_SourceAndConstantBothOrNeither_IsIssue(string? source, string? constant)
    {
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 4, new() { Target = "cliente", Source = source, Constant = constant });

        AssertSingleIssue(template, "source.records[1].mappings[4]");
    }

    [Fact]
    public void Mapping_FromRecordThatIsNotTheHeader_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 4,
            new() { Target = "cliente", Source = "NR_DOC", FromRecord = "06" });

        AssertSingleIssue(template, "source.records[1].mappings[4].fromRecord");
    }

    [Fact]
    public void Mapping_FromHeaderWithUnknownField_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 4,
            new() { Target = "cliente", Source = "NR_DOC", FromRecord = "00" });

        AssertSingleIssue(template, "source.records[1].mappings[4].source");
    }

    [Fact]
    public void Mapping_ValueMapWithConstant_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Demissao, 0,
            new() { Target = "acao", Constant = "DEMISSAO", ValueMap = new Dictionary<string, string> { ["D"] = "DEMISSAO" } });

        AssertSingleIssue(template, "source.records[3].mappings[0].valueMap");
    }

    [Fact]
    public void Mapping_EmptyValueMap_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 0,
            new() { Target = "acao", Source = "TP_MANUT", ValueMap = new Dictionary<string, string>() });

        AssertSingleIssue(template, "source.records[1].mappings[0].valueMap");
    }

    [Fact]
    public void Mapping_DefaultWithConstant_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Demissao, 0, new() { Target = "acao", Constant = "DEMISSAO", Default = "X" });

        AssertSingleIssue(template, "source.records[3].mappings[0].default");
    }

    [Fact]
    public void Mapping_DecimalsOnTextTarget_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 1, new() { Target = "documento", Source = "NR_DOC", Decimals = 2 });

        AssertSingleIssue(template, "source.records[1].mappings[1].decimals");
    }

    [Fact]
    public void Mapping_FormatOnDecimalTarget_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 3, new() { Target = "valor", Source = "VL_LIMITE", Format = "yyyyMMdd" });

        AssertSingleIssue(template, "source.records[1].mappings[3].format");
    }

    [Fact]
    public void Mapping_UnknownCulture_IsIssue()
    {
        var template = WithMapping(FixedWidthTemplate(), Beneficiario, 3, new() { Target = "valor", Source = "VL_LIMITE", Culture = "xx-YY" });

        AssertSingleIssue(template, "source.records[1].mappings[3].culture");
    }

    [Fact]
    public void RequiredTargetWithoutMapping_IsIssue_ForEachDetailRecord()
    {
        // Cada tipo de detalhe gera linhas próprias: o 06 também precisa de "documento".
        var template = WithRecord(FixedWidthTemplate(), Demissao, r => r with { Mappings = r.Mappings.Where(m => m.Target != "documento").ToList() });

        AssertSingleIssue(template, "source.records[3].mappings");
    }

    [Fact]
    public void OptionalTargetWithoutMapping_IsValid()
    {
        // O 06 não mapeia "valor" nem "cliente", que são opcionais.
        Assert.DoesNotContain(TemplateValidator.ValidateTemplate(FixedWidthTemplate(), Schema()), i => i.Path.StartsWith("source.records[3]"));
    }
}
