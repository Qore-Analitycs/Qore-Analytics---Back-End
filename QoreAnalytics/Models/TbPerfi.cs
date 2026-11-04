using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbPerfi
{
    public short Id { get; set; }

    public string Descricao { get; set; } = null!;

    public virtual ICollection<TbUsuariosPerfi> TbUsuariosPerfis { get; set; } = new List<TbUsuariosPerfi>();
}
