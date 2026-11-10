using QoreAnalytics.Enums;
using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbMapeamentosDependencium
{
    public int Id { get; set; }

    public int ProjetoId { get; set; }

    public int PlanoTesteId { get; set; }

	public TpCamadaArquitetural TipoCamada { get; set; }
	public string PadraoArquivoOrigem { get; set; } = null!;

    public virtual TbPlanosTeste PlanoTeste { get; set; } = null!;

    public virtual TbProjeto Projeto { get; set; } = null!;
}
