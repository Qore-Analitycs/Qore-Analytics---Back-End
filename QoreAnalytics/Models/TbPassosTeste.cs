using QoreAnalytics.Enums;
using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbPassosTeste
{
    public int Id { get; set; }

    public int PlanoTesteId { get; set; }

    public TpTipoTeste TipoTeste { get; set; }

    public short NumeroPasso { get; set; }

    public bool EhSeletorEstrito { get; set; }

    public bool EhCriterioCriticoDod { get; set; }

    public string? CodigoIdentificador { get; set; }

    public string TituloPasso { get; set; } = null!;

    public string AcaoExecucao { get; set; } = null!;

    public string? ResultadoEsperado { get; set; }

    public virtual TbPlanosTeste PlanoTeste { get; set; } = null!;

    public virtual ICollection<TbPassosExecucao> TbPassosExecucaos { get; set; } = new List<TbPassosExecucao>();
}
