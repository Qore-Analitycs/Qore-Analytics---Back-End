using QoreAnalytics.Enums;
using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbLogsAutoCura
{
    public DateTime CriadoEm { get; set; }

    public Guid? RevisadoPorUsuarioId { get; set; }

    public int Id { get; set; }

    public int PassoExecucaoId { get; set; }

	public TpStatusHomologacaoCura StatusHomologacao { get; set; }
	public decimal PontuacaoConfianca { get; set; }

    public string SeletorOriginal { get; set; } = null!;

    public string SeletorCurado { get; set; } = null!;

    public string? JustificativaRevisao { get; set; }

    public virtual TbPassosExecucao PassoExecucao { get; set; } = null!;

    public virtual TbUsuario? RevisadoPorUsuario { get; set; }
}
