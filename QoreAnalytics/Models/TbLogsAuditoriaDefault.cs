using System;
using System.Collections.Generic;
using System.Net;

namespace QoreAnalytics.Models;

public partial class TbLogsAuditoriaDefault
{
    public long Id { get; set; }

    public DateTime CriadoEm { get; set; }

    public Guid? UsuarioId { get; set; }

    public IPAddress EnderecoIp { get; set; } = null!;

    public string NomeAcao { get; set; } = null!;

    public string RecursoAfetado { get; set; } = null!;

    public string? AgenteUsuario { get; set; }

    public string? DadosDetalhesJson { get; set; }

    public virtual TbUsuario? Usuario { get; set; }
}
