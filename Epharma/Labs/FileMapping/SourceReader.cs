using System.Globalization;

namespace Epharma.Labs.FileMapping;

/// <summary>
/// Reads a client file row by row, as described by a <see cref="SourceLayout"/>.
/// Gives the raw text of each field. It does not convert or validate the values.
/// </summary>
/// <remarks>
/// <para>Check the template with <see cref="TemplateValidator.ValidateTemplate"/> before you read a file.</para>
/// <para>
/// The reader stops with <see cref="SourceFileException"/> when the structure of the file is wrong:
/// unknown record type, header that is not the first row, row after the trailer,
/// missing trailer, or record count that is not correct.
/// Some of these problems are found only at the end of the file, after the reader gave the rows before them.
/// Thus, do not keep the result of a conversion until the reading is complete.
/// </para>
/// <para>
/// The reader ignores blank lines, and they are not in the record count.
/// It accepts CRLF and LF line ends, and a last line without a line end.
/// </para>
/// </remarks>
public static class SourceReader
{
    /// <summary>Reads the rows of a client file.</summary>
    /// <param name="stream">The file content. The reader does not close the stream.</param>
    /// <param name="layout">The layout of the file.</param>
    /// <param name="cancellationToken">A token to stop the reading.</param>
    /// <returns>The rows, in file order, including the header and the trailer rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="SourceFileException">The structure of the file is not correct. The exception occurs during the enumeration.</exception>
    public static IEnumerable<SourceRow> Read(Stream stream, SourceLayout layout, CancellationToken cancellationToken = default)
    {
        // Validação fora do iterator: com yield, o erro de argumento só apareceria
        // na primeira leitura, longe de quem passou o argumento errado.
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(layout);
        return ReadRows(stream, layout, cancellationToken);
    }

    private static IEnumerable<SourceRow> ReadRows(Stream stream, SourceLayout layout, CancellationToken cancellationToken)
    {
        var isCsv = layout.Format == SourceFormat.Csv;
        var header = layout.Records.FirstOrDefault(r => r.Role == RecordRole.Header);
        var trailer = layout.Records.FirstOrDefault(r => r.Role == RecordRole.Trailer);
        var recordsByCode = layout.RecordType is null
            ? null
            : layout.Records.ToDictionary(r => r.Code!, StringComparer.Ordinal);

        using var reader = new StreamReader(
            stream, TextEncodings.Get(layout.Encoding), detectEncodingFromByteOrderMarks: true, leaveOpen: true);

        Dictionary<string, int>? columnsByName = null;
        var rowCount = 0;
        var detailCount = 0;
        SourceRow? trailerRow = null;

        foreach (var (lineNumber, text, csvValues) in ReadLines(reader, layout, cancellationToken))
        {
            // Com linha de nomes, a primeira linha não é registro: só diz onde fica cada coluna.
            if (isCsv && layout.HasHeader && columnsByName is null)
            {
                columnsByName = IndexColumns(csvValues!);
                continue;
            }

            if (trailerRow is not null)
                throw new SourceFileException(SourceFileError.RowAfterTrailer, lineNumber, "The file has a row after the trailer row.");

            var record = FindRecord(layout, recordsByCode, text, csvValues)
                ?? throw new SourceFileException(SourceFileError.UnknownRecordType, lineNumber,
                    "The record type code is not in the template.");

            rowCount++;
            if (header is not null)
            {
                if (rowCount == 1 && record != header)
                    throw new SourceFileException(SourceFileError.MissingHeader, lineNumber, "The first row is not the header row.");
                if (rowCount > 1 && record == header)
                    throw new SourceFileException(SourceFileError.DuplicateHeader, lineNumber, "The header row must be the first row only.");
            }
            if (record.Role == RecordRole.Detail) detailCount++;

            var values = isCsv
                ? CsvValues(record, csvValues!, columnsByName, lineNumber)
                : FixedWidthValues(record, text);
            var row = new SourceRow(lineNumber, record, values);

            if (record == trailer) trailerRow = row;
            yield return row;
        }

        if (header is not null && rowCount == 0)
            throw new SourceFileException(SourceFileError.MissingHeader, 0, "The file has no rows.");
        if (trailer is not null && trailerRow is null)
            throw new SourceFileException(SourceFileError.MissingTrailer, 0, "The file has no trailer row.");
        if (trailerRow is not null) CheckRecordCount(trailerRow, rowCount, detailCount);
    }

    // Devolve as linhas com conteúdo, já sem as linhas iniciais ignoradas e sem as linhas em branco.
    // Em CSV, junta as linhas físicas de um valor entre aspas que contém quebra de linha.
    private static IEnumerable<(int LineNumber, string Text, List<string>? CsvValues)> ReadLines(
        StreamReader reader, SourceLayout layout, CancellationToken cancellationToken)
    {
        var physicalLine = 0;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            physicalLine++;
            if (physicalLine <= layout.SkipLines || string.IsNullOrWhiteSpace(line)) continue;

            var startLine = physicalLine;
            if (layout.Format == SourceFormat.FixedWidth)
            {
                yield return (startLine, line, null);
                continue;
            }

            var text = line;
            List<string>? values;
            while ((values = CsvSplitter.TrySplit(text, layout.Delimiter, layout.Quote)) is null)
            {
                var next = reader.ReadLine()
                    ?? throw new SourceFileException(SourceFileError.UnclosedQuote, startLine, "A quoted value has no closing quote.");
                physicalLine++;
                text += "\n" + next;
            }
            yield return (startLine, text, values);
        }
    }

    private static SourceRecord? FindRecord(
        SourceLayout layout, Dictionary<string, SourceRecord>? recordsByCode, string text, List<string>? csvValues)
    {
        if (recordsByCode is null) return layout.Records[0];

        var locator = layout.RecordType!;
        string? code;
        if (csvValues is not null)
        {
            // Em CSV, espaço em volta do delimitador é comum ("D ; 123"); em largura fixa,
            // o código tem tamanho exato e o espaço faria parte dele.
            code = locator.Column!.Value < csvValues.Count ? csvValues[locator.Column.Value].Trim() : null;
        }
        else
        {
            var start = locator.Start!.Value;
            var length = locator.Length!.Value;
            code = text.Length >= start + length ? text.Substring(start, length) : null;
        }

        return code is not null && recordsByCode.TryGetValue(code, out var record) ? record : null;
    }

    private static Dictionary<string, string> FixedWidthValues(SourceRecord record, string text)
    {
        var values = new Dictionary<string, string>(record.Fields.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var field in record.Fields)
        {
            var start = field.Start!.Value;
            var length = field.Length!.Value;

            // Linha mais curta que o layout acontece quando o sistema do cliente corta os
            // espaços do fim. Como no SUBSTR do legado, o que falta vira texto vazio, e a
            // obrigatoriedade do campo é conferida na conversão.
            values[field.Name] = start >= text.Length
                ? string.Empty
                : text.Substring(start, Math.Min(length, text.Length - start));
        }
        return values;
    }

    private static Dictionary<string, string> CsvValues(
        SourceRecord record, List<string> csvValues, Dictionary<string, int>? columnsByName, int lineNumber)
    {
        var values = new Dictionary<string, string>(record.Fields.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var field in record.Fields)
        {
            int column;
            if (field.Column is { } index) column = index;
            else if (columnsByName is not null && columnsByName.TryGetValue(field.Header!, out var found)) column = found;
            else
                throw new SourceFileException(SourceFileError.ColumnNotFound, lineNumber,
                    $"The file has no column with the name of field '{field.Name}'.");

            // Coluna ausente no fim da linha vira texto vazio, pelo mesmo motivo da largura fixa.
            values[field.Name] = column < csvValues.Count ? csvValues[column] : string.Empty;
        }
        return values;
    }

    private static Dictionary<string, int> IndexColumns(List<string> names)
    {
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < names.Count; i++)
        {
            // TryAdd: com nome repetido, vale a primeira coluna, que é a que uma pessoa lendo o arquivo veria primeiro.
            columns.TryAdd(names[i].Trim(), i);
        }
        return columns;
    }

    private static void CheckRecordCount(SourceRow trailerRow, int rowCount, int detailCount)
    {
        var field = trailerRow.Record.RecordCountField;
        if (field is null) return;

        if (!int.TryParse(trailerRow.Values[field].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var expected))
            throw new SourceFileException(SourceFileError.InvalidRecordCount, trailerRow.LineNumber,
                $"The record count in field '{field}' is not a whole number.");

        var actual = trailerRow.Record.RecordCountScope == RecordCountScope.AllRows ? rowCount : detailCount;
        if (expected != actual)
            throw new SourceFileException(SourceFileError.RecordCountMismatch, trailerRow.LineNumber,
                $"The trailer gives {expected} rows, but the file has {actual}.");
    }
}
