using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbProjeto
{
    public DateTime CriadoEm { get; set; }

    public int Id { get; set; }

    public string Nome { get; set; } = null!;

    public string? UrlAlvo { get; set; }

    public string? UrlSwagger { get; set; }

    public int EmpresaId { get; set; } = 1;

    public bool Ativo { get; set; } = true;

    public virtual TbEmpresa? EmpresaNavigation { get; set; }

    public virtual ICollection<TbMapeamentosDependencium> TbMapeamentosDependencia { get; set; } = new List<TbMapeamentosDependencium>();

    public virtual ICollection<TbPlanosTeste> TbPlanosTestes { get; set; } = new List<TbPlanosTeste>();

    public virtual ICollection<TbProjetosUsuario> TbProjetosUsuarios { get; set; } = new List<TbProjetosUsuario>();

    public virtual ICollection<TbRepositoriosGit> TbRepositoriosGits { get; set; } = new List<TbRepositoriosGit>();
    public virtual ICollection<TbUsuario> Usuarios { get; set; } = new List<TbUsuario>();
}
