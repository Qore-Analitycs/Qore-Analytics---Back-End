namespace QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto
{
    public class RequisitoDto
    {
        public string IdRequisito { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string Categoria { get; set; } = "";
        public string Modulo { get; set; } = "";
        public List<string> ArquivosAfetados { get; set; } = new();
        public List<string> CasosTesteIds { get; set; } = new();
        public string StatusCobertura { get; set; } = "";
        public string Prioridade { get; set; } = "";
        public string Justificativa { get; set; } = "";
    }
}
