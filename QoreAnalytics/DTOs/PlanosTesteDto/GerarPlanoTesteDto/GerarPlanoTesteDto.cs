namespace QoreAnalytics.DTOs.PlanosTesteDto.GerarPlanoTesteDto
{
    public class GerarPlanoTesteDto
    {
        public string Titulo { get; set; } = "";
        public string Resumo { get; set; } = "";
        public List<RequisitoDto> MatrizRastreabilidade { get; set; } = new();
        public List<PassoTesteDto> Passos { get; set; } = new();
    }
}
