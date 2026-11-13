namespace QoreAnalytics.DTOs.PlanosTesteDto
{
    public class LerPlanosTesteDto
    {
        public int Id { get; set; }
        public DateTime CriadoEm { get; set; }
        public string TituloTeste { get; set; } = string.Empty;
        public string UrlAlvo { get; set; } = string.Empty;
        public string? ModeloIaUtilizado { get; set; }
        public string? PromptOrigem { get; set; }
        public int ProjetoId { get; set; }
    }
}