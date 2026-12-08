namespace Epharma.Labs.Tests;

using Epharma.Labs.FileMapping;

// Dados fictícios. Cada teste parte de um objeto válido e quebra uma regra com `with`,
// assim o teste prova a regra quebrada, não um efeito colateral.
internal static class FileMappingTestData
{
    // Padrão com coluna de ação: cada tipo de registro do cliente vira uma ação.
    public static TargetSchema Schema() => new()
    {
        Id = "padrao",
        Version = 1,
        Fields =
        [
            new() { Name = "acao", Required = true, AllowedValues = ["INCLUSAO", "ATUALIZACAO", "DEMISSAO"] },
            new() { Name = "documento", Required = true, MaxLength = 11, Pattern = @"^\d{11}$" },
            new() { Name = "data_referencia", Type = FieldType.Date, Required = true, Format = "yyyy-MM-dd" },
            new() { Name = "valor", Type = FieldType.Decimal, Min = 0 },
            new() { Name = "cliente" },
        ],
    };

    // Parecido com os layouts legados: código do tipo nas 2 primeiras posições,
    // header 00, detalhes, trailer 99 com o total de linhas.
    public static ClientTemplate FixedWidthTemplate() => new()
    {
        Id = "cliente-a",
        Version = 1,
        TargetSchemaId = "padrao",
        TargetSchemaVersion = 1,
        Source = new()
        {
            Format = SourceFormat.FixedWidth,
            Encoding = "windows-1252",
            RecordType = new() { Start = 0, Length = 2 },
            Records =
            [
                new()
                {
                    Code = "00", Name = "header", Role = RecordRole.Header,
                    Fields = [new() { Name = "NR_CLIENTE", Start = 2, Length = 6 }, new() { Name = "DT_ARQUIVO", Start = 8, Length = 8 }],
                },
                new()
                {
                    Code = "01", Name = "beneficiario",
                    Fields =
                    [
                        new() { Name = "TP_MANUT", Start = 2, Length = 1 },
                        new() { Name = "NR_DOC", Start = 3, Length = 11 },
                        new() { Name = "DT_INICIO", Start = 14, Length = 8 },
                        new() { Name = "VL_LIMITE", Start = 22, Length = 9 },
                    ],
                    Mappings =
                    [
                        new() { Target = "acao", Source = "TP_MANUT", ValueMap = new Dictionary<string, string> { ["I"] = "INCLUSAO", ["A"] = "ATUALIZACAO" } },
                        new() { Target = "documento", Source = "NR_DOC", Transforms = [ValueTransform.OnlyDigits] },
                        new() { Target = "data_referencia", Source = "DT_INICIO", Format = "yyyyMMdd" },
                        new() { Target = "valor", Source = "VL_LIMITE", Decimals = 2, Default = "0" },
                        new() { Target = "cliente", Source = "NR_CLIENTE", FromRecord = "00" },
                    ],
                },
                // Tipo conhecido que o padrão não usa: é lido, mas não gera linha.
                new() { Code = "02", Name = "medico", Fields = [new() { Name = "NR_CRM", Start = 2, Length = 6 }] },
                new()
                {
                    Code = "06", Name = "demissao",
                    Fields = [new() { Name = "NR_DOC", Start = 2, Length = 11 }, new() { Name = "DT_DEMISSAO", Start = 13, Length = 8 }],
                    Mappings =
                    [
                        new() { Target = "acao", Constant = "DEMISSAO" },
                        new() { Target = "documento", Source = "NR_DOC" },
                        new() { Target = "data_referencia", Source = "DT_DEMISSAO", Format = "yyyyMMdd" },
                    ],
                },
                new()
                {
                    Code = "99", Name = "trailer", Role = RecordRole.Trailer,
                    Fields = [new() { Name = "QT_REGISTROS", Start = 2, Length = 6 }],
                    RecordCountField = "QT_REGISTROS",
                },
            ],
        },
    };

    // CSV com um tipo de registro e linha de nomes de coluna.
    public static ClientTemplate CsvTemplate() => new()
    {
        Id = "cliente-b",
        Version = 3,
        TargetSchemaId = "padrao",
        TargetSchemaVersion = 1,
        Source = new()
        {
            Format = SourceFormat.Csv,
            HasHeader = true,
            Delimiter = ',',
            Records =
            [
                new()
                {
                    Fields = [new() { Name = "doc", Header = "Documento do Cliente" }, new() { Name = "data", Column = 3 }],
                    Mappings =
                    [
                        new() { Target = "acao", Constant = "INCLUSAO" },
                        new() { Target = "documento", Source = "doc", Transforms = [ValueTransform.Trim, ValueTransform.OnlyDigits] },
                        new() { Target = "data_referencia", Source = "data", Format = "dd/MM/yyyy", Culture = "pt-BR" },
                    ],
                },
            ],
        },
    };

    // CSV com vários tipos de registro: código na primeira coluna.
    public static ClientTemplate MultiRecordCsvTemplate() => new()
    {
        Id = "cliente-c",
        Version = 1,
        TargetSchemaId = "padrao",
        TargetSchemaVersion = 1,
        Source = new()
        {
            Format = SourceFormat.Csv,
            RecordType = new() { Column = 0 },
            Records =
            [
                new() { Code = "H", Role = RecordRole.Header, Fields = [new() { Name = "data", Column = 1 }] },
                new()
                {
                    Code = "D",
                    Fields = [new() { Name = "doc", Column = 1 }],
                    Mappings =
                    [
                        new() { Target = "acao", Constant = "INCLUSAO" },
                        new() { Target = "documento", Source = "doc" },
                        new() { Target = "data_referencia", Source = "data", FromRecord = "H", Format = "yyyyMMdd" },
                    ],
                },
                new()
                {
                    Code = "T", Role = RecordRole.Trailer,
                    Fields = [new() { Name = "total", Column = 1 }],
                    RecordCountField = "total", RecordCountScope = RecordCountScope.DetailRows,
                },
            ],
        },
    };
}
