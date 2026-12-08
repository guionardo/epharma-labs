using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Epharma.Labs.FileMapping;

/// <summary>A problem in a schema or template.</summary>
/// <param name="Path">The location of the problem, for example <c>mappings[2].source</c>.</param>
/// <param name="Message">The description of the problem.</param>
public sealed record TemplateIssue(string Path, string Message)
{
    /// <inheritdoc />
    public override string ToString() => $"{Path}: {Message}";
}

/// <summary>
/// Checks schemas and templates before you save or use them.
/// An empty result means that the schema or template is valid.
/// </summary>
/// <remarks>
/// The validator returns all problems, not only the first one,
/// so that the person who writes the template can correct them in one step.
/// </remarks>
public static class TemplateValidator
{
    // Nomes de campo comparados sem caixa: "Doc" e "doc" no mesmo template
    // são quase sempre erro de digitação, e o mapeamento ficaria ambíguo.
    private static readonly StringComparer NameComparer = StringComparer.OrdinalIgnoreCase;

    static TemplateValidator()
    {
        // Arquivos legados de clientes costumam vir em windows-1252/latin-1,
        // que o .NET só reconhece com este provider registrado.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>Checks the rules of a target schema.</summary>
    /// <param name="schema">The schema.</param>
    /// <returns>The problems found. Empty if the schema is valid.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="schema"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<TemplateIssue> ValidateSchema(TargetSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var issues = new List<TemplateIssue>();

        if (string.IsNullOrWhiteSpace(schema.Id)) issues.Add(new("id", "The identifier is empty."));
        if (schema.Version < 1) issues.Add(new("version", "The version must be 1 or more."));
        CheckEncoding(schema.Encoding, "encoding", issues);
        if (schema.Delimiter is '"' or '\r' or '\n')
            issues.Add(new("delimiter", "The delimiter must not be a quote or a line break."));

        if (schema.Fields.Count == 0) issues.Add(new("fields", "The schema has no fields."));

        var names = new HashSet<string>(NameComparer);
        for (var i = 0; i < schema.Fields.Count; i++)
        {
            var field = schema.Fields[i];
            var path = $"fields[{i}]";

            if (string.IsNullOrWhiteSpace(field.Name)) issues.Add(new($"{path}.name", "The name is empty."));
            else if (!names.Add(field.Name)) issues.Add(new($"{path}.name", $"The name '{field.Name}' is not unique."));

            if (field.MaxLength is < 1) issues.Add(new($"{path}.maxLength", "The maximum length must be 1 or more."));
            if (field.Pattern is not null) CheckPattern(field.Pattern, $"{path}.pattern", issues);
            if (field.AllowedValues is { Count: 0 })
                issues.Add(new($"{path}.allowedValues", "The list is empty. Remove it to accept all values."));

            var isNumeric = field.Type is FieldType.Integer or FieldType.Decimal;
            if (!isNumeric && (field.Min is not null || field.Max is not null))
                issues.Add(new(path, "Min and max apply only to numeric types."));
            if (field.Min > field.Max) issues.Add(new(path, "Min is greater than max."));
        }

        return issues;
    }

    /// <summary>Checks the rules of a client template against its target schema.</summary>
    /// <param name="template">The template.</param>
    /// <param name="schema">The target schema. Check it first with <see cref="ValidateSchema"/>.</param>
    /// <returns>The problems found. Empty if the template is valid.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> or <paramref name="schema"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<TemplateIssue> ValidateTemplate(ClientTemplate template, TargetSchema schema)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(schema);
        var issues = new List<TemplateIssue>();

        if (string.IsNullOrWhiteSpace(template.Id)) issues.Add(new("id", "The identifier is empty."));
        if (template.Version < 1) issues.Add(new("version", "The version must be 1 or more."));

        // Template feito para outra versão do padrão pode apontar para campos
        // que mudaram de tipo ou sumiram; exigir a versão exata evita isso.
        if (template.TargetSchemaId != schema.Id || template.TargetSchemaVersion != schema.Version)
            issues.Add(new("targetSchemaId",
                $"The template is for schema '{template.TargetSchemaId}' v{template.TargetSchemaVersion}, " +
                $"not '{schema.Id}' v{schema.Version}."));

        CheckSource(template.Source, schema, issues);
        return issues;
    }

    private static void CheckSource(SourceLayout source, TargetSchema schema, List<TemplateIssue> issues)
    {
        CheckEncoding(source.Encoding, "source.encoding", issues);
        if (source.SkipLines < 0) issues.Add(new("source.skipLines", "The value must be 0 or more."));

        if (source.Format == SourceFormat.FixedWidth)
        {
            if (source.HasHeader)
                issues.Add(new("source.hasHeader", "A fixed-width file has no row with column names. Use skipLines to ignore lines."));
        }
        else
        {
            if (source.Delimiter == source.Quote)
                issues.Add(new("source.delimiter", "The delimiter and the quote must be different."));
            if (source.Delimiter is '\r' or '\n' || source.Quote is '\r' or '\n')
                issues.Add(new("source.delimiter", "The delimiter and the quote must not be line breaks."));
        }

        if (source.RecordType is null) CheckSingleRecordType(source, issues);
        else CheckRecordTypes(source, source.RecordType, issues);

        // Nomes de campo por registro, calculados antes dos mapeamentos porque
        // um mapeamento pode ler campo do header, que pode vir depois na lista.
        var fieldNames = new HashSet<string>[source.Records.Count];
        for (var i = 0; i < source.Records.Count; i++)
            fieldNames[i] = CheckFields(source, source.Records[i].Fields, $"source.records[{i}]", issues);

        var headerIndex = IndexOfRole(source.Records, RecordRole.Header);
        var headerCode = headerIndex >= 0 ? source.Records[headerIndex].Code : null;
        var headerFields = headerIndex >= 0 ? fieldNames[headerIndex] : null;

        var anyMappedRecord = false;
        for (var i = 0; i < source.Records.Count; i++)
        {
            var record = source.Records[i];
            var path = $"source.records[{i}]";

            if (record.Role != RecordRole.Detail && record.Mappings.Count > 0)
                issues.Add(new($"{path}.mappings", "Only a detail record makes rows in the standard file."));
            else if (record.Mappings.Count > 0)
            {
                anyMappedRecord = true;
                CheckMappings(record.Mappings, path, fieldNames[i], headerCode, headerFields, schema, issues);
            }

            CheckRecordCount(record, fieldNames[i], path, issues);
        }

        if (source.Records.Count > 0 && !anyMappedRecord)
            issues.Add(new("source.records", "No record has mappings. The conversion would make no rows."));
    }

    private static void CheckSingleRecordType(SourceLayout source, List<TemplateIssue> issues)
    {
        if (source.Records.Count != 1)
        {
            issues.Add(new("source.records", "Without recordType, the file has one record type. Give exactly one record."));
            return;
        }

        var record = source.Records[0];
        if (record.Code is not null)
            issues.Add(new("source.records[0].code", "A code applies only when recordType is set."));
        if (record.Role != RecordRole.Detail)
            issues.Add(new("source.records[0].role", "Without recordType, the only record must be a detail record."));
    }

    private static void CheckRecordTypes(SourceLayout source, RecordTypeLocator locator, List<TemplateIssue> issues)
    {
        if (source.Format == SourceFormat.FixedWidth)
        {
            if (locator.Column is not null)
                issues.Add(new("source.recordType.column", "A column applies only to CSV files."));
            if (locator.Start is null or < 0) issues.Add(new("source.recordType.start", "The start must be 0 or more."));
            if (locator.Length is null or < 1) issues.Add(new("source.recordType.length", "The length must be 1 or more."));
        }
        else
        {
            if (locator.Start is not null || locator.Length is not null)
                issues.Add(new("source.recordType", "Start and length apply only to fixed-width files."));
            if (locator.Column is null or < 0) issues.Add(new("source.recordType.column", "The column must be 0 or more."));
        }

        if (source.Records.Count == 0) issues.Add(new("source.records", "The source has no records."));

        // Códigos comparados com caixa: o leitor compara o texto da linha exatamente.
        // Código repetido deixaria o segundo registro inalcançável, como o '04'
        // testado duas vezes no layout 0302 do legado.
        var codes = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < source.Records.Count; i++)
        {
            var record = source.Records[i];
            var path = $"source.records[{i}].code";

            if (string.IsNullOrEmpty(record.Code)) issues.Add(new(path, "The code is empty."));
            else if (!codes.Add(record.Code)) issues.Add(new(path, $"The code '{record.Code}' is not unique."));
            else if (source.Format == SourceFormat.FixedWidth && locator.Length is >= 1 && record.Code.Length != locator.Length)
                issues.Add(new(path, $"The code must have {locator.Length} characters, as recordType.length."));
        }

        if (source.Records.Count(r => r.Role == RecordRole.Header) > 1)
            issues.Add(new("source.records", "The file can have only one header record."));
        if (source.Records.Count(r => r.Role == RecordRole.Trailer) > 1)
            issues.Add(new("source.records", "The file can have only one trailer record."));
    }

    private static HashSet<string> CheckFields(
        SourceLayout source, IReadOnlyList<SourceField> fields, string recordPath, List<TemplateIssue> issues)
    {
        var names = new HashSet<string>(NameComparer);
        for (var i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            var path = $"{recordPath}.fields[{i}]";

            if (string.IsNullOrWhiteSpace(field.Name)) issues.Add(new($"{path}.name", "The name is empty."));
            else if (!names.Add(field.Name)) issues.Add(new($"{path}.name", $"The name '{field.Name}' is not unique."));
        }

        if (source.Format == SourceFormat.FixedWidth) CheckFixedWidthFields(fields, recordPath, issues);
        else CheckCsvFields(source, fields, recordPath, issues);

        return names;
    }

    private static void CheckFixedWidthFields(IReadOnlyList<SourceField> fields, string recordPath, List<TemplateIssue> issues)
    {
        var placed = new List<(int Start, int End, string Path)>();
        for (var i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            var path = $"{recordPath}.fields[{i}]";

            if (field.Column is not null || field.Header is not null)
                issues.Add(new(path, "Column and header apply only to CSV files."));
            if (field.Start is null or < 0) issues.Add(new($"{path}.start", "The start must be 0 or more."));
            if (field.Length is null or < 1) issues.Add(new($"{path}.length", "The length must be 1 or more."));

            if (field.Start is >= 0 && field.Length is >= 1)
                placed.Add((field.Start.Value, field.Start.Value + field.Length.Value, path));
        }

        // Sobreposição quase sempre é erro de digitação na posição; ordenar por
        // início permite comparar só vizinhos.
        placed.Sort((a, b) => a.Start.CompareTo(b.Start));
        for (var i = 1; i < placed.Count; i++)
        {
            if (placed[i].Start < placed[i - 1].End)
                issues.Add(new(placed[i].Path, $"The field overlaps {placed[i - 1].Path}."));
        }
    }

    private static void CheckCsvFields(
        SourceLayout source, IReadOnlyList<SourceField> fields, string recordPath, List<TemplateIssue> issues)
    {
        var columns = new HashSet<int>();
        var headers = new HashSet<string>(NameComparer);
        for (var i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            var path = $"{recordPath}.fields[{i}]";

            if (field.Start is not null || field.Length is not null)
                issues.Add(new(path, "Start and length apply only to fixed-width files."));

            if ((field.Column is null) == (field.Header is null))
            {
                issues.Add(new(path, "Set column or header, not both."));
                continue;
            }

            if (field.Column is { } column)
            {
                if (column < 0) issues.Add(new($"{path}.column", "The column must be 0 or more."));
                else if (!columns.Add(column)) issues.Add(new($"{path}.column", $"The column {column} is not unique."));
            }
            // Com vários tipos de registro, cada tipo tem colunas próprias e uma
            // única linha de nomes não descreve todos; por isso só vale com um tipo.
            else if (!source.HasHeader || source.RecordType is not null)
                issues.Add(new($"{path}.header", "A header name needs hasHeader and one record type. Use column."));
            else if (string.IsNullOrWhiteSpace(field.Header))
                issues.Add(new($"{path}.header", "The header is empty."));
            else if (!headers.Add(field.Header!))
                issues.Add(new($"{path}.header", $"The header '{field.Header}' is not unique."));
        }
    }

    private static void CheckMappings(
        IReadOnlyList<FieldMapping> mappings,
        string recordPath,
        HashSet<string> recordFields,
        string? headerCode,
        HashSet<string>? headerFields,
        TargetSchema schema,
        List<TemplateIssue> issues)
    {
        // TryAdd: um schema com nome repetido já foi apontado por ValidateSchema;
        // aqui só não pode derrubar a validação do template.
        var targets = new Dictionary<string, TargetField>(NameComparer);
        foreach (var field in schema.Fields) targets.TryAdd(field.Name, field);

        var mapped = new HashSet<string>(NameComparer);
        for (var i = 0; i < mappings.Count; i++)
        {
            var mapping = mappings[i];
            var path = $"{recordPath}.mappings[{i}]";

            if (!targets.TryGetValue(mapping.Target, out var target))
            {
                issues.Add(new($"{path}.target", $"The schema has no field '{mapping.Target}'."));
                continue;
            }
            if (!mapped.Add(mapping.Target))
                issues.Add(new($"{path}.target", $"The field '{mapping.Target}' has more than one mapping."));

            if ((mapping.Source is null) == (mapping.Constant is null))
                issues.Add(new(path, "Set source or constant, not both."));
            else if (mapping.Source is not null)
                CheckMappingSource(mapping, path, recordFields, headerCode, headerFields, issues);

            if (mapping.Source is null)
            {
                if (mapping.Default is not null)
                    issues.Add(new($"{path}.default", "A default applies only to a mapping with a source."));
                if (mapping.ValueMap is not null)
                    issues.Add(new($"{path}.valueMap", "A value map applies only to a mapping with a source."));
            }
            if (mapping.ValueMap is { Count: 0 })
                issues.Add(new($"{path}.valueMap", "The table is empty."));

            if (mapping.Decimals < 0) issues.Add(new($"{path}.decimals", "The value must be 0 or more."));
            else if (mapping.Decimals > 0 && target.Type != FieldType.Decimal)
                issues.Add(new($"{path}.decimals", "Implied decimals apply only to a decimal target."));

            if (mapping.Format is not null && target.Type is not (FieldType.Date or FieldType.DateTime))
                issues.Add(new($"{path}.format", "A format applies only to a date or date-time target."));

            if (mapping.Culture is not null) CheckCulture(mapping.Culture, $"{path}.culture", issues);
        }

        // Cada tipo de detalhe gera linhas próprias, então cada um precisa
        // preencher todos os campos obrigatórios do padrão.
        foreach (var field in schema.Fields)
        {
            if (field.Required && !mapped.Contains(field.Name))
                issues.Add(new($"{recordPath}.mappings", $"The required field '{field.Name}' has no mapping."));
        }
    }

    private static void CheckMappingSource(
        FieldMapping mapping,
        string path,
        HashSet<string> recordFields,
        string? headerCode,
        HashSet<string>? headerFields,
        List<TemplateIssue> issues)
    {
        if (mapping.FromRecord is null)
        {
            if (!recordFields.Contains(mapping.Source!))
                issues.Add(new($"{path}.source", $"The record has no field '{mapping.Source}'."));
            return;
        }

        if (headerFields is null || mapping.FromRecord != headerCode)
            issues.Add(new($"{path}.fromRecord", $"'{mapping.FromRecord}' is not the code of the header record."));
        else if (!headerFields.Contains(mapping.Source!))
            issues.Add(new($"{path}.source", $"The header record has no field '{mapping.Source}'."));
    }

    private static void CheckRecordCount(SourceRecord record, HashSet<string> fieldNames, string path, List<TemplateIssue> issues)
    {
        if (record.RecordCountField is null) return;

        if (record.Role != RecordRole.Trailer)
            issues.Add(new($"{path}.recordCountField", "A record count applies only to a trailer record."));
        else if (!fieldNames.Contains(record.RecordCountField))
            issues.Add(new($"{path}.recordCountField", $"The record has no field '{record.RecordCountField}'."));
    }

    private static int IndexOfRole(IReadOnlyList<SourceRecord> records, RecordRole role)
    {
        for (var i = 0; i < records.Count; i++)
        {
            if (records[i].Role == role) return i;
        }
        return -1;
    }

    private static void CheckEncoding(string name, string path, List<TemplateIssue> issues)
    {
        try
        {
            Encoding.GetEncoding(name);
        }
        catch (ArgumentException)
        {
            issues.Add(new(path, $"The encoding '{name}' is not known."));
        }
    }

    private static void CheckPattern(string pattern, string path, List<TemplateIssue> issues)
    {
        try
        {
            _ = new Regex(pattern);
        }
        catch (ArgumentException)
        {
            issues.Add(new(path, "The regular expression is not valid."));
        }
    }

    private static void CheckCulture(string name, string path, List<TemplateIssue> issues)
    {
        try
        {
            // predefinedOnly: sem isso, qualquer nome bem formado ("xx-YY") vira
            // uma cultura sintética e o erro de digitação passa despercebido.
            CultureInfo.GetCultureInfo(name, predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            issues.Add(new(path, $"The culture '{name}' is not known."));
        }
    }
}
