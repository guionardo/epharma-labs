using System.Text;

namespace Epharma.Labs.FileMapping;

/// <summary>Finds text encodings by name, including the legacy code pages.</summary>
internal static class TextEncodings
{
    static TextEncodings()
    {
        // Arquivos legados de clientes costumam vir em windows-1252/latin-1,
        // que o .NET só reconhece com este provider registrado.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>Gets the encoding with the given name.</summary>
    /// <exception cref="ArgumentException">The encoding is not known.</exception>
    public static Encoding Get(string name) => Encoding.GetEncoding(name);
}
