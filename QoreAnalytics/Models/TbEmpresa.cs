using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbEmpresa
{
    public int Id { get; set; }

    public string Nome { get; set; } = null!;

    public string Codigo { get; set; } = null!;

    public DateTime CriadoEm { get; set; }

    public virtual ICollection<TbProjeto> TbProjetos { get; set; } = new List<TbProjeto>();
}
