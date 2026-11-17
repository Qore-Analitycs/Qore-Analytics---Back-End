namespace QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto
{
    public class PassoTesteDto
    {
        public int Id { get; set; }
        public string Codigo { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string Tecnica { get; set; } = "";
        public string Prioridade { get; set; } = "";
        public string PreCondicao { get; set; } = "";
        public string DadosTeste { get; set; } = "";
        public string Acao { get; set; } = "";
        public string Alvo { get; set; } = "";
        public string Descricao { get; set; } = "";
        public string ResultadoEsperado { get; set; } = "";
        public bool CriterioMinimo { get; set; }
        public string CriterioMinimoDescricao { get; set; } = "";
        public List<string> CriteriosMinimos { get; set; } = new();
    }
}
