namespace QoreAnalytics.DTOs.PlanosTesteDto
{
    public class AtuaizarPlanosTesteDto
    {
        public string Titulo { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string? ModeloIaUtilizado { get; set; }
        public string? PromptOrigem { get; set; }
        public int ProjetoId { get; set; }
    }
}