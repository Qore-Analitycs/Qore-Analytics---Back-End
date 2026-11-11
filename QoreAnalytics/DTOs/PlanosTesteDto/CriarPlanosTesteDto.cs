namespace QoreAnalytics.DTOs.PlanosTesteDto
{
    public class CriarPlanosTesteDto
    {
        public string TituloTeste { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string? ModeloIaUtilizado { get; set; }
        public string? PromptOrigem { get; set; }
        public int ProjetoId { get; set; }
    }
}
