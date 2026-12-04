using System;

namespace QoreAnalytics.Models;

public partial class TbPlanosDev
{
    public int PlanoTesteId { get; set; }

    public Guid UsuarioId { get; set; }

    public DateTime AtribuidoEm { get; set; }

    public virtual TbPlanosTeste PlanoTeste { get; set; } = null!;

    public virtual TbUsuario Usuario { get; set; } = null!;
}
