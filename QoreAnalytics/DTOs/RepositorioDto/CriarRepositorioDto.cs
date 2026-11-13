namespace QoreAnalytics.DTOs.RepositorioDto
{
    public class CriarRepositorioDto
    {
        public string UrlRepositorio { get; set; }
        public string Webhook { get; set; } = string.Empty;
        public string BranchPadrao { get; set; }
        public int ProjetoId { get; set; } = 0;
    }
}
