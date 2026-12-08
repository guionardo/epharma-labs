namespace Epharma.Labs.FileMapping;

// Propriedades opcionais usam `set`, não `init`: com `init`, o source generator do
// System.Text.Json cria o objeto atribuindo todas elas, e chave ausente no JSON vira
// default(T), apagando o valor padrão (ex.: Encoding = null, Delimiter = '\0').
// O mesmo vale para TargetSchema.cs. O teste ReadTemplate_MinimalJson_UsesDefaults cobre isso.

/// <summary>Format of a client file.</summary>
public enum SourceFormat
{
    /// <summary>Delimited text (CSV).</summary>
    Csv,

    /// <summary>Fields with a fixed position and length.</summary>
    FixedWidth,
}

/// <summary>Text change applied to a source value before the conversion to the target type.</summary>
public enum ValueTransform
{
    /// <summary>Removes white space at the start and at the end.</summary>
    Trim,

    /// <summary>Changes the text to upper case.</summary>
    Upper,

    /// <summary>Changes the text to lower case.</summary>
    Lower,

    /// <summary>Keeps only the digits 0 to 9.</summary>
    OnlyDigits,
}

/// <summary>Describes one field of a client file and where to find it in a row.</summary>
/// <remarks>
/// Fixed-width files: set <see cref="Start"/> and <see cref="Length"/>.
/// CSV files: set <see cref="Column"/> or <see cref="Header"/>, not both.
/// </remarks>
public sealed record SourceField
{
    /// <summary>Gets the field name. Mappings use this name in <see cref="FieldMapping.Source"/>.</summary>
    public required string Name { get; init; }

    /// <summary>Gets or sets the zero-based start position in a fixed-width row.</summary>
    public int? Start { get; set; }

    /// <summary>Gets or sets the length in a fixed-width row.</summary>
    public int? Length { get; set; }

    /// <summary>Gets or sets the zero-based column index in a CSV row.</summary>
    public int? Column { get; set; }

    /// <summary>Gets or sets the column header text in a CSV file with a header row.</summary>
    public string? Header { get; set; }
}

/// <summary>Tells where the record type code is in a row.</summary>
/// <remarks>
/// Fixed-width files: set <see cref="Start"/> and <see cref="Length"/>.
/// CSV files: set <see cref="Column"/>.
/// </remarks>
public sealed record RecordTypeLocator
{
    /// <summary>Gets or sets the zero-based start position of the code in a fixed-width row.</summary>
    public int? Start { get; set; }

    /// <summary>Gets or sets the length of the code in a fixed-width row.</summary>
    public int? Length { get; set; }

    /// <summary>Gets or sets the zero-based column index of the code in a CSV row.</summary>
    public int? Column { get; set; }
}

/// <summary>Role of a record type in the file.</summary>
public enum RecordRole
{
    /// <summary>Data row. A file can have zero or more detail rows of each detail type.</summary>
    Detail,

    /// <summary>First row of the file. A file has exactly one header row.</summary>
    Header,

    /// <summary>Last row of the file. A file has exactly one trailer row.</summary>
    Trailer,
}

/// <summary>Tells which rows the trailer row count includes.</summary>
public enum RecordCountScope
{
    /// <summary>All rows, including the header and the trailer.</summary>
    AllRows,

    /// <summary>Only the detail rows.</summary>
    DetailRows,
}

/// <summary>
/// Describes one record type of a client file: its fields and its mappings to the standard file.
/// </summary>
/// <remarks>
/// A detail record without mappings is known but makes no row in the standard file.
/// Use this for record types that the standard file does not use.
/// </remarks>
public sealed record SourceRecord
{
    /// <summary>
    /// Gets or sets the record type code, for example <c>01</c>.
    /// Set it only when <see cref="SourceLayout.RecordType"/> is set.
    /// </summary>
    // O código só tem sentido dentro do template: o mesmo "02" é médico num layout
    // e endereço em outro. Por isso não existe tabela global de códigos.
    public string? Code { get; set; }

    /// <summary>Gets or sets a name for people, for example <c>beneficiario</c>. It appears in messages.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets the role of the record in the file.</summary>
    public RecordRole Role { get; set; } = RecordRole.Detail;

    /// <summary>Gets or sets the fields of the record.</summary>
    public IReadOnlyList<SourceField> Fields { get; set; } = [];

    /// <summary>Gets or sets the field mappings to the standard file. Use them only in a detail record.</summary>
    public IReadOnlyList<FieldMapping> Mappings { get; set; } = [];

    /// <summary>
    /// Gets or sets the field that holds the expected number of rows in the file.
    /// Use it only in a trailer record.
    /// </summary>
    public string? RecordCountField { get; set; }

    /// <summary>Gets or sets which rows <see cref="RecordCountField"/> counts.</summary>
    public RecordCountScope RecordCountScope { get; set; } = RecordCountScope.AllRows;
}

/// <summary>Describes how to read a client file.</summary>
/// <remarks>
/// A file with one record type: do not set <see cref="RecordType"/> and give one detail record.
/// A file with many record types: set <see cref="RecordType"/> and give one record for each code.
/// </remarks>
public sealed record SourceLayout
{
    /// <summary>Gets the file format.</summary>
    public required SourceFormat Format { get; init; }

    /// <summary>Gets or sets the text encoding, for example <c>utf-8</c> or <c>windows-1252</c>.</summary>
    public string Encoding { get; set; } = "utf-8";

    /// <summary>Gets or sets the number of lines to ignore at the start of the file, before the header row.</summary>
    public int SkipLines { get; set; }

    /// <summary>Gets or sets a value that tells if a CSV file has a row with the column names.</summary>
    public bool HasHeader { get; set; }

    /// <summary>Gets or sets the column separator of a CSV file.</summary>
    public char Delimiter { get; set; } = ';';

    /// <summary>Gets or sets the quote character of a CSV file.</summary>
    public char Quote { get; set; } = '"';

    /// <summary>
    /// Gets or sets where the record type code is in a row.
    /// Keep it <see langword="null"/> for a file with one record type.
    /// </summary>
    public RecordTypeLocator? RecordType { get; set; }

    /// <summary>Gets or sets the record types of the file.</summary>
    public IReadOnlyList<SourceRecord> Records { get; set; } = [];
}

/// <summary>
/// Maps one field of the standard file to a value of the client file.
/// Set <see cref="Source"/> or <see cref="Constant"/>, not both.
/// </summary>
public sealed record FieldMapping
{
    /// <summary>Gets the name of the field in the standard file.</summary>
    public required string Target { get; init; }

    /// <summary>
    /// Gets or sets the name of the client field that gives the value.
    /// The field is in the same record, or in the record that <see cref="FromRecord"/> names.
    /// </summary>
    public string? Source { get; set; }

    /// <summary>
    /// Gets or sets the code of the header record that contains <see cref="Source"/>.
    /// Use it to copy a header value, for example the file date, to each detail row.
    /// </summary>
    public string? FromRecord { get; set; }

    /// <summary>Gets or sets a fixed value for all rows.</summary>
    /// <remarks>Use it to give the action of a record type, for example <c>DEMISSAO</c> for the record <c>06</c>.</remarks>
    public string? Constant { get; set; }

    /// <summary>Gets or sets the value to use when the source value is empty. Use it only with <see cref="Source"/>.</summary>
    public string? Default { get; set; }

    /// <summary>Gets or sets the text changes, applied in order, before the conversion.</summary>
    public IReadOnlyList<ValueTransform> Transforms { get; set; } = [];

    /// <summary>
    /// Gets or sets a table that replaces a client value with a standard value, for example <c>I</c> → <c>INCLUSAO</c>.
    /// The table applies after <see cref="Transforms"/>. A value that is not in the table is an error.
    /// </summary>
    public IReadOnlyDictionary<string, string>? ValueMap { get; set; }

    /// <summary>Gets or sets the date format of the source value, for example <c>yyyyMMdd</c>.</summary>
    public string? Format { get; set; }

    /// <summary>Gets or sets the culture of the source value, for example <c>pt-BR</c>. The default is the invariant culture.</summary>
    public string? Culture { get; set; }

    /// <summary>
    /// Gets or sets the number of implied decimal places, for example 2 to read <c>000123</c> as 1.23.
    /// Use it only with a <see cref="FieldType.Decimal"/> target.
    /// </summary>
    public int Decimals { get; set; }
}

/// <summary>
/// Describes the file of one client and how its records map to the standard file.
/// </summary>
/// <remarks>
/// The template is data, not code: save it with <see cref="FileMappingJson"/>
/// and check it with <see cref="TemplateValidator.ValidateTemplate"/> before you use it.
/// </remarks>
public sealed record ClientTemplate
{
    /// <summary>Gets the template identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the template version.</summary>
    public required int Version { get; init; }

    /// <summary>Gets the identifier of the target schema.</summary>
    public required string TargetSchemaId { get; init; }

    /// <summary>Gets the version of the target schema.</summary>
    public required int TargetSchemaVersion { get; init; }

    /// <summary>Gets the layout of the client file, with its record types and mappings.</summary>
    public required SourceLayout Source { get; init; }
}
