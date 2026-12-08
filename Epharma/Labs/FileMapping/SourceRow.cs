namespace Epharma.Labs.FileMapping;

/// <summary>One row of a client file, with the raw text of each field.</summary>
/// <param name="LineNumber">The one-based line number in the file where the row starts.</param>
/// <param name="Record">The record type of the row.</param>
/// <param name="Values">
/// The raw text of each field of <paramref name="Record"/>, by field name (case is ignored).
/// The reader does not trim or convert the text.
/// </param>
public sealed record SourceRow(int LineNumber, SourceRecord Record, IReadOnlyDictionary<string, string> Values);

/// <summary>Kind of structural problem in a client file.</summary>
public enum SourceFileError
{
    /// <summary>The row has a record type code that the template does not know.</summary>
    UnknownRecordType,

    /// <summary>The template has a header record, but the first row is not a header.</summary>
    MissingHeader,

    /// <summary>The file has a header row that is not the first row.</summary>
    DuplicateHeader,

    /// <summary>The template has a trailer record, but the file has no trailer row.</summary>
    MissingTrailer,

    /// <summary>The file has a row after the trailer row.</summary>
    RowAfterTrailer,

    /// <summary>The record count in the trailer is not a whole number.</summary>
    InvalidRecordCount,

    /// <summary>The record count in the trailer is not equal to the number of rows.</summary>
    RecordCountMismatch,

    /// <summary>The CSV row with the column names has no column with a name that the template uses.</summary>
    ColumnNotFound,

    /// <summary>A CSV value starts with a quote but has no closing quote.</summary>
    UnclosedQuote,
}

/// <summary>A structural problem that stops the reading of a client file.</summary>
/// <remarks>
/// The message does not contain field values from the file, because the file can contain personal data.
/// It can contain row counts.
/// Use <see cref="LineNumber"/> and <see cref="Error"/> to find the problem.
/// </remarks>
public sealed class SourceFileException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="error">The kind of problem.</param>
    /// <param name="lineNumber">The one-based line number of the problem, or 0 for the full file.</param>
    /// <param name="message">The description of the problem, without field values from the file.</param>
    public SourceFileException(SourceFileError error, int lineNumber, string message)
        : base(lineNumber > 0 ? $"Line {lineNumber}: {message}" : message)
    {
        Error = error;
        LineNumber = lineNumber;
    }

    /// <summary>Gets the kind of problem.</summary>
    public SourceFileError Error { get; }

    /// <summary>Gets the one-based line number of the problem, or 0 for the full file.</summary>
    public int LineNumber { get; }
}
