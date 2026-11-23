namespace QoreAnalytics.DTOs.AutenticacaoDto
{
    public class TokenDto
    {
        public string Token { get; set; } = null!;
        public Guid UsuarioId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Cargo { get; set; } = string.Empty;
    }
}
