namespace QoreAnalytics.DTOs.AutenticacaoDto
{
    public class MeDto
    {
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Cargo { get; set; } = string.Empty;
        public Guid id { get; set; }
        public string? pathFoto { get; set; }
    }
}
