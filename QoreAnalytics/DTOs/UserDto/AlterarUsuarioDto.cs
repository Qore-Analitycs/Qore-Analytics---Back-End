using System.Collections.Generic;

namespace QoreAnalytics.DTOs.UserDto
{
    public class AlterarUsuarioDto
    {
        public string? Email { get; set; }
        public string? Nome { get; set; }
        public short? PerfilId { get; set; }
        public int? ProjetoId { get; set; }
        public List<int>? ProjetosIds { get; set; }
        public string? SenhaAtual { get; set; }
        public string? NovaSenha { get; set; }
        public string? ConfirmarNovaSenha { get; set; }
    }

    public class AlterarProjetoUsuarioDto
    {
        public int? ProjetoId { get; set; }
        public List<int>? ProjetosIds { get; set; }
    }
}
