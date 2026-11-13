using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbRepositoriosGit
{
    public int Id { get; set; }

    public int ProjetoId { get; set; }

    public bool EstaAtivo { get; set; }

    public string UrlRepositorio { get; set; } = null!;

    public string SegredoWebhookCriptografado { get; set; } = null!;

    public string BranchPadrao { get; set; } = null!;

    public string? HashCommit { get; set; }

    public virtual TbProjeto Projeto { get; set; } = null!;

    public virtual ICollection<TbCommitsGit> TbCommitsGits { get; set; } = new List<TbCommitsGit>();
}
