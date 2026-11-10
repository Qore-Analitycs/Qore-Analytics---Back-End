using System.ComponentModel.DataAnnotations;

namespace QoreAnalytics.DTOs.ProjetoDTO
{
    public class AtualizarProjetoDTO
    {
        [Required(ErrorMessage = "O nome do projeto é obrigatório.")]
        [StringLength(150, MinimumLength = 2, ErrorMessage = "O nome deve ter entre 2 e 150 caracteres.")]
        public string Nome { get; set; } = null!;

        [Required(ErrorMessage = "A URL Alvo é obrigatória.")]
        [MaxLength(300, ErrorMessage = "A URL Alvo não pode exceder 300 caracteres.")]
        public string UrlAlvo { get; set; } = null!;

        [MaxLength(300, ErrorMessage = "A URL Swagger não pode exceder 300 caracteres.")]
        public string? UrlSwagger { get; set; }

        [Required(ErrorMessage = "O projeto deve estar vinculado a pelo menos um usuário.")]
        [MinLength(1, ErrorMessage = "Informe ao menos um ID de usuário.")]
        public List<Guid> UsuariosIds { get; set; } = new();
    }
}
