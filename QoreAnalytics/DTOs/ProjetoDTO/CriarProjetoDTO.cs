using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QoreAnalytics.DTOs.ProjetoDTO
{
    public class CriarProjetoDTO
    {
        [Required(ErrorMessage = "O nome do projeto é obrigatório.")]
        [StringLength(150, MinimumLength = 2, ErrorMessage = "O nome deve ter entre 2 e 150 caracteres.")]
        public string Nome { get; set; } = null!;

        [JsonConverter(typeof(EmpresaReferenciaJsonConverter))]
        public string? Empresa { get; set; }

        public int? EmpresaId { get; set; }

        public string? UrlAlvo { get; set; }

        public List<Guid>? UsuariosIds { get; set; }
    }

    public sealed class EmpresaReferenciaJsonConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return null;

            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var numero))
                return numero > 0 ? numero.ToString() : null;

            if (reader.TokenType == JsonTokenType.String)
            {
                var texto = reader.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(texto) ||
                    texto.Equals("string", StringComparison.OrdinalIgnoreCase) ||
                    texto.Equals("null", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
                return texto;
            }

            throw new JsonException("Formato inválido para o campo 'empresa'. Envie o ID numérico ou o nome da empresa.");
        }

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
        {
            if (value == null)
                writer.WriteNullValue();
            else
                writer.WriteStringValue(value);
        }
    }
}
