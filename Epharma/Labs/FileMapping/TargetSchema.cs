namespace Epharma.Labs.FileMapping;

// Propriedades opcionais usam `set`, não `init`: ver o comentário em ClientTemplate.cs.

/// <summary>Data type of a field in the standard file.</summary>
public enum FieldType
{
    /// <summary>Free text.</summary>
    String,

    /// <summary>Whole number (64 bits).</summary>
    Integer,

    /// <summary>Decimal number.</summary>
    Decimal,

    /// <summary>True or false.</summary>
    Boolean,

    /// <summary>Date without time.</summary>
    Date,

    /// <summary>Date and time.</summary>
    DateTime,
}

/// <summary>Describes one field of the standard file and its validation rules.</summary>
public sealed record TargetField
{
    /// <summary>Gets the field name. It is the column header in the standard file.</summary>
    public required string Name { get; init; }

    /// <summary>Gets or sets the data type of the field.</summary>
    public FieldType Type { get; set; } = FieldType.String;

    /// <summary>Gets or sets a value that tells if the field must have a value.</summary>
    public bool Required { get; set; }

    /// <summary>Gets or sets the maximum text length, or <see langword="null"/> for no limit.</summary>
    public int? MaxLength { get; set; }

    /// <summary>Gets or sets a regular expression that the text value must match, or <see langword="null"/>.</summary>
    public string? Pattern { get; set; }

    /// <summary>Gets or sets the values that the field accepts, or <see langword="null"/> to accept all values.</summary>
    public IReadOnlyList<string>? AllowedValues { get; set; }

    /// <summary>Gets or sets the minimum value. Use it only with numeric types.</summary>
    public decimal? Min { get; set; }

    /// <summary>Gets or sets the maximum value. Use it only with numeric types.</summary>
    public decimal? Max { get; set; }

    /// <summary>Gets or sets the format to write the value in the standard file, for example <c>yyyy-MM-dd</c>.</summary>
    public string? Format { get; set; }
}

/// <summary>
/// Describes the standard CSV file: the target of all client file conversions.
/// </summary>
/// <remarks>
/// The schema is data, not code: save it with <see cref="FileMappingJson"/>
/// and check it with <see cref="TemplateValidator.ValidateSchema"/>.
/// </remarks>
public sealed record TargetSchema
{
    /// <summary>Gets the schema identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the schema version. Templates refer to one specific version.</summary>
    public required int Version { get; init; }

    /// <summary>Gets or sets the column separator of the standard file.</summary>
    public char Delimiter { get; set; } = ';';

    /// <summary>Gets or sets the text encoding of the standard file.</summary>
    public string Encoding { get; set; } = "utf-8";

    /// <summary>Gets or sets the fields of the standard file, in column order.</summary>
    public IReadOnlyList<TargetField> Fields { get; set; } = [];
}
