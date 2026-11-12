using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbProjetosUsuario
{
    public DateTime AtribuidoEm { get; set; }

    public int ProjetoId { get; set; }

    public Guid UsuarioId { get; set; }

    public virtual TbProjeto Projeto { get; set; } = null!;

    public virtual TbUsuario Usuario { get; set; } = null!;
}
