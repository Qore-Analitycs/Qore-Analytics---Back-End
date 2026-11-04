using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbTokensAtualizacao
{
    public DateTime ExpiraEm { get; set; }

    public DateTime? SubstituidoEm { get; set; }

    public Guid Id { get; set; }

    public Guid UsuarioId { get; set; }

    public bool EstaRevogado { get; set; }

    public string HashToken { get; set; } = null!;

    public virtual TbUsuario Usuario { get; set; } = null!;
}
