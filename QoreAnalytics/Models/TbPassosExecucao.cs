using QoreAnalytics.Enums;
using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbPassosExecucao
{
    public int Id { get; set; }

    public int ExecucaoTesteId { get; set; }

    public int? PassoTesteId { get; set; }

    public int DuracaoMs { get; set; }

    public int TimestampRelativoMs { get; set; }

    public TpStatusPasso StatusPasso { get; set; } = TpStatusPasso.PENDENTE;

    public short NumeroPasso { get; set; }

    public string? CaminhoCapturaTela { get; set; }

    public string? DetalhesErro { get; set; }

    public virtual TbExecucoesTeste ExecucaoTeste { get; set; } = null!;

    public virtual TbPassosTeste? PassoTeste { get; set; }

    public virtual ICollection<TbLogsAutoCura> TbLogsAutoCuras { get; set; } = new List<TbLogsAutoCura>();
}
