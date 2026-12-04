using NpgsqlTypes;
using System.ComponentModel.DataAnnotations;

namespace QoreAnalytics.Enums;

public enum TpCamadaArquitetural
{
	[PgName("FRONTEND")]
	FRONTEND = 1,
	[PgName("BACKEND")]
	BACKEND = 2,
	[PgName("INFRA")]
	INFRA = 3
}

public enum TpDecisaoDod
{
	[PgName("APROVADO_POR_QA")]
	APROVADO_POR_QA = 1,
	[PgName("REPROVADO_POR_QA")]
	REPROVADO_POR_QA = 2
}

public enum TpPerfilUsuario
{
	[PgName("DEV")]
	DEV = 1,
	[PgName("QA")]
	QA = 2,
	[PgName("ADMIN")]
	ADMIN = 3
}

public enum TpStatusDod
{
	[PgName("PENDENTE")]
	PENDENTE = 1,
	[PgName("APROVADO")]
	APROVADO = 2,
	[PgName("AVISO_DOD")]
	AVISO_DOD = 3,
	[PgName("IMPEDITIVO_BLOCKER")]
	IMPEDITIVO_BLOCKER = 4,
	[PgName("APROVADO_POR_QA")]
	APROVADO_POR_QA = 5,
	[PgName("REPROVADO_POR_QA")]
	REPROVADO_POR_QA = 6
}

public enum TpStatusExecucao
{
	[PgName("PENDENTE")]
	PENDENTE = 1,
	[PgName("EXECUTANDO")]
	EXECUTANDO = 2,
	[PgName("APROVADO")]
	APROVADO = 3,
	[PgName("FALHO")]
	FALHO = 4,
	[PgName("ABORTADO_TIMEOUT")]
	ABORTADO_TIMEOUT = 5,
	[PgName("ISENTO_NAO_CODIGO")]
	ISENTO_NAO_CODIGO = 6
}

public enum TpStatusHomologacaoCura
{
	[PgName("PENDENTE_REVISAO")]
	PENDENTE_REVISAO = 1,
	[PgName("APROVADO")]
	APROVADO = 2,
	[PgName("REJEITADO")]
	REJEITADO = 3
}

public enum TpStatusPasso
{
	[PgName("PENDENTE")]
	PENDENTE = 1,
	[PgName("EXECUTANDO")]
	EXECUTANDO = 2,
	[PgName("APROVADO")]
	APROVADO = 3,
	[PgName("FALHO")]
	FALHO = 4,
	[PgName("APROVADO_COM_CURA")]
	APROVADO_COM_CURA = 5,
	[PgName("IGNORADO")]
	IGNORADO = 6
}

public enum TpTipoAlteracaoGit
{
	[PgName("ADICIONADO")]
	ADICIONADO = 1,
	[PgName("MODIFICADO")]
	MODIFICADO = 2,
	[PgName("REMOVIDO")]
	REMOVIDO = 3,
	[PgName("RENOMEADO")]
	RENOMEADO = 4
}

public enum TpTipoMidia
{
	[PgName("VIDEO_WEBM")]
	VIDEO_WEBM = 1,
	[PgName("RASTRO_PLAYWRIGHT")]
	RASTRO_PLAYWRIGHT = 2,
	[PgName("IMAGEM")]
	IMAGEM = 3
}

public enum TpTipoTeste
{
	[PgName("FUNCIONAL")]
	FUNCIONAL = 1,
	[PgName("REGRESSAO")]
	REGRESSAO = 2,
	[PgName("NEGATIVO")]
	NEGATIVO = 3,
	[PgName("BORDA")]
	BORDA = 4,
	[PgName("SEGURANCA")]
	SEGURANCA = 5
}

public enum TpEmpresa
{
    [Display(Name = "Alfa Soluções")][PgName("ALFA_SOLUCOES")] ALFA_SOLUCOES = 1,
    [Display(Name = "Beta Sistemas")][PgName("BETA_SISTEMAS")] BETA_SISTEMAS = 2,
    [Display(Name = "Gama Tecnologia")][PgName("GAMA_TECNOLOGIA")] GAMA_TECNOLOGIA = 3
}
