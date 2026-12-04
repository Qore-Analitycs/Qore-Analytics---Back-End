namespace QoreAnalytics.DTOs.RepositorioDto
{
    public class ListarRepositorioDto
    {
        public string UrlRepositorio { get; set; } = string.Empty;
        public string Webhook { get; set; } = string.Empty;
        public string BranchPadrao { get; set; } = string.Empty;
        public int Id { get; set; }
        public int ProjetoId { get; set; }
    }
}
