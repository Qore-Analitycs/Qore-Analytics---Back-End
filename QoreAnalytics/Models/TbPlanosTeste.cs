using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbPlanosTeste
{
    public DateTime CriadoEm { get; set; }

    public int Id { get; set; }

    public int ProjetoId { get; set; }

    public string Titulo { get; set; } = null!;

    public string UrlAlvo { get; set; } = null!;

    public string? ModeloIaUtilizado { get; set; }

    public string? PromptOrigem { get; set; }

    public Guid? CriadoPorUsuarioId { get; set; }

    public virtual TbUsuario? CriadoPorUsuario { get; set; }

    public virtual TbProjeto Projeto { get; set; } = null!;

    public virtual ICollection<TbExecucoesTeste> TbExecucoesTestes { get; set; } = new List<TbExecucoesTeste>();

    public virtual ICollection<TbMapeamentosDependencium> TbMapeamentosDependencia { get; set; } = new List<TbMapeamentosDependencium>();

    public virtual ICollection<TbPassosTeste> TbPassosTestes { get; set; } = new List<TbPassosTeste>();

    public virtual ICollection<TbPlanosDev> TbPlanosDevs { get; set; } = new List<TbPlanosDev>();
}
