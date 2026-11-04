using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbUsuariosPerfi
{
    public DateTime AtribuidoEm { get; set; }

    public Guid UsuarioId { get; set; }

    public short PerfilId { get; set; }

    public virtual TbPerfi Perfil { get; set; } = null!;

    public virtual TbUsuario Usuario { get; set; } = null!;
}
