using QoreAnalytics.Enums;
using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbPerfi
{
    public short Id { get; set; }

    public TpPerfilUsuario Nome { get; set; }

    public string Descricao { get; set; } = null!;

    public virtual ICollection<TbUsuario> TbUsuarios { get; set; } = new List<TbUsuario>();
}
