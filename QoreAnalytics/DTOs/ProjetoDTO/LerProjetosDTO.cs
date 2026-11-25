namespace QoreAnalytics.DTOs.ProjetoDTO
{
    public class LerProjetosDTO
    {
        public int Id { get; set; }

        public DateTime CriadoEm { get; set; }

        public string Nome { get; set; } = null!;

        public string UrlAlvo { get; set; } = null!;

        public string? UrlSwagger { get; set; }

        public List<UsuarioResumoDTO> Usuarios { get; set; } = new();
    }

    public class UsuarioResumoDTO
    {
        public Guid Id { get; set; }

        public string Nome { get; set; } = null!;

        public string Email { get; set; } = null!;

        public string Cargo { get; set; } = string.Empty;
    }
}
