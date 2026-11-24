namespace QoreAnalytics.DTOs.UserDto
{
    public class CriarUsuarioDto
    {
        public string Nome { get; set; }
        public string Email { get; set; }
        public string Senha { get; set; }
        public short PerfilId { get; set; }
        public string Empresa { get; set; }
    }
}
