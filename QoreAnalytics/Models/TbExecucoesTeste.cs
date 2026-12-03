using QoreAnalytics.Enums;
using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbExecucoesTeste
{
    public DateTime IniciadoEm { get; set; }

    public DateTime? FinalizadoEm { get; set; }

    public int Id { get; set; }

    public int? PlanoTesteId { get; set; }

    public int? CommitGitId { get; set; }

    public TpStatusExecucao StatusExecucao { get; set; } = TpStatusExecucao.PENDENTE;

    public TpStatusDod StatusDod { get; set; } = TpStatusDod.PENDENTE;

    public short PassosAprovados { get; set; }

    public short PassosFalhos { get; set; }

    public short PassosAutoCurados { get; set; }

    public short PassosIgnorados { get; set; }

    public short? TotalPassos { get; set; }

    public string? LogsBrutos { get; set; }

    public Guid? ExecutadoPorUsuarioId { get; set; }

    public virtual TbCommitsGit? CommitGit { get; set; }

    public virtual TbUsuario? ExecutadoPorUsuario { get; set; }

    public virtual TbPlanosTeste? PlanoTeste { get; set; }

    public virtual ICollection<TbAvaliacoesDod> TbAvaliacoesDods { get; set; } = new List<TbAvaliacoesDod>();

    public virtual ICollection<TbExecucoesDev> TbExecucoesDevs { get; set; } = new List<TbExecucoesDev>();

    public virtual ICollection<TbMidiasExecucao> TbMidiasExecucaos { get; set; } = new List<TbMidiasExecucao>();

    public virtual ICollection<TbPassosExecucao> TbPassosExecucaos { get; set; } = new List<TbPassosExecucao>();
}
