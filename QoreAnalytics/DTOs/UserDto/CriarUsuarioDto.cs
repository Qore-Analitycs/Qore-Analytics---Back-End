using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace QoreAnalytics.DTOs.UserDto
{
    public class CriarUsuarioDto
    {
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Senha { get; set; } = string.Empty;
        public short PerfilId { get; set; }
        public int? ProjetoId { get; set; }
        public List<int>? ProjetosIds { get; set; }
    }
}
