namespace QoreAnalytics.DTOs.RepositorioDto
{
    public class CriarRepositorioDto
    {
        public string UrlRepositorio { get; set; } = string.Empty;
        public string? Webhook { get; set; }
        public string? HashCommit { get; set; }
        public string BranchPadrao { get; set; } = string.Empty;
        public int ProjetoId { get; set; } = 0;
    }
}
