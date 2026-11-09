namespace QoreAnalytics.DTOs.UserDto
{
    public class ListarUsuarioDto
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = null!;
        public string Email { get; set; } = null!;
        public bool Ativo { get; set; }
        public string Cargo { get; set; } = null!;
    }
}
