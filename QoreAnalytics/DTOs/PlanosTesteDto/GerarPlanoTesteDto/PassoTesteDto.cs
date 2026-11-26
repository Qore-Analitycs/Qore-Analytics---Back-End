namespace QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto
{
    public class PassoTesteDto
    {
        public int Id { get; set; }
        public string Titulo { get; set; } = "";
        public string Acao { get; set; } = "";
        public string Alvo { get; set; } = "";
        public string Descricao { get; set; } = "";
        public string DadosTeste { get; set; } = "";
        public string ResultadoEsperado { get; set; } = "";
        public bool CriterioMinimo { get; set; }
    }
}
