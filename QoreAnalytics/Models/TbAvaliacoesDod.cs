using QoreAnalytics.Enums;
using System;
using System.Collections.Generic;
using System.Net;

namespace QoreAnalytics.Models;

public partial class TbAvaliacoesDod
{
    public DateTime AssinadoEm { get; set; }

    public Guid AvaliadoPorUsuarioId { get; set; }

    public int Id { get; set; }

    public int ExecucaoTesteId { get; set; }

    public TpDecisaoDod DecisaoParecer { get; set; }

    public string HashAssinatura { get; set; } = null!;

    public string JustificativaTecnica { get; set; } = null!;

    public string? AssinaturaImagem { get; set; }

    public bool TermoAceito { get; set; } = true;

    public IPAddress? EnderecoIp { get; set; }

    public virtual TbUsuario AvaliadoPorUsuario { get; set; } = null!;

    public virtual TbExecucoesTeste ExecucaoTeste { get; set; } = null!;
}
