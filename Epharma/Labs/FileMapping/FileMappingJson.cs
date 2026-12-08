using System.Text.Json;
using System.Text.Json.Serialization;

namespace Epharma.Labs.FileMapping;

// Leitura estrita: um template com chave digitada errado ("sorce") seria aceito em
// silêncio e geraria um mapeamento incompleto; aqui ele falha ao carregar.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = true,
    AllowDuplicateProperties = false,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(TargetSchema))]
[JsonSerializable(typeof(ClientTemplate))]
internal partial class FileMappingJsonContext : JsonSerializerContext;

/// <summary>Reads and writes schemas and templates as JSON (camelCase keys, enums as text).</summary>
/// <remarks>
/// The reader rejects unknown keys, duplicate keys and <see langword="null"/> in non-nullable properties.
/// The reader does not check the rules of the content: use <see cref="TemplateValidator"/> for that.
/// </remarks>
public static class FileMappingJson
{
    /// <summary>Reads a target schema from JSON.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The schema.</returns>
    /// <exception cref="JsonException">The JSON is not valid or does not match the schema shape.</exception>
    public static TargetSchema ReadSchema(string json) =>
        JsonSerializer.Deserialize(json, FileMappingJsonContext.Default.TargetSchema)
        ?? throw new JsonException("The JSON does not contain a schema.");

    /// <summary>Reads a client template from JSON.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The template.</returns>
    /// <exception cref="JsonException">The JSON is not valid or does not match the template shape.</exception>
    public static ClientTemplate ReadTemplate(string json) =>
        JsonSerializer.Deserialize(json, FileMappingJsonContext.Default.ClientTemplate)
        ?? throw new JsonException("The JSON does not contain a template.");

    /// <summary>Writes a target schema as JSON.</summary>
    /// <param name="schema">The schema.</param>
    /// <returns>The JSON text.</returns>
    public static string Write(TargetSchema schema) =>
        JsonSerializer.Serialize(schema, FileMappingJsonContext.Default.TargetSchema);

    /// <summary>Writes a client template as JSON.</summary>
    /// <param name="template">The template.</param>
    /// <returns>The JSON text.</returns>
    public static string Write(ClientTemplate template) =>
        JsonSerializer.Serialize(template, FileMappingJsonContext.Default.ClientTemplate);
}
