namespace QoreAnalytics.Enums;

public enum TpCamadaArquitetural
{   
    FRONTEND = 1,
    BACKEND = 2,
    INFRA = 3
}

public enum TpDecisaoDod
{
    APROVADO_POR_QA = 1,
    REPROVADO_POR_QA = 2
}

public enum TpPerfilUsuario
{
    DEV = 1,
    QA = 2,
    ADMIN = 3
}

public enum TpStatusDod
{
    PENDENTE = 1,
    APROVADO = 2,
    AVISO_DOD = 3,
    IMPEDITIVO_BLOCKER = 4,
    APROVADO_POR_QA = 5,
    REPROVADO_POR_QA = 6
}

public enum TpStatusExecucao
{
    PENDENTE = 1,
    EXECUTANDO = 2,
    APROVADO = 3,
    FALHO = 4,
    ABORTADO_TIMEOUT = 5,
    ISENTO_NAO_CODIGO = 6
}

public enum TpStatusHomologacaoCura
{
    PENDENTE_REVISAO = 1,
    APROVADO = 2,
    REJEITADO = 3
}

public enum TpStatusPasso
{
    PENDENTE = 1,
    EXECUTANDO = 2,
    APROVADO = 3,
    FALHO = 4,
    APROVADO_COM_CURA = 5,
    IGNORADO = 6
}

public enum TpTipoAlteracaoGit
{
    ADICIONADO = 1,
    MODIFICADO = 2,
    REMOVIDO = 3,
    RENOMEADO = 4
}

public enum TpTipoMidia
{
    VIDEO_WEBM = 1,
    RASTRO_PLAYWRIGHT = 2,
    IMAGEM = 3
}

public enum TpTipoTeste
{
    FUNCIONAL = 1,
    REGRESSAO = 2,
    NEGATIVO = 3,
    BORDA = 4,
    SEGURANCA = 5
}