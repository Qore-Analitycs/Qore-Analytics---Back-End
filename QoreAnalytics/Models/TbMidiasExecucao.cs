using QoreAnalytics.Enums;
using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbMidiasExecucao
{
    public DateTime ExpiraEm { get; set; }

    public long TamanhoBytes { get; set; }

    public int Id { get; set; }

    public int ExecucaoTesteId { get; set; }

    public TpTipoMidia TipoMidia { get; set; }

    public bool EstaExpurgado { get; set; }

    public string CaminhoArmazenamento { get; set; } = null!;

    public string? ConteudoBase64 { get; set; }

    public virtual TbExecucoesTeste ExecucaoTeste { get; set; } = null!;
}
