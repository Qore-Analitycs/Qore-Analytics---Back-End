namespace QoreAnalytics.DTOs.UserDto
{
    public class AlterarUsuarioDto
    {
        public string? Email { get; set; }
        public string? Nome { get; set; }
        public string? SenhaAtual { get; set; }
        public string? NovaSenha { get; set; }
        public string? ConfirmarNovaSenha { get; set; }
    }
}
