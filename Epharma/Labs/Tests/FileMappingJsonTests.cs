namespace Epharma.Labs.Tests;

using System.Text.Json;
using Epharma.Labs.FileMapping;

public class FileMappingJsonTests
{
    [Fact]
    public void Template_RoundTrip_KeepsAllValues()
    {
        var template = FileMappingTestData.FixedWidthTemplate();

        var copy = FileMappingJson.ReadTemplate(FileMappingJson.Write(template));

        // Records comparam listas por referência; por isso compara campo a campo.
        Assert.Equal(template.Id, copy.Id);
        Assert.Equal(template.Source.RecordType, copy.Source.RecordType);
        Assert.Equal(template.Source.Records.Select(r => (r.Code, r.Role)), copy.Source.Records.Select(r => (r.Code, r.Role)));
        Assert.Equal(template.Source.Records[1].Fields, copy.Source.Records[1].Fields);
        Assert.Equal("QT_REGISTROS", copy.Source.Records[4].RecordCountField);

        var mappings = copy.Source.Records[1].Mappings;
        Assert.Equal("ATUALIZACAO", mappings[0].ValueMap!["A"]);
        Assert.Equal([ValueTransform.OnlyDigits], mappings[1].Transforms);
        Assert.Equal(2, mappings[3].Decimals);
        Assert.Equal("0", mappings[3].Default);
        Assert.Equal("00", mappings[4].FromRecord);
        Assert.Equal("DEMISSAO", copy.Source.Records[3].Mappings[0].Constant);
    }

    [Fact]
    public void Schema_RoundTrip_KeepsAllValues()
    {
        var schema = FileMappingTestData.Schema();

        var copy = FileMappingJson.ReadSchema(FileMappingJson.Write(schema));

        // Records comparam listas por referência; por isso a lista é comparada à parte.
        Assert.Equal(schema.Fields.Count, copy.Fields.Count);
        Assert.Equal(schema.Fields[1], copy.Fields[1]);
        Assert.Equal(schema.Fields[0].AllowedValues, copy.Fields[0].AllowedValues);
    }

    [Fact]
    public void Write_UsesCamelCaseKeysAndEnumNames()
    {
        var json = FileMappingJson.Write(FileMappingTestData.FixedWidthTemplate());

        Assert.Contains("\"targetSchemaId\"", json);
        Assert.Contains("\"FixedWidth\"", json);
        Assert.Contains("\"OnlyDigits\"", json);
        Assert.Contains("\"Trailer\"", json);
        Assert.DoesNotContain("\"constant\": null", json);
    }

    [Fact]
    public void ReadTemplate_MinimalJson_UsesDefaults()
    {
        const string json = """
            {
              "id": "cliente-c", "version": 1, "targetSchemaId": "padrao", "targetSchemaVersion": 1,
              "source": {
                "format": "csv",
                "records": [ { "fields": [ { "name": "doc", "column": 0 } ], "mappings": [ { "target": "documento", "source": "doc" } ] } ]
              }
            }
            """;

        var template = FileMappingJson.ReadTemplate(json);

        Assert.Equal(SourceFormat.Csv, template.Source.Format);
        Assert.Equal("utf-8", template.Source.Encoding);
        Assert.Equal(';', template.Source.Delimiter);
        Assert.Equal('"', template.Source.Quote);
        Assert.Null(template.Source.RecordType);
        Assert.Equal(RecordRole.Detail, template.Source.Records[0].Role);
        Assert.Equal(RecordCountScope.AllRows, template.Source.Records[0].RecordCountScope);
        Assert.Empty(template.Source.Records[0].Mappings[0].Transforms);
    }

    [Fact]
    public void ReadSchema_MinimalJson_UsesDefaults()
    {
        var schema = FileMappingJson.ReadSchema("""{ "id": "padrao", "version": 1, "fields": [ { "name": "doc" } ] }""");

        Assert.Equal(';', schema.Delimiter);
        Assert.Equal("utf-8", schema.Encoding);
        Assert.Equal(FieldType.String, schema.Fields[0].Type);
    }

    [Theory]
    // Chave com erro de digitação ("sorce") não pode virar mapeamento vazio em silêncio.
    [InlineData("""{ "target": "documento", "sorce": "doc" }""")]
    // Chave repetida: qual valor vale seria ambíguo.
    [InlineData("""{ "target": "documento", "source": "doc", "source": "outro" }""")]
    // Campo obrigatório ausente.
    [InlineData("""{ "source": "doc" }""")]
    // null em propriedade não anulável.
    [InlineData("""{ "target": null, "source": "doc" }""")]
    public void ReadTemplate_InvalidMapping_Throws(string mapping)
    {
        var json = $$"""
            {
              "id": "x", "version": 1, "targetSchemaId": "padrao", "targetSchemaVersion": 1,
              "source": { "format": "Csv", "records": [ { "mappings": [ {{mapping}} ] } ] }
            }
            """;

        Assert.ThrowsAny<JsonException>(() => FileMappingJson.ReadTemplate(json));
    }

    [Fact]
    public void ReadTemplate_JsonNull_Throws()
    {
        Assert.Throws<JsonException>(() => FileMappingJson.ReadTemplate("null"));
    }
}
