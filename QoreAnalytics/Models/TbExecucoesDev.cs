using System;

namespace QoreAnalytics.Models;

public partial class TbExecucoesDev
{
    public int ExecucaoTesteId { get; set; }

    public Guid UsuarioId { get; set; }

    public DateTime AtribuidoEm { get; set; }

    public virtual TbExecucoesTeste ExecucaoTeste { get; set; } = null!;

    public virtual TbUsuario Usuario { get; set; } = null!;
}
