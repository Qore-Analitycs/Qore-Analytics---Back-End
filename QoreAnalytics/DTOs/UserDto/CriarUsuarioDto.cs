namespace QoreAnalytics.DTOs.UserDto
{
    public class CriarUsuarioDto
    {
        public string Nome { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string Senha { get; set; } = null!;
        public short PerfilId { get; set; }
    }
}
