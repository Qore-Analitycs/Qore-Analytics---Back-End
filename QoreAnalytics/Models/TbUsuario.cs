using System;
using System.Collections.Generic;

namespace QoreAnalytics.Models;

public partial class TbUsuario
{
    public DateTime CriadoEm { get; set; }

    public Guid Id { get; set; }

    public bool EstaAtivo { get; set; }

    public string Nome { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string HashSenha { get; set; } = null!;

    public short? PerfilId { get; set; }

    public virtual TbPerfi? Perfil { get; set; }

    public virtual ICollection<TbAvaliacoesDod> TbAvaliacoesDods { get; set; } = new List<TbAvaliacoesDod>();

    public virtual ICollection<TbLogsAuditoria202610> TbLogsAuditoria202610s { get; set; } = new List<TbLogsAuditoria202610>();

    public virtual ICollection<TbLogsAuditoria202611> TbLogsAuditoria202611s { get; set; } = new List<TbLogsAuditoria202611>();

    public virtual ICollection<TbLogsAuditoria202612> TbLogsAuditoria202612s { get; set; } = new List<TbLogsAuditoria202612>();

    public virtual ICollection<TbLogsAuditoriaDefault> TbLogsAuditoriaDefaults { get; set; } = new List<TbLogsAuditoriaDefault>();

    public virtual ICollection<TbLogsAutoCura> TbLogsAutoCuras { get; set; } = new List<TbLogsAutoCura>();

    public virtual ICollection<TbTokensAtualizacao> TbTokensAtualizacaos { get; set; } = new List<TbTokensAtualizacao>();
}
