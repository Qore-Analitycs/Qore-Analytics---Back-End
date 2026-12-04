using QoreAnalytics.Enums;
using System.Text.Json.Serialization;

namespace QoreAnalytics.DTOs.PassosTesteDto
{
    /// <summary>
    /// DTO de entrada para atualização de um passo de teste existente.
    /// </summary>
    public class AtualizarPassosTesteDto
    {
        public int PlanoTesteId { get; set; }

        public short NumeroPasso { get; set; }

        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TpTipoTeste TipoTeste { get; set; } = TpTipoTeste.FUNCIONAL;

        public string TituloPasso { get; set; } = string.Empty;

        public string AcaoExecucao { get; set; } = string.Empty;

        public string? ResultadoEsperado { get; set; }

        public bool EhCriterioCriticoDod { get; set; } = true;

        public bool EhSeletorEstrito { get; set; } = false;

        public string? CodigoIdentificador { get; set; }
    }
}
