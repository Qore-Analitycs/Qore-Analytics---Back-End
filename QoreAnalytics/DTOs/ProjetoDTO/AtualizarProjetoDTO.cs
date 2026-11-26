using QoreAnalytics.Enums;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace QoreAnalytics.DTOs.ProjetoDTO
{
    public class AtualizarProjetoDTO
    {
        [Required(ErrorMessage = "O nome do projeto é obrigatório.")]
        [StringLength(150, MinimumLength = 2, ErrorMessage = "O nome deve ter entre 2 e 150 caracteres.")]
        public string Nome { get; set; } = null!;

        [EnumDataType(typeof(TpEmpresa))]
        [JsonConverter(typeof(TpEmpresaNullableJsonConverter))]
        public TpEmpresa? Empresa { get; set; }

        public int? EmpresaId { get; set; }

        public bool? Ativo { get; set; }

        public List<Guid>? UsuariosIds { get; set; }
    }

    public class VincularUsuariosProjetoDTO
    {
        public List<Guid> UsuariosIds { get; set; } = new();
    }
}
