using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbCommitsGit
{
    public DateTime DataCommit { get; set; }

    public int Id { get; set; }

    public int RepositorioId { get; set; }

    public string HashCommit { get; set; } = null!;

    public string NomeBranch { get; set; } = null!;

    public string NomeAutor { get; set; } = null!;

    public string Mensagem { get; set; } = null!;

    public virtual TbRepositoriosGit Repositorio { get; set; } = null!;

    public virtual ICollection<TbExecucoesTeste> TbExecucoesTestes { get; set; } = new List<TbExecucoesTeste>();
}
