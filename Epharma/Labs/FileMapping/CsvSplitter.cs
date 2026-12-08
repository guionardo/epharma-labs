using System.Text;

namespace Epharma.Labs.FileMapping;

/// <summary>Splits CSV text into values (RFC 4180, with a configurable delimiter and quote).</summary>
internal static class CsvSplitter
{
    /// <summary>
    /// Splits <paramref name="text"/> into values.
    /// Returns <see langword="null"/> when a quoted value is still open at the end of the text:
    /// the caller must add the next line and try again.
    /// </summary>
    public static List<string>? TrySplit(string text, char delimiter, char quote)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var atValueStart = true;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (inQuotes)
            {
                if (c != quote) current.Append(c);
                // Aspa duplicada dentro de valor entre aspas é uma aspa literal.
                else if (i + 1 < text.Length && text[i + 1] == quote) { current.Append(quote); i++; }
                else inQuotes = false;
                continue;
            }

            if (c == delimiter)
            {
                values.Add(current.ToString());
                current.Clear();
                atValueStart = true;
                continue;
            }

            // Só a aspa no início do valor abre um trecho entre aspas; no meio, ela é texto.
            // Arquivos de cliente nem sempre seguem a RFC à risca, e assim o valor não se perde.
            if (c == quote && atValueStart) inQuotes = true;
            else current.Append(c);
            atValueStart = false;
        }

        if (inQuotes) return null;

        values.Add(current.ToString());
        return values;
    }
}
