using QoreAnalytics.Enums;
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

    public short PerfilId { get; set; }

    public string? FotoCaminho { get; set; }

    public byte[] HashSenha { get; set; } = null!;

    public virtual TbPerfi Perfil { get; set; } = null!;

    public virtual ICollection<TbAvaliacoesDod> TbAvaliacoesDods { get; set; } = new List<TbAvaliacoesDod>();

    public virtual ICollection<TbExecucoesDev> TbExecucoesDevs { get; set; } = new List<TbExecucoesDev>();

    public virtual ICollection<TbExecucoesTeste> TbExecucoesTestes { get; set; } = new List<TbExecucoesTeste>();

    public virtual ICollection<TbLogsAuditorium> TbLogsAuditoria { get; set; } = new List<TbLogsAuditorium>();

    public virtual ICollection<TbLogsAutoCura> TbLogsAutoCuras { get; set; } = new List<TbLogsAutoCura>();

    public virtual ICollection<TbPlanosDev> TbPlanosDevs { get; set; } = new List<TbPlanosDev>();

    public virtual ICollection<TbPlanosTeste> TbPlanosTestes { get; set; } = new List<TbPlanosTeste>();

    public virtual ICollection<TbProjetosUsuario> TbProjetosUsuarios { get; set; } = new List<TbProjetosUsuario>();

    public virtual ICollection<TbTokensAtualizacao> TbTokensAtualizacaos { get; set; } = new List<TbTokensAtualizacao>();
}
