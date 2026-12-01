using QoreAnalytics.DTOs.ProjetoDTO;
using System.ComponentModel.DataAnnotations;

namespace QoreAnalytics.DTOs.EmpresaDto
{
    public class CriarEmpresaDTO
    {
        [Required(ErrorMessage = "O nome da empresa é obrigatório.")]
        [StringLength(120, MinimumLength = 2, ErrorMessage = "O nome da empresa deve ter entre 2 e 120 caracteres.")]
        public string Nome { get; set; } = null!;
    }

    public class ListarEmpresaDTO
    {
        public int Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public string Codigo { get; set; } = string.Empty;
        public DateTime CriadoEm { get; set; }
        public int TotalProjetos => Projetos?.Count ?? 0;
        public List<LerProjetosDTO> Projetos { get; set; } = new();
    }
}
