using QoreAnalytics.Enums;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QoreAnalytics.DTOs.ProjetoDTO
{
    public class CriarProjetoDTO
    {
        [Required(ErrorMessage = "O nome do projeto é obrigatório.")]
        [StringLength(150, MinimumLength = 2, ErrorMessage = "O nome deve ter entre 2 e 150 caracteres.")]
        public string Nome { get; set; } = null!;

        [EnumDataType(typeof(TpEmpresa))]
        [JsonConverter(typeof(TpEmpresaNullableJsonConverter))]
        public TpEmpresa? Empresa { get; set; }

        public int? EmpresaId { get; set; }

        public List<Guid>? UsuariosIds { get; set; }
    }

    public sealed class TpEmpresaNullableJsonConverter : JsonConverter<TpEmpresa?>
    {
        public override TpEmpresa? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return null;

            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var numero))
            {
                return Enum.IsDefined(typeof(TpEmpresa), numero)
                    ? (TpEmpresa)numero
                    : throw new JsonException($"Empresa inválida ({numero}). Valores aceitos: 1, 2 ou 3.");
            }

            if (reader.TokenType == JsonTokenType.String)
            {
                var texto = reader.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(texto) || texto.Equals("string", StringComparison.OrdinalIgnoreCase))
                    return null;

                if (int.TryParse(texto, out var numeroStr) && Enum.IsDefined(typeof(TpEmpresa), numeroStr))
                    return (TpEmpresa)numeroStr;

                if (Enum.TryParse<TpEmpresa>(texto, ignoreCase: true, out var direto))
                    return direto;

                var normalizado = RemoverAcentos(texto).ToLowerInvariant();
                foreach (var valor in Enum.GetValues<TpEmpresa>())
                {
                    if (RemoverAcentos(valor.NomeExibicao()).Equals(normalizado, StringComparison.OrdinalIgnoreCase))
                        return valor;
                }

                throw new JsonException($"Empresa inválida ('{texto}').");
            }

            throw new JsonException("Formato inválido para o campo 'empresa'.");
        }

        public override void Write(Utf8JsonWriter writer, TpEmpresa? value, JsonSerializerOptions options)
        {
            if (!value.HasValue)
                writer.WriteNullValue();
            else
                writer.WriteNumberValue((int)value.Value);
        }

        private static string RemoverAcentos(string valor)
        {
            var formD = valor.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(formD.Length);
            foreach (var c in formD)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
