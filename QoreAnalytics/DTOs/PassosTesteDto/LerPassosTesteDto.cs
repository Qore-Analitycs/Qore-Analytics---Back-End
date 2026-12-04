using QoreAnalytics.Enums;
using System.Text.Json.Serialization;

namespace QoreAnalytics.DTOs.PassosTesteDto
{
    public class LerPassosTesteDto
    {
        public int Id { get; set; }

        public int PlanoTesteId { get; set; }

        public short NumeroPasso { get; set; }

        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TpTipoTeste TipoTeste { get; set; }

        public string TituloPasso { get; set; } = string.Empty;

        public string AcaoExecucao { get; set; } = string.Empty;

        public string? ResultadoEsperado { get; set; }

        public bool EhCriterioCriticoDod { get; set; }

        public bool EhSeletorEstrito { get; set; }

        public string? CodigoIdentificador { get; set; }
    }
}
